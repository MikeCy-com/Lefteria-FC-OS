using System;
using PlayerX.Simulation;

internal static class Program
{
    static int checks;
    static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        Console.WriteLine("OK  " + name);
        checks++;
    }

    static void Run(Session session, int steps, Controls controls = default)
    {
        for (int i = 0; i < steps; i++) session.Advance(Pitch.Step, controls);
    }

    static Frame KickAndWait(Session session, Kick kick, int receiver = 0, float aim = 0, float? yaw = null)
    {
        session.Advance(Pitch.Step, new Controls(default, action: kick, receiver: receiver, aim: aim, shotYaw: yaw));
        for (int i = 0; i < 80 && session.Live.Flying; i++) Run(session, 1);
        return session.Live;
    }

    static void CheckDirectedPasses()
    {
        var received = new Session();
        KickAndWait(received, Kick.Pass, 11);
        Check(received.Blend < .5f && Pitch.Number(received.From.Controlled) == 9 &&
              Pitch.Number(received.Live.Controlled) == 11, "display still shows #9 as #11 receives");
        int tick = received.Live.Tick;
        received.Advance(Pitch.Step, new Controls(default, action: Kick.Pass, receiver: 11));
        Check(received.Live.Tick == tick + 1 && !received.Live.Flying && Pitch.Number(received.Live.Controlled) == 11,
              "tap on the new carrier never redirects a pass");

        foreach (var action in new[] { Kick.Pass, Kick.Cross })
        {
            foreach (int number in new[] { 9, 4, 99 })
            {
                var moving = new Session();
                moving.Advance(Pitch.Step, new Controls(new Point(1, 0), action: action, receiver: number));
                Check(moving.Live.Event == Moment.Running && moving.Live.Velocity(0).Length > 0,
                      $"invalid {action} to #{number} preserves movement");
            }
            var automatic = new Session();
            automatic.Advance(Pitch.Step, new Controls(default, action: action));
            Check(automatic.Live.Flying, $"automatic {action} still selects a teammate");
        }

        var valid = new Controls(default, action: Kick.Pass, receiver: 10);
        var invalid = new Controls(default, action: Kick.Cross, receiver: 9);
        foreach (bool validFirst in new[] { true, false })
        {
            var taps = new Session();
            taps.Advance(.005f, validFirst ? valid : invalid);
            taps.Advance(.005f, validFirst ? invalid : valid);
            Run(taps, 1);
            Check(taps.Live.Event == Moment.Pass, "only valid taps can claim the next step");
            for (int i = 0; i < 80 && taps.Live.Flying; i++) Run(taps, 1);
            Check(Pitch.Number(taps.Live.Controlled) == 10, "queued pass retains its explicit recipient");
        }
        Check(KickAndWait(new Session(), Kick.Shot, receiver: 9).Event == Moment.Goal, "shots ignore receiver");
    }

    static void Main()
    {
        var s = new Session();
        Check(s.Live.Tick == 0 && Pitch.Number(s.Live.Controlled) == 9 && Pitch.Count == 7 &&
              s.Live.Position(0).X == 15.5f && s.Live.Position(0).Y == 10.5f, "4v3 starts with #9");
        s.ToggleReplay();
        Check(!s.Watching, "empty replay stays closed");
        var received = KickAndWait(s, Kick.Pass, 11);
        Check(received.Event == Moment.Received && Pitch.Number(received.Controlled) == 11, "#9 to #11");
        Check(KickAndWait(s, Kick.Shot).Event == Moment.Goal, "#11 finishes");
        int end = s.Live.Tick;
        Run(s, 100);
        Check(s.Live.Tick == end, "terminal frame stays still");
        Check(KickAndWait(new Session(), Kick.Shot, aim: -4).Event == Moment.Wide, "outside the posts");
        Check(KickAndWait(new Session(), Kick.Shot).Event == Moment.Goal, "straight shot");
        Check(KickAndWait(new Session(), Kick.Pass, 10).Controlled == 3, "back pass to #10");
        var cross = new Session();
        cross.Advance(.005f, new Controls(default, action: Kick.Cross, receiver: 7));
        Run(cross, 9);
        Check(cross.Live.Flying && cross.Live.Height > .65f, "short tap queues an airborne cross");
        for (int i = 0; i < 80 && cross.Live.Flying; i++) Run(cross, 1);
        Check(cross.Live.Controlled == 2, "cross reaches #7");

        var a = new Session();
        var b = new Session();
        var move = new Controls(new Point(1, -1), true);
        Run(a, 16, move);
        for (int i = 0; i < 80; i++) b.Advance(.01f, move);
        Check(a.Live.Tick == 16 && b.Live.Tick == a.Live.Tick &&
              a.Live.Ball.Equals(b.Live.Ball) && a.Live.Position(4).Equals(b.Live.Position(4)),
              "equivalent fixed steps at different render rates");
        Check(a.Live.Velocity(0).Length < 7.501f, "diagonal sprint capped");
        var tackle = new Session();
        Run(tackle, 100, new Controls(new Point(3.6f, -6.9f), true));
        Check(tackle.Live.Event == Moment.Intercepted, "carrying into the press loses possession");
        var replay = new Session();
        Run(replay, 500);
        Check(!replay.CanWatch && replay.Live.Tick == 0, "no idle footage before kick-off");
        Run(replay, 40, new Controls(new Point(-1, 1), true));
        Run(replay, 40, new Controls(new Point(-1, 0), true));
        Run(replay, 120, new Controls(new Point(1, 0), true));
        Check(replay.Live.Tick == 200 && !replay.Live.Finished, "live touchline run");
        Point before = replay.Live.Ball;
        replay.Advance(.01f, new Controls(default, action: Kick.Shot));
        replay.ToggleReplay();
        Check(replay.From.Tick == 40, "ring retains the latest eight seconds");
        Run(replay, 20, move);
        Check(replay.From.Tick == 50 && replay.Live.Tick == 200, "half-speed playback without live movement");
        Run(replay, 400, new Controls(default, action: Kick.Shot));
        Check(replay.Progress == 1 && replay.To.Tick == 200 && replay.Live.Event == Moment.Running && replay.Live.Ball.Equals(before),
              "replay commands ignored and cursor bounded");
        replay.ToggleReplay();
        Run(replay, 3, move);
        Check(replay.Live.Tick == 200 && replay.WaitingForNeutral, "stale stick blocked on return");
        Run(replay, 2);
        Check(replay.Live.Event == Moment.Running && replay.Live.Tick == 201, "no deferred shot on resume");
        replay.Advance(.005f, new Controls(default, action: Kick.Pass));
        replay.Interrupt();
        replay.Advance(1, default, true);
        Run(replay, 2);
        Check(replay.Live.Event == Moment.Running && replay.Live.Ball.Equals(before), "focus loss clears queued pass");
        replay.Reset();
        Run(replay, 4, move);
        Check(!replay.CanWatch && replay.Live.Tick == 0 && replay.Live.Controlled == 0, "reset clears tape and blocks held input");
        Run(replay, 1);
        Run(replay, 1, move);
        Check(replay.Live.Position(0).X > 15.5f, "fresh stick works");
        Point wing = new Point(23.7f, 5.8f);
        float facing = ControlView.GoalYaw(wing);
        Check(facing > 0 && Math.Abs(ControlView.ShotEnd(facing, wing).Y - Pitch.Width / 2) < .001f, "face goal from wing, not parallel to touchline");
        Point turn = ControlView.Direction((float)Math.PI / 2, 0, 1);
        Check(Math.Abs(turn.X) < .001f && turn.Y > .999f, "turn right then move forward");
        Check(ControlView.Direction(0, -1, 0).Y == -1, "strafe left in eye view");

        Frame backward = KickAndWait(new Session(), Kick.Shot, yaw: (float)Math.PI);
        Check(backward.Event == Moment.Wide && backward.Ball.X < .001f, "backward shot travels behind #9 and cannot score");
        Frame sideways = KickAndWait(new Session(), Kick.Shot, yaw: (float)Math.PI / 2);
        Check(sideways.Event == Moment.Wide && Math.Abs(sideways.Ball.Y - Pitch.Width) < .001f &&
              Math.Abs(sideways.Ball.X - 15.92f) < .001f, "sideways shot exits at near touchline");
        Check(KickAndWait(new Session(), Kick.Shot, yaw: 0).Event == Moment.Goal, "eye view straight ahead scores");
        var fromWing = new Session();
        KickAndWait(fromWing, Kick.Pass, 11);
        Check(KickAndWait(fromWing, Kick.Shot, yaw: ControlView.GoalYaw(fromWing.Live.Ball)).Event == Moment.Goal,
              "aim at centre and finish from the wing");

        var inFlight = new Session();
        inFlight.Advance(.05f, new Controls(default, action: Kick.Cross, receiver: 7));
        Run(inFlight, 5);
        var midAir = inFlight.Live;
        float altitude = midAir.Height;
        inFlight.ToggleReplay();
        Run(inFlight, 16, move);
        inFlight.ToggleReplay();
        Check(inFlight.Live == midAir && inFlight.Live.Height == altitude, "mid-cross playback preserves live flight");
        Run(inFlight, 14);
        Check(inFlight.Live.Controlled == 2, "same recipient after replay");
        Check(!inFlight.Live.Flying, "flight ends after replay");
        CheckDirectedPasses();
        Console.WriteLine(checks + " checks passed");
    }
}
