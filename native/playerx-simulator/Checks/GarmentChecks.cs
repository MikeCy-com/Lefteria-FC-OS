using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static void CheckGarment()
    {
        foreach (int side in new[]{-1,1})
        {
            var p = new Vector3(-side*.012f,0,0);
            var v = new Vector3(-side*.3f,.21f,.19f);
            KitMotion.RibContact(ref p,ref v,side);
            Check(p.X*side==-.008f && v.X==0 && v.Y>0 && v.Y<.21f && v.Z>0 && v.Z<.19f,
                  $"side {side} chest contact stops inward motion and damps slip");
            p.X = 0;
            v.X = side*.12f;
            var free = v;
            KitMotion.RibContact(ref p,ref v,side);
            Check(v==free && p.X==0,$"side {side} separating panel remains free");
        }
        var source = ReadMesh("player-mesh");
        var raw = new FootballerData.Decoded(source);
        Anatomy.SplitSpine(raw,source.positionScale);
        var mesh = raw.DetailedFace(source.positionScale).DetailedBody(source.positionScale,ReadBoots());
        int[] fabric = Enumerable.Range(0,mesh.Surface.Length).Where(i=>mesh.Surface[i]>=2 && mesh.Surface[i]<=4).ToArray();
        for (int k=0;k<Build.Count;k++)
        {
            Build build = Build.At(k);
            var anchors = Garment.Anchors(build);
            var rig = Anatomy.Skeleton(source,build);
            var rest = new Vector3[rig.Length];
            for (int j=0;j<rig.Length;j++)
            {
                int i = Anatomy.Joint(j);
                var b = rig[i];
                rest[i] = new Vector3(b.position[0],b.position[1],b.position[2]) +
                          (b.parent<0 ? default : rest[b.parent]);
            }
            int count=mesh.Surface.Length;
            var bind = new Vector3[count];
            var shapes = new Vector3[AthleteDetail.Count*count];
            int face = 0, upper = 0, legs = 0, arms = 0;
            float peak = 0;
            for (int i=0;i<count;i++)
            {
                byte s = mesh.Surface[i];
                Anatomy.Shape(mesh,source.positionScale,i,build,out Vector3 p,out Vector3 n);
                var control = p;
                var baseNormal = n;
                Anatomy.Refine(s,build,ref p,ref n);
                bind[i] = p;
                if (s==0 || s==2 || s==3 || s==4 || s==5 || s==9)
                {
                    Anatomy.Refine(s,build,ref control,ref baseNormal,false);
                    float dz = Vector3.Distance(p,control);
                    peak = Math.Max(peak,dz);
                    if (dz>.0001f)
                    {
                        if (s==2) upper++;
                        else if (p.Y>1.46f) face++;
                        else if (p.Y<.8f) legs++;
                        else arms++;
                        if (!float.IsFinite(n.Length()) || Vector3.Dot(n,baseNormal)<.35f)
                            throw new Exception("Invalid scan normal");
                    }
                }
                if (s<2 || s>4) continue;
                for (int d=3;d<AthleteDetail.Count;d++)
                    if (!AthleteDetail.IsHand(d)) shapes[d*count+i] = AthleteDetail.Delta(d,s,p,n,build);
            }
            Check(face>350 && upper>100 && arms>500 && legs>500 && peak>.001f && peak<.006f,
                $"build {k} scan relief >0.1 mm at {face} head + {upper} chest + {legs} leg + {arms} arm vertices, peak {peak*1000:F2} mm");
            var before = new double[6];
            var after = new double[6];
            var affected = new int[6];
            int observed = 0, pinned = 0;
            float correction = 0;
            var game = new Session();
            var actor = new PlayerPose();
            var v = new Vector4[Garment.Count];
            Vector3[] Probe(float t, bool keeper=false)
            {
                var detail = new AthleteDetail(game.From,game.To,t,keeper?Pitch.Count:0);
                if (keeper) actor.InGoal(KeeperPose.Sample(game.From,game.To,t));
                else actor.Outfield(game.From,game.To,t,0);
                var skin = FingerMatrices(rig,detail,false,actor);
                var root = Matrix4x4.CreateScale(build.Scale)*Matrix4x4.CreateRotationZ(actor.Bank*MathF.PI/180)*
                           Matrix4x4.CreateRotationY(actor.Yaw*MathF.PI/180)*Matrix4x4.CreateTranslation(17,0,-13);
                for (int j=0;j<skin.Length;j++) skin[j] *= root;
                for (int j=0;j<anchors.Length;j++)
                {
                    var a = anchors[j];
                    v[j] = new Vector4(Vector3.Transform(a.Local+rest[a.Joint],skin[a.Joint]),a.Radius*build.Scale);
                }
                var vertices = new Vector3[fabric.Length];
                for (int f=0;f<fabric.Length;f++)
                {
                    int i = fabric[f], s = mesh.Surface[i];
                    var p = bind[i];
                    for (int d=3;d<AthleteDetail.Count;d++)
                        if (!AthleteDetail.IsHand(d)) p += detail.Weight(d)*shapes[d*count+i];
                    Vector3 world = default;
                    for (int j=i*4;j<i*4+4;j++)
                        world += (mesh.Weights[j]/255f)*Vector3.Transform(p,skin[mesh.Bones[j]]);
                    Vector3 result = Garment.Project(world,s,bind[i],v);
                    vertices[f] = result;
                    float movement = Vector3.Distance(result,world);
                    if (!float.IsFinite(movement)) throw new Exception("Nonfinite cloth projection");
                    correction = Math.Max(correction,movement);
                    float y = bind[i].Y;
                    if (y<=.65f || (s==2 ? y<=.922f || y>=1.375f : s==3 ? y>=1.35f : y>=.865f))
                    {
                        if (result!=world) throw new Exception("Moved a pinned seam");
                        pinned++;
                        continue;
                    }
                    int bin = 2*(s-2)+(bind[i].X<0 ? 0 : 1);
                    before[bin] += Garment.Body(world,s,bind[i],v).Length();
                    after[bin] += Garment.Body(result,s,bind[i],v).Length();
                    if (movement>.0001f) affected[bin]++;
                    observed++;
                }
                return vertices;
            }
            var idle = Probe(0);
            for (int j=0;j<20;j++)
            {
                Run(game,1,new Controls(j<12 ? new Point(1,-1) : new Point(0,-1),true,cut:j==12));
                if (j==3 || j==11 || j==13 || j==16) Probe(.5f);
            }
            var live = Probe(.5f);
            game.ToggleReplay();
            Run(game,39);
            Check(live.SequenceEqual(Probe(game.Blend)), $"build {k} fully skinned cloth repeats on replay");
            game.Reset();
            Check(idle.SequenceEqual(Probe(0)), $"build {k} restart clears fabric contact");
            foreach (var delivery in new[]{Kick.Pass,Kick.Cross,Kick.Shot})
            {
                game.Reset();
                Run(game,1,new Controls(default,action:delivery,receiver:delivery==Kick.Shot?0:11,aim:2.25f));
                for (int j=0;j<7;j++)
                {
                    if (j==0 || j==2 || j==5) Probe(.5f);
                    Run(game,1);
                }
                if (delivery!=Kick.Shot) continue;
                for (int j=0;j<16;j++) { Run(game,1); if (j%4==0) Probe(.5f,true); }
            }
            Console.WriteLine($"Garment {k}, {observed} unpinned vertex samples, {pinned} pinned, max {correction*1000:F2} mm");
            for (int j=0;j<6;j++)
                Check(affected[j]>100 && before[j]>0 && after[j]<before[j]*.60,
                    $"build {k} {FootballerData.Surfaces[2+j/2]} side {j%2} proxy penetration {before[j]:F3} to {after[j]:F3} m summed, {affected[j]} corrected samples");
            Check(correction<=.02101f && pinned>5000, $"build {k} correction cap and seam anchors");
        }
    }
}
