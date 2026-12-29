using System;
using System.Numerics;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    internal enum Lighting { Day, Sunset, Floodlights }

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
