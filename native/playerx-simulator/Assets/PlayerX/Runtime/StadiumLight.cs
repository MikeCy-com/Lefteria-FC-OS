using System;
using System.Numerics;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    internal enum Lighting { Day, Sunset, Floodlights }

    internal enum VisualMode { Auto, Performance, Balanced, Ultra }

    // One decision at startup or on explicit user input. Neither the camera
    // nor the device budget selects a different body, hair or skeleton.
    internal readonly struct VisualBudget
    {
        public const int BodyTriangles = 80800, HairTriangles = 21120;
        public readonly VisualMode Mode;
        public readonly int MobileFrames;
        public bool Silhouette => Mode == VisualMode.Ultra;
        public bool Limbs => Mode != VisualMode.Performance;
        public static VisualMode Next(VisualMode current) => current == VisualMode.Ultra ?
            VisualMode.Auto : (VisualMode)((int)current+1);

        public VisualBudget(VisualMode requested, bool mobile, int systemMB, int videoMB)
        {
            // Mobile devices often share memory. Unknown RAM starts conservatively.
            Mode = requested != VisualMode.Auto ? requested :
                mobile ? (systemMB >= 5500 ? VisualMode.Balanced : VisualMode.Performance) :
                videoMB >= 4096 ? VisualMode.Ultra : VisualMode.Balanced;
            MobileFrames = !mobile ? 0 : Mode == VisualMode.Performance ? 30 : 60;
        }
    }

    // One sample per view, independent of render rate, wall time or replay seeks.
    // Key.xyz is the incident direction, Key.w enables the stadium banks.
    // Air carries cloud movement, sunset warmth, cloud cover and shadow density.
    internal readonly struct StadiumLight
    {
        public readonly Vector4 Key, Air;
        public Vector2 Cast => new Vector2(-Key.X/Key.Y,-Key.Z/Key.Y);

        public StadiumLight(Lighting mode,float seconds)
        {
            bool lamps = mode == Lighting.Floodlights;
            bool late = mode == Lighting.Sunset;
            float drift = MathF.Sin(.071f*seconds);
            Vector3 source = lamps ? new Vector3(-.69f,.84f,-.53f) :
                late ? new Vector3(-.77f+.08f*drift,.54f,-.28f-.09f*drift) :
                       new Vector3(-.44f+.09f*drift,.80f,-.40f-.07f*drift);
            Key = new Vector4(Vector3.Normalize(source),lamps ? 1 : 0);
            Air = new Vector4(seconds*.81f,late ? 1 : 0,lamps ? 0 : .19f,lamps ? .56f : late ? .88f : 1);
        }

        public static StadiumLight Sample(Lighting mode,Frame a,Frame b,float blend) =>
            new StadiumLight(mode,(a.Tick+(b.Tick-a.Tick)*blend)*Pitch.Step);
    }
}
