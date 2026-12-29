using System;
using PlayerX.Practice;
using PlayerX.Simulation;

internal static partial class Program
{
    static void CheckRebounds()
    {
        // A diagonal up/right stick or W+D, followed by a low shot on release.
        float diagonal = -2.25f / MathF.Sqrt(2);
        var s = new Session();
        Frame contact = KickAndWait(s, Kick.Shot, aim: diagonal);
        Check(contact.Loose && !contact.Flying && !contact.CanKick && !contact.Finished && contact.Controlled == -1,
              "parry keeps play live with no owner");
        Check(contact.LooseVelocity.X < 0 && contact.LooseVelocity.Y < 0 &&
              MathF.Abs(contact.Ball.X - Keeper.ContactPlane) < .001f, "deflection starts at glove contact");
        Run(s, 1);
        Check(s.Live.Ball.X < contact.Ball.X && s.Live.Height > contact.Height &&
              MathF.Abs(s.Live.Keeper.Dive) < MathF.Abs(contact.Keeper.Dive) && s.Live.Keeper.Dive < -.5f,
              "keeper recovers gradually as the ball rebounds");
        var atPause = s.Live;
        s.ToggleReplay();
        Run(s, 90, new Controls(default, action: Kick.Cross));
        Check(s.From.Loose && s.To.Controlled == -1 && s.Live == atPause &&
              s.To.LooseVelocity.Equals(atPause.LooseVelocity), "parry playback holds loose velocity and no owner");
        s.ToggleReplay();
        Run(s, 1);
        for (int tick = 0; tick < 40 && s.Live.Loose; tick++)
        {
            s.Advance(.005f, new Controls(default, action: Kick.Pass, receiver: 7));
            s.Advance(.045f, new Controls(default, action: Kick.Shot, lift: 1));
        }
        Check(s.Live.Event == Moment.Recovered && s.Live.CanKick && Pitch.Number(s.Live.Controlled) == 11 &&
              s.Live.Height <= .551f, "number 11 collects the dropping rebound");
        var recovered = s.Live;
        var direct = new Session();
        KickAndWait(direct, Kick.Shot, aim: diagonal);
        Run(direct, recovered.Tick - contact.Tick);
        Check(direct.Live.Event == Moment.Recovered && direct.Live.Ball.Equals(recovered.Ball) &&
              direct.Live.Keeper.Equals(recovered.Keeper) && direct.Live.Orientation == recovered.Orientation,
              "live recovery matches uninterrupted play after replay");
        foreach (int delay in new[] { 0, 1 })
        foreach (int side in new[] { -1, 1 })
        {
            var rebound = new Session();
            var deflected = KickAndWait(rebound,Kick.Shot,aim:diagonal);
            Run(rebound,recovered.Tick - deflected.Tick + delay);
            var before = KeeperPose.Sample(rebound.From,rebound.To,1);
            Run(rebound,1,new Controls(default,action:Kick.Shot,aim:side*2.25f));
            var after = KeeperPose.Sample(rebound.From,rebound.To,0);
            Check(rebound.Live.Flying && before.Bank < -15 && !after.Held && before.Equals(after),
                  $"number 11 shooting to {side} after {delay} ticks preserves the entire keeper pose");
            Keeper release = rebound.Live.Keeper;
            bool waited = true;
            for (int step = 0; step < Keeper.ReactionTicks; step++)
            {
                Run(rebound,1);
                waited &= release.Equals(rebound.Live.Keeper);
            }
            Check(Math.Abs(KeeperAt(rebound).Bank) < 3 && !KeeperAt(rebound).Held,
                  "first landing decays as the second shot travels");
            Run(rebound,1);
            Keeper reacted = rebound.Live.Keeper;
            Check(waited && side*(reacted.Y-release.Y) > 0 && side*reacted.Dive >= 0 &&
                  (side < 0 || reacted.Dive > 0) && Math.Abs(reacted.Dive-release.Dive) <= .15501f,
                  $"observed second flight guides the keeper after four ticks ({side}, delay {delay})");
            int response = rebound.Live.Tick;
            Run(rebound,5);
            Check(rebound.Live.Event == Moment.Goal, "second finish still reaches the corner");
            rebound.ToggleReplay();
            Run(rebound,2*response);
            Check(reacted.Equals(rebound.From.Keeper), "recorded direction change matches live recovery");
        }
        var diving = new Keeper(Pitch.Width/2,-.8f,.94f);
        Keeper Observe(float offset)
        {
            var last = new Frame { Ball = new Point(20,diving.Y+offset), Height = .94f };
            var next = new Frame { Ball = new Point(21,diving.Y+offset), Height = .94f, Tick = Keeper.ReactionTicks+1 };
            return diving.React(last,next);
        }
        Check(Math.Abs(Observe(1).Dive + .645f) < .0001f && Math.Abs(Observe(.5f).Dive + .955f) < .0001f,
              "deep dive brakes at the normal rate and keeps its sign inside shuffle range");
        Run(s, 1);
        Check(s.Live.Event == Moment.Recovered && s.Live.Backswing == 0, "discard pass and shot taps made while loose");
        var second = KickAndWait(s, Kick.Shot, aim: 2.25f);
        Check(second.Event == Moment.Goal, "fresh opposite corner strike converts the second chance");
        s.ToggleReplay();
        Run(s, contact.Tick * 2);
        Check(s.From.Loose && s.From.Ball.Equals(contact.Ball) && s.Live.Event == Moment.Goal,
              "the same replay includes the original parry and second finish");

        var defence = new Session();
        KickAndWait(defence, Kick.Pass, 11);
        Frame deflection = KickAndWait(defence, Kick.Shot);
        Check(deflection.Loose, "angled strike to centre parried across goal");
        Run(defence, 40);
        Check(defence.Live.Event == Moment.Intercepted && defence.Live.Controlled < 0 && defence.Live.Finished,
              "defender reaches the rebound before the attacker");
        var reset = new Session();
        KickAndWait(reset, Kick.Shot, aim: diagonal);
        reset.Reset();
        Check(reset.Live.Controlled == 0 && reset.Live.CanKick && reset.Live.LooseVelocity.Length == 0 &&
              reset.Live.LooseRise == 0 && !reset.CanWatch, "restart forgets the loose ball");

        float hit = Rebound.Contact(new Point(-1, 0), new Point(2, 0), .1f, .1f, .55f);
        Check(MathF.Abs(hit - .24f) < .0001f, "swept touch uses first entry, not closest approach");
        float descending = Rebound.Contact(new Point(-1, 0), new Point(2, 0), .95f, .15f, .55f);
        Check(MathF.Abs(descending - .5f) < .0001f, "a descending rebound can enter reach mid-step");
        Check(float.IsPositiveInfinity(Rebound.Contact(new Point(-1, 0), new Point(2, 0), .95f, .52f, .55f)),
              "an overhead rebound is already past the boot when it drops");

        var old = new Frame { Ball = new Point(12, .12f), Height = Pitch.Radius, LooseVelocity = new Point(0, -6) };
        var next = new Frame { Controlled = -1 };
        Rebound.Advance(old, next);
        Check(next.Event == Moment.Wide && MathF.Abs(next.Ball.Y) < .001f, "touchline stops a deflection");
        old.Ball = new Point(12, 8);
        old.LooseVelocity = new Point(0, -14);
        old.Positions[0] = next.Positions[0] = new Point(12, 7.3f);
        old.Positions[5] = next.Positions[5] = new Point(12, 7.4f);
        Rebound.Advance(old, next);
        Check(next.Event == Moment.Intercepted, "earlier defender touch beats lower attacker slot");
        old.Positions[0] = next.Positions[0] = old.Positions[5];
        Rebound.Advance(old, next);
        Check(next.Event == Moment.Recovered && next.Controlled == 0, "exact tie resolves by stable slot");

        Point eye = new Point(20, 7), target = new Point(24, 7);
        Check(ControlView.Clearance(eye, target, .11f, new Point(22, 7)) > 3.8f &&
              ControlView.Clearance(eye, target, .11f, eye) > 2f, "close camera rises over the defender");
        Check(ControlView.Clearance(eye, target, .11f, new Point(22, 9)) == 0 &&
              ControlView.Clearance(eye, target, .11f, target) == 0, "camera holds for off-axis players and the attacking boot");

        var winding = new Session();
        var pose = new PlayerPose();
        Run(winding, 4, new Controls(default, preparing: true));
        pose.Outfield(winding.From, winding.To, 1, 0);
        float thigh = pose.Local[11].X * MathF.PI / 180;
        float shin = thigh + pose.Local[12].X * MathF.PI / 180;
        float ankleY = .93f - pose.Drop - .43f * MathF.Cos(thigh) - .42f * MathF.Cos(shin);
        float ankleZ = -.43f * MathF.Sin(thigh) - .42f * MathF.Sin(shin);
        Check(winding.Live.Backswing == 1 && ankleY > .38f && ankleZ < -.35f && !winding.Live.Flying,
              "held shot lifts the boot behind the hip before release");
        var leg = pose.Local[12];
        winding.ToggleReplay();
        Run(winding, 12);
        pose.Outfield(winding.From, winding.To, winding.Blend, 0);
        Check(pose.Local[12].Equals(leg), "recorded backswing survives replay");
        winding.ToggleReplay();
        Run(winding, 2);
        Check(winding.Live.Backswing == 0 && !winding.Live.Flying, "cancelled hold returns to stance without firing");

        foreach (int hz in new[] { 30, 60, 90, 120, 240 })
        {
            var play = new Session();
            var button = new ShotButton();
            button.Press(23);
            for (int i = 0; i < hz / 5; i++)
            {
                play.Advance(1f / hz, new Controls(default, preparing: button.Held));
                button.Advance(1f / hz);
            }
            Check(play.Live.Backswing == 1 && button.Release(23, false) && button.Lift == 0,
                  $"200 ms hold gives a full backswing with zero lift at {hz} Hz");
            Point axis = new Point(1, -1).Unit;
            play.Advance(1f / hz, new Controls(axis, true, Kick.Shot, aim: axis.Y * 2.25f, lift: button.Lift));
            for (int i = 0; i < 2 * hz && play.Live.Event != Moment.Recovered; i++) play.Advance(1f / hz, default);
            Check(play.Live.Event == Moment.Recovered && play.Live.Controlled == 1 && play.Live.Tick == 29 &&
                  play.Live.Ball.Equals(recovered.Ball) && play.Live.Keeper.Equals(recovered.Keeper),
                  $"same rebound to number 11 at {hz} Hz");
            button.Press(24);
            for (int i = 0; i < 2 * hz / 5; i++) button.Advance(1f / hz);
            Check(button.Release(24, false) && button.Lift == .3125f, $"400 ms hold gives the same elevated shot at {hz} Hz");
        }

        var jog = CapturedMotion.Stride(0, 1);
        var wrapped = CapturedMotion.Stride(MathF.PI * 2, 1);
        Check(jog.Equals(wrapped) && jog.Left.Forward > 0 && jog.Right.Forward < 0 &&
              jog.Right.Lift > 200 && CapturedMotion.Stride(0, 0).Right.Lift < 100,
              "captured jog loops at left plant and differs from walk");
        Check(CapturedMotion.Strike(-.15f).Right.Forward < 0 && CapturedMotion.Strike(0).Right.Forward > 260 &&
              CapturedMotion.Strike(.10f).Right.Forward > 480, "recorded kick moves through contact into follow-through");

        CheckShotRange();
    }

