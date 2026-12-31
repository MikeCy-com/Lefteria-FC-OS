using System;
using System.Numerics;

namespace PlayerX.Simulation
{
    // One local red team and one computer-controlled blue team. This state
    // never owns a practice Session, a recording, or a progression result.
    public sealed class FormatGame
    {
        public const int Duration = 180;
        public readonly FormatPitch Field;
        public readonly WeeklyScene Weekly;
        public readonly FormatPlayer[] Players;
        public int Tick { get; private set; }
        public int Owner { get; private set; }
        public int Controlled { get; private set; }
        public int Home { get; private set; }
        public int Away { get; private set; }
        public int Possession => redTime+blueTime==0 ? 50 : redTime*100/(redTime+blueTime);
        public FormatEvent Event { get; private set; }
        public bool Finished => Tick>=Duration*20;
        public float Blend => Finished ? 1 : (float)(clock/Pitch.Step);
        public Point Ball => body.Plan;
        public float Height => body.Position.Y;
        public Point LastBall { get; private set; }
        public float LastHeight { get; private set; }
        public Quaternion Spin { get; private set; } = Quaternion.Identity;
        public Quaternion LastSpin { get; private set; } = Quaternion.Identity;
        public bool InPlay => !Finished && stoppage==0;

        private readonly FormatBall body = new FormatBall();
        private int last, received, release, receiver, restart, stoppage, redTime, blueTime;
        private int redPress, bluePress;
        private double clock;
        private Controls pending;
        private Point restartAt;

        public FormatGame(int size) : this(new FormatPitch(size)) { KickOff(0); }

        public FormatGame(WeeklyScene scene) : this(scene?.Field ?? throw new ArgumentNullException(nameof(scene)))
        {
            Weekly=scene;
            Controlled=scene.Controlled;
            foreach (var p in Players) p.Reset(scene.At(p.Index));
            Gain(scene.Owner);
            Event=FormatEvent.Play;
            LastBall=Ball;
            LastHeight=Height;
            foreach (var p in Players) { p.Record(this,true); p.Record(this,true); }
        }

        private FormatGame(FormatPitch pitch)
        {
            Field=pitch;
            Players=new FormatPlayer[2*pitch.Size];
            for (int i=0; i<Players.Length; i++) Players[i]=new FormatPlayer(Field,i);
        }

        public void ClearInput() => pending=default;

        public void Advance(float seconds, Controls command)
        {
            if (Finished || seconds<=0 || float.IsInfinity(seconds) || float.IsNaN(seconds)) return;
            if (InPlay && (command.Action!=Kick.None || command.Cut)) pending=command;
            clock+=Math.Min(.2f,seconds);
            while (!Finished && clock+1e-8>=Pitch.Step)
            {
                clock=Math.Max(0,clock-Pitch.Step);
                var action=pending;
                pending=default;
                Step(command,action);
            }
        }

        private void KickOff(int side)
        {
            int striker=(side+1)*Field.Size-1;
            foreach (var p in Players)
                p.Reset(p.Index==striker ? Field.Centre-new Point(p.Direction*.4f,0) : p.Anchor);
            Gain(striker);
            body.Place(Field.Centre);
            LastBall=Ball;
            LastHeight=Height;
            Event=FormatEvent.KickOff;
            if (Weekly==null) Controlled=side==0 ? striker : Nearest(0,Ball);
            // Set both interpolation samples to the restarted pose.
            foreach (var p in Players) { p.Record(this,true); p.Record(this,true); }
        }

        private int Nearest(int side, Point target)
        {
            float best=float.MaxValue;
            int slot=side*Field.Size+1;
            for (int i=side*Field.Size+1; i<(side+1)*Field.Size; ++i)
            {
                var player=Players[i];
                float cost=(player.Position-target).Length;
                if (i==Controlled) cost-=.55f;
                if (cost<best) { best=cost; slot=i; }
            }
            return slot;
        }

        private void Gain(int slot)
        {
            Owner=last=slot;
            received=Tick;
            receiver=-1;
            Event=Players[slot].Role==FormatRole.Keeper ? FormatEvent.Save : FormatEvent.Play;
            if (Weekly==null && Players[slot].Side==0 && Players[slot].Role!=FormatRole.Keeper) Controlled=slot;
            body.Place(Players[slot].Position+Players[slot].Heading*.38f);
        }

