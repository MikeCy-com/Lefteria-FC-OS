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
        internal const int SceneCount = 18, ReplayCount = SceneCount - 2, ImageCount = 603;
        internal bool Done => Stage == SceneCount-1 && Index == Last;
        internal bool Timed => Stage == 0 && Index >= Warmup;
        internal bool Capture => Stage >= 2 || Index == Last;
        internal bool Eye => Stage == 1;
        internal bool IsKeeper => Stage == 5 || Stage == 10;
        internal bool IsReception => Stage >= 12 && Stage <= 14;
        internal bool IsTurnPass => Stage == 17;
        internal bool FollowReceiver => IsReception || IsTurnPass;
        internal bool IsPivot => Stage == 15 || Stage == 16;
        // Field coordinates. Look across the passing lane, clear of the
        // defender closing down the right wing during the follow-through.
        // The return crosses the defender on the far side. Look from
        // the near touchline so the block stays behind the moving ball.
        internal Point ReceiverOffset => IsTurnPass ? new Point(2,3.5f) :
                                         new Point(1.42f,Actor == 1 ? 3.65f : -3.65f);
        private int receiver;
        internal int Actor => FollowReceiver ? receiver : IsKeeper ? Pitch.Count : Stage == 9 ? Pitch.Attackers : 0;
        internal Lighting Light => Stage == 0 || Stage == 2 || (Stage >= 6 && Stage <= 9) || Stage >= 11 ? Lighting.Day :
                                   Stage == 1 || Stage == 3 ? Lighting.Sunset : Lighting.Floodlights;
        internal string Name => Stage switch
        {
            0 => "sprint", 1 => "first-person", 2 => "pass", 3 => "cross", 4 => "shot", 5 => "save",
            6 => "dribble", 7 => "cut-left", 8 => "cut-right", 9 => "tackle", 10 => "reflex", 11 => "walk",
            12 => "receive-left", 13 => "receive-right", 14 => "receive-loft",
            15 => "pivot-left", 16 => "pivot-right", 17 => "turn-pass",
            _ => throw new InvalidOperationException("Unknown play check stage.")
        };
        internal Moment Action => Stage switch
        {
            2 or 17 => Moment.Pass, 3 => Moment.Cross, 4 or 5 or 10 => Moment.Shot, 9 => Moment.Intercepted,
            12 or 13 or 14 => Moment.Received,
            _ => Moment.Running
        };
        internal MatchMotion.Move Expected(FootballTakes takes) => Stage switch
        {
            2 or 17 when takes.For(Action) == null => MatchMotion.Move.Pass,
            3 when takes.For(Action) == null => MatchMotion.Move.Cross,
            4 when takes.For(Action) == null => MatchMotion.Move.Shot,
            5 => MatchMotion.Move.Dive, 6 => MatchMotion.Move.Dribble, 7 => MatchMotion.Move.Left,
            8 => MatchMotion.Move.Right, 9 => MatchMotion.Move.Tackle, 10 => MatchMotion.Move.Block,
            11 => MatchMotion.Move.Walk,
            12 => MatchMotion.Move.ReceiveLeft, 13 => MatchMotion.Move.ReceiveRight, 14 => MatchMotion.Move.ReceiveLoft,
            15 => MatchMotion.Move.PivotLeft, 16 => MatchMotion.Move.PivotRight,
            _ => MatchMotion.Move.None
        };
        internal string Source(FootballTakes takes, MatchMotion.Layer applied)
        {
            if (Eye) return "First-person camera";
            if (IsReception || (IsTurnPass && (Index <= Contact-3 || Index == Last)))
                return applied.Credit ?? "Receiver locomotion";
            if (IsKeeper) return applied.Credit ?? "Procedural goalkeeper";
            if (Stage == 9) return applied.Credit ?? "Defender locomotion";
            if (((Stage >= 2 && Stage <= 4) || IsTurnPass) && applied.Weight > 0) return applied.Credit + " + " + takes.Source(Action);
            return applied.Credit ?? takes.Source(Action);
        }
        internal int Contact { get; private set; }
        internal Frame Display => Game.Blend < .5f ? Game.From : Game.To;

        private void Window(int centre, int before, int after)
        {
            Contact = 3 * before;
            Last = Contact + 3 * after;
            Game.ToggleReplay();
            for (int i = 0; i < centre - before; i++) Game.Advance(Pitch.Step * 2,default);
        }

        private void Begin()
        {
            Stage++;
            Index = 0;
            Game = new Session();
            if (Eye) { Last = 20; return; }
            if (IsTurnPass)
            {
                // Reproduce the long running touch and the return across
                // the body. Keep #7 in view as the ball leaves for #9.
                for (int i=0; i<18; ++i) Game.Advance(Pitch.Step,new Controls(new Point(1,-1),true));
                Game.Advance(Pitch.Step,new Controls(default,action:Kick.Pass,receiver:7));
                for (int i=0; i<50 && Game.Live.Flying; ++i) Game.Advance(Pitch.Step,default);
                receiver = Game.Live.Controlled;
                if (Game.Live.Event != Moment.Received || Pitch.Number(receiver) != 7)
                    throw new InvalidOperationException("Expected #7 to receive.");
                for (int i=0; i<9; ++i) Game.Advance(Pitch.Step,new Controls(new Point(1,0),true));
                Game.Advance(Pitch.Step,new Controls(default,action:Kick.Pass,receiver:9));
                int launch = Game.Live.Tick;
                if (!Game.Live.TurningRelease || Game.Live.Event != Moment.Pass)
                    throw new InvalidOperationException("Expected a return pass during the turn.");
                for (int i=0; i<2; ++i) Game.Advance(Pitch.Step,default);
                if (Game.Live.Tick != launch+2 || Game.Live.Event != Moment.Intercepted)
                    throw new InvalidOperationException("Expected a defender to block the return pass.");
                Window(launch,8,2);
                return;
            }
            if (IsPivot)
            {
                for (int i=0; i<12; ++i) Game.Advance(Pitch.Step,new Controls(new Point(1,0),true));
                int entry = Game.Live.Tick;
                var reverse = new Controls(new Point(-1,Stage == 15 ? -.55f : .55f),true);
                Game.Advance(Pitch.Step,reverse);
                int plant = Game.Live.Pivot.PlantTick;
                if (plant != 8) throw new InvalidOperationException("Expected a sprint into the turn.");
                for (int i=1; i<plant+BrakingTurn.Recovery; ++i) Game.Advance(Pitch.Step,reverse);
                Window(entry+plant,plant,BrakingTurn.Recovery);
                return;
            }
            if (IsReception)
            {
                int number = Stage == 12 ? 11 : 7;
                Game.Advance(Pitch.Step,new Controls(default,action:Stage == 14 ? Kick.Cross : Kick.Pass,receiver:number));
                for (int i=0; i<50 && Game.Live.Flying; i++) Game.Advance(Pitch.Step,default);
                receiver = Game.Live.Controlled;
                if (Game.Live.Event != Moment.Received || Pitch.Number(receiver) != number)
                    throw new InvalidOperationException("Expected a completed pass.");
                int arrived = Game.Live.Tick;
                for (int i=0; i<6; i++) Game.Advance(Pitch.Step,default);
                Window(arrived,6,6);
                return;
            }
            if (Stage == 11)
            {
                for (int k = 0; k < 24; k++) Game.Advance(Pitch.Step,new Controls(new Point(.36f,0)));
                Window(13,9,9);
                return;
            }
            if (Stage >= 6 && Stage <= 9)
            {
                int side = Stage == 8 ? 1 : -1;
                bool cut = Stage == 7 || Stage == 8;
                for (int k = 0; k < 24 && !Game.Live.Finished; k++)
                    Game.Advance(Pitch.Step,new Controls(new Point(k < 12 ? 1 : 0,side),true,cut:cut && k == 12));
                if (Stage == 9)
                {
                    if (Game.Live.Tackler != Actor) throw new InvalidOperationException("Missing standing tackle.");
                    Window(Game.Live.Tick,4,6);
                }
                else Window(cut ? 17 : 9,5,5);
                return;
            }
            Kick kick = Stage == 2 ? Kick.Pass : Stage == 3 ? Kick.Cross : Kick.Shot;
            if (Stage == 4)
                for (int i = 0; i < 4; i++) Game.Advance(Pitch.Step,new Controls(default,preparing:true));
            Game.Advance(Pitch.Step, new Controls(default, action:kick, receiver:11,
                         aim:Stage == 5 ? -1.75f : Stage == 10 ? 0 : 2.25f));
            if (Game.Live.Event != Action) throw new InvalidOperationException("Unexpected release.");
            Contact = 3 * Game.Live.Tick;
            Last = Contact + 18;
            for (int i = 0; i < 50 && Game.Live.Flying; i++) Game.Advance(Pitch.Step,default);
            if (Game.Live.Flying || Game.Live.Tick * 3 < Last) throw new InvalidOperationException("Short replay.");
            if (!IsKeeper) { Game.ToggleReplay(); return; }
            if (Game.Live.Event != Moment.Saved) throw new InvalidOperationException("Expected a keeper catch.");
            Window(Game.Live.Tick,9,5);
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
            if (Stage >= 2 && Index == Contact && Display.Event != (IsKeeper ? Moment.Saved : Action))
                throw new InvalidOperationException("Unexpected replay marker.");
        }
    }
}
#endif
