using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static byte[] ReadBoots() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Footballer", "playerx-boot-mesh.bytes"));

    static FootballerData ReadMesh(string id)
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Footballer", id + ".json"));
        return JsonSerializer.Deserialize<FootballerData>(json, new JsonSerializerOptions { IncludeFields = true });
    }

    // Validate the actual two meshes. The export reuses material IDs on
    // disconnected parts and both resolutions must meet the same contract.
    static void CheckKitFit(FootballerData model)
    {
        var mesh = new FootballerData.Decoded(model);
        Anatomy.SplitSpine(mesh,model.positionScale);
        int[] pieces = new int[10];
        int hem = 0, maxLeg = 0;
        bool rigid = true, fit = true;
        float kneeSlope = 0, backSlope = 0;
        for (int i=0; i<mesh.Surface.Length; i++)
        {
            int w = 4*i, v = 3*i, surface = mesh.Surface[i];
            float y = mesh.Positions[v+1]/(float)model.positionScale;
            if ((surface == 2 || surface == 4) && y >= .919f && y <= .975f)
            {
                int leg = 0;
                for (int k=w; k<w+4; k++)
                    if (mesh.Bones[k] == 8 || mesh.Bones[k] == 11) leg += mesh.Weights[k];
                maxLeg = Math.Max(maxLeg,leg);
                fit &= mesh.Bones[w] == 0;
                hem++;
            }
            // Verify that the decoded normals pick up the slopes on the
            // front of the knee and back of the shirt at both resolutions.
            if ((surface == 0 && Math.Abs(y-.497f)<.035f && mesh.Positions[v+2]>0) ||
                (surface == 2 && y<.975f && mesh.Positions[v+2]<0))
            {
                var before = Vector3.Normalize(new Vector3(mesh.Normals[v],mesh.Normals[v+1],mesh.Normals[v+2]));
                Anatomy.Shape(mesh,model.positionScale,i,Build.At(1),out _,out var after);
                if (surface == 0) kneeSlope = Math.Max(kneeSlope,Math.Abs(before.Y-after.Y));
                else backSlope = Math.Max(backSlope,Math.Abs(before.Z-after.Z));
            }
            bool ankle = (mesh.Bones[w] == 10 || mesh.Bones[w] == 13) && mesh.Weights[w] == 255;
            bool shoe = surface == 7 || ((surface == 4 || surface == 8) && y < .14f);
            if (shoe != ankle) throw new Exception("Boot material crosses a moving seam");
            if (!shoe) continue;
            pieces[surface]++;
            var original = new Vector3(mesh.Positions[v],mesh.Positions[v+1],mesh.Positions[v+2])/model.positionScale;
            for (int j=0; j<Build.Count; j++)
            {
                var build = Build.At(j);
                Anatomy.Shape(mesh,model.positionScale,i,build,out var p,out var n);
                rigid &= p == original;
                Anatomy.Refine(surface,build,ref p,ref n);
                rigid &= p == original;
            }
        }
        Check(kneeSlope>.01f && backSlope>.05f,
              $"contour normal changes, knee {kneeSlope:F4}, rear waist {backSlope:F4}");
        Check(hem>0 && fit && maxLeg<64,
              $"{model.triangleCount} triangles, {hem} waist points share pelvis support, max thigh weight {maxLeg}/255");
        Check(rigid && pieces[4]>0 && pieces[7]>0 && pieces[8]>0,
              $"all builds preserve {pieces[4]} plate and stud, {pieces[7]} upper and {pieces[8]} lace vertices");
    }

    // The closing hand passed through the shorts before the right plant,
    // before the lofted return and on recovery. Sample the skinned vertices
    // of the close model, including the knuckles and moving fabric.
    static void CheckHandToShorts()
    {
        var model = ReadMesh("player-mesh");
        var mesh = new FootballerData.Decoded(model);
        Anatomy.SplitSpine(mesh,model.positionScale);
        mesh = mesh.DetailedFace(model.positionScale).DetailedBody(model.positionScale,ReadBoots());
        var pose = new PlayerPose();
        var game = new Session();
        float Gap(int slot, float t)
        {
            var build = Build.For(slot);
            pose.Outfield(game.From,game.To,t,slot);
            var detail = new AthleteDetail(game.From,game.To,t,slot);
            var skin = FingerMatrices(Anatomy.Skeleton(model,build,true),detail,false,pose);
            var fabric = new System.Collections.Generic.List<Vector3>();
            var hand = new System.Collections.Generic.List<Vector3>();
            for (int i=0; i<mesh.Surface.Length; i++)
            {
                byte surface = mesh.Surface[i];
                if (surface != 1 && surface != 4) continue;
                Anatomy.Shape(mesh,model.positionScale,i,build,out var p,out var normal);
                if (p.Y<.6f || (surface==1 && p.Y>=.782f)) continue;
                Anatomy.Refine(surface,build,ref p,ref normal);
                var point = p;
                for (int d=0; d<AthleteDetail.Count; d++)
                    point += detail.Weight(d)*AthleteDetail.Delta(d,surface,p,normal,build);
                if (surface == 1)
                {
                    var w = FingerRig.Bind(p,build);
                    hand.Add(w.Wa*Vector3.Transform(point,skin[w.A]) + w.Wb*Vector3.Transform(point,skin[w.B]) +
                             w.Wc*Vector3.Transform(point,skin[w.C]) + w.Wd*Vector3.Transform(point,skin[w.D]));
                }
                else
                {
                    Vector3 vertex = default;
                    for (int k=4*i; k<4*i+4; k++)
                        vertex += (mesh.Weights[k]/255f)*Vector3.Transform(point,skin[mesh.Bones[k]]);
                    fabric.Add(vertex);
                }
            }
            float nearest = float.PositiveInfinity;
            foreach (var palm in hand)
            foreach (var shorts in fabric)
                nearest = Math.Min(nearest,Vector3.DistanceSquared(palm,shorts));
            return build.Scale*MathF.Sqrt(nearest);
        }
        Run(game,12,new Controls(new Point(1,0),true));
        Run(game,7,new Controls(new Point(-1,.55f),true));
        float plant = Gap(0,.25f);
        game = new Session();
        Run(game,8,new Controls(new Point(1,-1),true));
        int winger = KickAndWait(game,Kick.Cross,11).Controlled;
        Run(game,1,new Controls(default,true));
        Run(game,1,new Controls(new Point(1,0),true,cut:true));
        Run(game,2,new Controls(new Point(1,0),true));
        float approach = Gap(winger,1);
        Run(game,1,new Controls(new Point(1,0),true));
        Run(game,1,new Controls(default,action:Kick.Cross,receiver:10));
        if (Pitch.Number(winger)!=11 || !game.Live.TurningRelease)
            throw new Exception("Missing lofted return from 11");
        Run(game,5);
        float recovery = Gap(winger,5/6f);
        float minimum = Math.Min(plant,Math.Min(approach,recovery));
        Check(float.IsFinite(minimum) && minimum>.01f,
              $"hand to shorts vertex gap, turn {plant*1000:F1} mm, cross {approach*1000:F1} mm, recovery {recovery*1000:F1} mm");
    }

    static void CheckTurnBalance()
    {
        foreach (int side in new[] {-1,1})
        {
            var game = new Session();
            Run(game,12,new Controls(new Point(1,0),true));
            var pose = new PlayerPose();
            var prior = new PlayerPose.Rotation[8];
            bool tracked = false, stable = true, balanced = false;
            float peak = 0;
            for (int tick=1; tick<=19; tick++)
            {
                Run(game,1,new Controls(new Point(-1,.55f*side),true));
                for (int step=0; step<=12; step++)
                {
                    float t = step/12f;
                    pose.Outfield(game.From,game.To,t,0);
                    for (int j=2; j<=7; j++)
                    {
                        var r = pose.Local[j];
                        float delta = Math.Max(Math.Abs(r.X-prior[j].X),
                            Math.Max(Math.Abs(r.Y-prior[j].Y),Math.Abs(r.Z-prior[j].Z)));
                        if (tracked) peak = Math.Max(peak,delta);
                        if (step==0 && tracked) stable &= delta < .002f;
                        stable &= Math.Abs(r.Y)<38 && Math.Abs(r.Z)<81;
                        prior[j] = r;
                    }
                    tracked = true;
                }
                if (game.To.Pivot.Tick != game.To.Pivot.PlantTick) continue;
                int outer = side>0 ? 2 : 5, inner = side>0 ? 5 : 2;
                var hands = new AthleteDetail(game.From,game.To,1,0);
                int open = side>0 ? 8 : 9, tucked = side>0 ? 9 : 8;
                balanced = Math.Abs(pose.Local[outer].Z) > Math.Abs(pose.Local[inner].Z)+8 &&
                           pose.Local[outer+1].X > pose.Local[inner+1].X &&
                           hands.Weight(open)+.12f < hands.Weight(tucked);
            }
            Check(stable && balanced && peak<8,
                  $"braking {side}, outside arm and hand open, continuous at ticks, largest 240 Hz arm step {peak:F3} degrees");
        }
    }

    static void VerifyRig()
    {
        var near = ReadMesh("player-mesh");
        var far = ReadMesh("player-mesh-low");
        foreach (var data in new[] { near, far })
        {
            CheckKitFit(data);
            var model = new FootballerData.Decoded(data);
            Check(model.Triangles.Length == data.triangleCount * 3 && model.Surface.Distinct().Count() == 10,
                  "weighted kit, face and boots on " + data.triangleCount + " triangles");
        }
        Check(near.bones.Length == 14 && near.bones.Select((x, i) => x.parent == far.bones[i].parent &&
              x.position.SequenceEqual(far.bones[i].position)).All(match => match), "identical bind pose for both detail levels");
        var malformed = ReadMesh("player-mesh-low");
        malformed.bones[2].parent = 2;
        bool rejected = false;
        try { _ = new FootballerData.Decoded(malformed); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "reject a cyclic skeleton");

        CheckTurnBalance();
        CheckHandToShorts();
        var session = new Session();
        var pose = new PlayerPose();
        bool finite = true;
        float knee = 0, nearest = 10, furthest = 0;
        bool oppositeArm = false;
        for (int step = 0; step < 36; step++)
        {
            session.Advance(Pitch.Step, new Controls(new Point(1, -.25f), true));
            if (session.Live.Velocity(0).Length > 6 && !session.Live.Finished)
            {
                float gap = (session.Live.Ball - session.Live.Position(0)).Length;
                nearest = Math.Min(nearest, gap);
                furthest = Math.Max(furthest, gap);
                pose.Outfield(session.From, session.To, 1, 0);
                if (MathF.Cos(session.Live.Phase(0)) > .90f && pose.Local[8].X < pose.Local[11].X)
                    oppositeArm |= pose.Local[2].X > pose.Local[5].X;
            }
            for (int i = 0; i < Pitch.Count; i++)
            for (int j = 0; j < 5; j++)
            {
                pose.Outfield(session.From, session.To, j * .25f, i);
                finite &= float.IsFinite(pose.Yaw + pose.Drop) &&
                          pose.Local.All(x => float.IsFinite(x.X + x.Y + x.Z));
                if (i == 0) knee = Math.Max(knee, pose.Local[9].X);
            }
        }
        Check(finite && knee > 50, "finite joint interpolation and sprint recovery");
        Check(oppositeArm, "opposite arm drives forward as the lead leg plants");
        Check(furthest - nearest > .18f && nearest > .34f && furthest < .74f, "sprint touches vary with the stride");
        session = new Session();
        session.Advance(Pitch.Step, new Controls(default, action: Kick.Shot, aim: -1.75f));
        pose.Outfield(session.From, session.To, 1, 0);
        Check(pose.Local[11].X < pose.Local[8].X, "striking leg leads the planted leg");
        for (int i = 0; i < 40 && session.Live.Flying; i++) Run(session,1);
        Run(session,1);
        pose.InGoal(KeeperPose.Sample(session.From,session.To,session.Blend));
        var live = (PlayerPose.Rotation[])pose.Local.Clone();
        float bank = pose.Bank;
        Check(bank + live[0].Z < -30 && live[3].X <= 0 && live[6].X <= 0, "keeper leans into the catch");
        session.ToggleReplay();
        Run(session, 2 * session.Live.Tick);
        pose.InGoal(KeeperPose.Sample(session.From,session.To,session.Blend));
        Check(bank == pose.Bank && pose.Local.SequenceEqual(live), "recorded dive reproduces the same joints");
    }
}
