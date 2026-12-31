using System;
using System.Numerics;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static void CheckFormats()
    {
        foreach (var (size,length,width,goal,bar) in new[] {
            (5,40,20,3f,2f), (7,45,40,5f,2f), (9,60,40,5f,2f), (11,105,65,7.32f,2.44f) })
        {
            string label = $"{size}v{size}";
            var match = new FormatGame(size);
            var field = match.Field;
            Check(field.Length==length && field.Width==width && field.GoalWidth==goal && field.Bar==bar &&
                  Math.Abs(2*(field.PostAxis-FormatPitch.Tube)-goal)<.00001f &&
                  Math.Abs(field.BarAxis-FormatPitch.Tube-bar)<.00001f, label+" field and clear goal");
            int[] numbers = new int[2];
            int keepers=0;
            bool valid=match.Players.Length==size*2;
            foreach (var p in match.Players)
            {
                numbers[p.Side] |= 1<<p.Number;
                bool keeper = p.Role==FormatRole.Keeper;
                if (keeper) ++keepers;
                valid &= keeper ? p.Appearance==Pitch.Count && p.Number==1 : p.Appearance>=0 && p.Appearance<Pitch.Count;
                int ink=0;
                for (int y=0;y<ShirtPrint.Size;y++)
                for (int x=0;x<ShirtPrint.Size;x++) if (ShirtPrint.Ink(p.Number,x,y)) ink++;
                valid &= ink>460;
            }
            Check(valid && keepers==2 && numbers[0]==numbers[1] && numbers[1]==(2<<size)-2,
                  label+" two keepers, full numbered squads, safe pose slots");
            foreach (int sign in new[] {-1,1})
            {
                float line=sign==1 ? length : 0;
                var ball=new FormatBall();
                FormatEvent Strike(float across,float height)
                {
                    ball.Position=new Vector3(line-.45f*sign,height,width*.5f+across);
                    ball.Velocity=new Vector3(22*sign,0,0);
                    return ball.Step(field);
                }
                Check(Strike(goal/2-Pitch.Radius-.02f,.75f)==FormatEvent.Goal &&
                      Strike(0,bar-Pitch.Radius-.02f)==FormatEvent.Goal,label+" clean two-centimetre margins "+sign);
                for (int i=0;i<30;i++) ball.IntoNet(field);
                float into=(ball.Position.X-line)*sign;
                Check(into>0 && into<=field.NetDepth && ball.Position.Y>=Pitch.Radius,label+" net "+sign);
                Check(Strike(field.PostAxis,.65f)==FormatEvent.Post && ball.Velocity.X*sign<0 &&
                      Strike(-field.PostAxis,.65f)==FormatEvent.Post && ball.Velocity.X*sign<0 &&
                      Strike(0,field.BarAxis)==FormatEvent.Post && ball.Velocity.X*sign<0,
                      label+" both posts and crossbar "+sign);
                Check(Strike(field.PostAxis+.5f,1)==FormatEvent.Out && Strike(0,bar+.5f)==FormatEvent.Out,
                      label+" wide and high "+sign);
            }
            // Stage a short unopposed finish at each end. These use normal
            // kick, flight, scoring and restart paths through the public clock.
            var finish = new FormatGame(size);
            for (int end=0;end<2;end++)
            {
                int carrier=finish.Owner;
                valid &= finish.Players[carrier].Side==end;
                foreach (var actor in finish.Players)
                {
                    if (actor.Role==FormatRole.Keeper)
                        actor.Position=new Point(actor.Position.X,2);
                    else if (actor.Index==carrier)
                        actor.Position=new Point(end==0 ? length-4 : 4,width*.5f);
                }
                finish.Advance(Pitch.Step,new Controls(default,action:Kick.Shot));
                for (int k=0;k<16 && finish.Event!=FormatEvent.Goal;k++) finish.Advance(Pitch.Step,default);
                Check(valid && finish.Event==FormatEvent.Goal && finish.Home==1 && finish.Away==end,
                      label+" finish and award to correct side "+end);
                for (int k=0;k<30;k++) finish.Advance(Pitch.Step,default);
                Check(finish.Event==FormatEvent.KickOff && finish.Players[finish.Owner].Side!=end &&
                      (finish.Ball-field.Centre).Length<.001f,label+" restart at centre for conceding side "+end);
            }
            var pass = new Controls(new Point(1,0),action:Kick.Pass,receiver:2);
            match.Advance(Pitch.Step*.5f,pass);
            match.Advance(Pitch.Step*.5f,default);
            Check(match.Event==FormatEvent.Pass && match.Owner<0,label+" queued pass on sub-frame");
            var pose = new PlayerPose();
            bool kitParity=true;
            for (int i=0;i<240;i++)
            {
                match.Advance(Pitch.Step,new Controls(new Point(1,0),true,i%70==0 ? Kick.Shot : Kick.None));
                if (i%15!=0) continue;
                foreach (var player in match.Players)
                {
                    int slot=player.Appearance;
                    if (player.Role==FormatRole.Keeper) pose.InGoal(KeeperPose.Sample(player.From,player.To,.5f));
                    else pose.Outfield(player.From,player.To,.5f,slot);
                    var kit=player.To.KitAt(slot);
                    KitMotion.Record(player.From,player.To);
                    kitParity &= kit.Equals(player.To.KitAt(slot));
                    var detail = new AthleteDetail(player.From,player.To,.5f,slot);
                    valid &= float.IsFinite(detail.Breath+pose.Yaw+pose.Drop+pose.Bank) &&
                             player.Position.X>=0 && player.Position.X<=length &&
                             player.Position.Y>=0 && player.Position.Y<=width;
                }
            }
            Check(valid,label+" live interpolated keeper and outfield poses");
            Check(kitParity,label+" single-shirt cloth motion agrees with full recording");
            var a=new FormatGame(size);
            var b=new FormatGame(size);
            var shot = new Controls(default,action:Kick.Shot,aim:goal*.4f);
            for (int frame=0;frame<900;frame++)
            {
                Controls input=frame%120==0 ? shot : default;
                a.Advance(1f/30,input);
                b.Advance(1f/60,input);
                b.Advance(1f/60,default);
            }
            Check(a.Tick==600 && a.Tick==b.Tick && (a.Ball-b.Ball).Length<.0001f &&
                  a.Home==b.Home && a.Away==b.Away && a.Possession==b.Possession,label+" 30/60 Hz result");
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<3100;i++) a.Advance(Pitch.Step,default);
            long allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            Check(a.Finished && a.Event==FormatEvent.FullTime && a.Tick==20*FormatGame.Duration &&
                  a.Possession>0 && a.Possession<100 && allocated==0,label+" full time, both sides active, no tick allocations");
        }
    }
}
