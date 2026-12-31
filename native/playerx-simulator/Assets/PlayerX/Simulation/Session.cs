using System;

namespace PlayerX.Simulation
{
    // Bounded in-memory replay. Rendering interpolates two recorded samples,
    // never advances physics or applies commands while watching the recording.
    public sealed class Session
    {
        public const int Capacity = 161; // Eight seconds plus the starting frame.
        public const int SaveTicks = 22;
        private readonly Frame[] history = new Frame[Capacity];
        private readonly Frame[] finish = new Frame[32];
        private int extra;
        private double tail;
        private readonly Practice practice = new Practice();
        private int head, count;
        private double elapsed, cursor;
        private Controls pending;
        private float liveYaw, replayYaw;
        // Playback is free to look around without steering the next live shot.
        public float CameraYaw
        {
            get => Watching ? replayYaw : liveYaw;
            set
            {
                if (Watching) replayYaw = value;
                else liveYaw = value;
            }
        }

        public bool Watching { get; private set; }
        public bool WaitingForNeutral { get; private set; }
        public bool CanWatch => count > 1;
        public Frame Live => history[head];
        private double Position => Watching ? cursor : count - 1 + tail;
        private int Last => count - 1 + extra;
        private Frame Recorded(int index) => index < count ? At(index) : finish[index - count];
        // An intercepted pass ends in the middle of a swing. Hold the same
        // pair as live play at t=1 so the final pose retains the launch.
        // Tackle, save and net continuations own their extra frames.
        private int SampleStart => Watching && cursor >= Last && extra == 0 &&
            Live.Event == Moment.Intercepted && Live.Tackler < 0 ? Last - 1 : (int)Position;
        public Frame From => Watching || extra > 0 ? Recorded(SampleStart) : At(Math.Max(0, count - 2));
        public Frame To => Watching || extra > 0 ? Recorded(Math.Min(Last, SampleStart + 1)) : Live;
        public float Blend => Watching || extra > 0 ? (float)(Position - SampleStart)
                                       : Live.Finished ? 1f : (float)(elapsed / Pitch.Step);
        public float Progress => Watching ? (float)(cursor / Last) : 0f;
        public float NetTime => Live.Net.Active ? (float)Math.Max(0, Position - (count - 1)) * Pitch.Step : 0;
        private Frame At(int local) => history[(head + Capacity - count + 1 + local) % Capacity];

        public Session()
        {
            for (int i = 0; i < Capacity; i++) history[i] = new Frame();
            for (int i = 0; i < finish.Length; i++) finish[i] = new Frame();
            practice.Place(history[0]);
            count = 1;
        }

        public void Reset()
        {
            Watching = false;
            liveYaw = replayYaw = 0;
            head = extra = 0;
            tail = 0;
            count = 1;
            elapsed = 0;
            practice.Place(Live);
            Interrupt();
        }

        public void Interrupt()
        {
            pending = default;
            WaitingForNeutral = true;
        }

        public void ToggleReplay()
        {
            if (!CanWatch) return;
            Watching = !Watching;
            if (Watching) replayYaw = liveYaw;
            cursor = 0;
            Interrupt();
        }

        private bool ValidReceiver(Controls command)
        {
            // The displayed frame can still show the previous carrier just after reception.
            // Only jersey zero requests automatic selection.
            if (command.Receiver == 0 || (command.Action != Kick.Pass && command.Action != Kick.Cross))
                return true;
            for (int i = 0; i < Pitch.Attackers; i++)
                if (i != Live.Controlled && Pitch.Number(i) == command.Receiver) return true;
            return false;
        }

