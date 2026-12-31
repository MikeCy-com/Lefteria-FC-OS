using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PlayerX.Simulation
{
    // One immutable, approved starting situation. The server chooses the week and
    // role. No local calendar comparison, next-week cache or progression writes.
    public sealed class WeeklyScene
    {
        public const int Limit = 4096;
        public readonly int Version, Controlled, Owner;
        public readonly string Title, Objective;
        public readonly DateTime Monday;
        public readonly FormatPitch Field;
        public FormatRole Role => Field.Role(Controlled);
        private readonly Point[] positions;
        public Point At(int index) => positions[index];

        private WeeklyScene(Reader input)
        {
            var names=new HashSet<string>();
            var slots=new List<(int x,int y)>();
            string position=null;
            input.Need('{');
            for (int i=0;i<10;i++)
            {
                if (i!=0) input.Need(',');
                string field=input.Text();
                if (!names.Add(field)) throw new InvalidDataException();
                input.Need(':');
                switch (field)
                {
                    case "schema": input.Number(1,1); break;
                    case "version": Version=input.Number(1,int.MaxValue); break;
                    case "week_start":
                        if (!DateTime.TryParseExact(input.Text(),"yyyy-MM-dd",CultureInfo.InvariantCulture,
                              DateTimeStyles.None,out var date) || date.DayOfWeek!=DayOfWeek.Monday)
                            throw new InvalidDataException();
                        Monday=date;
                        break;
                    case "position": position=input.Text(); break;
                    case "title": Title=input.Text(96); break;
                    case "objective": Objective=input.Text(240); break;
                    case "size":
                        int size=input.Number(5,11);
                        if (size%2==0) throw new InvalidDataException();
                        Field=new FormatPitch(size);
                        break;
                    case "controlled": Controlled=input.Number(0,10); break;
                    case "owner": Owner=input.Number(0,21); break;
                    case "players":
                        input.Need('[');
                        do
                        {
                            if (slots.Count==22) throw new InvalidDataException();
                            input.Need('{');
                            string a=input.Text(); input.Need(':'); int v=input.Number(4,96);
                            input.Need(',');
                            string b=input.Text(); input.Need(':'); int w=input.Number(4,96);
                            input.Need('}');
                            if (a=="x" && b=="y") slots.Add((v,w));
                            else if (a=="y" && b=="x") slots.Add((w,v));
                            else throw new InvalidDataException();
                        } while (input.Take(','));
                        input.Need(']');
                        break;
                    default: throw new InvalidDataException();
                }
            }
            input.Need('}');
            if (!input.Done || slots.Count!=Field.Size*2 || Owner>=slots.Count || Controlled>=Field.Size)
                throw new InvalidDataException();
            string role=Role switch {
                FormatRole.Keeper => "goalkeeper", FormatRole.Back => "defender",
                FormatRole.Midfield => "midfielder", _ => "forward"
            };
            if (position!=role) throw new InvalidDataException();
            positions=new Point[slots.Count];
            for (int i=0;i<slots.Count;i++)
            {
                var (x,y)=slots[i];
                if (i%Field.Size==0 && (x!=(i==0 ? 4 : 96) || y<45 || y>55))
                    throw new InvalidDataException();
                for (int j=0;j<i;j++)
                {
                    // Work in centimetres so that exactly one metre is legal.
                    float dx=(x-slots[j].x)*Field.Length, dy=(y-slots[j].y)*Field.Width;
                    if (dx*dx+dy*dy<10000) throw new InvalidDataException();
                }
                positions[i]=new Point(x*Field.Length/100,y*Field.Width/100);
            }
        }

        public static WeeklyScene Decode(byte[] body,int count)
        {
            if (body==null || count<1 || count>Limit || count>body.Length) return null;
            try { return new WeeklyScene(new Reader(new UTF8Encoding(false,true).GetString(body,0,count))); }
            catch (DecoderFallbackException) { return null; }
            catch (InvalidDataException) { return null; }
        }

        // Unity JsonUtility silently defaults missing indices to 0, a valid
        // keeper. Accept only the exact bounded object, in any member order.
        private sealed class Reader
        {
            private readonly string json;
            private int at;
            internal Reader(string value) { json=value; }
            private char Next => at<json.Length ? json[at] : '\0';
            private void Skip() { while (Next is ' ' or '\t' or '\n' or '\r') at++; }
            internal bool Done { get { Skip(); return at==json.Length; } }
            internal bool Take(char c)
            {
                Skip();
                if (Next!=c) return false;
                ++at;
                return true;
            }
            internal void Need(char c) { if (!Take(c)) throw new InvalidDataException(); }
            internal int Number(int min,int max)
            {
                Skip();
                int start=at;
                while (Next>='0' && Next<='9') ++at;
                if (at==start || at-start>10 || at-start>1 && json[start]=='0' ||
                    !int.TryParse(json.Substring(start,at-start),NumberStyles.None,CultureInfo.InvariantCulture,out int n)
                    || n<min || n>max) throw new InvalidDataException();
                return n;
            }
            internal string Text(int max=24)
            {
                Need('"');
                var value=new StringBuilder();
                while (Next!='"')
                {
                    if (at>=json.Length || value.Length>=max) throw new InvalidDataException();
                    char c=json[at++];
                    if (c=='\\')
                    {
                        if (at>=json.Length) throw new InvalidDataException();
                        c=json[at++];
                        if (c=='u')
                        {
                            int code=0;
                            for (int i=0;i<4;i++)
                            {
                                int digit="0123456789abcdef".IndexOf(char.ToLowerInvariant(Next));
                                if (digit<0) throw new InvalidDataException();
                                code=code*16+digit;
                                ++at;
                            }
                            c=(char)code;
                        }
                        else if (c!='"' && c!='/' && c!='\\') throw new InvalidDataException();
                    }
                    if (char.IsControl(c) || c=='<' || c=='>' || char.GetUnicodeCategory(c)==UnicodeCategory.Format ||
                        c=='\u2028' || c=='\u2029') throw new InvalidDataException();
                    value.Append(c);
                }
                ++at;
                string result=value.ToString();
                if (string.IsNullOrWhiteSpace(result)) throw new InvalidDataException();
                for (int i=0;i<result.Length;i++)
                {
                    if (!char.IsSurrogate(result[i])) continue;
                    if (!char.IsSurrogatePair(result,i)) throw new InvalidDataException();
                    ++i;
                }
                return result;
            }
        }
    }
}
