using System;
using System.Linq;
using System.Numerics;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static void VerifyRunAndHands()
    {
        const float turn = 2 * MathF.PI;
        var run = CapturedMotion.Stride(0,1,1);
        var jog = CapturedMotion.Stride(0,1);
        var halfway = CapturedMotion.Stride(0,1,.5f);
        Check(run.Left.Forward == 327 && run.Right.Forward == -615 && run.Left.Elbow == -104 &&
              run.Left.Forward != jog.Left.Forward && halfway.Right.Forward == .5f*(jog.Right.Forward+run.Right.Forward),
              "CMU run has a distinct left plant, rear swing and interpolated lead-in");
        Check(run.Equals(CapturedMotion.Stride(turn,1,1)) && run.Equals(CapturedMotion.Stride(-turn,1,1)),
              "run closes at either end of the phase clock");
        bool smooth = true;
        for (int i = 0; i <= 32; i++)
        {
            float t = i*turn/32;
            var before = CapturedMotion.Stride(t-.001f,1,1);
            var centre = CapturedMotion.Stride(t,1,1);
            var after = CapturedMotion.Stride(t+.001f,1,1);
            smooth &= Math.Abs(before.Left.Forward + after.Left.Forward - 2*centre.Left.Forward) < .02f &&
                      Math.Abs(before.Right.Lift + after.Right.Lift - 2*centre.Right.Lift) < .02f;
        }
        Check(smooth, "run ankle slopes meet at all sample boundaries and wrap");
        var left = CapturedMotion.Sidestep(-1,.625f);
        var right = CapturedMotion.Sidestep(1,.875f);
        Check(left.Left.Across < -380 && right.Right.Across > 310 && left.Left.Lift < left.Right.Lift &&
              right.Right.Lift < right.Left.Lift, "each lateral take loads the correct lead foot");
        Check(CapturedMotion.Sidestep(-1,-.2f).Equals(CapturedMotion.Sidestep(-1,0)) &&
              CapturedMotion.Sidestep(1,1.3f).Equals(CapturedMotion.Sidestep(1,1)),
              "sidesteps clamp without recycling the take");

        var pose = new PlayerPose();
        var f = new Frame();
        f.Headings[0] = new Point(1,0);
        f.Velocities[0] = new Point(7.5f,0);
        pose.Outfield(f,f,.5f,0);
        Check(Math.Abs(pose.Local[2].X-run.Left.Arm) < .001f &&
              Math.Abs(pose.Local[6].X-run.Right.Elbow*.78f) < .001f, "top speed uses the measured arm pair");
        float arm = pose.Local[2].X;
        f.Duels[0] = new Duel { CutTick=5, Side=-1 };
        pose.Outfield(f,f,.5f,0);
        float exitLeft = pose.Local[2].X;
        f.Duels[0].Side = 1;
        pose.Outfield(f,f,.5f,0);
        float exitRight = pose.Local[2].X;
        Check(Math.Abs(exitLeft-exitRight)>5 && Math.Abs(exitLeft-arm)>1 && Math.Abs(exitRight-arm)>1,
              "both cut directions redirect the measured arm swing");
        var reset = new Frame();
        reset.Headings[0] = f.Heading(0);
        reset.Velocities[0] = f.Velocity(0);
        pose.Outfield(f,reset,1,0);
        var recovered = pose.Local.ToArray();
        pose.Outfield(reset,reset,0,0);
        Check(recovered.SequenceEqual(pose.Local), "interrupted sidestep leaves no residual motion");

        reset.Phases[0] = 2;
        reset.Phases[5] = 2 + MathF.PI;
        reset.Velocities[5] = reset.Velocity(0);
        var lead = new AthleteDetail(reset,reset,.5f,0);
        var opposite = new AthleteDetail(reset,reset,.5f,5);
        Check(Build.Profile(0)==Build.Profile(5) && lead.Weight(8)>opposite.Weight(8)+.20f &&
              lead.Weight(9)<opposite.Weight(9)-.20f && lead.Weight(10)>lead.Weight(11) &&
              lead.Weight(10)!=lead.Weight(8), "shared mesh has independent hands and delayed thumb opposition");
        var save = new Session();
        KickAndWait(save,Kick.Shot,aim:-1.75f);
        bool open = save.Live.Event == Moment.Saved;
        for (int i=0; i<16; i++)
        {
            var grip = new AthleteDetail(save.From,save.To,.5f,Pitch.Count);
            for (int j=AthleteDetail.HandStart; j<AthleteDetail.Count; j++) open &= grip.Weight(j)==0;
            Run(save,1);
        }
        Check(open,"outfield finger flexion stays off keeper gloves during a diving catch and landing");
        var mesh = ReadMesh("player-mesh");
        var data = new FootballerData.Decoded(mesh);
        Anatomy.SplitSpine(data,mesh.positionScale);
        for (int b=0;b<Build.Count;b++)
        {
            var build = Build.At(b);
            bool valid = true;
            float palm = 0, thumb = 0, tip = 0;
            var before = new Vector3[mesh.vertexCount];
            var flexed = new Vector3[mesh.vertexCount];
            for (int i=0;i<mesh.vertexCount;i++)
            {
                if (data.Surface[i]!=1) continue;
                Anatomy.Shape(data,mesh.positionScale,i,build,out var p,out var n);
                Anatomy.Refine(1,build,ref p,ref n);
                Vector3 point = p, normal = n;
                before[i] = flexed[i] = p;
                for (int j=AthleteDetail.HandStart; j<AthleteDetail.Count; j++)
                {
                    var move = AthleteDetail.Delta(j,1,p,n,build,out var dn);
                    point += move*lead.Weight(j);
                    normal += dn*lead.Weight(j);
                    flexed[i] += move;
                    if (p.Y>=.782f) valid &= move==default && dn==default;
                    if (j>=10) thumb = Math.Max(thumb,move.Length());
                }
                float d = Vector3.Distance(p,point);
                if (p.Y < .655f) tip = Math.Max(tip,d);
                if (p.Y > .744f) palm = Math.Max(palm,d);
                valid &= normal.Length() > .52f && normal.Length()<1.001f && d<.112f;
            }
            Check(valid && thumb>.018f && tip>.05f && palm<.026f,
                  $"build {b} bends fingertips more than the palm, preserves wrist and usable normals");
            // Stress both hands at full curl, including the webs where adjacent
            // fingers of different lengths share a triangle.
            float stretch = 0;
            for (int i=0;i<data.Triangles.Length;i++)
            {
                int a = data.Triangles[i], c = data.Triangles[i%3==2 ? i-2 : i+1];
                if (data.Surface[a]!=1) continue;
                stretch = Math.Max(stretch, Vector3.Distance(flexed[a],flexed[c])-Vector3.Distance(before[a],before[c]));
            }
            Check(stretch > 0 && stretch < .008f, $"build {b} maximum hand edge extension {1000*stretch:F2} mm");
        }
    }
}
