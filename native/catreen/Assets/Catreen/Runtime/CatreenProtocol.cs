using System;

namespace Catreen.Presentation
{
    // Display data only. There are deliberately no text, identity, network or task commands here.
    [Serializable]
    public sealed class FrameMessage
    {
        public int version;
        public int sequence;
        public string phase;
        public bool visible;
        public bool reducedMotion;
        public bool speaking;
        public float jaw;
        public float visemeA;
        public float visemeE;
        public float visemeI;
        public float visemeO;
        public float visemeU;
    }

    public sealed class PresentationState
    {
        public const int Version = 1;
        public const int MaximumMessageCharacters = 512;
        public int Sequence { get; private set; } = -1;
        public string Phase { get; private set; } = "idle";
        public bool Visible { get; private set; }
        public bool ReducedMotion { get; private set; }
        public bool Speaking { get; private set; }
        public float Jaw { get; private set; }
        public float VisemeA { get; private set; }
        public float VisemeE { get; private set; }
        public float VisemeI { get; private set; }
        public float VisemeO { get; private set; }
        public float VisemeU { get; private set; }
        public bool Entered { get; private set; }

        public bool Accept(FrameMessage message)
        {
            if (message == null || message.version != Version || message.sequence <= Sequence ||
                message.sequence < 0 || !KnownPhase(message.phase) || !Unit(message.jaw) ||
                !Unit(message.visemeA) || !Unit(message.visemeE) || !Unit(message.visemeI) ||
                !Unit(message.visemeO) || !Unit(message.visemeU) ||
                (message.speaking && message.phase != "speaking")) return false;
            Sequence = message.sequence;
            Phase = message.phase;
            Visible = message.visible;
            ReducedMotion = message.reducedMotion;
            Speaking = message.visible && message.speaking;
            Jaw = Speaking ? message.jaw : 0;
            VisemeA = Speaking ? message.visemeA : 0;
            VisemeE = Speaking ? message.visemeE : 0;
            VisemeI = Speaking ? message.visemeI : 0;
            VisemeO = Speaking ? message.visemeO : 0;
            VisemeU = Speaking ? message.visemeU : 0;
            return true;
        }

        public bool Enter(string command)
        {
            if (command != "1" || Entered || !Visible || Sequence < 0) return false;
            Entered = true;
            return !ReducedMotion;
        }

        private static bool Unit(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0 && value <= 1;

        private static bool KnownPhase(string value) => value == "idle" || value == "listening" ||
            value == "processing" || value == "speaking" || value == "review" || value == "error";
    }
}