        private void TrackKeeper(FormatPlayer keeper, Controls input)
        {
            float ahead=(Ball.X-keeper.Position.X)*keeper.Direction;
            float closing=-keeper.Direction*body.Velocity.X;
            float time=closing>1 ? ahead/closing : 10;
            bool read=Owner<0 && Tick-release>2 && time>=0 && time<.63f;
            float aim=Ball.Y-Field.Centre.Y;
            if (read) aim+=time*body.Velocity.Z;
            else aim*=Math.Min(.88f,3.8f/Math.Max(3,ahead));
            float target=Field.Centre.Y+Math.Clamp(aim,-Field.GoalWidth*.44f,Field.GoalWidth*.44f);
            float reach=(target-keeper.Position.Y)*(-keeper.Direction);
            float dive=read && time<.39f && Math.Abs(reach)>.23f ? Math.Sign(reach) : 0;
            float hands=read ? Math.Clamp(Height+time*(body.Velocity.Y-4.905f*time),.26f,1.8f) : .94f;
            keeper.Dive+=Math.Clamp(dive-keeper.Dive,-.17f,.17f);
            keeper.Hands+=Math.Clamp(hands-keeper.Hands,-.19f,.19f);
            float lateral=Math.Clamp((target-keeper.Position.Y)*6,-3.15f,3.15f);
            if (Weekly!=null && keeper.Index==Controlled)
            {
                // Learner owns the line. Keep the glove and dive solve for a
                // real incoming ball, without steering back against the stick.
                float range=Field.GoalWidth*.5f+.65f;
                float offset=keeper.Position.Y-Field.Centre.Y;
                lateral=Math.Clamp(input.Move.Y*4.2f,(-range-offset)/Pitch.Step,(range-offset)/Pitch.Step);
            }
            keeper.Velocity=new Point(0,lateral);
        }

        private Point Target(FormatPlayer p)
        {
            int side=p.Side;
            int press=side==0 ? redPress : bluePress;
            if (p.Index==Owner)
            {
                // Commit to an open channel, then square or shoot in range.
                float lane=Field.Centre.Y+Field.Width*.13f*MathF.Sin(p.Number*2.7f);
                return new Point(p.Direction>0 ? Field.Length : 0,lane);
            }
            bool attack=Players[last].Side==side;
            if (Owner<0 && p.Index==receiver) return Ball+new Point(body.Velocity.X,body.Velocity.Z)*.18f;
            if ((!attack || Owner<0) && p.Index==press) return Ball;
            float line=attack ? .13f : -.06f;
            if (attack && p.Role==FormatRole.Forward) line+=.14f;
            float x=p.Anchor.X+line*Field.Length*p.Direction+(Ball.X-Field.Centre.X)*.45f;
            float y=p.Anchor.Y+(Ball.Y-Field.Centre.Y)*.32f;
            if (!attack && p.Role==FormatRole.Back)
            {
                // Mark the closest runner in the defender's lane.
                float best=Field.Width*.3f;
                foreach (var runner in Players)
                {
                    if (runner.Side==side || runner.Role!=FormatRole.Forward) continue;
                    float gap=Math.Abs(runner.Position.Y-p.Anchor.Y);
                    if (gap>=best) continue;
                    best=gap;
                    y=.45f*y+.55f*runner.Position.Y;
                    x=.55f*x+.45f*(runner.Position.X-1.6f*p.Direction);
                }
            }
            return Field.Limit(new Point(x,y),2);
        }

        private void Steer(Controls input, bool tackle)
        {
            redPress=Nearest(0,Ball);
            bluePress=Nearest(1,Ball);
            if (Weekly==null && (Owner<0 || Players[Owner].Side!=0 || Players[Owner].Role==FormatRole.Keeper))
                Controlled=receiver>=0 && Players[receiver].Side==0 ? receiver : redPress;
            foreach (var p in Players)
            {
                p.Previous=p.Position;
                if (p.Role==FormatRole.Keeper) { TrackKeeper(p,input); continue; }
                bool manual=Controlled==p.Index && (Weekly!=null || Owner==p.Index || input.Move.Length>.01f || tackle);
                float speed=manual ? input.Sprint ? 7.6f : 5.2f :
                    p.Index==Owner ? 5.35f : p.Index==redPress || p.Index==bluePress || p.Index==receiver ? 6.7f : 4.65f;
                Point desired=manual ? input.Move*speed : ((Target(p)-p.Position)*2.1f).Limit(speed);
                if (p.Tackle>0 && ++p.Tackle>14) p.Tackle=0;
                if (p.Tackle==0 && Owner>=0 && Players[Owner].Side!=p.Side &&
                    (manual ? tackle : (Ball-p.Position).Length<1.6f))
                {
                    p.Tackle=1;
                    p.Velocity+=(Ball-p.Position).Unit*.85f;
                }
                p.Velocity+=(desired-p.Velocity).Limit(desired.Length<.1f ? 1.24f : .89f);
                p.Phase+=2*MathF.PI*Pitch.StrideHz(p.Velocity.Length)*Pitch.Step;
                var look=p.Velocity.Length>.2f ? p.Velocity : p.Index==Owner ? p.Heading : Ball-p.Position;
                if (look.Length>.01f) p.Heading=Duels.Turn(p.Heading,look.Unit,.38f);
            }
            foreach (var p in Players) p.Position=Field.Limit(p.Position+p.Velocity*Pitch.Step);
            for (int i=0; i<Players.Length; ++i)
            for (int j=i+1; j<Players.Length; ++j)
            {
                var a=Players[i]; var b=Players[j];
                Point delta=b.Position-a.Position;
                if (Math.Abs(delta.X)>.64f || Math.Abs(delta.Y)>.64f) continue;
                float gap=delta.Length;
                if (gap>=.64f) continue;
                Point push=(gap<.0001f ? new Point(0,1) : delta.Unit)*(.64f-gap);
                float share=a.Role==FormatRole.Keeper ? 0 : b.Role==FormatRole.Keeper ? 1 : .5f;
                a.Position=Field.Limit(a.Position-push*share);
                b.Position=Field.Limit(b.Position+push*(1-share));
            }
        }

