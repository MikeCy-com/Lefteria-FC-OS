using System;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace PlayerX.Simulation
{
    // Private format for the installed match scenery. No glTF, image or
    // network parsing on the simulation tick. Each batch uses 16-bit indices.
    public static class VenueData
    {
        public static void Read(byte[] data, Action<int,bool,short[],byte[]> visit)
        {
            using var input = new MemoryStream(data,false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var reader = new BinaryReader(gzip);
            if (reader.ReadInt32() != 0x31425850) throw new InvalidDataException("PlayerX arena");
            int count = reader.ReadInt32();
            if (count < 16 || count > 32) throw new InvalidDataException("Arena count");
            int sectors = 0;
            for (int c=0; c<count; c++)
            {
                int side=reader.ReadByte(), roof=reader.ReadByte(), n=reader.ReadUInt16();
                if (side>7 || roof>1 || n<1 || n>16000) throw new InvalidDataException("Arena sector");
                sectors |= 1 << (side+8*roof);
                var xyz=new short[n*12];
                var raw=reader.ReadBytes(n*24);
                var rgb=reader.ReadBytes(n*3);
                if (rgb.Length!=n*3) throw new EndOfStreamException();
                int at=0;
                for (int column=0;column<12;column++)
                {
                    int cm=0;
                    for (int j=column;j<xyz.Length;j+=12)
                    {
                        cm+=(short)(raw[at] | raw[at+1]<<8);
                        at+=2;
                        if (Math.Abs(cm)>11200) throw new InvalidDataException("Arena position");
                        xyz[j]=(short)cm;
                    }
                }
                visit(side,roof!=0,xyz,rgb);
            }
            if (sectors!=65535 || gzip.ReadByte()!=-1) throw new InvalidDataException("Incomplete arena");
        }

        public static float Span(short cm, float half, float extent, float scale)
        {
            float v=cm*.01f;
            return v*scale+Math.Clamp(v,-half,half)*(extent/half-scale);
        }
    }

    [Serializable]
    public sealed class StadiumCard
    {
        public string text, theme;
        public bool Valid() => (theme=="gold" || theme=="white" || theme=="lime") &&
            text!=null && text.Length>0 && text.Length<=36 && text.Trim()==text &&
            Regex.IsMatch(text, @"\A[A-Za-z0-9À-ÖØ-öø-ÿΆΈΉΊΌΎΏΐ-ώ &'.()!+,\-]+\z") &&
            Regex.IsMatch(text, "[A-Za-z0-9À-ÖØ-öø-ÿΆ-ώ]");
    }

    [Serializable]
    public sealed class StadiumFeed
    {
        public int version, seconds, ttl;
        public string effect;
        public StadiumCard[] cards;
        public bool Valid()
        {
            if (version!=1 || ttl<1 || ttl>45 || seconds<4 || seconds>30 ||
                (effect!="cut" && effect!="slide" && effect!="fade") ||
                cards==null || cards.Length<1 || cards.Length>8) return false;
            foreach (var card in cards) if (card==null || !card.Valid()) return false;
            return true;
        }
    }

    public sealed class SignRotation
    {
        private static readonly StadiumFeed Local=new StadiumFeed {version=1,seconds=8,ttl=45,effect="fade",
            cards=new[]{new StadiumCard{text="PLAYERX",theme="lime"},
                        new StadiumCard{text="ΛΕΥΤΕΡΙΑ FC",theme="gold"},
                        new StadiumCard{text="ONE TEAM - ONE DREAM",theme="white"}}};
        private StadiumFeed playlist=Local;
        private double expiry=double.PositiveInfinity;
        private float time;
        public int Slot => (int)(time/playlist.seconds);
        public StadiumCard Card => playlist.cards[Slot];
        public string Effect => playlist.effect;
        public float Transition => playlist.cards.Length<2 || playlist.effect=="cut" ? 0 :
            Math.Max(0,1-(playlist.seconds-time%playlist.seconds)/.32f);

        public void Replace(StadiumFeed list,double started)
        {
            var next=list!=null && list.Valid()?list:Local;
            expiry=next==Local?double.PositiveInfinity:started+next.ttl;
            bool same=next.seconds==playlist.seconds && next.effect==playlist.effect &&
                next.cards.Length==playlist.cards.Length;
            for (int i=0;same && i<next.cards.Length;i++)
                same=next.cards[i].text==playlist.cards[i].text && next.cards[i].theme==playlist.cards[i].theme;
            if (same) return;
            time=0;
            playlist=next;
        }

        public void Advance(double now,float delta)
        {
            if (now>=expiry) Replace(null,now);
            time=(time+Math.Clamp(delta,0,.2f))%(playlist.seconds*playlist.cards.Length);
        }
    }
}
