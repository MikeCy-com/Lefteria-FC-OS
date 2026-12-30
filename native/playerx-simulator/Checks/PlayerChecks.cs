using System;
using System.Linq;
using System.Numerics;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    // Forward kinematics independent of the contact solver. Unity composes
    // the local X pitch, Y yaw and Z roll in this order on the mesh.
    static Matrix4x4 BootMatrix(PlayerPose pose, int slot, int hip, Point root)
    {
        const float rad = MathF.PI / 180;
        Matrix4x4 Joint(int index)
        {
            var a = pose.Local[index];
            return Matrix4x4.CreateRotationX(a.X * rad) * Matrix4x4.CreateRotationY(a.Y * rad) *
                   Matrix4x4.CreateRotationZ(a.Z * rad);
        }
        var socket = Matrix4x4.CreateTranslation(hip == 8 ? -.101f : .101f, .93f - pose.Drop, 0);
        if (pose.Bank!=0)
            socket = Matrix4x4.CreateTranslation(hip == 8 ? -.101f : .101f, .005f, 0) *
                     Matrix4x4.CreateRotationZ(pose.Bank * rad) * Matrix4x4.CreateTranslation(0,.925f-pose.Drop,0);
        return Joint(hip + 2) * Matrix4x4.CreateTranslation(0,-.42f,0) *
               Joint(hip + 1) * Matrix4x4.CreateTranslation(0,-.43f,0) *
               Joint(hip) * socket *
               Matrix4x4.CreateScale(Build.For(slot).Scale) * Matrix4x4.CreateRotationY(pose.Yaw * rad) *
               Matrix4x4.CreateTranslation(root.X, 0, -root.Y);
    }

    static Vector3 Stud(PlayerPose pose, int slot, int hip, Point root) =>
        Vector3.Transform(new Vector3(0,-.08f,.046f),BootMatrix(pose,slot,hip,root));

    static void CheckPlayers()
    {
        var pose = new PlayerPose();
        foreach (float speed in new[] { 1.15f, 4.4f, 7.5f })
        {
            float drift = 0, gap = 0;
            for (int slot = 0; slot < Pitch.Count; slot++)
            foreach (int leg in new[] { 8, 11 })
            {
                var f = new Frame();
                f.Headings[slot] = new Point(0,-1);
                f.Velocities[slot] = new Point(0,-speed);
                float mid = (leg == 8 ? 0f : .5f) + (speed < 2 ? .27f : .14f);
                Vector3 start = default;
                for (int i = -7; i <= 7; i++)
                {
                    float d = i * .01f;
                    f.Phases[slot] = (mid + d) * MathF.PI * 2;
                    f.Positions[slot] = f.Velocity(slot) * (d / Pitch.StrideHz(speed));
                    pose.Outfield(f, f, .5f, slot);
                    var sole = Stud(pose, slot, leg, f.Position(slot));
                    if (i == -7) start = sole;
                    drift = Math.Max(drift, Vector3.Distance(start, sole));
                    gap = Math.Max(gap, Math.Abs(sole.Y));
                }
            }
            Check(drift < .002f && gap < .001f,
                  $"mid-stance on both sides at {speed} m/s across all outfield builds, movement {drift:F6} m, height {gap:F6} m");
        }
        var play = new Session();
        float cutDrift = 0, exitDrift = 0, shotDrift = 0;
        Vector3 origin = default;
        int samples = 0;
        for (int sample = 0; sample <= 85; sample++)
        {
            play.Advance(Pitch.Step / 4, new Controls(sample < 48 ? new Point(1,-1) : new Point(0,-1),
                                                       true, cut: sample == 48));
            bool inside = sample >= 65 && sample <= 69;
            if (!inside && (sample < 81 || sample > 85)) continue;
            float t = play.Blend;
            pose.Outfield(play.From, play.To, t, 0);
            Point root = play.From.Position(0) * (1 - t) + play.To.Position(0) * t;
            Vector3 foot = Stud(pose, 0, inside ? 11 : 8, root);
            if (sample == 65 || sample == 81) origin = foot;
            if (inside) cutDrift = Math.Max(cutDrift, Vector3.Distance(origin, foot));
            else exitDrift = Math.Max(exitDrift, Vector3.Distance(origin, foot));
            if (Math.Abs(foot.Y) < .002f && play.To.DuelAt(0).CutTick > 0) samples++;
        }
        Check(samples == 10 && cutDrift < .012f && exitDrift < .025f,
              $"two 50 ms support samples in the diagonal cut, movement {cutDrift:F6} and {exitDrift:F6} m");
        var saved = (PlayerPose.Rotation[])pose.Local.Clone();
        float blink = pose.Blink;
        // The live renderer interpolates one tick behind the simulation.
        int quarters = (int)Math.Round(4 * (play.From.Tick + play.Blend));
        play.ToggleReplay();
        pose.Outfield(play.From,play.To,play.Blend,1);
        for (int i = 0; i < quarters; i++) play.Advance(Pitch.Step / 2,default);
        pose.Outfield(play.From,play.To,play.Blend,0);
        Check(saved.SequenceEqual(pose.Local) && blink == pose.Blink, "out-of-order sample reproduces cut joints and eyes");
        play = new Session();
        for (int tick = 0; tick < 8; tick++)
        {
            play.Advance(Pitch.Step, new Controls(default, preparing: tick < 4,
                         action: tick == 4 ? Kick.Shot : Kick.None, aim: 2.25f));
            pose.Outfield(play.From,play.To,1,0);
            Vector3 foot = Stud(pose,0,8,play.To.Position(0));
            if (tick == 4) origin = foot;
            if (tick >= 4 && tick <= 6) shotDrift = Math.Max(shotDrift, Vector3.Distance(origin,foot));
        }
        Check(play.Live.Flying && shotDrift < .002f, $"support leg during standing shot moves {shotDrift:F6} m over 100 ms");
        CheckPortraits();
        CheckBoots();
        CheckDeliveries();
        CheckStadiumLight();
    }

    static void CheckBoots()
    {
        var mesh = ReadMesh("player-mesh");
        var data = new FootballerData.Decoded(mesh);
        Anatomy.SplitSpine(data,mesh.positionScale);
        var face = data.DetailedFace(mesh.positionScale);
        data = face.DetailedBody(mesh.positionScale,ReadBoots());
        CheckCloseGeometry(mesh,face,data);
        // Subdivide long edges for the clearance proof in the tests only.
        Vector3[] Points(int ankle, float axis)
        {
            var samples = new System.Collections.Generic.HashSet<Vector3>();
            var origin = new Vector3(axis,.08f,0);
            float limit = MaxTrimEdge/Enumerable.Range(0,Build.Count).Max(i => Build.At(i).Scale);
            void Cover(Vector3 a,Vector3 b,Vector3 c)
            {
                float ab = Vector3.DistanceSquared(a,b), bc = Vector3.DistanceSquared(b,c);
                float ca = Vector3.DistanceSquared(c,a);
                float longest = Math.Max(ab,Math.Max(bc,ca));
                if (longest <= limit*limit)
                {
                    samples.Add(a);
                    samples.Add(b);
                    samples.Add(c);
                    return;
                }
                if (longest==bc) (a,b,c) = (b,c,a);
                else if (longest==ca) (a,b,c) = (c,a,b);
                var m = (a+b)/2;
                Cover(a,m,c);
                Cover(m,b,c);
            }
            Vector3 Vertex(int t) => data.Point(data.Triangles[t])/mesh.positionScale-origin;
            for (int t = 0; t < data.Triangles.Length; t+=3)
            {
                int i = data.Triangles[t];
                if (data.Surface[i]==7 && data.Bones[i*4]==ankle)
                    Cover(Vertex(t),Vertex(t+1),Vertex(t+2));
            }
            return samples.ToArray();
        }
        BootSamples Boot(int joint,float axis)
        {
            var vertices = Points(joint,axis);
            var samples = new BootSamples(vertices);
            samples.Compare(vertices);
            return samples;
        }
        var left = Boot(10,-.101f);
        var right = Boot(13,.101f);
        CheckKeeperBoots(left,right);
        CheckReceptions(left,right);
        CheckBrakingTurns(left,right);
        var pose = new PlayerPose();
        float nearest = 10, floor = 10, contact = 10;
        void Sample(Frame a, Frame b, float t, bool launch = false)
        {
            pose.Outfield(a,b,t,0);
            Point pos = a.Position(0) * (1-t) + b.Position(0) * t;
            Point xy = a.Ball * (1-t) + b.Ball * t;
            Vector3 ball = new Vector3(xy.X,a.Height * (1-t) + b.Height * t,-xy.Y);
            void Inspect(int hip, BootSamples points)
            {
                Matrix4x4 transform = BootMatrix(pose,0,hip,pos);
                float distance = points.Nearest(transform,ball,ref floor);
                nearest = Math.Min(nearest,distance);
                if (launch && hip == 11) contact = Math.Min(contact,distance);
            }
            Inspect(8,left);
            Inspect(11,right);
        }

        foreach (bool shot in new[] { false, true })
        {
            nearest = floor = 10;
            var play = new Session();
            for (int i = 0; i < (shot ? 120 : 330); i++)
            {
                var input = shot ? new Controls(default, preparing: i < 48, action: i == 48 ? Kick.Shot : Kick.None, aim: 2.25f)
                                 : new Controls(i < 144 ? new Point(1,-1) : new Point(0,-1),true,cut:i==144);
                play.Advance(Pitch.Step/12, input);
                Sample(play.From,play.To,play.Blend);
            }
            Check(floor >= -.001f && nearest >= TrimClearance && nearest <= Pitch.Radius + .016f,
                  $"240 Hz {(shot ? "finish" : "cut")}, boot vertex closest to ball centre {nearest:F5} m, floor {floor:F5} m");
        }

        // Two kicks, three targets (including the back pass), three runs
        // and 20 release ticks. Include standing deliveries separately.
        foreach (Kick kick in new[] { Kick.Pass,Kick.Cross })
        foreach (int receiver in new[] { 7,11,10 })
        {
            float worst = 10, worstFloor = 10, widest = 0;
            for (int steps=0; steps<=20; steps++)
            for (int dy=-1; dy<=1; dy++)
            {
                if (steps==0 && dy!=0) continue;
                nearest = floor = contact = 10;
                var play = new Session();
                Point move = steps == 0 ? default : new Point(1,dy);
                Run(play,steps,new Controls(move,true));
                for (int tick=0; tick<=6 && !play.Live.Finished; tick++)
                {
                    Run(play,1,new Controls(move,steps>0,action:tick==0 ? kick : Kick.None,receiver:receiver));
                    // Include both the launch and the last subframe of a
                    // one-tick interception even when the live clock stops.
                    for (int sub=1; sub<=12; sub++)
                        Sample(play.From,play.To,sub/12f,tick==0 && sub==12);
                }
                if (!(floor >= -.001f && nearest >= TrimClearance && contact <= Pitch.Radius+.016f))
                    throw new Exception($"{kick} #{receiver} at {steps},{dy}, nearest {nearest}, launch {contact}, floor {floor}");
                worst = Math.Min(worst,nearest);
                widest = Math.Max(widest,contact);
                worstFloor = Math.Min(worstFloor,floor);
            }
            Check(worst>=TrimClearance && widest<=Pitch.Radius+.016f && worstFloor>=-.001f,
                  $"240 Hz {kick} #{receiver}, 61 paths, nearest {worst:F5} m, launch up to {widest:F5} m, floor {worstFloor:F5} m");
        }
    }

    static void CheckKeeperBoots(BootSamples left, BootSamples right)
    {
        foreach (float aim in new[] {-1.75f,0f,1.75f})
        {
            var play = new Session();
            var pose = new PlayerPose();
            float floor = 10;
            for (int tick=0; tick<55; ++tick)
            {
                Run(play,1,new Controls(default,action:tick==0 ? Kick.Shot : Kick.None,aim:aim));
                for (int sub=1; sub<=12; ++sub)
                {
                    pose.InGoal(KeeperPose.Sample(play.From,play.To,sub/12f));
                    left.Nearest(BootMatrix(pose,Pitch.Count,8,default),default,ref floor);
                    right.Nearest(BootMatrix(pose,Pitch.Count,11,default),default,ref floor);
                }
            }
            Check(play.Live.Event==Moment.Saved && floor>=-.001f,
                  $"240 Hz keeper catch and recovery at {aim} m, boot floor {floor:F5} m");
        }
    }

    static void CheckPortraits()
    {
        var mesh = ReadMesh("player-mesh");
        var source = new FootballerData.Decoded(mesh);
        var data = source.DetailedFace(mesh.positionScale);
        Check(data.Surface.Length == 12061 && data.Triangles.Length == 20425*3 &&
              source.Positions.SequenceEqual(data.Positions.Take(mesh.vertexCount*3)) &&
              source.UV.SequenceEqual(data.UV.Take(mesh.vertexCount*2)),
              "only the detailed mesh gains 1359 face vertices, original bind and UV indices retained");
        var used = new bool[data.Surface.Length];
        foreach (int i in data.Triangles) used[i] = true;
        for (int i=mesh.vertexCount; i<data.Surface.Length; i++)
            if (!used[i] || data.Surface[i]!=0 || data.Bones[i*4]!=1 || data.Weights[i*4]!=255)
                throw new Exception("Unbound or stray face vertex");
        Check(data.Triangles.Where(i=>data.Surface[i]!=0).SequenceEqual(
              source.Triangles.Where(i=>source.Surface[i]!=0)), "non-skin triangle streams stay unchanged");
        Anatomy.SplitSpine(data,mesh.positionScale);
        var flags = new bool[data.Surface.Length];
        foreach (int index in Enumerable.Range(0, Build.Count))
        {
            Build build = Build.At(index);
            float palm = 0, face = 0, calf = 0;
            for (int i = 0; i < data.Surface.Length; i++)
            {
                Anatomy.Shape(data, mesh.positionScale, i, build, out var p, out var n);
                var previous = p;
                byte surface = data.Surface[i];
                flags[i] = Portrait.IsHead(surface,p.Y);
                float coverage = Portrait.Coverage(p.Y,p.Z);
                Anatomy.Refine(surface,build,ref p,ref n);
                if (!float.IsFinite(p.Length() + n.Length()) || Math.Abs(n.Length()-1) > .001f ||
                    coverage < 0 || coverage > 1 || (previous.Y < .14f && previous != p))
                    throw new Exception("Invalid close mesh or moved boot");
                float delta = Vector3.Distance(p,previous);
                if (surface == 1) palm = Math.Max(palm,delta);
                if (flags[i] && coverage > .9f) face = Math.Max(face,delta);
                if (surface == 5) calf = Math.Max(calf,delta);
            }
            Check(face > .002f && palm > .01f && calf > .004f, $"face, hand and calf contours on build {index}");
            float Depth(float x,float y)
            {
                var p = new Vector3(x,y,.144f);
                var normal = Vector3.UnitZ;
                Anatomy.Refine(0,build,ref p,ref normal);
                return p.Z;
            }
            Check(Depth(0,1.602f)>Depth(.024f,1.602f)+.003f &&
                  Depth(.031f,1.645f)>Depth(.031f,1.636f)+.001f &&
                  Depth(0,1.575f)>Depth(0,1.569f),
                  $"nose, lid and lip contours in profile on build {index}");
        }
        int faces = 0;
        for (int k = 0; k < data.Triangles.Length; k += 3)
        {
            bool head = flags[data.Triangles[k]];
            if (head != flags[data.Triangles[k+1]] || head != flags[data.Triangles[k+2]])
                throw new Exception("Mixed surface attribute on a head triangle");
            if (head) faces++;
        }
        Check(faces > 4000, "portrait triangles stay on one surface");
        var cells = new System.Collections.Generic.HashSet<int>();
        var actor = new PlayerPose();
        var f = new Session().Live;
        f.Tick = 26;
        actor.Outfield(f, f, .3f, 0);
        Check(actor.Blink > .98f, "recorded blink closes on the striker's pose");
        f.Tick = 0;
        for (int slot = 0; slot <= Pitch.Count; slot++)
        {
            Portrait p = Portrait.At(slot);
            int Cell(float x,float y) => (int)(4*x/Portrait.Width) + 4*(int)(2*y/Portrait.Height);
            if (!cells.Add(Cell(p.Centre,p.Eyes)) || Cell(p.Centre - 128,p.Eyes - 103) != slot ||
                Cell(p.Centre + 128,p.Eyes + 249) != slot || p.Eyes + p.LipDistance >= Portrait.Height)
                throw new Exception("Invalid player cell");
            if (slot == Pitch.Count) actor.InGoal(f.Keeper,0);
            else actor.Outfield(f,f,.3f,slot);
            if (!(actor.Blink >= 0 && actor.Blink <= 1)) throw new Exception("Invalid eyelids");
        }
        Check(cells.Count == 8 && Portrait.Register(-.0305f,1.6365f) == Vector2.UnitX &&
              Portrait.Register(.0305f,1.6365f) == -Vector2.UnitX, "eight atlas cells and matching eye centres");
    }
}
