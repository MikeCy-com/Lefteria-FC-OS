using System;

namespace PlayerX.Simulation
{
    // One prospective receiver per flight. The pose follows the current
    // pass plan and observed travel, never a later frame of the replay.
    public readonly struct Reception
    {
        public readonly int Slot, Foot;
        public readonly bool Lofted;
        public readonly float Seconds, Weight, Plant;
        public readonly Point Facing, Target;
        public readonly float Rear;
        public bool Confirmed => Foot != 0 && Seconds >= 0;

        private Reception(int slot, int foot, bool lofted, float seconds, Point facing, Point target, float rear)
        {
            Slot = slot;
            Foot = foot;
            Lofted = lofted;
            Seconds = seconds;
            Facing = facing;
            Target = target;
            Rear = rear;
            float t = Math.Clamp(seconds < 0 ? (seconds + .25f) / .16f : 1 - seconds / .25f,0,1);
            Weight = t*t*(3-2*t);
            // Brake the stride before turning the pelvis. The recorded
            // trunk and arm cue only begins inside its own 25 Hz window.
            float brake = Math.Clamp((seconds+.45f)/.34f,0,1);
            Plant = seconds < 0 ? brake*brake*(3-2*brake) : Weight;
        }

        // The receiving pose ends at 250 ms, but its bearing may still be
        // almost opposite to the running heading. Carry only the remaining
        // rotation across the handoff. Never steer the ball or extend contact.
        internal static (int Slot, Point Facing) Exit(Frame previous, Frame current)
        {
            // An early save or interception can end a flight while the
            // kicker still has rotation left. Finish on the original slot.
            int slot = previous.FirstTimeRelease ? previous.Controlled :
                       previous.Reception.Confirmed ? previous.Reception.Slot : previous.ExitSlot;
            if (slot < 0 || (current.FirstTimeRelease && current.Controlled == slot) ||
                (current.Reception.Foot != 0 && current.Reception.Slot == slot)) return (-1,default);
            Point from = previous.FirstTimeRelease ? previous.ReleaseFacing :
                         previous.Reception.Confirmed ? previous.Reception.Facing : previous.ExitFacing;
            Point goal = current.Heading(slot);
            const float rate = .54f;
            if (Point.Dot(from,goal) >= MathF.Cos(rate)) return (-1,default);
            return (slot,Duels.Turn(from,goal,rate).Unit);
        }

        internal static Reception Observe(Frame last, Frame f, int receiver, int duration,
                                          Point destination, Point receiveAt)
        {
            Reception prior = last.Reception;
            if (prior.Confirmed && f.Event == Moment.Received && f.Controlled == prior.Slot)
            {
                float age = (f.Tick-f.EventTick)*Pitch.Step;
                if (age >= .25f) return default;
                Point exit = f.Ball-f.Position(prior.Slot);
                Point follow = Duels.Turn(prior.Facing,exit,.62f);
                return new Reception(prior.Slot,prior.Foot,prior.Lofted,age,
                                     follow,prior.Target,prior.Rear);
            }

            if (receiver < 0 || (last.Event != Moment.Pass && last.Event != Moment.Cross)) return default;
            bool landed = f.Event == Moment.Received && f.Controlled == receiver;
            if (!landed && f.Event != last.Event) return default;
            int remaining = last.EventTick + duration - f.Tick;
            if (!landed && (remaining <= 0 || remaining >= 9)) return default;
            int foot = prior.Foot;
            Point forward = (destination-receiveAt).Unit;
            if (forward.Length < .5f) forward = f.Heading(receiver);
            Point right = new Point(-forward.Y,forward.X);
            Point incoming = (last.Ball-f.Ball).Unit;
            if (foot == 0)
            {
                float lateral = Point.Dot(incoming,right);
                // Open towards the passer and cushion on the far foot.
                // Keep the preferred right foot in the near-straight lane.
                foot = lateral > .12f ? -1 : 1;
            }
            float turn = -foot * Math.Clamp(.51f-.31f*Point.Dot(incoming,forward),.20f,.82f);
            Point stance = forward*MathF.Cos(turn) + right*MathF.Sin(turn);
            // Advance from the last presented angle to avoid flipping at
            // the +/- pi seam when a runner doubles back during the pass.
            Point from = prior.Foot == 0 ? last.Heading(receiver) : prior.Facing;
            Point facing = remaining >= 7 ? f.Heading(receiver) : Duels.Turn(from,stance,.52f);
            float rear = prior.Foot == 0 ? -Point.Dot(incoming,stance) : prior.Rear;
            return new Reception(receiver,foot,last.Event == Moment.Cross,landed ? 0 : -remaining*Pitch.Step,
                                 facing,destination,rear);
        }
    }
}
