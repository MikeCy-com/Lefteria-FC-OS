using System;

namespace PlayerX.Simulation
{
    // Bounded in-memory replay. Rendering interpolates two recorded samples,
    // never advances physics or applies commands while watching the recording.
    public sealed class Session
    {
        public const int Capacity = 161; // Eight seconds plus the starting frame.
        private readonly Frame[] history = new Frame[Capacity];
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
        public Frame From => Watching ? At((int)cursor) : At(Math.Max(0, count - 2));
        public Frame To => Watching ? At(Math.Min(count - 1, (int)cursor + 1)) : Live;
        public float Blend => Watching ? (float)(cursor - Math.Floor(cursor))
                                       : Live.Finished ? 1f : (float)(elapsed / Pitch.Step);
        public float Progress => Watching ? (float)(cursor / (count - 1)) : 0f;
        private Frame At(int local) => history[(head + Capacity - count + 1 + local) % Capacity];

        public Session()
        {
            for (int i = 0; i < Capacity; i++) history[i] = new Frame();
            practice.Place(history[0]);
            count = 1;
        }

        public void Reset()
        {
            Watching = false;
            liveYaw = replayYaw = 0;
            head = 0;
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

        public void Advance(float seconds, Controls command, bool anyHeld = false)
        {
            // Discard suspended time. Never catch up a whole background interval.
            double dt = Math.Clamp(seconds, 0, .2f);
            if (Watching)
            {
                cursor = Math.Min(count - 1, cursor + .5 * dt / Pitch.Step);
                return;
            }
            if (WaitingForNeutral)
            {
                if (!anyHeld && command.Move.Length == 0 && !command.Sprint && !command.Preparing && command.Action == Kick.None)
                    WaitingForNeutral = false;
                return;
            }
            if (Live.Finished) return;

            // A tap may begin and end between fixed steps. Consume it once.
            if (command.Action != Kick.None && pending.Action == Kick.None && Live.CanKick && ValidReceiver(command))
                pending = command;
            // Waiting at the starting mark must not fill replay with idle frames.
            if (Live.Event == Moment.Ready && pending.Action == Kick.None && command.Move.Length == 0 &&
                !command.Preparing && Live.Backswing == 0) return;
            elapsed += dt;
            while (elapsed + 1e-8 >= Pitch.Step && !Live.Finished)
            {
                elapsed = Math.Max(0, elapsed - Pitch.Step);
                int next = (head + 1) % Capacity;
                var input = pending.Action != Kick.None ? pending : new Controls(command.Move, command.Sprint, preparing: command.Preparing);
                practice.Step(Live, history[next], input);
                pending = default;
                head = next;
                count = Math.Min(count + 1, Capacity);
            }
        }
    }
}
