using System;
using PlayerX.Simulation;

namespace PlayerX.Practice
{
    // One evaluation drives the hips, arm targets, carried ball and camera.
    // Coordinates of glove targets are relative to the keeper's facing direction.
    internal readonly struct KeeperPose
    {
        public readonly float Tick, Centre, Bank, Lean, Hip, Power, Landing, Rise, Shuffle;
        public readonly float Across, Height, Forward, Grip;
        public readonly bool Held;
        internal readonly MatchMotion.Layer Preparation;
        public Point Ball => new Point(Keeper.Line - Forward,Centre - Across);

        private static float Smooth(float value)
        {
            float u = Math.Clamp(value,0,1);
            return u*u*(3-2*u);
        }
        private static float Mix(float a,float b,float t) => a + (b-a)*t;

        public static KeeperPose Sample(Frame a, Frame b, float t)
        {
            float tick = Mix(a.Tick,b.Tick,t);
            Keeper keeper = Keeper.Between(a.Keeper,b.Keeper,t);
            bool held = b.Event == Moment.Saved;
            bool loose = b.Landing.Tick > 0;
            float seconds = (tick - (loose ? b.Landing.Tick : b.EventTick)) * Pitch.Step;
            float shuffle = Mix(a.KeeperVelocity,b.KeeperVelocity,t);
            bool contact = held || b.Event == Moment.Parried;
            bool reacting = !a.Flying || b.Tick - a.EventTick > Keeper.ReactionTicks;
            float weight = contact && reacting ? Smooth(1 + seconds / Pitch.Step) : 0;
            return new KeeperPose(keeper,tick,held,loose,seconds,b.Landing.Dive,shuffle,weight,
                                  held ? keeper.Y - b.Ball.Y : b.Landing.Across,
                                  held ? b.Height : b.Landing.Height, MatchMotion.KeeperAction(a,b,t));
        }

        public KeeperPose(Keeper keeper, float tick, bool held = false, bool loose = false,
                          float seconds = 0, float deflect = 0, float shuffle = 0,
                          float weight = 0, float contactAcross = 0, float contactHeight = 0,
                          MatchMotion.Layer preparation = default)
        {
            Preparation = preparation;
            Tick = tick;
            Held = held && seconds >= 0;
            float dive = keeper.Dive;
            float extension = Math.Abs(dive);
            float side = Math.Sign(dive);
            float takeoff = Smooth((extension - .12f)/.88f);
            float coil = Smooth(extension/.34f) * (1-Smooth((extension-.34f)/.43f));
            float high = Smooth((keeper.Hands-.94f)/.88f);
            float low = Smooth((.92f-keeper.Hands)/.63f);
            float bank = 55*side*takeoff;
            float lean = bank + 6*dive;
            float hip = .77f + high*.20f - low*.246f + takeoff*.06f - coil*.106f;
            // A live deflection releases the gloves. Its landing remembers
            // the signed dive even as the simulation recovers its coverage.
            float strength = deflect != 0 ? deflect : dive;
            float rollSide = Math.Sign(strength);
            float fall = (held || loose) ? Smooth((Math.Abs(strength)-.2f)/.65f) : 0;
            float land = fall * Smooth(seconds/.30f);
            float rise = Smooth((seconds-.43f)/.63f);
            if (!held) land *= 1 - Smooth((seconds-.34f)/.42f);
            float tuck = held ? Smooth(seconds/.316f) : 0;
            float settle = tuck*(1-fall);
            Power = takeoff * (1 - rise*land) * (1 - settle);
            Landing = land;
            Rise = land > 0 ? rise : 0;
            Bank = Mix(bank*(1-settle),rollSide * (83 - 80*rise),land);
            Lean = Mix(lean*(1-settle),rollSide * (87 - 80*rise),land);
            Hip = Mix(Mix(hip,.715f,settle),.269f + .412f*rise,land);
            Centre = keeper.Y + rollSide * (held ? .31f : .115f) * land;
            Shuffle = Math.Clamp(shuffle/2.9f,-1,1) * (1 - Smooth(extension/.48f)) * (1 - land);

            float catchWeight = held ? weight : weight * (1 - Smooth(seconds/.138f));
            float radians = Lean * MathF.PI/180;
            float reach = Mix(-.71f*dive,contactAcross,catchWeight);
            float hands = Mix(keeper.Hands,contactHeight,catchWeight);
            Grip = catchWeight;
            float gather = held ? tuck : land;
            Across = Mix(reach,-(held ? .39f : .52f)*MathF.Sin(radians),gather);
            Height = Mix(hands,Hip + .345f*MathF.Cos(radians),gather);
            Forward = Mix(.32f - .06f*extension,.26f,catchWeight) + .043f*tuck;
        }
    }

    public sealed partial class PlayerPose
    {
        public float Bank { get; private set; }

        public void InGoal(Keeper keeper, float tick = 0) => InGoal(new KeeperPose(keeper,tick));

