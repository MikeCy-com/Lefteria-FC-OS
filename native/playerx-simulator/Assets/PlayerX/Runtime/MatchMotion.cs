using System;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // De-identified 25 Hz joint estimates from professional matches. These
    // tracks cannot steer players, trigger tackles or change a save outcome.
    internal static partial class MatchMotion
    {
        internal enum Move { None, Dribble, Left, Right, Tackle, Block, Dive, Walk, Pass, Cross, Shot,
                             ReceiveLeft, ReceiveRight, ReceiveLoft, PivotLeft, PivotRight }

        internal readonly struct Limb
        {
            internal readonly float Arm, Spread, Thigh, Open, Forward, Lift;
            internal readonly float Flex, Confidence;

            internal Limb(float arm, float spread, float thigh = 0, float open = 0, float forward = 0, float lift = 0,
                          float flex = 0, float confidence = 0)
            {
                Arm = arm;
                Spread = spread;
                Thigh = thigh;
                Open = open;
                Forward = forward;
                Lift = lift;
                Flex = flex;
                Confidence = confidence;
            }

            internal Limb Mirror() => new Limb(Arm, -Spread, Thigh, -Open, Forward, Lift, Flex, Confidence);

            internal float Elbow(float current, float weight)
            {
                // Flex is already multiplied by confidence. Avoid dividing
                // by a small number when crossing an occlusion boundary.
                float trust = Math.Clamp(Confidence*.01f,0,1);
                if (trust <= 0 || weight <= 0) return current;
                float residual = Math.Clamp(-Flex-current*trust,-38*trust,38*trust);
                return current + .54f*weight*residual;
            }

            internal static Limb Blend(Limb a, Limb b, float t) =>
                new Limb(Mix(a.Arm,b.Arm,t), Mix(a.Spread,b.Spread,t), Mix(a.Thigh,b.Thigh,t),
                         Mix(a.Open,b.Open,t), Mix(a.Forward,b.Forward,t), Mix(a.Lift,b.Lift,t),
                         Mix(a.Flex,b.Flex,t), Mix(a.Confidence,b.Confidence,t));
        }

        internal readonly struct Sample
        {
            internal readonly float Lean, Twist, Roll;
            internal readonly Limb Left, Right;

            internal Sample(float lean, float twist, float roll, Limb left, Limb right)
            {
                Lean = lean;
                Twist = twist;
                Roll = roll;
                Left = left;
                Right = right;
            }

            internal Limb Side(int sign) => sign < 0 ? Left : Right;
            internal Sample Mirror() => new Sample(Lean, -Twist, -Roll, Right.Mirror(), Left.Mirror());

            internal static Sample Blend(Sample a, Sample b, float t) =>
                new Sample(Mix(a.Lean,b.Lean,t), Mix(a.Twist,b.Twist,t), Mix(a.Roll,b.Roll,t),
                           Limb.Blend(a.Left,b.Left,t), Limb.Blend(a.Right,b.Right,t));
        }

        internal readonly struct Layer
        {
            internal readonly Move Action;
            internal readonly Sample Target;
            internal readonly float Weight;
            internal readonly bool Preparing, Mirrored;

            internal Layer(Move action, Sample target, float weight, bool mirror = false, bool preparing = false)
            {
                Action = weight > 0 ? action : Move.None;
                Weight = weight;
                Preparing = preparing;
                Mirrored = mirror;
                Target = mirror ? target.Mirror() : target;
            }

            private Layer(Layer primary, Sample target, float weight)
            {
                Action = primary.Action;
                Preparing = primary.Preparing;
                Mirrored = primary.Mirrored;
                Target = target;
                Weight = weight;
            }

            // Both poses are already reflected and weighted. A change
            // of dominant source must not cause a pose discontinuity.
            internal static Layer BlendWeighted(Layer movement, Layer cue)
            {
                if (movement.Weight <= 0) return cue;
                if (cue.Weight <= 0) return movement;
                float sum = movement.Weight + cue.Weight;
                var target = Sample.Blend(movement.Target,cue.Target,cue.Weight/sum);
                var primary = cue.Weight > movement.Weight ? cue : movement;
                return new Layer(primary,target,MathF.Min(sum,1));
            }

            internal string Credit => Action switch
            {
                Move.Dribble => "SkillCorner 1925299 / carry",
                Move.Walk => "SkillCorner 1925299 / close control",
                Move.Pass => "SkillCorner 1925299 / low pass",
                Move.Cross => "SkillCorner 1996435 / lofted pass",
                Move.Shot => "SkillCorner 1996435 / shot",
                Move.ReceiveLeft => Preparing ? "SkillCorner 1996435 / left approach" : "SkillCorner 1996435 / left control",
                Move.ReceiveRight => Preparing ? "SkillCorner 1996435 / right approach" : "SkillCorner 1996435 / right control",
                Move.ReceiveLoft => Preparing ? "SkillCorner 1925299 / loft approach" : "SkillCorner 1925299 / loft control",
                Move.Left => "SkillCorner 1925299 / left cut",
                Move.Right => "SkillCorner 1925299 / right cut",
                Move.PivotLeft => "SkillCorner 1996435 / left braking turn",
                Move.PivotRight => "SkillCorner 1925299 / right braking turn",
                Move.Tackle => "SkillCorner 1925299 / standing regain",
                Move.Block => "SkillCorner 1996435 / reflex preparation",
                Move.Dive => "SkillCorner 1996435 / dive push-off",
                _ => null
            };
        }

        private static float Mix(float a, float b, float t) => a+(b-a)*t;
        private static float Ease(float t)
        {
            t = Math.Clamp(t,0,1);
            return t*t*(3-2*t);
        }

        // Cubic interpolation with continuous velocity at a cycle boundary.
        private static Sample Read(Sample[] frames, float phase, bool loop = false)
        {
            int n = frames.Length;
            float time = loop ? (phase-MathF.Floor(phase))*n : Math.Clamp(phase,0,1)*(n-1);
            int i = Math.Min((int)time,n-1);
            float t = time-i;
            Sample At(int index) => frames[loop ? (index+n)%n : Math.Clamp(index,0,n-1)];
            Sample a = At(i), b = At(i+1);
            var mid = Sample.Blend(a,b,t);
            var first = Sample.Blend(Sample.Blend(At(i-1),a,1+t),mid,(1+t)*.5f);
            var last = Sample.Blend(mid,Sample.Blend(b,At(i+2),t-1),t*.5f);
            return Sample.Blend(first,last,t);
        }

        internal static Layer Outfield(Frame a, Frame b, int slot, float t, float phase,
                                       float speed, float progress, float transfer, float strike)
        {
            var from = a.DuelAt(slot);
            var to = b.DuelAt(slot);
            if (slot >= Pitch.Attackers)
            {
                // Reach peaks on tick five. The sample is a left-boot
                // recovery. Reflect the full pose for a right-foot challenge.
                float reach = Mix(from.Reach,to.Reach,t);
                if (reach <= 0) return default;
                float age = Mix(from.TackleTick,to.TackleTick,t);
                int foot = to.Foot != 0 ? to.Foot : from.Foot;
                return new Layer(Move.Tackle,Read(Regain,(age-1)/8),reach,foot > 0);
            }

            float Carrying(Frame f) => f.Controlled == slot && f.Event == Moment.Running ? 1 : 0;
            float dribble = Mix(Carrying(a),Carrying(b),t)*Ease((speed-.3f)/1.28f)*(1-strike);
            if (dribble <= 0 && transfer <= 0) return default;
            float run = Ease((speed-1.6f)/2.8f);
            var gait = run < .5f ? Move.Walk : Move.Dribble;
            float clock = phase/(2*MathF.PI);
            var cycle = run == 1 ? Read(Carry,clock,true) : Read(CloseControl,clock,true);
            if (run > 0 && run < 1) cycle = Sample.Blend(cycle,Read(Carry,clock,true),run);
            if (transfer <= 0) return new Layer(gait,cycle,dribble);
            bool left = (to.CutTick != 0 ? to.Side : from.Side) < 0;
            var cut = Read(left ? CutLeft : CutRight,progress);
            float weight = transfer + dribble*(1-transfer);
            float fraction = transfer / weight;
            var primary = fraction < .5f ? gait : left ? Move.Left : Move.Right;
            return new Layer(primary,Sample.Blend(cycle,cut,fraction),weight);
        }

        // Both event markers align to sample 14. Use the outside ankle's
        // measured fore-aft reach at that marker, independent of render time.
        internal static float PlantReach(int turnSide) =>
            .001f * (turnSide < 0 ? PivotLeft[14].Right : PivotRight[14].Left).Forward;

        // The reference braking window is centred on sample fourteen.
        // Fit the incoming half to the observed deceleration. The exit
        // plays for eleven ticks regardless of the initial running speed.
        internal static Layer Braking(Frame a, Frame b, int slot, float t, out float load)
        {
            int side = BrakingWindow(a,b,slot,t,out float phase,out float weight,out load);
            if (side == 0) return default;
            return new Layer(side < 0 ? Move.PivotLeft : Move.PivotRight,
                             Read(side < 0 ? PivotLeft : PivotRight,phase),weight);
        }

        // Fingers and shoulders follow one plant clock, including cancellation.
        internal static int BrakingWindow(Frame a, Frame b, int slot, float t,
                                          out float phase, out float weight, out float load)
        {
            phase = weight = load = 0;
            var turn = b.Pivot.Side != 0 ? b.Pivot : a.Pivot;
            if (turn.Side == 0 || turn.Slot != slot) return default;
            bool cancelled = b.Pivot.Side == 0;
            float age = cancelled ? a.Pivot.Tick : Mix(a.Pivot.Tick,b.Pivot.Tick,t);
            phase = age < turn.PlantTick ? .5f*age/turn.PlantTick :
                          .5f+.5f*(age-turn.PlantTick)/BrakingTurn.Recovery;
            weight = Ease(phase*3)*Ease((1-phase)*3)*(cancelled ? 1-Ease(t) : 1);
            if (weight <= 0) return default;
            load = weight*Ease(1-MathF.Abs(phase-.5f)*2);
            return turn.Side;
        }

        internal static Layer FirstTouch(Reception take, float seconds, float weight)
        {
            // Thirteen 25 Hz estimates centred on sample six. Only the
            // airborne reception needs reflection for a right-foot take.
            float phase = .5f + seconds/.48f;
            if (take.Lofted) return new Layer(Move.ReceiveLoft,Read(ReceiveLoft,phase),weight,take.Foot>0,seconds<0);
            return take.Foot < 0 ? new Layer(Move.ReceiveLeft,Read(ReceiveLeft,phase),weight,false,seconds<0) :
                                  new Layer(Move.ReceiveRight,Read(ReceiveRight,phase),weight,false,seconds<0);
        }

        internal static Layer Release(Moment action, float seconds, float weight, FootballTakes takes)
        {
            // These are upper-body cues only. Frame five is the observed
            // boot approach. Keep the existing strike and private overrides.
            if (weight <= 0 || takes?.For(action) != null) return default;
            float phase = (5 + seconds*25) / 11;
            weight *= Ease((.24f-seconds)/.12f);
            if (weight <= 0) return default;
            return action switch
            {
                Moment.Pass => new Layer(Move.Pass,Read(ShortPass,phase),weight),
                Moment.Cross => new Layer(Move.Cross,Read(Loft,phase),weight),
                Moment.Shot => new Layer(Move.Shot,Read(Finish,phase),weight),
                _ => default
            };
        }

        internal static float Pressure(Frame frame, int slot)
        {
            if (slot != frame.Controlled || frame.Event != Moment.Running) return 0;
            Point facing = frame.Heading(slot);
            Point right = new Point(-facing.Y,facing.X);
            float side = 0;
            for (int i=Pitch.Attackers; i<Pitch.Count; i++)
            {
                Point offset = frame.Position(i)-frame.Position(slot);
                float distance = offset.Length;
                if (distance < .01f || distance >= 1.65f) continue;
                side += Point.Dot(offset,right)/distance * Ease((1.65f-distance)/.95f);
            }
            return Math.Clamp(side,-1,1);
        }

        internal static Layer KeeperAction(Frame a, Frame b, float t)
        {
            // Begin only after the simulation has reacted to the observed
            // shot. No shot direction, target or future save flag is consulted.
            if (a.Event != Moment.Shot) return default;
            float age = Mix(a.Tick,b.Tick,t)-a.EventTick-Keeper.ReactionTicks;
            if (age <= 0) return default;
            float dive = Mix(a.Keeper.Dive,b.Keeper.Dive,t);
            float weight = Ease(age/2)*(1-Ease((age-7)/4));
            if (b.Event != Moment.Shot) weight *= 1-Ease(t);
            if (weight <= 0) return default;
            float progress = age/9;
            float launch = Ease(MathF.Abs(dive)/.46f);
            var reflex = Read(Reflex,progress);
            var push = Read(PushOff,progress);
            // The source pushes to the keeper's right. Positive simulation
            // dive is toward the keeper's left when facing the shooter.
            if (dive > 0) push = push.Mirror();
            return new Layer(launch >= .5f ? Move.Dive : Move.Block, Sample.Blend(reflex,push,launch),weight);
        }
    }
}
