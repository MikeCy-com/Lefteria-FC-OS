using System;

namespace PlayerX.Simulation
{
    // One keeper defends the attacking end. Positive dive moves towards the near
    // touchline. Both body and gloves are sampled on the same clock as the ball.
    public readonly struct Keeper
    {
        public const float Line = Pitch.GoalLine - .82f;
        public const float ContactPlane = Line - .26f;
        public const int ReactionTicks = 4;
        public readonly float Y, Dive, Hands;
        public Keeper(float y, float dive, float hands) { Y = y; Dive = dive; Hands = hands; }
        public static Keeper Ready => new Keeper(Pitch.Width / 2, 0, .94f);

        private static float Approach(float from, float to, float max) =>
            from + Math.Clamp(to - from, -max, max);

        internal Keeper Track(Point ball)
        {
            float angle = (ball.Y - Pitch.Width / 2) / Math.Max(3, Pitch.GoalLine - ball.X);
            float centre = Pitch.Width / 2 + Math.Clamp(angle * 2.8f, -1.55f, 1.55f);
            return new Keeper(Approach(Y, centre, 2.9f * Pitch.Step), 0, .94f);
        }

        internal Keeper React(Frame last, Frame next)
        {
            if (next.Tick - next.EventTick <= ReactionTicks) return this;
            Point travel = next.Ball - last.Ball;
            if (travel.X <= .001f || last.Ball.X > ContactPlane) return this;
            // Read only the observed flight, never the command, aim or final outcome.
            float remaining = Math.Max(0, (ContactPlane - next.Ball.X) / travel.X);
            float target = next.Ball.Y + travel.Y * remaining;
            float seconds = remaining * Pitch.Step;
            float vertical = (next.Height - last.Height) / Pitch.Step - 4.905f * Pitch.Step;
            float high = Math.Clamp(next.Height + vertical * seconds - 4.905f * seconds * seconds, .26f, 1.82f);
            float side = Math.Clamp(target - Pitch.Width / 2, -2.05f, 2.05f) + Pitch.Width / 2;
            float direction = Math.Abs(Dive) > .01f ? Math.Sign(Dive)
                : Math.Abs(side - Y) > .51f ? Math.Sign(side - Y) : 0;
            float dive = Approach(Dive, direction, 3.1f * Pitch.Step);
            float shift = (1.84f + .45f * Math.Abs(dive)) * Pitch.Step;
            return new Keeper(Approach(Y, side, shift), dive, Approach(Hands, high, 3.3f * Pitch.Step));
        }

        public static Keeper Between(Keeper a, Keeper b, float t) =>
            new Keeper(a.Y + (b.Y - a.Y) * t, a.Dive + (b.Dive - a.Dive) * t, a.Hands + (b.Hands - a.Hands) * t);

        internal static float Contact(Frame last, Frame next)
        {
            // The ball can cross the entire keeper in one 50 ms step.
            if (last.Ball.X > ContactPlane || next.Ball.X < ContactPlane || next.Ball.X <= last.Ball.X)
                return float.PositiveInfinity;
            float t = (ContactPlane - last.Ball.X) / (next.Ball.X - last.Ball.X);
            var keeper = Between(last.Keeper, next.Keeper, t);
            float height = last.Height + (next.Height - last.Height) * t;
            float offset = last.Ball.Y + (next.Ball.Y - last.Ball.Y) * t - keeper.Y;
            float depth = Math.Abs(keeper.Dive);
            bool body = Math.Abs(offset - .14f * keeper.Dive) <= .34f && height <= 1.68f - .43f * depth;
            float side = offset - .71f * keeper.Dive;
            float vertical = height - keeper.Hands;
            bool gloves = side * side + vertical * vertical <= .295f * .295f;
            return body || gloves ? t : float.PositiveInfinity;
        }
    }
}
