using System;

namespace PlayerX.Simulation
{
    // Recorded alongside the stride. This cue follows a real slowdown,
    // never changes steering and is independent of the sidestep button.
    public readonly struct BrakingTurn
    {
        public readonly int Slot, Side, Tick, PlantTick;
        public const int Recovery = 11;
        private readonly Point exit;

        private BrakingTurn(int slot, int side, int tick, int plant, Point exit)
        {
            Slot = slot;
            Side = side;
            Tick = tick;
            PlantTick = plant;
            this.exit = exit;
        }

        internal static BrakingTurn Observe(Frame prior, Frame current, Controls input)
        {
            int slot = current.Controlled;
            if (prior.Event != Moment.Running || current.Event != Moment.Running ||
                slot < 0 || slot != prior.Controlled || input.Move.Length < .25f ||
                current.Backswing > 0 || current.DuelAt(slot).CutTick != 0) return default;

            var turn = prior.Pivot;
            if (turn.Side != 0)
            {
                if (turn.Tick >= turn.PlantTick + Recovery || Point.Dot(input.Move,turn.exit) < 0)
                    return default;
                return new BrakingTurn(slot,turn.Side,turn.Tick+1,turn.PlantTick,turn.exit);
            }

            Point entry = prior.Velocity(slot), target = input.Move.Unit;
            float speed = entry.Length, loss = speed - current.Velocity(slot).Length;
            if (speed < 1.6f || loss < .18f || Point.Dot(entry.Unit,target) > -.5f) return default;
            // Choose the side once. Close to a full reversal, use the
            // current bearing to avoid alternating on small stick noise.
            float across = Point.Dot(new Point(-entry.Y,entry.X),target)/speed;
            Point facing = prior.Heading(slot);
            if (MathF.Abs(across) < .06f)
                across = Point.Dot(new Point(-facing.Y,facing.X),target);
            int side = across < 0 ? -1 : 1;
            int brake = Math.Clamp((int)MathF.Round(speed/loss),3,9);
            return new BrakingTurn(slot,side,1,brake,target);
        }
    }
}