    private static void CheckShotRange()
    {
        int parries = 0, recovered = 0, blocked = 0;
        var game = new Session();
        for (int steps = 0; steps <= 2; steps++)
        for (int lift = 0; lift <= 6; lift++)
        for (int aim = -45; aim <= 45; aim++)
        {
            game.Reset();
            Run(game, 1);
            Run(game, steps, new Controls(new Point(1, Math.Sign(aim)).Unit));
            var hit = KickAndWait(game, Kick.Shot, aim: aim * .05f, lift: lift * .1f);
            if (!hit.Loose) continue;
            parries++;
            for (int i = 0; i < 100 && game.Live.Loose; i++)
            {
                if (game.Live.CanKick || game.Live.Controlled >= 0 || !float.IsFinite(game.Live.Height))
                    throw new Exception($"Invalid parry at {steps}, {lift}, {aim}");
                Run(game, 1);
            }
            if (game.Live.Event == Moment.Recovered && game.Live.CanKick) recovered++;
            else if (game.Live.Event == Moment.Intercepted) blocked++;
            else if (game.Live.Event != Moment.Wide)
                throw new Exception($"Stalled rebound at {steps}, {lift}, {aim}");
        }
        Check(recovered > 0 && blocked > 0, $"1,911 shots, {parries} parries, {recovered} recoveries, {blocked} blocks, no stalled rebounds");
    }
}
