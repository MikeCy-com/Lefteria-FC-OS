using System;

namespace PlayerX.Simulation
{
    // A catch ends this exercise. A fingertip contact redirects energy back
    // onto the pitch. No teammate owns that ball until a reachable touch.
    internal static class Rebound
    {
        internal static void Save(Frame frame, Point incoming)
        {
            Keeper keeper = frame.Keeper;
            float offset = frame.Ball.Y - keeper.Y;
            if (keeper.Covers(offset, frame.Height, .155f))
            {
                frame.Mark(Moment.Saved);
                return;
            }

            float side = Math.Sign(offset);
            frame.LooseVelocity = new Point(-incoming.X * .43f, incoming.Y * .28f + side * 4.2f);
            frame.LooseRise = 1.15f;
            frame.Controlled = -1;
            frame.Mark(Moment.Parried);
        }

        // Earliest intersection of a moving player cylinder with the moving
        // ball, including a ball dropping into reach during the overlap.
        internal static float Contact(Point start, Point travel, float fromHeight, float toHeight, float reach,
                                      float radius = .52f)
        {
            float a = Point.Dot(travel, travel);
            float b = Point.Dot(start, travel);
            float c = Point.Dot(start, start) - radius * radius;
            float t = 0;
            if (c > 0)
            {
                float discriminant = b * b - a * c;
                if (b >= 0 || a < .0000001f || discriminant < 0) return float.PositiveInfinity;
                t = (-b - MathF.Sqrt(discriminant)) / a;
            }
            if (fromHeight > reach)
            {
                if (toHeight > reach) return float.PositiveInfinity;
                t = Math.Max(t, (fromHeight - reach) / (fromHeight - toHeight));
            }
            if (t > 1 || fromHeight + (toHeight - fromHeight) * t > reach + .00001f ||
                (start + travel * t).Length > radius + .00001f) return float.PositiveInfinity;
            return t;
        }

        private static float Exit(float origin, float delta, float edge)
        {
            if (origin + delta > edge) return (edge - origin) / delta;
            if (origin + delta < 0) return -origin / delta;
            return float.PositiveInfinity;
        }

        internal static void Advance(Frame last, Frame next)
        {
            float dt = Pitch.Step;
            Point travel = last.LooseVelocity * dt;
            float height = last.Height + last.LooseRise * dt - 4.905f * dt * dt;
            float rise = last.LooseRise - 9.81f * dt;
            if (height <= Pitch.Radius)
            {
                height = Pitch.Radius;
                rise = rise < -1f ? -rise * .39f : 0;
            }
            float drag = height > Pitch.Radius ? .992f : last.Height > Pitch.Radius ? .80f : .959f;
            next.LooseVelocity = last.LooseVelocity * drag;
            next.LooseRise = rise;

            float first = Math.Min(Exit(last.Ball.X, travel.X, Pitch.Length), Exit(last.Ball.Y, travel.Y, Pitch.Width));
            int winner = -1;
            // Keep the first slot on an exact tie. A boundary crossing has
            // precedence over a later touch, even within a single tick.
            for (int i = 0; i < Pitch.Count; i++)
            {
                Point origin = last.Ball - last.Position(i);
                Point relative = travel - (next.Position(i) - last.Position(i));
                // A defender can block at waist height. A striker must be
                // able to settle the ball below the knee to take possession.
                float reach = i < Pitch.Attackers ? .55f : 1.15f;
                float t = Contact(origin, relative, last.Height, height, reach);
                if (t >= first) continue;
                first = t;
                winner = i;
            }
            float fraction = Math.Min(first, 1);
            next.Ball = last.Ball + travel * fraction;
            next.Height = last.Height + (height - last.Height) * fraction;
            if (first > 1) return;
            next.LooseVelocity = default;
            next.LooseRise = 0;
            if (winner < 0) next.Mark(Moment.Wide);
            else if (winner >= Pitch.Attackers) next.Mark(Moment.Intercepted);
            else
            {
                next.Controlled = winner;
                next.Mark(Moment.Recovered);
            }
        }
    }
}
