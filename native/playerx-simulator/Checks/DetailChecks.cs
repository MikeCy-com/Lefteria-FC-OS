using System;
using System.Linq;
using System.Numerics;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static void VerifyAthleteDetail()
    {
        var model = ReadMesh("player-mesh");
        var data = new FootballerData.Decoded(model);
        Anatomy.SplitSpine(data,model.positionScale);
        var scalp = new HairMesh.Scalp(model,data);
        var cuts = Enumerable.Range(0,Pitch.Count+1).Select(slot => new HairMesh(slot,scalp)).ToArray();
        Check(cuts.All(h => h.Points.Length == 12672 && h.Triangles.Length == 21120*3 && h.Points.Length == h.Normals.Length &&
              h.Points.Length == h.Strand.Length && h.Triangles.Length % 3 == 0 &&
              h.Triangles.All(i => i >= 0 && i < h.Points.Length)), "bounded head meshes and valid indices");
        Check(cuts.All(h => h.Points.All(p => p.Length() < .32f && p.Y > -.02f) &&
              h.Normals.All(n => Math.Abs(n.LengthSquared() - 1) < .001f) &&
              h.Strand.All(s => s.X >= 0 && s.X <= 1 && s.Y >= 0 && s.Y <= 1 && s.Z > 0)),
              "head-local locks with finite unit normals, shade and strand coordinates");
        Check(cuts.Select(h => h.Points[5]).Distinct().Count() == cuts.Length &&
              cuts[3].Points.SequenceEqual(new HairMesh(3,scalp).Points), "eight reproducible cuts");
        var roots = Enumerable.Range(0,HairMesh.Locks).Select(i => scalp.Sample((i+.5f)/HairMesh.Locks,.37f,.73f)).ToArray();
        Check(roots.All(p => p.Y > 1.59f && p.Y < 1.76f && Math.Abs(p.X) < .085f) &&
              roots.Any(p => p.X < -.06f) && roots.Any(p => p.X > .06f) && roots.Any(p => p.Y > 1.74f),
              "cap sampling covers the crown and both temples");

        var session = new Session();
        var still = new AthleteDetail(session.From,session.To,0,0);
        bool bounded = true;
        float split = 0;
        var pc = new VisualBudget(VisualMode.Auto,false,8192,4096);
        var phone = new VisualBudget(VisualMode.Auto,true,0,0);
        var tablet = new VisualBudget(VisualMode.Auto,true,6144,0);
        Check(pc.Silhouette && pc.MobileFrames == 0 && !phone.Limbs && phone.MobileFrames == 30 &&
              tablet.Limbs && !tablet.Silhouette && tablet.MobileFrames == 60 &&
              new VisualBudget(VisualMode.Ultra,true,0,0).Silhouette &&
              new VisualBudget(VisualMode.Auto,false,8192,2048).Mode == VisualMode.Balanced &&
              VisualMode.Auto == VisualBudget.Next(VisualBudget.Next(VisualBudget.Next(VisualBudget.Next(VisualMode.Auto)))),
              "auto and manual graphics budgets on mobile and desktop");
        Check(VisualBudget.BodyTriangles*(Pitch.Count+1) == 646400 &&
              VisualBudget.HairTriangles*(Pitch.Count+1) == 168960, "full TV geometry across eight players");
        float drag = 0, sway = 0, ripple = 0, focus = 0;
        for (int i = 0; i < 38; i++)
        {
            Run(session,1,new Controls(i < 12 ? new Point(1,-1) : new Point(0,-1),true,cut: i == 12));
            for (int j = 0; j <= Pitch.Count; j++)
            {
                var kit = session.Live.KitAt(j);
                var detail = new AthleteDetail(session.From,session.To,.5f,j);
                bounded &= kit.Chest.Length() <= .01201f && kit.Hem.Length() <= .03401f &&
                           kit.LeftPanel.Length() <= .02301f && kit.RightPanel.Length() <= .02301f &&
                           Math.Abs(detail.Gaze) <= 1 && detail.Weight(12)*detail.Weight(13) == 0 &&
                           detail.Weight(14)*detail.Weight(15) == 0;
                split = Math.Max(split, Math.Abs(detail.Weight(12)-detail.Weight(13)-detail.Weight(14)+detail.Weight(15)));
                for (int k = 0; k < AthleteDetail.Count; k++)
                    bounded &= detail.Weight(k) >= 0 && detail.Weight(k) <= 1;
                if (j != 0) continue;
                focus = Math.Max(focus,detail.Focus);
                drag = Math.Max(drag,detail.Weight(5));
                sway = Math.Max(sway,detail.Weight(3) + detail.Weight(4));
                ripple = Math.Max(ripple,detail.Weight(6) + detail.Weight(7));
            }
        }
        Check(bounded && drag > .2f && sway > .1f && ripple > .1f, "bounded kit lag, compression and drag through a cut");
        Check(split > .35f, "opposite cloth panel movement on a plant and turn");
        Check(focus > still.Focus + .45f, "a sprint and feint compress the brow");
        var live = new AthleteDetail(session.From,session.To,.5f,0);
        session.ToggleReplay();
        Run(session,75);
        var replay = new AthleteDetail(session.From,session.To,session.Blend,0);
        Check(live.Equals(replay), "half-tick face, gaze and fabric weights survive replay");
        session.Reset();
        Check(Enumerable.Range(0,Pitch.Count+1).All(i => session.Live.KitAt(i).Equals(default(KitMotion))),
              "restart clears displacement and spring velocity");

        var moved = new int[AthleteDetail.Count];
        bool pinned = true;
        for (int i = 0; i < model.vertexCount; i++)
        {
            byte surface = data.Surface[i];
            Anatomy.Shape(data,model.positionScale,i,Build.For(0),out var p,out var normal);
            Anatomy.Refine(surface,Build.For(0),ref p,ref normal);
            for (int k = 0; k < moved.Length; k++)
            {
                var change = AthleteDetail.Delta(k,surface,p,normal,Build.For(0));
                if (change == Vector3.Zero) continue;
                moved[k]++;
                if (AthleteDetail.IsHand(k))
                {
                    pinned &= surface == 1 && p.Y < .782f && change.Length() < .0023f &&
                              ((k & 1) == 0 ? p.X < 0 : p.X > 0) && Math.Abs(normal.Length()-1) < .001f;
                    continue;
                }
                if (k >= AthleteDetail.PanelStart)
                    pinned &= (k < 14 ? p.X < -.012f : p.X > .012f) && change.Length() < .012f;
                pinned &= change.Length() <= .021f && (k < 3 ? surface == 0 && p.Y > 1.51f :
                    surface == 2 && p.Y > .922f && p.Y < 1.375f ||
                    surface == 3 && p.Y < 1.35f || surface == 4 && p.Y < .865f && p.Y > .65f);
            }
        }
        Check(pinned && moved.All(n => n > 0), "sixteen active shapes preserve eyes, wrists, collar, waistband and studs");
        // Test the actual subdivided mesh. Accumulate even opposing channels
        // together to exercise a stricter case than the runtime weight limits.
        var refined = data.DetailedFace(model.positionScale).DetailedBody(model.positionScale,ReadBoots());
        for (int profile = 0; profile < Build.Count; profile++)
        {
            var build = Build.At(profile);
            bool stable = true;
            int face = 0, cloth = 0;
            for (int i = 0; i < refined.Surface.Length; i++)
            {
                byte surface = refined.Surface[i];
                Anatomy.Shape(refined,model.positionScale,i,build,out var p,out var n);
                Anatomy.Refine(surface,build,ref p,ref n);
                Vector3 tilted = n;
                for (int k = 0; k < AthleteDetail.Count; k++)
                {
                    if (AthleteDetail.IsHand(k)) continue;
                    var offset = AthleteDetail.Delta(k,surface,p,n,build);
                    var bend = AthleteDetail.NormalDelta(k,surface,p,n);
                    stable &= bend.Length() <= .31001f && offset.Length() <= .021f &&
                              (offset != default || bend == default);
                    if (bend.Length() > .025f)
                    {
                        if (surface == 0) face++;
                        else if (surface >= 2 && surface <= 4) cloth++;
                        else stable = false;
                    }
                    tilted += bend;
                }
                stable &= Vector3.Dot(n,tilted) > .48f && tilted.Length() < 2;
                if (!stable) throw new Exception($"Unstable normal at build {profile}, vertex {i}, surface {surface}, {Vector3.Dot(n,tilted)} / {tilted.Length()}");
            }
            Check(stable && face > 50 && cloth > 200,
                  $"build {profile} finite face and fabric normals with fixed seams and studs");
        }
        var goal = new Session();
        KickAndWait(goal,Kick.Shot,aim:2.25f);
        Run(goal,15);
        Check(new AthleteDetail(goal.From,goal.To,0,0).Smile > .95f &&
              new AthleteDetail(goal.From,goal.To,0,Pitch.Count).Smile == 0, "only scoring side celebrates");
    }

    static KeeperPose KeeperAt(Session s) => KeeperPose.Sample(s.From,s.To,s.Blend);

    // Independent forward solve of the folded arms against the carried ball.
    // The wrist-to-palm vector follows the hand, not the forearm.
    static bool PalmsCover(KeeperPose sample)
    {
        var rig = new PlayerPose();
        rig.InGoal(sample);
        const float rad = MathF.PI/180;
        var model = Build.For(Pitch.Count);
        Vector3 Rotate(Vector3 p,int joint)
        {
            var r = rig.Local[joint];
            Quaternion q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ,r.Z*rad) *
                           Quaternion.CreateFromYawPitchRoll(r.Y*rad,r.X*rad,0);
            return Vector3.Transform(p,q);
        }
        Vector3 ball = new Vector3(sample.Across,sample.Height,sample.Forward);
        for (int side = -1; side <= 1; side += 2)
        {
            int arm = side < 0 ? 2 : 5;
            Vector3 palm = Rotate(new Vector3(-side*.018f,-.102f,-.018f),arm+2);
            palm = Rotate(palm - Vector3.UnitY*.27f,arm+1);
            palm = Rotate(palm - Vector3.UnitY*.29f,arm);
            palm = Rotate(palm + new Vector3(side*(.216f+model.Shoulder),.27f,0),14);
            palm = Rotate(palm + Vector3.UnitY*.19f,0);
            palm = Vector3.Transform(palm,Quaternion.CreateFromAxisAngle(Vector3.UnitZ,rig.Bank*rad));
            palm = (palm + Vector3.UnitY*(.925f-rig.Drop))*model.Scale;
            if (!(side*(palm.X-ball.X) > .055f && Vector3.Distance(palm,ball) < .25f)) return false;
        }
        return true;
    }

    static void VerifyKeeps()
    {
        foreach (int side in new[] {-1,1})
        {
            var s = new Session();
            s.Advance(Pitch.Step,new Controls(default,action:Kick.Shot,aim:side*1.75f));
            Run(s,Keeper.ReactionTicks);
            var waiting = KeeperPose.Sample(s.From,s.To,1);
            Check(waiting.Bank == 0 && waiting.Grip == 0 && waiting.Centre == Pitch.Width/2,
                  "keeper waits for observed flight " + side);
            for (int i = 0; i < 40 && s.Live.Flying; i++) Run(s,1);
            int tick = s.Live.Tick;
            var ball = s.Live.Ball;
            Check(s.Live.Event == Moment.Saved && !KeeperAt(s).Held, "no early attachment " + side);
            Run(s,1);
            var reach = KeeperAt(s);
            Check(reach.Held && side*reach.Bank > 45 && (reach.Ball-ball).Length < .001f &&
                  reach.Height == s.Live.Height && PalmsCover(reach), "both hands frame first contact " + side);
            Run(s,7);
            var fall = KeeperAt(s);
            Check(fall.Held && side*fall.Bank > 78 && fall.Height > Pitch.Radius &&
                  fall.Height < .4f && PalmsCover(fall), "shoulder landing protects the ball " + side);
            Run(s,Session.SaveTicks);
            var end = KeeperAt(s);
            Check(end.Held && Math.Abs(end.Bank) < 6 && end.Height > .9f && PalmsCover(end) &&
                  s.Live.Tick == tick && (s.Live.Ball-ball).Length == 0 && s.From.Tick == tick + Session.SaveTicks,
                  "recovery leaves scored state frozen " + side);
            s.ToggleReplay();
            Run(s,2*tick);
            Check(reach.Equals(KeeperAt(s)), "replay restarts at same contact " + side);
            Run(s,14);
            Check(fall.Equals(KeeperAt(s)), "replay reproduces landing after sampling recovery " + side);
        }
        var high = new Session();
        KickAndWait(high,Kick.Shot,lift:.43f);
        Run(high,1);
        var overhead = KeeperAt(high);
        Run(high,8);
        Check(overhead.Held && overhead.Height > 1.6f && PalmsCover(overhead) && KeeperAt(high).Bank == 0 &&
              KeeperAt(high).Height < 1.1f, "central high catch settles onto both feet");
        var loose = new Session();
        KickAndWait(loose,Kick.Shot,aim:2);
        int parry = loose.Live.Tick;
        Run(loose,7);
        Check(loose.Live.Loose && !KeeperAt(loose).Held && KeeperAt(loose).Bank > 75 &&
              loose.Live.Landing.Tick == parry && loose.Live.Ball.X < Keeper.ContactPlane - 1,
              "parry keeps a signed landing and releases the ball");
        loose.Reset();
        Check(loose.Live.Landing.Tick == 0 && KeeperAt(loose).Bank == 0 && !KeeperAt(loose).Held,
              "landing cleared on restart");
    }
}
