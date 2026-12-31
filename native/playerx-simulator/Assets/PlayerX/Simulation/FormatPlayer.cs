using System;

namespace PlayerX.Simulation
{
    // Each actor owns a pair of recorded poses. Appearance is an atlas/rig
    // slot (0..6 or keeper 7), independent of the shirt and tactical index.
    public sealed class FormatPlayer
    {
        public readonly int Index, Side, Number, Appearance;
        public readonly FormatRole Role;
        public readonly Point Anchor;
        public int Direction => Side==0 ? 1 : -1;
        public Point Position { get; internal set; }
        public Point Previous { get; internal set; }
        public Point Velocity { get; internal set; }
        public Point Heading { get; internal set; }
        public Frame From { get; private set; } = new Frame();
        public Frame To { get; private set; } = new Frame();
        internal float Phase, Dive, Hands;
        internal int StrikeTick, Tackle;
        internal Moment Strike;

        internal FormatPlayer(FormatPitch field, int index)
        {
            Index=index;
            Side=index/field.Size;
            int local=index%field.Size;
            Number=local+1;
            Appearance=local==0 ? Pitch.Count : (local-1+Side*3)%Pitch.Count;
            int backs=field.Defenders, mids=field.Midfielders;
            Role=local==0 ? FormatRole.Keeper : local<=backs ? FormatRole.Back :
                 local<=backs+mids ? FormatRole.Midfield : FormatRole.Forward;
            int row=Role==FormatRole.Forward ? backs+mids+1 : Role==FormatRole.Midfield ? backs+1 : 1;
            int count=Role==FormatRole.Forward ? field.Size-1-backs-mids :
                      Role==FormatRole.Midfield ? mids : backs;
            float depth=Role==FormatRole.Keeper ? .88f : field.Length*(Role==FormatRole.Back ? .20f :
                        Role==FormatRole.Midfield ? .35f : .45f);
            float across=local==0 ? .5f : (local-row+1f)/(count+1);
            Anchor=new Point(Side==0 ? depth : field.Length-depth,field.Width*across);
        }

        internal void Reset(Point at)
        {
            Position=Previous=at;
            Velocity=default;
            Heading=new Point(Direction,0);
            Phase=Index*1.72f;
            StrikeTick=-100;
            Dive=0;
            Hands=.94f;
            Tackle=0;
        }

        internal void Record(FormatGame game, bool reset)
        {
            (From,To)=(To,From);
            int slot=Appearance;
            var frame=To;
            frame.Tick=game.Tick;
            frame.Ball=game.Ball;
            frame.Height=game.Height;
            frame.Controlled=game.Owner==Index ? slot : -1;
            frame.Event=Moment.Running;
            frame.EventTick=0;
            if (Role==FormatRole.Keeper)
            {
                // Both actors use the measured right-end glove solve.
                // Reflect the ball and signed lateral travel for the left end.
                var rel=(game.Ball-Position)*(-Direction);
                frame.Keeper=new Keeper(WidthCoordinate(Position.Y),Dive,Hands);
                frame.KeeperVelocity=Velocity.Y*(-Direction);
                frame.Ball=new Point(Keeper.Line+rel.X,frame.Keeper.Y+rel.Y);
            }
            else
            {
                frame.Positions[slot]=Position;
                frame.Velocities[slot]=Velocity;
                frame.Headings[slot]=Heading;
                frame.Phases[slot]=Phase;
                var side=new Point(-Heading.Y,Heading.X);
                frame.Duels[slot]=new Duel {
                    Lean=reset ? 0 : Math.Clamp(-Point.Dot(From.Heading(slot),side)*2,-1,1),
                    TackleTick=Tackle, Foot=Point.Dot(side,game.Ball-Position)<0 ? -1 : 1
                };
                if (game.Tick-StrikeTick<=6)
                {
                    frame.Controlled=slot;
                    frame.Event=Strike;
                    frame.EventTick=StrikeTick;
                }
            }
            if (reset) frame.Kits[slot]=default;
            else KitMotion.Record(From,To,slot);
            float WidthCoordinate(float y) => Pitch.Width*.5f+(y-game.Field.Width*.5f)*(-Direction);
        }
    }
}
