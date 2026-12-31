using System;

namespace PlayerX.Simulation
{
    // One ungraded possession. All trajectories and decisions advance on the same
    // 50 ms clock, even when the display is running at 30, 60 or 120 Hz.
    internal sealed class Practice
    {
        private Point launch, destination, receiveAt;
        private int receiver, duration;
        private float lift, launchHeight;

        internal void Place(Frame f)
        {
            f.Tick = f.Controlled = 0;
            Array.Clear(f.Duels, 0, Pitch.Count);
            Array.Clear(f.FollowFacing,0,Pitch.Attackers);
            Array.Clear(f.Kits, 0, f.Kits.Length);
            f.Landing = default;
            f.Reception = default;
            f.ExitFacing = default;
            f.ExitSlot = -1;
            f.Pivot = default;
            f.ReleaseFacing = default;
            f.TurningRelease = false;
            f.TurnTouch = default;
            f.CrossExit = default;
            f.KeeperVelocity = 0;
            f.Tackler = -1;
            f.Net = default;
            f.Mark(Moment.Ready);
            for (int i = 0; i < Pitch.Count; i++)
            {
                f.Positions[i] = Pitch.Home(i);
                f.Velocities[i] = default;
                f.Phases[i] = i * .73f;
                f.Headings[i] = new Point(i < Pitch.Attackers ? 1 : -1, 0);
            }
            f.Keeper = Keeper.Ready;
            f.Backswing = 0;
            f.LooseVelocity = default;
            f.LooseRise = 0;
            f.Orientation = System.Numerics.Quaternion.Identity;
            f.Ball = f.Position(0) + new Point(.42f, 0);
            f.Height = Pitch.Radius;
            receiver = -1;
        }

        internal void Step(Frame last, Frame f, Controls input)
        {
            int intended = receiver;
            Integrate(last, f, input);
            f.Reception = Reception.Observe(last,f,intended,duration,destination,receiveAt);

            f.Orientation = f.SpinFrom(last, 1);
            if (f.Flying && f.Tick - f.EventTick < 6)
                f.Headings[f.Controlled] = Duels.Turn(last.Heading(f.Controlled), destination - launch, .56f);
            // A delayed kick may still be unwinding from the first touch.
            // Use the nearby ball as a target without snapping the body
            // around to it, then keep rotating through the follow-through.
            f.ReleaseFacing = default;
            f.TurningRelease = f.Flying && (last.CanKick ? last.ExitSlot == f.Controlled : last.TurningRelease);
            if (f.Flying && last.Reception.Confirmed)
                f.ReleaseFacing = (f.Ball-f.Position(f.Controlled)).Unit;
            else if (f.Flying && last.CanKick && last.ExitSlot == f.Controlled)
                f.ReleaseFacing = Duels.Turn(last.ExitFacing,f.Ball-f.Position(f.Controlled),.62f);
            else if (f.Flying && last.FirstTimeRelease)
                f.ReleaseFacing = Duels.Turn(last.ReleaseFacing,f.Heading(f.Controlled),.54f);
        }

        private void Integrate(Frame last, Frame f, Controls input)
        {
            f.Tick = last.Tick + 1;
            f.Tackler = -1;
            f.Net = default;
            f.Backswing = input.Preparing && last.CanKick && input.Action == Kick.None
                ? Math.Min(1, last.Backswing + .25f) : 0;
            f.Keeper = last.Event == Moment.Shot ? last.Keeper : last.Keeper.Track(last.Ball);
            f.Controlled = last.Controlled;
            f.Event = last.Event;
            f.EventTick = last.EventTick;
            f.LooseVelocity = default;
            f.LooseRise = 0;
            if (last.Loose)
            {
                MovePlayers(last, f, default);
                Rebound.Advance(last, f);
                return;
            }
            if (last.Flying)
            {
                MovePlayers(last, f, default);
                Fly(last, f);
                return;
            }

            if (input.Action != Kick.None)
            {
                Release(last, f, input);
                MovePlayers(last, f, default);
                f.Ball = launch;
                f.Height = launchHeight;
                return;
            }

            if ((last.Event == Moment.Ready && (input.Move.Length > 0 || input.Cut)) ||
                ((last.Event == Moment.Received || last.Event == Moment.Recovered) && f.Tick - last.EventTick >= 12))
                f.Mark(Moment.Running);

            MovePlayers(last, f, input);
            f.Ball = Duels.Touch(last, f);
            f.Height = Math.Max(Pitch.Radius, last.Height - .15f);
            if (f.Event != Moment.Ready) Duels.Challenge(last, f);
        }

