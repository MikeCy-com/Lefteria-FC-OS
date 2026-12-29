using System;

namespace PlayerX.Simulation
{
    // One gesture owns the shot until release. A tap stays low, a longer hold
    // raises the trajectory. The maximum setting can clear the crossbar.
    public sealed class ShotButton
    {
        private int? owner;
        private float time;
        public bool Held => owner.HasValue;
        public float Lift => Math.Clamp((time - .13f) / .70f, 0, 1);
        public void Press(int id)
        {
            if (Held) return;
            owner = id;
            time = 0;
        }
        public void Advance(float dt)
        {
            if (Held) time += Math.Clamp(dt, 0f, .20f);
        }
        public bool Release(int id, bool cancelled)
        {
            if (owner != id) return false;
            owner = null;
            return !cancelled;
        }
        public void Cancel() { owner = null; time = 0; }
    }
}