        private static void RecordPresentation(Frame previous, Frame current, Controls input = default)
        {
            KitMotion.Record(previous,current);
            current.Pivot = BrakingTurn.Observe(previous,current,input);
            // The ball can cross both legs on the following tick. Retain
            // the launch point in the original facing basis for replay.
            current.TurnTouch = default;
            current.CrossExit = default;
            if (current.TurningRelease)
            {
                if (current.Tick == current.EventTick)
                {
                    Point f = current.ReleaseFacing;
                    Point ball = current.Ball - current.Position(current.Controlled);
                    current.TurnTouch = new Point(Point.Dot(ball,new Point(-f.Y,f.X)),Point.Dot(ball,f));
                }
                else
                {
                    current.TurnTouch = previous.TurnTouch;
                    // Decide which side of the shin the rising cross will
                    // clear once, in the first flight interval. Preserve this
                    // choice even as the pelvis turns across the ball.
                    if (current.Event == Moment.Cross && current.Tick == current.EventTick+1)
                    {
                        Point ball = current.Ball - current.Position(current.Controlled);
                        current.CrossExit = new Point(Point.Dot(ball,current.ReleaseFacing),current.Height);
                    }
                    else current.CrossExit = previous.CrossExit;
                }
            }
            (current.ExitSlot,current.ExitFacing) = Reception.Exit(previous,current);
            // On a running pass the boot meets the previous touch, but
            // the steering heading may already be turning towards the
            // receiver. Never repay both ticks of yaw in the first 50 ms.
            // Retain a separate visual direction until steering catches up.
            for (int i=0; i<Pitch.Attackers; i++)
            {
                current.FollowFacing[i] = default;
                bool carrier = current.Controlled==i;
                bool blocked = current.Event==Moment.Intercepted && previous.Controlled==i && previous.Flying;
                if (carrier && ((!current.Flying && !blocked) || current.FirstTimeRelease || current.Event==Moment.Shot))
                    continue;
                if (carrier && current.Flying && current.Tick==current.EventTick)
                {
                    Point touch = current.Ball-current.Position(i);
                    if (touch.Length>.12f) current.FollowFacing[i] = touch.Unit;
                    continue;
                }
                Point origin = previous.FollowFacing[i];
                if (origin.Length<.5f) continue;
                bool launch = previous.Controlled==i && previous.Flying && previous.Tick==previous.EventTick;
                float limit = launch ? .285f : .415f;
                Point target = current.Heading(i);
                // Keep tracking during the six steering ticks, even when
                // the visual direction momentarily catches the target.
                if (Point.Dot(origin,target)<MathF.Cos(limit))
                    current.FollowFacing[i] = Duels.Turn(origin,target,limit);
                else if (carrier && current.Flying && current.Tick-current.EventTick<6)
                    current.FollowFacing[i] = target;
            }
            current.KeeperVelocity = (current.Keeper.Y - previous.Keeper.Y) / Pitch.Step;
            bool released = current.Tick == current.EventTick &&
                            (current.Event == Moment.Parried || current.Event == Moment.Goal);
            // A second kick can happen before the keeper has even risen.
            // Only a new impact or expiry supersedes that landing.
            bool reset = current.Event == Moment.Saved || current.Tick - previous.Landing.Tick > SaveTicks;
            current.Landing = released ? new KeeperLanding(current) : reset ? default : previous.Landing;
        }

        public void Advance(float seconds, Controls command, bool anyHeld = false)
        {
            // Discard suspended time. Never catch up a whole background interval.
            double dt = Math.Clamp(seconds, 0, .2f);
            if (Watching)
            {
                cursor = Math.Min(Last, cursor + .5 * dt / Pitch.Step);
                return;
            }
            if (WaitingForNeutral)
            {
                if (!anyHeld && command.Move.Length == 0 && !command.Sprint && !command.Preparing && !command.Cut && command.Action == Kick.None)
                    WaitingForNeutral = false;
                return;
            }
            if (Live.Finished)
            {
                tail = Math.Min(extra, tail + dt / Pitch.Step);
                return;
            }

            // A tap may begin and end between fixed steps. Consume it once.
            if (Live.CanKick && pending.Action == Kick.None && ValidReceiver(command) &&
                (command.Action != Kick.None || (command.Cut && !pending.Cut)))
                pending = command;
            // Waiting at the starting mark must not fill replay with idle frames.
            if (Live.Event == Moment.Ready && pending.Action == Kick.None && !pending.Cut && command.Move.Length == 0 &&
                !command.Preparing && Live.Backswing == 0) return;
            elapsed += dt;
            while (elapsed + 1e-8 >= Pitch.Step && !Live.Finished)
            {
                elapsed = Math.Max(0, elapsed - Pitch.Step);
                int next = (head + 1) % Capacity;
                var input = pending.Action != Kick.None || pending.Cut ? pending : new Controls(command.Move, command.Sprint, preparing: command.Preparing);
                practice.Step(Live, history[next], input);
                RecordPresentation(Live,history[next],input);
                pending = default;
                head = next;
                count = Math.Min(count + 1, Capacity);
                if (Live.Net.Active || Live.Tackler >= 0 || Live.Event == Moment.Saved)
                {
                    extra = Live.Net.Active ? finish.Length : Live.Event == Moment.Saved ? SaveTicks : 16;
                    // Continue the normal one-tick interpolation delay.
                    tail = Math.Min(extra, elapsed / Pitch.Step - 1);
                    for (int i = 0; i < extra; i++)
                    {
                        Frame before = i == 0 ? Live : finish[i - 1];
                        Practice.FollowThrough(before,finish[i]);
                        RecordPresentation(before,finish[i]);
                    }
                }
            }
        }
    }
}