        private void MovePlayers(Frame last, Frame f, Controls input)
        {
            Point carrier = last.Loose ? last.Ball : last.Position(last.Controlled);
            for (int i = 0; i < Pitch.Count; i++)
            {
                Point pos = last.Position(i);
                Point desired;
                if (last.Loose)
                {
                    // Both teams react to the visible deflection and accelerate
                    // towards the projected ball under the normal movement cap.
                    Point meet = (last.Ball + last.LooseVelocity * .18f).OnPitch;
                    desired = ((meet - pos) * 5).Limit(i < Pitch.Attackers ? 6.4f : 5.9f);
                }
                else if (i == last.Controlled)
                    desired = input.Move * (input.Sprint ? 7.5f : 4.4f);
                else if (i < Pitch.Attackers)
                {
                    Point run = Pitch.Home(i) + new Point((carrier.X - 15.5f) * .38f, (carrier.Y - 10.5f) * .18f);
                    Point target = f.Flying && i == receiver ? receiveAt : run.OnPitch;
                    desired = ((target - pos) * (1f / Pitch.Step)).Limit(i == receiver ? 6f : 2.45f);
                }
                else
                {
                    Point offset = last.Ball - pos;
                    bool press = offset.Length < 7f || i == 6;
                    desired = f.Event == Moment.Ready ? default :
                        press ? offset.Limit(3.55f) : (Pitch.Home(i) + (last.Ball - Pitch.Home(i)) * .2f - pos).Limit(2);
                }

                Point velocity = Duels.Steer(last, f, i, input, desired);
                f.Positions[i] = (pos + velocity * Pitch.Step).OnPitch;
            }
            Duels.Separate(last, f);
        }

        // Visual follow-through never changes the scored frame, ownership
        // or clock. Decelerate, finish the lunge and let the keeper recover.
        internal static void FollowThrough(Frame last, Frame f)
        {
            f.Reception = default;
            f.ReleaseFacing = default;
            f.TurningRelease = false;
            f.Tick = last.Tick + 1;
            f.Event = last.Event;
            f.EventTick = last.EventTick;
            f.Tackler = last.Tackler;
            f.Controlled = last.Controlled;
            f.Net = last.Net;
            f.Keeper = last.Event == Moment.Saved ? last.Keeper : last.Keeper.Track(last.Ball);
            for (int i = 0; i < Pitch.Count; i++)
            {
                Point v = Duels.Steer(last, f, i, default, default);
                f.Positions[i] = (last.Position(i) + v * Pitch.Step).OnPitch;
            }
            Duels.Separate(last, f);
            f.Height = last.Height;
            f.Ball = last.Ball;
            if (f.Tackler >= 0)
            {
                float age = (f.Tick - f.EventTick) * Pitch.Step;
                Point poke = last.DuelAt(f.Tackler).Bearing * (3.5f * MathF.Exp(-4 * age) * Pitch.Step);
                f.Ball = new Point(Math.Clamp(f.Ball.X + poke.X, Pitch.Radius, Pitch.GoalLine - Pitch.Radius),
                                   Math.Clamp(f.Ball.Y + poke.Y, Pitch.Radius, Pitch.Width - Pitch.Radius));
                f.Height = Pitch.Radius;
            }
            f.Orientation = f.SpinFrom(last, 1);
        }

        private static int Choose(Frame last, Controls input)
        {
            int best = -1;
            float score = float.MinValue;
            Point direction = input.Move.Length > .1f ? input.Move.Unit : new Point(1, 0);
            for (int i = 0; i < Pitch.Attackers; i++)
            {
                if (i == last.Controlled) continue;
                if (Pitch.Number(i) == input.Receiver) return i;
                Point lane = last.Position(i) - last.Ball;
                float option = Point.Dot(direction, lane.Unit) - lane.Length * .009f;
                if (option > score) { best = i; score = option; }
            }
            return best;
        }

