using System;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // Presentation only. Derive the same targets on a seek, a pause and a live tick.
    internal readonly struct HumanoidMotion
    {
        public readonly float Right, Forward, Lean, Cycle, Feet, Arms;

        public HumanoidMotion(Frame frame, int slot)
        {
            Point facing = frame.Heading(slot);
            Point velocity = frame.Velocity(slot);
            Right = Point.Dot(velocity, new Point(-facing.Y, facing.X));
            Forward = Point.Dot(velocity, facing);
            var duel = frame.DuelAt(slot);
            Lean = 8f * duel.Lean;
            Cycle = frame.Phase(slot) / (2 * MathF.PI);
            // Close to a touch, follow the already solved foot trajectory. A planted
            // boot, a high reception and a shot through the ball are different goals.
            float near = 1 - Ease(((frame.Position(slot) - frame.Ball).Length - .78f) / .70f);
            float action = Math.Max(Math.Abs(duel.Shift), duel.Reach);
            if (frame.Controlled == slot)
            {
                action = Math.Max(action, frame.Backswing);
                if (frame.Flying || frame.Event == Moment.Received || frame.Event == Moment.Recovered)
                    action = Math.Max(action, 1 - Ease((frame.Tick - frame.EventTick - 2) / 5f));
            }
            if (frame.FollowHeading(slot).Length > .5f) action = 1;
            if (frame.Tackler == slot) action = 1;
            Feet = Math.Max(near, action);
            Arms = Math.Max(action, .25f * near);
        }

        private static float Ease(float x)
        {
            x = Math.Clamp(x, 0, 1);
            return x*x*(3-2*x);
        }

        // Foot clearance, measured along the pitch normal. Correct a loaded
        // sole and release the airborne boot well before the top of its swing.
        public static float Plant(float clearance) => 1 - Ease((clearance - .012f) / .055f);

        // Independent, repeatable dimensions. Never modify Build, reach or collision radii.
        public static (float height, float width) Dimensions(int number, bool away)
        {
            uint state = unchecked((uint)number * 2654435761u + (away ? 0xD24B818Bu : 0x504C4159u));
            float Next()
            {
                state = unchecked(1664525u * state + 1013904223u);
                return .96f + .08f * (state >> 8) / 16777215f;
            }
            return (Next(), Next());
        }
    }
}