        private int Receiver(FormatPlayer passer, Controls input)
        {
            float best=float.NegativeInfinity;
            int target=-1;
            foreach (var p in Players)
            {
                if (p.Side!=passer.Side || p==passer) continue;
                if (p.Number==input.Receiver && (p.Role!=FormatRole.Keeper || Weekly!=null && p.Index==Controlled))
                    return p.Index;
                if (p.Role==FormatRole.Keeper) continue;
                var d=p.Position-passer.Position;
                float progress=d.X*passer.Direction;
                float alignment=Point.Dot(d.Unit,input.Move.Length>.1f ? input.Move.Unit : passer.Heading);
                float score=alignment*6+progress*.16f-Math.Abs(d.Length-(input.Action==Kick.Cross ? 25 : 11))*.32f;
                foreach (var defender in Players)
                    if (defender.Side!=p.Side && (defender.Position-p.Position).Length<3) score-=4;
                if (score>best) { best=score; target=p.Index; }
            }
            return target;
        }

        private void Deliver(FormatPlayer player, Controls action)
        {
            bool shot=action.Action==Kick.Shot, cross=action.Action==Kick.Cross;
            Point destination;
            if (shot)
            {
                float offset=Math.Clamp(action.Aim,-Field.GoalWidth*.48f,Field.GoalWidth*.48f);
                destination=new Point(player.Direction>0 ? Field.Length : 0,Field.Centre.Y+offset);
            }
            else
            {
                receiver=Receiver(player,action);
                var next=Players[receiver];
                float lead=Math.Clamp((next.Position-Ball).Length*.032f,.13f,.64f);
                destination=Field.Limit(next.Position+next.Velocity*lead);
            }
            Point delta=destination-Ball;
            float speed=shot ? 27f : Math.Clamp(9+delta.Length*.6f,12,26);
            float time=Math.Clamp(delta.Length/speed,.18f,1.45f);
            float rise=shot ? Math.Min(8,4.905f*time+1.15f/Math.Max(.32f,time)) :
                       cross ? Math.Clamp(4.905f*time,3.1f,8.5f) : .28f;
            Point velocity=delta.Unit*speed;
            body.Velocity=new Vector3(velocity.X,rise,velocity.Y);
            body.Curl=cross ? .17f*player.Direction : shot ? -.025f*Math.Sign(action.Aim) : 0;
            player.StrikeTick=release=Tick;
            player.Strike=shot ? Moment.Shot : cross ? Moment.Cross : Moment.Pass;
            Event=shot ? FormatEvent.Shot : cross ? FormatEvent.Cross : FormatEvent.Pass;
            Owner=-1;
        }