        private void Release(Frame last, Frame f, Controls input)
        {
            launch = last.Ball;
            launchHeight = last.Height;
            lift = input.Lift;
            receiver = -1;
            if (input.Action == Kick.Shot)
            {
                f.Mark(Moment.Shot);
                destination = input.ShotYaw.HasValue
                    ? ControlView.ShotEnd(input.ShotYaw.Value, launch)
                    : new Point(Pitch.GoalLine + Pitch.Radius, Pitch.Width / 2 + input.Aim);
            }
            else
            {
                f.Mark(input.Action == Kick.Cross ? Moment.Cross : Moment.Pass);
                receiver = Choose(last, input);
                // Keep the receiver's centre behind the first touch.
                receiveAt = (last.Position(receiver) + last.Velocity(receiver) * .25f).OnPitch;
                destination = (receiveAt + last.Heading(receiver) * .32f).OnPitch;
            }
            float speed = f.Event == Moment.Shot ? 23f : f.Event == Moment.Cross ? 11f : 15f;
            duration = Math.Max(2, (int)Math.Ceiling((destination - launch).Length / (speed * Pitch.Step)));
        }

        private void Fly(Frame last, Frame f)
        {
            float t = (f.Tick - f.EventTick) / (float)duration;
            float progress = t + (f.Event == Moment.Pass ? .19f : .035f) * t * (1 - t);
            f.Ball = launch + (destination - launch) * progress;
            float seconds = duration * Pitch.Step;
            // Vertical launch speed is calibrated to the selected elevation at
            // the target plane. Gravity acts over elapsed flight time.
            float rise = f.Event == Moment.Shot ? (.82f + 1.68f * lift) * t : 0;
            f.Height = Pitch.Radius + (launchHeight - Pitch.Radius) * (1 - t) + rise + (f.Event == Moment.Pass ? 0 : 4.905f * seconds * seconds * t * (1 - t));
            if (f.Event == Moment.Shot) f.Keeper = last.Keeper.React(last, f);
            if (ResolveContact(last, f) || t < 1) return;
            if (f.Event == Moment.Shot)
            {
                bool inside = f.Ball.X >= Pitch.GoalLine &&
                              Math.Abs(f.Ball.Y - Pitch.Width / 2) + Pitch.Radius < Pitch.GoalWidth / 2 &&
                              f.Height + Pitch.Radius < Pitch.Crossbar;
                f.Mark(inside ? Moment.Goal : Moment.Wide);
                if (inside) f.Net = new GoalNet(last, f);
                return;
            }
            f.Controlled = receiver;
            receiver = -1;
            f.Mark(Moment.Received);
        }

        private static bool ResolveContact(Frame last, Frame f)
        {
            float first = f.Event == Moment.Shot ? Keeper.Contact(last, f) : float.PositiveInfinity;
            Moment result = Moment.Saved;
            // Sweep relative motion. A fast shot can cross a boot between two frames.
            for (int i = Pitch.Attackers; i < Pitch.Count; i++)
            {
                Point start = last.Ball - last.Position(i);
                Point delta = f.Ball - f.Position(i) - start;
                float t = Math.Clamp(-Point.Dot(start, delta) / Math.Max(.000001f, Point.Dot(delta, delta)), 0, 1);
                float y = last.Height + t * (f.Height - last.Height);
                if (y > 1.15f || (start + delta * t).Length > .65f) continue;
                if (t >= first) continue;
                first = t;
                result = Moment.Intercepted;
            }
            if (first > 1) return false;
            Point incoming = (f.Ball - last.Ball) * (1 / Pitch.Step);
            f.Ball = last.Ball + (f.Ball - last.Ball) * first;
            f.Height = last.Height + first * (f.Height - last.Height);
            f.Keeper = Keeper.Between(last.Keeper, f.Keeper, first);
            if (result == Moment.Saved) Rebound.Save(f, incoming);
            else f.Mark(result);
            return true;
        }
    }
}
