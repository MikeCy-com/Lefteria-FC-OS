using System;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // All pose inputs are recorded samples. The same instant produces the
    // same foot plant and keeper reach in live play and half-speed replay.
    public sealed partial class PlayerPose
    {
        public readonly struct Rotation
        {
            public readonly float X, Y, Z;
            public Rotation(float x, float y = 0, float z = 0) { X = x; Y = y; Z = z; }
        }

        public readonly Rotation[] Local = new Rotation[15];
        internal FootballTakes Takes { get; set; }
        internal MatchMotion.Layer MatchLayer { get; private set; }
        public float Yaw { get; private set; }
        public float Drop { get; private set; }
        public float Blink { get; private set; }
        private const float Rad = MathF.PI / 180;
        private static float Mix(float a, float b, float t) => a + (b - a) * t;
        private static float Sat(float value) => Math.Clamp(value, 0, 1);
        private static float Ease(float t) => t * t * (3 - 2 * t);
        private static float Adapt(float current, float target, float weight, float limit) =>
            current + weight * Math.Clamp(target-current, -limit, limit);

        private static float EaseExtension(float length) =>
            length <= .775f ? length : .775f + .07f*MathF.Tanh((length-.775f)/.07f);

        // Two-segment solve. Positive pitch bends the shin behind the thigh.
        // Set the ankle target relative to the moving hip, keeping the sole
        // down throughout support and lifting the heel on the return stroke.
        private void Leg(int thigh, float forward, float lift, float roll, float toe, bool ground = false,
                         float recovery = 0)
        {
            const float upper = .43f, lower = .42f;
            float down = MathF.Max(.16f, .85f - Drop - lift);
            if (ground)
            {
                // Account for lateral reach before solving in the leg plane.
                // Shorten the stride if the requested ankle is out of reach.
                down /= MathF.Cos(roll * Rad);
                float span = MathF.Sqrt(MathF.Max(0, .85f * .85f - down * down));
                forward = Math.Clamp(forward, -span, span);
            }
            float length = MathF.Min(upper + lower, MathF.Sqrt(forward * forward + down * down));
            if (recovery > 0) length = Mix(length,EaseExtension(length),recovery);
            float alpha = MathF.Acos(Math.Clamp((upper * upper + length * length - lower * lower) /
                                              (2 * upper * length), -1, 1));
            float knee = MathF.Acos(Math.Clamp((length * length - upper * upper - lower * lower) /
                                             (2 * upper * lower), -1, 1)) / Rad;
            float hip = -(MathF.Atan2(forward, down) + alpha) / Rad;
            Local[thigh] = new Rotation(hip, 0, roll);
            Local[thigh + 1] = new Rotation(knee);
            if (!ground)
            {
                Local[thigh + 2] = new Rotation(toe - hip - knee, 0, -roll * .65f);
                return;
            }
            // Cancel thigh roll in the bent shin's local frame. Negating the
            // roll alone leaves one edge of the sole above the turf.
            float s = MathF.Sin((hip + knee) * Rad), c = MathF.Cos((hip + knee) * Rad);
            float tilt = MathF.Sin(roll * Rad), upright = MathF.Cos(roll * Rad);
            Local[thigh + 2] = new Rotation(toe - MathF.Atan2(s * upright, c) / Rad,
                -MathF.Asin(s * tilt) / Rad, MathF.Atan2(-c * tilt, upright) / Rad);
        }

        private static float EyeClosure(float tick, int slot)
        {
            float period = 62 + slot * 3;
            float time = (tick + slot * 9) % period;
            return Ease(Sat(1 - MathF.Abs(time - 26) / 1.65f));
        }

        // The simulation can already be rotating toward the receiver while
        // the prior touch is still at the striker's feet. At launch only,
        // align to that touch so opposite pass directions use the same plant.
        private static Point DeliveryFacing(Frame frame, int slot)
        {
            if (frame.Controlled == slot && frame.FirstTimeRelease) return frame.ReleaseFacing;
            if (frame.ExitSlot == slot && frame.ExitFacing.Length > .5f) return frame.ExitFacing;
            Point follow = frame.FollowHeading(slot);
            if (follow.Length > .5f) return follow;
            if (frame.Controlled == slot && frame.Tick == frame.EventTick &&
                (frame.Event == Moment.Pass || frame.Event == Moment.Cross))
            {
                var touch = frame.Ball - frame.Position(slot);
                if (touch.Length > .12f) return touch.Unit;
            }
            Reception take = frame.Reception;
            return take.Slot == slot && take.Plant > 0 ? take.Facing : frame.Heading(slot);
        }

        // Pin one stud in pitch space, not the entire boot. Let the ankle
        // rotate around it as the pelvis turns. Reconstruct the anchor from
        // the adjacent recorded samples so seeking needs no previous pose.
        private static float PinnedStud(Frame a, Frame b, float t, int slot, int side, float scale,
                                        Point right, Point forward, out Point ankle)
        {
            ankle = default;
            bool Centre(Frame frame) => frame.Pivot.Side == -side && frame.Pivot.Slot == slot &&
                                        frame.Pivot.Tick == frame.Pivot.PlantTick;
            Frame plant = Centre(a) ? a : Centre(b) ? b : null;
            if (plant == null) return 0;
            float distance = a == b ? 0 : plant == a ? t : 1-t;
            if (distance >= 1) return 0;
            Point axis = plant.Heading(slot);
            const float stud = .046f;
            Point pin = axis * (MatchMotion.PlantReach(-side)+stud) + new Point(-axis.Y,axis.X) * (side*.17f);
            Point root = a.Position(slot)*(1-t) + b.Position(slot)*t;
            pin += (plant.Position(slot)-root)*(1/scale);
            ankle = new Point(Point.Dot(right,pin)-side*.101f,Point.Dot(forward,pin)-stud);
            return Ease(Sat(2*(1-distance)));
        }

        public void Outfield(Frame a, Frame b, float t, int slot)
        {
            Bank = 0;
            Point start = DeliveryFacing(a,slot), finish = DeliveryFacing(b,slot);
            Point facing = start*(1-t) + finish*t;
            // A near reversal on the way out of a reception would pass
            // through a near-zero heading halfway through a linear blend.
            bool turning = a.Controlled == slot && a.Event == Moment.Received;
            if ((turning || a.FirstTimeRelease && a.Controlled == slot || b.FirstTimeRelease && b.Controlled == slot) && t>0 && t<1)
            {
                Point perpendicular = new Point(-start.Y,start.X);
                float angle = t*MathF.Atan2(Point.Dot(perpendicular,finish),Point.Dot(start,finish));
                facing = start*MathF.Cos(angle)+perpendicular*MathF.Sin(angle);
            }
            Yaw = 90 + MathF.Atan2(facing.Y, facing.X) / Rad;
            float speed = Mix(a.Velocity(slot).Length, b.Velocity(slot).Length, t);
            float phase = Mix(a.Phase(slot), b.Phase(slot), t);
            float tick = Mix(a.Tick, b.Tick, t);
            Blink = EyeClosure(tick, slot);
            float jog = Ease(Sat((speed - 1.15f) / 2.1f));
            float sprint = Sat((speed - 3.25f) / 4.25f);
            float run = Ease(Sat((speed - 3.4f) / 3.3f));
            float motion = Ease(Sat(speed / 1.2f));
            Duel from = a.DuelAt(slot), to = b.DuelAt(slot);
            float bend = Mix(from.Lean, to.Lean, t);
            float cut = Mix(from.Shift, to.Shift, t);
            float load = MathF.Abs(cut);
            float stepOut = Mix(from.Reach, to.Reach, t);
            int foot = to.Foot != 0 ? to.Foot : from.Foot;
            Point impulse = from.Bump * (1 - t) + to.Bump * t;
            float brace = impulse.Length;
            float sideways = Point.Dot(impulse, new Point(-facing.Y, facing.X));
            float back = Point.Dot(impulse, facing);
            float plant = MathF.Max(load, stepOut);
            // A short pass can be received before follow-through ends.
            // Fade out the old owner independently of the receiving player.
            bool handoff = a.Controlled == slot && a.Flying && !b.Flying;
            Frame delivery = handoff ? a : b;
            float age = tick - delivery.EventTick;
            bool releasing = delivery.Controlled == slot && delivery.Flying && age <= 6;
            // A one-touch release can replace the reception event on the
            // very next tick. Start the new swing from the last receiving pose.
            bool receiving = b.Controlled == slot && (b.Event == Moment.Received || b.Event == Moment.Recovered);
            bool leaving = !receiving && a.Controlled == slot && (a.Event == Moment.Received || a.Event == Moment.Recovered);
            float receiveAge = tick - (leaving ? a : b).EventTick;
            float receive = receiving || leaving ? Ease(Sat(1-receiveAge/5f)) *
                            (leaving ? 1-Ease(t) : Ease(Sat(1+receiveAge))) : 0;
            float preparation = Mix(a.Controlled == slot ? a.Backswing : 0, b.Controlled == slot ? b.Backswing : 0, t);
            float strike = preparation;
            float time = -.2f * preparation;
            if (releasing)
            {
                // Short taps strike immediately. Held shots have already
                // recorded part or all of the backswing before release.
                strike = age < 0 ? Mix(a.Backswing, 1, Ease(t)) : 1 - Ease(Sat((age - 2) / 4));
                // The early backswing samples cover little distance. Advance
                // those faster so the last 12 ms don't contain half the kick.
                float swing = t * (1.93f - t * (1.50f - .57f * t));
                // A full wind-up can start too fast at the ankle. Redistribute
                // travel inside the release tick, keeping both endpoints and
                // the velocity at contact. Preserve private take timing.
                if (delivery.Event == Moment.Shot && a.Backswing == 1 && Takes?.For(Moment.Shot) == null)
                    swing -= .6f*t*(1-t)*(1-t);
                time = age < 0 ? (swing - 1) * MathF.Max(.05f, .20f * a.Backswing) : age * Pitch.Step;
                if (handoff) strike *= 1-Ease(t);
            }
            var gait = CapturedMotion.Stride(phase, jog, run);
            // Compress the measured transfer into the active cut. Blend out
            // on a lost ball as well as on the normal recovery, even on seek.
            bool cancelled = to.CutTick == 0;
            float progress = Mix(from.CutTick, cancelled ? from.CutTick : to.CutTick, t) * .10f;
            float transfer = Ease(Sat(progress*4)) * Ease(Sat((1-progress)*4)) *
                             (cancelled ? 1-Ease(t) : 1) * (1-strike);
            int direction = cancelled ? from.Side : to.Side;
            // The right take lands later (about 7/8 vs 5/8). Align the
            // loaded ankle with the same exit beat on both sides.
            float takeTime = direction > 0 ? progress*(2-progress) : progress;
            var redirect = transfer > 0 ? CapturedMotion.Sidestep(direction,takeTime) : default;
            bool passing = releasing && delivery.Event != Moment.Shot;
            bool immediate = releasing && delivery.FirstTimeRelease;
            bool turnKick = releasing && delivery.TurningRelease;
            // A plain pass starts from the calibrated transition. Only an
            // actual cancelled wind-up carries an imported shot into a pass.
            var shot = CapturedMotion.Strike(time, Moment.Shot, passing && a.Backswing == 0 ? null : Takes);
            // A defender may stop the pass in its very first interval.
            // Keep clearance on the final, stationary interception frame.
            bool blocked = b.Controlled == slot && b.Event == Moment.Intercepted && b.Tackler < 0;
            float clearance = passing || immediate ? Ease(Sat(5*(age+1))) * Ease(Sat(6-age)) : 0;
            if (handoff || blocked) clearance = Mix(clearance,blocked ? 1 : 0,a == b ? 1 : Ease(t));
            if (passing)
            {
                // A cancelled shot starts from the exact charged pose, even
                // if the replacement input is a pass on the next 50 ms tick.
                var target = CapturedMotion.Strike(time, delivery.Event, Takes);
                shot = age < 0 ? CapturedMotion.Pose.Between(shot,target,Ease(t)) : target;
            }
            float cadence = Pitch.StrideHz(speed);
            float stature = Build.For(slot).Scale;
            float stride = speed / (cadence * stature);
            float scale = stride / Mix(Mix(1.31f, 2.25f, jog), 2.882f, run);
            Point right = new Point(-facing.Y, facing.X).Unit;
            Point travel = (a.Velocity(slot) * (1 - t) + b.Velocity(slot) * t).Unit;
            // While unwinding, the runner may still be facing across or
            // away from the sprint. Shorten this first stride so the boot
            // does not sweep a full running arc through the other leg.
            float Unwind(Frame frame) => frame.ExitSlot == slot && frame.ExitFacing.Length > .5f
                ? Ease(Sat((1-Point.Dot(frame.ExitFacing,frame.Heading(slot)))*1.5f)) : 0;
            float unwind = Mix(Unwind(a),Unwind(b),Ease(t));
            scale *= 1-.64f*unwind;
            stride *= 1-.52f*unwind;
            Point ball = (a.Ball - a.Position(slot)) * (1 - t) + (b.Ball - b.Position(slot)) * t;
            var contact = new BootContact(ball, facing.Unit, Mix(a.Height,b.Height,t), stature);
            // On a delayed kick a running touch can still be well ahead.
            // Sink into the plant and meet it closer to the front of the boot.
            float turnHit = turnKick ? Ease(Sat(1-MathF.Abs(age))) : 0;
            float stretch = turnHit*Ease(Sat((ball.Length/stature-.48f)/.11f));
            Point launch = turnKick ? delivery.TurnTouch * (1/stature) : default;
            float carrying = Mix(a.Controlled == slot && a.CanKick ? 1 : 0,
                                 b.Controlled == slot && b.CanKick ? 1 : 0, t);
            float firstTurn = Mix(a.Controlled == slot && a.Event == Moment.Received ? 1 : 0,
                                  b.Controlled == slot && b.Event == Moment.Received ? 1 : 0,t);
            MatchLayer = MatchMotion.Outfield(a,b,slot,t,phase,speed,progress,transfer,strike);
            var pivotCue = MatchMotion.Braking(a,b,slot,t,out float brakeLoad);
            if (pivotCue.Weight > 0)
            {
                var gaitCue = new MatchMotion.Layer(MatchLayer.Action,MatchLayer.Target,MatchLayer.Weight*(1-pivotCue.Weight));
                MatchLayer = MatchMotion.Layer.BlendWeighted(gaitCue,pivotCue);
            }
            Reception before = a.Reception, after = b.Reception;
            bool had = before.Slot == slot && before.Foot != 0;
            bool has = after.Slot == slot && after.Foot != 0;
            Reception take = has ? after : before;
            float available = (1-transfer) * (1-strike);
            float settle = Mix(had ? before.Plant : 0,has ? after.Plant : 0,t) * available;
            float seconds = had && has ? Mix(before.Seconds,after.Seconds,t) :
                            has ? after.Seconds - (1-t)*Pitch.Step : before.Seconds + t*Pitch.Step;
            Point meet = default;
            float stepAround = 0, widePlant = 0;
            if (settle > 0)
            {
                float measuredWeight = Mix(had ? before.Weight : 0,has ? after.Weight : 0,t) * available;
                if (measuredWeight > 0)
                    MatchLayer = MatchMotion.Layer.BlendWeighted(MatchLayer,MatchMotion.FirstTouch(take,seconds,measuredWeight));
                // Shape the stance around the projected first touch, not
                // around the moving ball several metres before arrival.
                Point target = take.Target - (a.Position(slot)*(1-t) + b.Position(slot)*t);
                // Open the plant before a ball that arrives under the hips
                // and leave space for the first touch to roll past the heel.
                stepAround = Ease(Sat((take.Rear-.33f)/.12f));
                widePlant = stepAround*Ease(Sat((.33f-target.Length)/.18f));
                // Once the touch is real, unwind with the controlled ball.
                // Chasing a world-space marker would cross the legs on exit.
                if (seconds > 0) target += (ball-target)*Ease(Sat(seconds/.055f));
                meet = new Point(Point.Dot(right,target)/stature,Point.Dot(facing.Unit,target)/stature);
            }
            var measured = MatchLayer.Target;
            float influence = MatchLayer.Weight * (1 - .6f*brace);
            float pressure = Mix(MatchMotion.Pressure(a,slot),MatchMotion.Pressure(b,slot),t) * (1-strike);
            var release = releasing ? MatchMotion.Release(delivery.Event,time,
                strike*(age < 0 ? Ease(t) : 1),Takes) : default;
            if (release.Weight > MatchLayer.Weight) MatchLayer = release;
            float attention = Point.Dot(right, ball.Unit) * Sat(.58f + .78f * Point.Dot(facing, ball.Unit));
            // A cut starts immediately. A sprint transfers the weight
            // after the initial plant. Let a tackle finish clearing the toe.
            float cutting = Ease(Sat(transfer*3));
            float runningOut = Ease(Sat((speed-.6f)/1.2f))*Ease(Sat((receiveAge-3)*.8f));
            float protect = immediate && age > 0 ? Ease(Sat(age*5))*clearance :
                            !releasing ? firstTurn*MathF.Max(cutting,runningOut)*(1-settle) : 0;
            bool dispossessed = slot < Pitch.Attackers && b.Event == Moment.Intercepted && b.Tackler >= 0;
            float breath = MathF.Sin(.119f * tick + 1.67f * slot) * (1 - motion);
            float drop = Mix(.029f, Math.Clamp(Mix(.001f,.00059f,run) * gait.Drop + .018f * sprint, .01f, .125f), motion);
            drop = Mix(drop,redirect.Drop * .00058f,.55f * transfer);
            Drop = Mix(drop, Math.Clamp(shot.Drop * .00048f, .045f, .135f), strike) + .038f * receive;
            Drop = Mix(Drop + .052f * load + .03f * brace, .205f, stepOut);
            Drop = Mix(Drop, .083f + .015f*receive, settle);
            // Flex the knees under the hips while the outside boot
            // supports the change of direction, then rise into the exit.
            Drop += .038f*brakeLoad + .024f*unwind;
            float holdBack = immediate && (passing || turnKick) ? Ease(Sat(age+1))*(1-Ease(Sat((age-1.6f)/1.8f))) : 0;
            Drop = Mix(Drop,MathF.Max(.096f,Drop),holdBack);
            float extend = MathF.Max(stretch,turnHit*Ease(Sat((MathF.Abs(launch.X)-.08f)/.1f)));
            Drop += extend*MathF.Max(0,.154f-Drop);

            float lean = Mix(Mix(5, gait.Lean * Mix(1,.51f,run) + 3 * sprint, motion), shot.Lean + 4, strike);
            float turn = Mix(gait.Turn * motion, shot.Turn * .74f, strike);
            float roll = Mix(gait.Roll * motion, shot.Roll, strike) - 9 * bend;
            lean = Mix(lean,redirect.Lean * .61f,.48f * transfer);
            turn = Mix(turn,redirect.Turn,.56f * transfer);
            roll += .55f * transfer * redirect.Roll;
            // Keep the hips over the planted foot while the chest sells the
            // dummy or absorbs the shoulder. The eyes lead the exit.
            lean += 6 * load + 12 * stepOut + 10 * back + .91f * breath;
            turn += 12 * cut - 17 * stepOut * foot + 9 * sideways;
            roll += -11 * cut - 14 * sideways + 6 * stepOut * foot;
            // Measured shoulder and hip opposition distinguishes a tight
            // dribble from free running and a reach from a body collision.
            lean = Adapt(lean, measured.Lean, .67f*influence, 17);
            turn = Adapt(turn, measured.Twist, .58f*influence, 32);
            roll = Adapt(roll, measured.Roll, .52f*influence, 19);
            float pelvis = 4 * MathF.Sin(phase) * motion * (1 - strike) - 5 * cut;
            Local[0] = new Rotation(.48f * lean, pelvis, .34f * roll);
            // Open the near shoulder to shield the ball. Keep pelvis, support
            // and toe clearance independent of pressure and delivery cues.
            float chest = Adapt(lean,release.Target.Lean,.61f*release.Weight,17);
            turn = Adapt(turn,release.Target.Twist,.67f*release.Weight,34) + 10*pressure;
            float tilt = Adapt(roll,release.Target.Roll,.56f*release.Weight,18);
            // The outside shoulder checks the turn as the support leg loads.
            // Rotate the ribs above the hip sockets. Keep the gaze steadier
            // than the chest and leave the support solve untouched.
            float leadTurn = (pivotCue.Action == MatchMotion.Move.PivotLeft ? -1 : 1)*brakeLoad;
            float lower = 4.5f*brakeLoad;
            float bank = -4*leadTurn;
            // The ribs wind against the kicking hip, then travel over
            // the support leg. The forearm trails the chest by about
            // 40 ms. Use only replay time, never an integrator or dt.
            // A cancelled wind-up belongs to the shot until release,
            // even if the replacing delivery uses an imported clip.
            float wind = preparation > 0 && Takes?.For(Moment.Shot) == null ? Ease(preparation) : 0;
            float drive = releasing && Takes?.For(delivery.Event) == null
                ? strike * Ease(Sat(age+1)) : 0;
            bool lofted = passing && delivery.Event == Moment.Cross;
            float effort = drive * (lofted ? .81f : passing ? .51f : 1);
            float through = effort*Ease(Sat((age+.35f)/2.24f));
            float trail = effort*Ease(Sat((age-.45f)/2.45f));
            // The feet recover first. Carry the shoulder line over the supporting
            // leg for another 200 ms, even once the kick sample has ended.
            float Finish(Frame f)
            {
                if (!f.Flying || f.Controlled != slot || Takes?.For(f.Event) != null) return 0;
                float power = f.Event == Moment.Shot ? 1 : f.Event == Moment.Cross ? .82f : .45f;
                float elapsed = f.Tick - f.EventTick;
                return power * Ease(Sat((elapsed-1)/3)) * Ease(Sat((10-elapsed)/5));
            }
            float carry = Mix(Finish(a),Finish(b),t);
            // A second, phase-aligned studio kick supplies upper-body
            // counterbalance. Leave the calibrated ankle and hip solve intact.
            float captureBlend = release.Weight;
            var filmed = captureBlend > 0 ? CapturedMotion.Balance(delivery.Event,time) : default;
            chest = Adapt(chest,filmed.Lean,.36f*captureBlend,12);
            turn = Adapt(turn,filmed.Turn,.31f*captureBlend,19);
            tilt = Adapt(tilt,filmed.Roll,.38f*captureBlend,14);
            // Use the source take past the foot release. Sample on the event
            // clock and fade through either endpoint of an early reception.
            float ReturnWeight(Frame f)
            {
                if (!f.Flying || f.Controlled != slot || Takes?.For(f.Event) != null) return 0;
                float ageTicks = f.Tick - f.EventTick;
                return Ease(Sat((ageTicks-2)/3))*Ease(Sat((12-ageTicks)/5));
            }
            float fromTake = (1-t)*ReturnWeight(a), toTake = t*ReturnWeight(b);
            float returnBlend = fromTake + toTake;
            var source = fromTake > 0 ? a : b;
            var returnPose = returnBlend > 0 ? CapturedMotion.Recovery(source.Event,(tick-source.EventTick)*Pitch.Step) : default;
            if (returnBlend > 0)
                returnPose = CapturedMotion.Pose.Between(returnPose,
                    CapturedMotion.Balance(source.Event,(tick-source.EventTick)*Pitch.Step),.41f);
            chest = Adapt(chest,returnPose.Lean,.57f*returnBlend,12);
            turn = Adapt(turn,returnPose.Turn,.48f*returnBlend,25);
            tilt = Adapt(tilt,returnPose.Roll,.52f*returnBlend,13);
            // Leave the full-speed lab take untouched.
            float driveRun = jog * (1-run)*(1-strike)*(1-stepOut)*(1-transfer)*(1-brakeLoad);
            float pump = driveRun*MathF.Sin(phase-.36f);
            float coil = 8*wind + 3*effort - 15*through - 14*carry - 4*pump;
            float follow = 2*wind + (lofted ? -5 : 3)*effort + 5*through + 7*carry +
                           (2+1.6f*MathF.Cos(2*phase-.48f))*driveRun;
            float counter = 3*wind + 6*effort - 4*through - 6*carry + 2.8f*pump;
            // Keep the head above the ball through contact, then lift
            // the eyes along the exit while the trunk continues to turn.
            Local[14] = new Rotation(chest - .48f * lean + lower + follow, turn - pelvis + 6*leadTurn + coil,
                                     tilt - .34f * roll + 6*pressure + bank + counter);
            float glance = (1 - Sat((ball.Length - .55f) / 2.1f)) * (4 + 3 * motion) + 10 * receive;
            Local[1] = new Rotation(-lean * .79f + glance - .45f * breath - .82f*lower - .8f*follow + 4*wind - 6*trail,
                -turn * .78f + 13 * bend + 36 * attention + 11 * leadTurn - .84f*coil,
                -.73f * roll - .8f*bank - .81f*counter);

            // Match spreads are signed in the hip frame. Their sum is the
            // difference in outward reach. Blend continuous signals, never
            // switch sides when the dominant action label changes.
            float opposition = Mix((measured.Right.Spread + measured.Left.Spread)*influence,
                release.Target.Right.Spread + release.Target.Left.Spread, release.Weight);
            float reachBias = Math.Clamp(opposition/48f,-1,1);
            float active = Mix(influence,1,release.Weight);

            for (int side = -1; side <= 1; side += 2)
            {
                var step = side < 0 ? gait.Left : gait.Right;
                var weightShift = side < 0 ? redirect.Left : redirect.Right;
                var kick = side < 0 ? shot.Left : shot.Right;
                float z = Mix(.001f * scale * step.Forward, .001f * kick.Forward, strike);
                float height = Mix(step.Lift * .001f * motion * (1 - .12f * run), kick.Lift * .001f, strike);
                float toe = Math.Clamp(Mix(step.Toe * motion, kick.Toe, strike), -32, 63);
                if ((passing || immediate) && side > 0)
                {
                    // Retarget only around the strike. After impact retain
                    // the measured low drive or raised crossing follow-through.
                    float hit = Ease(Sat(1-MathF.Abs(age))) * strike;
                    z = Mix(z,Mix(contact.StrikeReach,contact.ExtendedReach,stretch),hit);
                    toe *= 1-stretch;
                    height = Mix(height,.035f,hit);
                    // The running root carries the swing forward too. Take
                    // that travel out of the ankle until the ball clears it.
                    float travelTime = Math.Clamp(age,0,1.5f)*Pitch.Step;
                    z -= travelTime * speed * .58f * (1-Ease(Sat((age-1.5f)/2))) * strike;
                }
                // Align the three cycles at the same mid-stance.
                // Move opposite to the recorded ground travel in metres, not
                // the actor's original stride. This also survives replay seeks.
                float cycle = phase / (2 * MathF.PI) - (side > 0 ? .5f : 0) - Mix(.27f,.14f,jog);
                cycle -= MathF.Floor(cycle + .5f);
                float hold = Mix(.165f,.083f,jog);
                float support = 1 - Ease(Sat((MathF.Abs(cycle) - hold) / Mix(.117f,.084f,jog)));
                support *= (1 - strike) * motion;
                support *= 1-firstTurn*transfer*Ease(Sat(side*cut/.85f));
                float across = 0;
                if (support > 0)
                {
                    // Integrate the short arc to mid-stance. Recorded lean
                    // estimates turn rate even at the edge of a replay seek.
                    // Include the changing offset from the pelvis to the stud.
                    float rate = .30f * bend * jog;
                    float pivot = -cycle * rate / (cadence * Pitch.Step);
                    float arc = .5f * (rate + pivot);
                    float reach = -cycle * stride;
                    float dx = Point.Dot(right, travel) * reach;
                    float dz = Point.Dot(facing.Unit, travel) * reach;
                    float behind = .04f * jog * carrying;
                    float shift = side * .132f, stud = .046f - behind;
                    float s = MathF.Sin(pivot), c = MathF.Cos(pivot) - 1;
                    float lateral = dx * MathF.Cos(arc) + dz * MathF.Sin(arc);
                    float along = dz * MathF.Cos(arc) - dx * MathF.Sin(arc);
                    across = support * (lateral + shift * c + stud * s);
                    z = Mix(z, along - shift * s + stud * c - behind, support);
                }
                float flat = support;
                // The standing leg stays beside the ball through the strike.
                // Leave room for forward travel if the player is still moving.
                if (side < 0)
                {
                    float standing = strike * (1 - Sat(speed / 3.2f));
                    z = Mix(z, .118f, standing);
                    flat = MathF.Max(flat, standing);
                }
                height *= 1 - flat;
                toe *= 1 - flat;
                // The outside boot opens to receive the lateral touch. During
                // a challenge the far foot supports the extended tackling leg.
                float touch = Math.Max(0, cut * side) * (1 - support);
                float free = transfer * (1 - flat);
                var limb = measured.Side(side);
                // Fit the unweighted leg, then run the ordinary ground and
                // ball constraints. Leave the support and contact tracks fixed.
                float swingWeight = influence * (1-flat) * (1-touch) * (1-stepOut) * (1-strike);
                z = Adapt(z,limb.Forward*.001f,.35f*swingWeight,.145f);
                height = Adapt(height,MathF.Max(0,limb.Lift*.001f),.30f*swingWeight,.085f);
                across += swingWeight * Math.Clamp(.001f*limb.Open,-.021f,.021f);
                across += free * Math.Clamp(.00028f * (weightShift.Across - side*132), -.046f, .046f);
                height = Mix(height, MathF.Max(0,weightShift.Lift * .00075f), .46f * free);
                toe = Mix(toe, weightShift.Toe, .46f * free);
                z = Mix(z, .27f, touch);
                height = Mix(height, .024f, touch);
                toe = Mix(toe, -7, touch);
                bool reaching = side == foot;
                z = Mix(z, reaching ? .46f : -.21f, stepOut);
                height = Mix(height, reaching ? .026f : 0, stepOut);
                toe = Mix(toe, reaching ? -8 : 0, stepOut);
                bool trap = take.Foot == side;
                if (settle > 0)
                {
                    float behind = -.235f-.138f*Ease(Sat((.16f-meet.Y)/.16f));
                    float stance = Mix(behind,.24f,stepAround)-.12f*widePlant;
                    // Leave room for a diagonal ball to clear the instep
                    // before extending. Avoid a sudden toe correction.
                    float draw = stepAround*Ease(Sat((side*meet.X-.18f)/.12f))*Math.Clamp(-seconds*6,0,.105f);
                    float reach = Math.Clamp(meet.Y-.29f+.056f*stepAround-draw,-.31f,.32f);
                    z = Mix(z,trap ? reach : stance,settle);
                    height = Mix(height,trap ? .018f + Math.Clamp(limb.Lift*.00022f,0,.028f) : 0,settle);
                    toe = Mix(toe,0,settle);
                }
                // Approach and leave the plant with the measured outside leg.
                // Reduce the running stride before constraining the sole.
                Point planted = default;
                float pin = 0;
                bool outside = side < 0 ? pivotCue.Action == MatchMotion.Move.PivotRight :
                                          pivotCue.Action == MatchMotion.Move.PivotLeft;
                float braceFoot = 0;
                if (outside)
                {
                    braceFoot = Ease(Sat((brakeLoad-.45f)*2));
                    var leg = pivotCue.Target.Side(side);
                    z = Mix(z,Math.Clamp(.001f*leg.Forward,-.24f,.2f),braceFoot);
                    height = Mix(height,Math.Clamp(.001f*leg.Lift,0,.065f),braceFoot);
                    toe *= 1-braceFoot;
                    pin = PinnedStud(a,b,t,slot,side,stature,right,facing.Unit,out planted);
                }
                if (pin > 0)
                {
                    z = Mix(z,planted.Y,pin);
                    height *= 1-pin;
                    toe *= 1-pin;
                }
                // Raise the ankle as the heel comes up so the toe stays on
                // the surface even on a shorter leg than the recorded actor's.
                float sin = MathF.Sin(toe * Rad), cos = MathF.Cos(toe * Rad);
                // Support the rear studs, forefoot studs and curved toe of
                // the PlayerX pair in ankle space as the foot rolls forward.
                float sole = MathF.Max(.08f * cos + (toe > 0 ? .142f : -.058f) * sin,
                             MathF.Max(.063f * cos - .082f * sin, MathF.Max(.0735f * cos + .1762f * sin,
                             MathF.Max(.063f * cos + .198f * sin, .0555f * cos + .207f * sin))));
                height = MathF.Max(height, MathF.Max(0,sole - .08f));
                if (side > 0 && !had && !has) z += .13f * receive;
                float width = side * (.031f + .054f * strike + .097f * touch + .054f * load * (1 - support));
                float offset = Math.Clamp(across + width, -.16f, .16f);
                if (settle > 0)
                {
                    float aim = Math.Clamp(side*meet.X-.031f+.061f*stepAround,-.08f,.272f);
                    offset = Mix(offset,side*(trap ? aim : .049f+.155f*stepAround),settle);
                    if (!trap) offset += side*.125f*widePlant*Ease(Sat(settle*2));
                }
                if (outside)
                {
                    offset = Mix(offset,side*.069f,braceFoot);
                    offset = Mix(offset,Math.Clamp(planted.X,-.2f,.2f),pin);
                }
                float ankle = .101f*side + offset;
                float control = trap ? Ease(Sat(settle*2)) : 0;
                float held = carrying > 0 && control < 1 ? Mix(z,contact.Limit(ankle,z,height,sin,cos,turning),carrying) : z;
                z = control > 0 ? Mix(held,contact.Cushion(ankle,z,height,sin,cos),control) : held;
                if (dispossessed)
                {
                    // Finish the interrupted stride as the ball passes
                    // behind the toe, instead of releasing at 20 cm.
                    float near = a.Event == Moment.Intercepted ? 1 : Ease(t);
                    z = Mix(z,contact.Cushion(ankle,z,height,sin,cos),near);
                }
                if (firstTurn > 0 && !releasing && transfer > 0)
                    contact.ClearTurn(side,ref offset,cutting*firstTurn);
                if (releasing && side > 0)
                {
                    // The contact is on the recorded launch frame. Open the
                    // instep for the swing, then let it follow through.
                    float reach = Ease(Sat(1 - MathF.Abs(age) / (age < 0 ? 1 : 2)));
                    offset = Mix(offset,contact.InsideEdge,reach * (handoff ? 1-Ease(t) : 1));
                    if (passing && age > 0 && !turnKick)
                    {
                        float open = Ease(Sat(age*2)) * (1-Ease(Sat((age-1.25f)/1.5f))) * strike;
                        offset = Mix(offset,MathF.Max(offset,contact.InsideEdge+.008f),open);
                    }
                }
                if (immediate && passing && side < 0)
                {
                    // Set the plant behind a return pass. Keep it there
                    // while the ball crosses the stance on its way out.
                    z = Mix(z,-.233f,holdBack);
                }
                if (immediate && age < 0)
                {
                    if (turnKick)
                        contact.KeepOutside(side,ref offset,ref z,height,sin,cos,Drop,
                                            firstTurn*MathF.Max(cutting,runningOut)*(1-Ease(t)),false);
                    if (!turnKick || side*launch.X <= .3f)
                        contact.OpenForRelease(side,ref offset,ref z,height,sin,cos,t,turnKick);
                }
                else if (clearance > 0)
                {
                    if (immediate && (passing || turnKick) && side > 0)
                    {
                        // Continue the swing as the ball departs.
                        float open = Ease(Sat(age/.62f))*(1-Ease(Sat((age-1)/1.4f)));
                        z = Mix(z,MathF.Max(z,.395f),open);
                    }
                    if (turnKick)
                        contact.TurnExit(side,ref offset,ref z,ref height,sole,age,launch,
                            delivery.Event == Moment.Cross,delivery.CrossExit*(1/stature),clearance);
                    else contact.ClearDelivery(side,ref offset,ref z,ref height,sole,clearance,immediate);
                }
                if (protect > 0 && !turnKick) contact.KeepOutside(side,ref offset,ref z,height,sin,cos,Drop,protect,immediate);
                if (turnKick)
                    contact.TurnContact(side,age,launch,stretch,ref offset,ref z,ref height,ref toe);
                float rollAngle = MathF.Atan2(offset, MathF.Max(.18f, .85f - Drop - height)) / Rad;
                // Soften the airborne return from a fully extended pass.
                // The standing leg and the actual impact keep their reach.
                float recovery = passing && side > 0 ? strike * Ease(Sat(age)) *
                    Ease(Sat((height-.06f)/.08f)) * Ease(Sat((ball.Length-.55f)/.3f)) : 0;
                Leg(side < 0 ? 8 : 11, z, height, rollAngle, toe, true, recovery);

                int arm = side < 0 ? 2 : 5;
                float forward = Mix(Mix(9, step.Arm, motion), kick.Arm, strike);
                float spread = Mix(step.Spread * motion, kick.Spread, strike);
                float elbow = Mix(Mix(-17, step.Elbow * Mix(.86f,.78f,run), motion), kick.Elbow, strike);
                forward = Mix(forward, weightShift.Arm, .68f * transfer);
                spread = Mix(spread, weightShift.Spread, .82f * transfer);
                elbow = Mix(elbow, weightShift.Elbow * .81f, .68f * transfer);
                forward = Mix(forward, reaching ? 27 : -35, stepOut);
                float balance = 21 * plant + 13 * brace + 10 * MathF.Abs(bend);
                // Preserve counterbalance on the outside arm even at full transfer.
                forward = Adapt(forward, limb.Arm, .74f*influence, 46) - side * 16 * cut;
                spread = Adapt(spread, limb.Spread, .68f*influence, 38);
                var strikingArm = release.Target.Side(side);
                float shield = MathF.Max(0,side*pressure);
                forward = Adapt(forward,strikingArm.Arm,.66f*release.Weight,46) - 8*shield;
                spread = Adapt(spread,strikingArm.Spread,.70f*release.Weight,48) + side*24*shield;
                elbow -= 12*shield;
                // Let the braking arm open, then tuck the recovering arm.
                // Calibrate elbow flexion to the observed forearm when both
                // endpoints are reliable. The optical take fills other frames.
                var extra = side < 0 ? filmed.Left : filmed.Right;
                forward = Adapt(forward,extra.Arm,.39f*captureBlend,26);
                spread = Adapt(spread,extra.Spread,.39f*captureBlend,35);
                elbow = Adapt(elbow,extra.Elbow,.42f*captureBlend,35);
                elbow = limb.Elbow(elbow,influence*(1-strike));
                elbow = strikingArm.Elbow(elbow,release.Weight);
                float armReach = Sat(side*(.72f*reachBias-leadTurn));
                float tuck = Sat(-side*(.64f*reachBias-.8f*leadTurn));
                float sweep = Math.Clamp(-forward/42f,-1,1)*active;
                float swivel = 16*armReach - 9*tuck - 5*sweep;
                float opening = 14*armReach - 4*tuck;
                float abduction = 7 + 4 * sprint + balance + side*.7f * spread;
                abduction = Mix(abduction,Math.Clamp(abduction+opening,8,79),active);
                float flex = elbow - 12 * brace;
                flex = Adapt(flex,-24,.64f*armReach,42);
                flex = Adapt(flex,-83,.51f*tuck,38);
                // The left arm opens on the plant and folds back
                // as the right boot clears the ball. A cross stays wide.
                float extension = side < 0 ? 13*wind + 16*effort - 11*trail : 4*wind + 7*effort;
                forward += side*(8*wind + 5*effort - 16*through);
                swivel += 5*wind + 9*effort - 11*trail;
                abduction += MathF.Min(extension,MathF.Max(0,82-abduction));
                flex += side < 0 ? 7*wind + 6*effort - 20*trail : -9*through;
                // Drive the opposite elbow through the run. The trailing arm
                // closes a fraction later as it comes back across the chest.
                forward -= side*(11*carry + 5*pump);
                flex -= (side < 0 ? 21 : 12)*carry;
                flex = Adapt(flex,-73+side*9*pump,.46f*driveRun,34);
                swivel -= 7*carry + 4*driveRun;
                abduction += (side < 0 ? 4 : 9)*carry;
                var settling = side < 0 ? returnPose.Left : returnPose.Right;
                forward = Adapt(forward,settling.Arm,.57f*returnBlend,36);
                abduction = Adapt(abduction,MathF.Max(14,side*settling.Spread),.51f*returnBlend,24);
                flex = Adapt(flex,settling.Elbow,.59f*returnBlend,33);
                // During recovery a bent elbow can swing the palm through
                // the shorts as the upper arm passes the hip. Leave room
                // only on that part of the arc, with a soft shoulder limit.
                float acrossHip = Ease(Sat((-flex-23)/55))*Ease(Sat((forward+6)/28));
                float margin = 14 + 15*acrossHip - abduction;
                float blend = Sat(.5f+margin/8);
                float space = margin > 4 ? margin : 4*blend*blend;
                float returning = (1-jog)*(1-strike)*Ease(Sat((9-forward)/11));
                abduction += space*MathF.Max(active,returning);
                // The BVH forearm points along +/- X. Our bind arms point
                // down, so axial hand rotation maps to opposite local Y signs.
                // Distribute the measured deflection over the shoulder and
                // elbow, reducing inward motion while the palm passes the hip.
                float Channel(float strideValue, float kickValue, float cutValue) =>
                    Mix(Mix(strideValue*motion,kickValue,strike),cutValue,transfer) * (1-stepOut);
                float forearm = Channel(step.Forearm,kick.Forearm,weightShift.Forearm);
                float twist = Channel(step.Twist,kick.Twist,weightShift.Twist);
                float palm = Channel(step.Palm,kick.Palm,weightShift.Palm);
                forearm = Adapt(forearm,extra.Forearm,.38f*captureBlend,22);
                twist = Adapt(twist,extra.Twist,.36f*captureBlend,21);
                palm = Adapt(palm,extra.Palm,.37f*captureBlend,21);
                forearm = Adapt(forearm,settling.Forearm,.54f*returnBlend,24);
                twist = Adapt(twist,settling.Twist,.58f*returnBlend,26);
                palm = Adapt(palm,settling.Palm,.58f*returnBlend,24);
                float guide = 24*MathF.Tanh(forearm/30);
                guide *= 1 - acrossHip*Sat(-side*guide/5);
                Local[arm] = new Rotation(forward, side*(swivel-8) + .27f*guide, side*abduction);
                Local[arm + 1] = new Rotation(flex,side*(7*armReach - 6*tuck),side*3*armReach + .24f*guide);
                float wrist = 9 + 12*jog + 9*armReach - 4*sweep - .66f*twist + 4*wind + 6*effort - 8*trail;
                if (wrist > 28) wrist = 28 + 9*MathF.Tanh((wrist-28)/9);
                Local[arm + 2] = new Rotation(7 - 12 * jog + .10f * forward + 6*tuck - 5*armReach - .38f*palm,
                    side*wrist,
                    side * (4 * stepOut - 7 * strike + 8*armReach - 5*tuck));
            }
        }
    }
}