        private void Carry(Controls action)
        {
            var p=Players[Owner];
            float ahead=.38f+.11f*MathF.Sin(p.Phase*2)*Math.Min(1,p.Velocity.Length/5);
            body.Place(Field.Limit(p.Position+p.Heading*ahead,.04f));
            int held=Tick-received;
            // Stay in role after a pass. The red teammates run the same AI
            // as blue, and the learner can ask for the ball with Pass.
            if (Weekly!=null && p.Side==0 && p.Index!=Controlled && action.Action==Kick.Pass)
            {
                Deliver(p,new Controls(p.Heading,action:Kick.Pass,receiver:Players[Controlled].Number));
                return;
            }
            if (p.Role==FormatRole.Keeper && p.Index!=Controlled)
            {
                if (held>=17) Deliver(p,new Controls(p.Heading,action:Kick.Pass));
                return;
            }
            int challenger=p.Side==0 ? bluePress : redPress;
            float pressure=(Players[challenger].Position-Ball).Length;
            if (held>6 && (pressure<.52f || pressure<1.15f && Players[challenger].Tackle is >=3 and <=7))
            {
                Gain(challenger);
                return;
            }
            if (p.Index==Controlled)
            {
                if (action.Action!=Kick.None) Deliver(p,action);
                return;
            }
            float distance=p.Side==0 ? Field.Length-p.Position.X : p.Position.X;
            if (held>5 && distance<Math.Min(20,Field.Length*.31f))
            {
                float target=(Tick/7%2==0 ? 1 : -1)*Field.GoalWidth*.37f;
                Deliver(p,new Controls(default,action:Kick.Shot,aim:target));
            }
            else if (held>40 || held>8 && pressure<2.5f)
                Deliver(p,new Controls(p.Heading,action:Kick.Pass));
        }

        private void Flight()
        {
            var previous=body.Position;
            var result=body.Step(Field);
            if (result==FormatEvent.Post) Event=result;
            // Evaluate a swept contact to retain fast passes at low display rates.
            Vector3 travel=body.Position-previous;
            float first=2;
            int closest=-1;
            foreach (var p in Players)
            {
                if (p.Index==last && Tick-release<5) continue;
                var centre=new Vector3(p.Position.X,0,p.Position.Y);
                var direction=new Vector3(travel.X,0,travel.Z);
                float fraction=Math.Clamp(Vector3.Dot(centre-previous,direction)/Math.Max(1e-7f,direction.LengthSquared()),0,1);
                var point=previous+travel*fraction;
                float height=point.Y;
                point.Y=0;
                float distance=(point-centre).Length();
                if (p.Role==FormatRole.Keeper)
                {
                    var keeper=new Keeper(p.Position.Y,p.Dive,p.Hands);
                    if (Math.Abs(point.X-centre.X)>.54f ||
                        !keeper.Covers((point.Z-centre.Z)*(-p.Direction),height,.34f)) continue;
                }
                else if (distance>(p.Index==receiver ? .86f : .59f) ||
                         height>(p.Index==receiver ? 1.28f : .69f)) continue;
                if (fraction>=first) continue;
                first=fraction;
                closest=p.Index;
            }
            if (closest>=0) { Gain(closest); return; }
            if (result==FormatEvent.Goal || result==FormatEvent.Out)
            {
                Event=result;
                if (result==FormatEvent.Goal)
                {
                    if (Ball.X>Field.Centre.X) { ++Home; restart=1; }
                    else { ++Away; restart=0; }
                    stoppage=30;
                }
                else
                {
                    restart=1-Players[last].Side;
                    restartAt=Field.Limit(Ball,.75f);
                    stoppage=12;
                }
                return;
            }
        }

        // Preserve the signed rotation when a pass travels more than
        // half a circumference in a single fixed step.
        public Quaternion SpinAt(float fraction)
        {
            var roll=Ball-LastBall;
            float distance=roll.Length;
            if (distance<.00001f || fraction<=0) return LastSpin;
            var axis=new Vector3(-roll.Y,0,-roll.X)/distance;
            float angle=distance*fraction/Pitch.Radius*(Height>Pitch.Radius ? .42f : 1);
            return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis,angle)*LastSpin);
        }

        private void Step(Controls input, Controls action)
        {
            ++Tick;
            LastBall=Ball;
            LastHeight=Height;
            LastSpin=Spin;
            if (stoppage>0)
            {
                foreach (var p in Players) p.Previous=p.Position;
                if (Event==FormatEvent.Goal) body.IntoNet(Field);
                if (--stoppage==0)
                {
                    if (Event==FormatEvent.Goal) KickOff(restart);
                    else
                    {
                        int taker=Nearest(restart,restartAt);
                        Players[taker].Reset(restartAt);
                        Gain(taker);
                        Players[taker].Record(this,true);
                        LastBall=Ball;
                        LastHeight=Height;
                    }
                }
            }
            else
            {
                Steer(input,action.Cut);
                if (Players[last].Side==0) redTime++; else blueTime++;
                if (Owner>=0) Carry(action);
                else Flight();
            }
            Spin=SpinAt(1);
            if (Finished) Event=FormatEvent.FullTime;
            foreach (var p in Players) p.Record(this,false);
        }
    }
}
