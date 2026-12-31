using System;
using System.IO;
using System.Linq;
using System.Text;
using PlayerX.Editor;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    // A rotating leg only tests the importer. It is never a game asset.
    private static string BvhFixture(int fps, bool left = false)
    {
        const string channels = "CHANNELS 3 Yrotation Zrotation Xrotation ";
        string Joint(string name, string offset, string children = "") =>
            "JOINT rig:" + name + " { OFFSET " + offset + " " + channels + children + "} ";
        string Arm(string s, int side) => Joint(s+"Arm", side*17+" 0 0",
            Joint(s+"ForeArm", "0 -28 0", Joint(s+"Hand", "0 -23 5")));
        string Leg(string s, int side) => Joint(s+"UpLeg", side*10+" 0 0", Joint(s+"Leg", "0 -43 0",
            Joint(s+"Foot", "0 -42 0", Joint(s+"ToeBase", "0 -4 15"))));
        var bvh = new StringBuilder("HIERARCHY ROOT rig:Hips { OFFSET 0 0 0 CHANNELS 6 Xposition Yposition Zposition Xrotation Zrotation Yrotation ");
        bvh.Append(Joint("Neck","0 50 0",Arm("Left",-1) + Arm("Right",1))).Append(Leg("Left",-1)).Append(Leg("Right",1));
        bvh.Append("}\nMOTION\nFrames: ").Append(fps+1).Append("\nFrame Time: ")
            .Append((1f/fps).ToString("R",System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        for (int i = 0; i <= fps; i++)
        {
            int swing = Math.Clamp((fps/2 - i) * 360 / fps, -56, 44);
            bvh.Append("0 94 0 0 0 0");
            for (int j = 0; j < 15; j++) bvh.Append(" 0 0 ").Append(j == (left ? 7 : 11) ? swing : 0);
            bvh.Append('\n');
        }
        return bvh.ToString();
    }

    private static void CheckMotionImports(string[] args)
    {
        string fixture = BvhFixture(60);
        var capture = FootballBvh.Read(fixture, Moment.Pass, 30, false);
        var pass = capture.Build(Moment.Pass);
        var mirror = FootballBvh.Read(BvhFixture(240,true), Moment.Pass,120,true).Build(Moment.Pass);
        var takes = new FootballTakes(pass,null,null);
        Check(takes.For(Moment.Pass) == pass && takes.Source(Moment.Pass).Contains("Private BVH") &&
            takes.Source(Moment.Shot) == "CMU 10_03" && takes.Source(Moment.Cross) == "CMU 11_01",
            "take assignment and built-in provenance stay separate by action");
        Check(Array.TrueForAll(new[] {0, 4, 8, 11, 16, 20}, i =>
            Math.Abs(pass.Samples[i].Right.Forward - mirror.Samples[i].Right.Forward) < .1f &&
            Math.Abs(pass.Samples[i].Right.Spread - mirror.Samples[i].Right.Spread) < .1f),
            "60 and 240 Hz opposite-foot recordings resample and mirror on the same timeline");
        var imported = CapturedMotion.Strike(0,Moment.Pass,takes);
        var original = CapturedMotion.Strike(0,Moment.Pass);
        Check(imported.Left.Twist==0 && imported.Right.Palm==0 && imported.Left.Forearm==0 &&
            original.Right.Palm!=0 && original.Left.Forearm!=0 &&
            CapturedMotion.Strike(0,Moment.Cross,takes).Equals(CapturedMotion.Strike(0,Moment.Cross)),
            "private pass owns both arms and leaves the captured cross intact");
        var game = new Session();
        game.Advance(Pitch.Step, new Controls(default, action: Kick.Pass, receiver: 11));
        var stock = new PlayerPose();
        var custom = new PlayerPose { Takes = takes };
        stock.Outfield(game.From,game.To,1,0);
        custom.Outfield(game.From,game.To,1,0);
        Check(stock.Local[14].Y != custom.Local[14].Y && stock.Drop == custom.Drop &&
              stock.Local[11].X == custom.Local[11].X && stock.Local[12].X == custom.Local[12].X &&
              game.Live.Event == Moment.Pass, "private movement reaches the releasing player while preserving impact");
        var privateShot = FootballBvh.Read(fixture, Moment.Shot, 30, false).Build(Moment.Shot);
        custom.Takes = new FootballTakes(null, null, privateShot);
        int leaks = 0;
        foreach (var kick in new[] { Kick.Pass, Kick.Cross })
        {
            var clean = new Session();
            Run(clean,1,new Controls(default,action:kick,receiver:11));
            foreach (float t in new[] { 1f/3, 2f/3 })
            {
                stock.Outfield(clean.From,clean.To,t,0);
                custom.Outfield(clean.From,clean.To,t,0);
                if (!stock.Local.SequenceEqual(custom.Local) || stock.Drop != custom.Drop) leaks++;
            }
            var charged = new Session();
            Run(charged,4,new Controls(default,preparing:true));
            custom.Outfield(charged.From,charged.To,1,0);
            float turn = custom.Local[14].Y, drop = custom.Drop;
            stock.Outfield(charged.From,charged.To,1,0);
            Run(charged,1,new Controls(default,action:kick,receiver:11));
            custom.Outfield(charged.From,charged.To,0,0);
            Check(turn != stock.Local[14].Y && Math.Abs(turn-custom.Local[14].Y) < .001f &&
                  Math.Abs(drop-custom.Drop) < .0001f, "private backswing survives replacement by " + kick);
        }
        Check(leaks == 0, $"private shot changed {leaks} of four uncharged pass and cross subframes");
        bool Reject(Action test)
        {
            try { test(); return false; }
            catch (InvalidDataException) { return true; }
        }
        void Read(string data) => FootballBvh.Read(data, Moment.Pass, 30, false);
        Check(Reject(() => Read(fixture.Replace("RightHand","RightPalm"))) &&
            Reject(() => Read(fixture.Replace("RightHand","LeftHand"))) &&
            Reject(() => Read(fixture.Replace("Zrotation","Xrotation"))) &&
            Reject(() => Read(fixture.Replace("RightUpLeg","Hips"))), "reject missing, duplicate and ambiguous rig data");
        Check(Reject(() => Read(fixture.Replace("0 94", "0 NaN"))) && Reject(() => Read(fixture + "1")) &&
            Reject(() => Read(fixture.Substring(0,fixture.Length-22))) && Reject(() => Read(BvhFixture(30))),
            "reject bad frame values, trailing motion, truncation and insufficient capture rate");
        Check(Reject(() => FootballBvh.Read(fixture,Moment.Shot,30,true)) &&
            Reject(() => FootballBvh.Read(fixture,Moment.Shot,0,false)) &&
            Reject(() => FootballBvh.Read(fixture,Moment.Shot,45,false)) &&
            Reject(() => FootballBvh.Read(fixture,Moment.Shot,13,false)),
            "reject planted striking foot, clipped windows and inactive contact markers");
        // A bad frame between two retained samples can disappear in the
        // 40 Hz reduction. The support boot returns before the next sample.
        string Slip(int fps, int delta, int cm)
        {
            string data = BvhFixture(fps);
            int start = data.IndexOf("0 94 0",StringComparison.Ordinal);
            for (int i=0; i<fps/2+delta; ++i) start = data.IndexOf('\n',start)+1;
            return data.Substring(0,start)+cm+data.Substring(start+1);
        }
        foreach (int hz in new[] { 60,120,240 })
        {
            int frame = hz/2;
            Check(Reject(() => FootballBvh.Read(Slip(hz,-1,24),Moment.Pass,frame,false)) &&
                  Reject(() => FootballBvh.Read(Slip(hz,1,24),Moment.Pass,frame,false)) &&
                  FootballBvh.Read(Slip(hz,1,1),Moment.Pass,frame,false).Build(Moment.Pass) != null,
                  $"native {hz} Hz support-foot excursions on both sides of contact");
        }
        capture.targets[0] = float.NaN;
        Check(Reject(() => capture.Build(Moment.Shot)) && Reject(() => capture.Build(Moment.Pass)) &&
            float.IsFinite(pass.Samples[0].Drop), "invalid reload cannot change the active take");
        if (args.Length != 2 || args[0] != "--bvh-check") return;
        foreach (var (name, action, frame) in new[] { ("10_03",Moment.Shot,141), ("10_05",Moment.Pass,305), ("11_01",Moment.Cross,410) })
        {
            string file = File.ReadAllText(Path.Combine(args[1],name+".bvh"));
            var data = FootballBvh.Read(file,action,frame,false);
            var active = data.Build(action);
            var contact = CapturedMotion.Strike(0,action);
            Check(active.Samples.Length == 21 && active.Samples[8].Right.Forward == contact.Right.Forward &&
                active.Samples[8].Right.Lift == contact.Right.Lift && active.Samples[8].Turn != contact.Turn &&
                Reject(() => FootballBvh.Read(file,action,frame,true)), "real CMU BVH " + name + " with marked " + action);
        }
    }
}