        internal void InGoal(KeeperPose pose)
        {
            MatchLayer = pose.Preparation;
            Build build = Build.For(Pitch.Count);
            Blink = EyeClosure(pose.Tick,Pitch.Count);
            Yaw = -90;
            Drop = .925f - pose.Hip;
            Bank = pose.Bank;
            Local[0] = new Rotation(0,0,pose.Lean - Bank);
            var cue = MatchLayer.Target;
            float prepare = MatchLayer.Weight * (1-pose.Grip) * (1-pose.Landing);
            // Shift the shoulders over the knees while loading. Return to the
            // solver's exact shoulder plane before the gloves meet the ball.
            float ready = prepare * (1-pose.Power);
            Local[14] = new Rotation(ready*.43f*cue.Lean,ready*.32f*cue.Twist,ready*.41f*cue.Roll);
            Local[1] = new Rotation(5 + 15*pose.Grip - prepare*.22f*cue.Lean,
                -pose.Lean*.11f - ready*.24f*cue.Twist, -.51f*pose.Lean - prepare*.28f*cue.Roll);
            for (int side = -1; side <= 1; side += 2)
            {
                KeeperLeg(side,pose);
                int arm = side < 0 ? 2 : 5;
                float tilt = MathF.Sin(pose.Lean*Rad);
                float cradle = Ease(Sat((MathF.Abs(pose.Lean)-59)/26));
                float grip = .199f - .026f*pose.Power - .031f*side*tilt*pose.Landing*cradle;
                float width = Mix(.197f - .088f * pose.Power,grip,pose.Grip);
                float across = (pose.Across + side*width) / build.Scale;
                float brace = pose.Held ? 0 : pose.Landing*side*Math.Sign(pose.Lean);
                float up = (pose.Height + .145f*brace)/build.Scale - pose.Hip;
                float c = MathF.Cos(pose.Lean*Rad), s = MathF.Sin(pose.Lean*Rad);
                float x = across*c + up*s - side*(.216f + build.Shoulder);
                float y = up*c - across*s - .46f;
                // Solve shoulder and elbow in the plane of the palm target.
                const float upper = .29f, lower = .35f;
                float reach = pose.Forward/build.Scale;
                float ahead = MathF.Sqrt(x*x + reach*reach);
                float distance = Math.Clamp(MathF.Sqrt(ahead*ahead + y*y),.10f,upper+lower);
                float elbow = MathF.Acos(Math.Clamp((distance*distance-upper*upper-lower*lower) /
                                                  (2*upper*lower),-1,1));
                float shoulder = MathF.Atan2(lower*MathF.Sin(elbow),upper + lower*MathF.Cos(elbow));
                var upperArm = cue.Side(side);
                float pitch = Adapt((shoulder - MathF.Atan2(ahead,-y))/Rad,upperArm.Arm,.62f*ready,38);
                Local[arm] = new Rotation(pitch,MathF.Atan2(x,reach)/Rad,.5f*ready*upperArm.Spread);
                Local[arm+1] = new Rotation(-elbow/Rad);
                Local[arm+2] = new Rotation(5 - 8*pose.Grip,side*pose.Grip*13,-side*(9 + 12*pose.Grip));
            }
        }

        private void KeeperLeg(int side, KeeperPose pose)
        {
            int hip = side < 0 ? 8 : 11;
            float beat = MathF.Sin(pose.Tick*.64f) * side;
            float shuffle = Math.Abs(pose.Shuffle);
            float step = MathF.Max(0,beat) * shuffle;
            float fold = pose.Landing*(1 - pose.Rise);
            float lead = side*Math.Sign(pose.Lean);
            float lateral = side * (14 + 4*step) + 10*pose.Shuffle*beat;
            var thigh = MatchLayer.Target.Side(side);
            float prepare = MatchLayer.Weight * (1-pose.Landing) * (1-pose.Power);
            lateral = Adapt(lateral,thigh.Open,.53f*prepare,24);
            float roll = Mix(lateral, Math.Sign(pose.Lean)*(58+lead*9),pose.Power);
            // Fold the lower knee under the body. Roll the outside edge
            // of that boot onto the grass before lifting the shoulder.
            roll = Mix(roll, Math.Sign(pose.Lean)*(90+lead*10),fold);
            float local = roll - Bank;
            float height = pose.Hip + .005f*MathF.Cos(Bank*Rad) + .101f*side*MathF.Sin(Bank*Rad);
            float back = -.07f - (.12f + .09f*lead)*pose.Power - .045f*step;
            back += Math.Clamp((thigh.Thigh-30)*.0018f,-.05f,.05f)*prepare;
            back = Mix(back,-.22f + .10f*lead,fold);
            float clearance = .083f + .077f*step + .029f*MathF.Min(1,2*pose.Power)*(1 - 1.12f*fold);
            if (!pose.Held) clearance += .018f*pose.Landing*(1-pose.Power);
            float down = MathF.Min(.84f, (height - clearance) / MathF.Max(.08f,MathF.Cos(roll*Rad)));
            down = MathF.Max(.17f,MathF.Min(down, .834f - .129f*fold - .14f*pose.Power*(1-lead)*.5f));
            // A hard stop at .85 m sends the knee through the singularity
            // of the two-link solve. Ease the final stretch and retain a
            // small bend in the airborne leg, without extending into turf.
            float length = MathF.Sqrt(back*back+down*down);
            if (length > .775f) length = .775f + .07f*MathF.Tanh((length-.775f)/.07f);
            float bend = MathF.Acos(Math.Clamp((length*length-.43f*.43f-.42f*.42f)/(.86f*.42f),-1,1));
            float swing = MathF.Atan2(.42f*MathF.Sin(bend),.43f+.42f*MathF.Cos(bend));
            float pitch = -(MathF.Atan2(back,down) + swing)/Rad;
            Local[hip] = new Rotation(pitch,0,local);
            Local[hip+1] = new Rotation(bend/Rad);
            Local[hip+2] = new Rotation(-pitch-bend/Rad + 16*pose.Power,0,-roll*(1-pose.Power)*(1-fold));
        }
    }
}
