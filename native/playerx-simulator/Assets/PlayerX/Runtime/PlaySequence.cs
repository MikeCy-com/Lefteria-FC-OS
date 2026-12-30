#if UNITY_EDITOR || PLAYERX_CHECKS
using System;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // One deterministic sample per rendered frame. No direct writes into
    // history, no time scale changes, no access to the user's live session.
    internal sealed class PlaySequence
    {
        internal const int Warmup = 18, Intervals = 60;
        internal Session Game { get; private set; } = new Session();
        internal int Stage { get; private set; }
        internal int Index { get; private set; } = -1;
        internal int Last { get; private set; } = Warmup + Intervals;
        internal bool Done => Stage == 5 && Index == Last;
        internal bool Timed => Stage == 0 && Index >= Warmup;
        internal bool Capture => Stage >= 2 || Index == Last;
        internal bool Eye => Stage == 1;
        internal Lighting Light => Stage == 0 || Stage == 2 ? Lighting.Day :
                                   Stage == 1 || Stage == 3 ? Lighting.Sunset : Lighting.Floodlights;
        internal string Name => Stage switch
        {
            0 => "sprint", 1 => "first-person", 2 => "pass", 3 => "cross", 4 => "shot", _ => "save"
        };
        internal Moment Action => Stage switch
        {
            2 => Moment.Pass, 3 => Moment.Cross, 4 or 5 => Moment.Shot, _ => Moment.Running
        };
        internal int Contact { get; private set; }
        internal Frame Display => Game.Blend < .5f ? Game.From : Game.To;

        private void Begin()
        {
            Stage++;
            Index = 0;
            Game = new Session();
            if (Eye) { Last = 20; return; }
            Kick kick = Stage == 2 ? Kick.Pass : Stage == 3 ? Kick.Cross : Kick.Shot;
            if (Stage == 4)
                for (int i = 0; i < 4; i++) Game.Advance(Pitch.Step,new Controls(default,preparing:true));
            Game.Advance(Pitch.Step, new Controls(default, action:kick, receiver:11, aim:Stage == 5 ? -1.75f : 2.25f));
            if (Game.Live.Event != Action) throw new InvalidOperationException("Unexpected release.");
            Contact = 3 * Game.Live.Tick;
            Last = Contact + 18;
            for (int i = 0; i < 50 && Game.Live.Flying; i++) Game.Advance(Pitch.Step,default);
            if (Game.Live.Flying || Game.Live.Tick * 3 < Last) throw new InvalidOperationException("Short replay.");
            Game.ToggleReplay();
            if (Stage != 5) return;
            if (Game.Live.Event != Moment.Saved) throw new InvalidOperationException("Expected a keeper catch.");
            Contact = 18;
            Last = Contact + 24;
            for (int i = 0; i < Game.Live.Tick - 6; i++)
                Game.Advance(Pitch.Step * 2,default);
        }

        internal void Step()
        {
            if (Done) throw new InvalidOperationException("Play check already complete.");
            if (Index == Last) Begin();
            else Index++;
            if (Stage < 2)
                Game.Advance(Pitch.Step/3, new Controls(new Point(1,-1),true));
            else if (Index > 0)
                Game.Advance(Pitch.Step*2/3,default); // half speed, 60 recorded instants per second
            if (Stage < 2 && Capture && Display.Event != Moment.Running)
                throw new InvalidOperationException("Expected active movement.");
            if (Stage >= 2 && Index == Contact && Display.Event != (Stage == 5 ? Moment.Saved : Action))
                throw new InvalidOperationException("Unexpected replay contact.");
        }
    }
}
#endif
