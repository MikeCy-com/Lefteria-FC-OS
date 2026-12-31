using System;
using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace PlayerX.Practice
{
    // One manually evaluated Mecanim graph per visible player. It consumes two
    // recorded frames, never Time.deltaTime, root motion or physics callbacks.
    [DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    public sealed class PlayerAnimationController : MonoBehaviour
    {
        internal const string Lateral = "VelocityX", Longitudinal = "VelocityZ";
        internal const string State = "Locomotion";
        internal static readonly string[] Names = { "Idle", "Walk", "Jog", "Sprint", "Strafe left", "Strafe right" };
        internal static readonly Vector2[] Directions = {
            Vector2.zero, new Vector2(0,1.5f), new Vector2(0,3.8f), new Vector2(0,7.5f),
            new Vector2(-3,0), new Vector2(3,0)
        };
        // Same order as the PlayerX contact/shadow rig. The source rig remains
        // authoritative for tackles, trapping a high pass and a swinging boot.
        private static readonly HumanBodyBones[] Joints = {
            HumanBodyBones.Hips, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
            HumanBodyBones.Spine, HumanBodyBones.LeftEye, HumanBodyBones.RightEye,
            HumanBodyBones.LeftIndexDistal, HumanBodyBones.RightIndexDistal,
            HumanBodyBones.LeftThumbDistal, HumanBodyBones.RightThumbDistal,
            HumanBodyBones.LeftToes, HumanBodyBones.RightToes
        };
        private static readonly int Run = Animator.StringToHash("Base Layer." + State);
        private static readonly int X = Animator.StringToHash(Lateral), Z = Animator.StringToHash(Longitudinal);

        private Animator animator;
        private PlayableGraph graph;
        private AnimatorControllerPlayable controller;
        private Transform[] guide;
        internal readonly Transform[] Bones = new Transform[Joints.Length];
        private Vector3 sight, normal, origin;
        private Quaternion lean;
        private float footWeight, handWeight;
        private bool solved;
        internal bool Solved => solved;

        internal static void CheckClips(AnimationClip[] clips)
        {
            if (clips.Length != Names.Length) throw new InvalidOperationException("Expected six locomotion clips.");
            for (int i = 0; i < clips.Length; ++i)
            {
                var clip = clips[i];
                if (!clip || !clip.humanMotion || clip.empty || !clip.isLooping || clip.length < .1f ||
                    clip.averageSpeed.magnitude > .05f || Mathf.Abs(clip.averageAngularSpeed) > .05f ||
                    clip.events.Length != 0)
                    throw new InvalidOperationException("Use in-place, looping Humanoid clips without Animation Events.");
                for (int j = 0; j < i; ++j)
                    if (clips[j] == clip) throw new InvalidOperationException("Use distinct clips for each motion.");
            }
        }

        internal void Bind()
        {
            animator = GetComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            for (int i = 0; i < Joints.Length; ++i)
            {
                var bone = animator.GetBoneTransform(Joints[i]);
                if (!bone || !bone.IsChildOf(transform)) throw new InvalidOperationException("Missing mapped " + Joints[i]);
                Bones[i] = bone;
            }
            bool x = false, z = false;
            foreach (var parameter in animator.parameters)
            {
                if (parameter.type != AnimatorControllerParameterType.Float) continue;
                x |= parameter.nameHash == X;
                z |= parameter.nameHash == Z;
            }
            if (!x || !z || animator.layerCount != 1 || !animator.HasState(0, Run))
                throw new InvalidOperationException("Use the PlayerX locomotion Blend Tree with IK Pass.");
            var asset = animator.runtimeAnimatorController;
            animator.runtimeAnimatorController = null;
            graph = PlayableGraph.Create("PlayerX locomotion");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            controller = AnimatorControllerPlayable.Create(graph, asset);
            var output = AnimationPlayableOutput.Create(graph, "Body", animator);
            output.SetSourcePlayable(controller);
            graph.Play();
        }

        // Reconstruct damping over the recorded interval rather than accumulating
        // the previous display state. Normalising the response makes t=1 of this
        // interval equal t=0 of the next, including after a replay seek.
        private static Vector3 Damped(Vector3 a, Vector3 b, float t)
        {
            if (t <= 0) return a;
            if (t >= 1) return b;
            Vector3 rate = Vector3.zero;
            const float smooth = .045f;
            Vector3 sample = Vector3.SmoothDamp(a, b, ref rate, smooth, Mathf.Infinity, Pitch.Step*t);
            rate = Vector3.zero;
            float end = Vector3.SmoothDamp(Vector3.zero, Vector3.one, ref rate, smooth, Mathf.Infinity, Pitch.Step).x;
            return a + (sample-a) / end;
        }

        internal bool Sample(Frame a, Frame b, float t, int slot, Transform[] contactRig,
                             Vector3 centre, Vector3 ball, Quaternion rotation)
        {
            if (!graph.IsValid() || !isActiveAndEnabled || !animator || !animator.enabled) return false;
            transform.SetPositionAndRotation(centre, rotation);
            origin = centre;
            normal = rotation * Vector3.up;
            sight = ball;
            guide = contactRig;
            var from = new HumanoidMotion(a, slot);
            var to = new HumanoidMotion(b, slot);
            var v = Damped(new Vector3(from.Right,from.Lean,from.Forward),
                           new Vector3(to.Right,to.Lean,to.Forward),t);
            controller.SetFloat(X, v.x);
            controller.SetFloat(Z, v.z);
            lean = Quaternion.Slerp(Quaternion.identity,
                Quaternion.AngleAxis(-Mathf.Sign(v.y)*8, rotation*Vector3.forward), Mathf.Abs(v.y)/8);
            float blend = Mathf.SmoothStep(0,1,t);
            footWeight = Mathf.Lerp(from.Feet,to.Feet,blend);
            handWeight = Mathf.Lerp(from.Arms,to.Arms,blend);
            float cycle = Mathf.Lerp(from.Cycle,to.Cycle,t);
            float rest = 1-Mathf.SmoothStep(0,1,Mathf.Clamp01(v.sqrMagnitude/.25f));
            cycle += rest*.13f*Mathf.Sin(Mathf.Lerp(a.Tick,b.Tick,t)*Pitch.Step*2.7f);
            solved = false;
            controller.Play(Run,0,Mathf.Repeat(cycle,1));
            graph.Evaluate(0);
            return solved;
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || !graph.IsValid()) return;
            animator.bodyRotation = lean * animator.bodyRotation;
            if (guide != null)
            {
                // Carry the measured knee flexion into the reach without shifting
                // the player's position in the simulation or overriding root motion.
                float drop = .925f*guide[0].lossyScale.y - Vector3.Dot(guide[0].position-origin,normal);
                animator.bodyPosition -= normal*(handWeight*Mathf.Clamp(drop,0,.24f));
                animator.SetIKHintPositionWeight(AvatarIKHint.LeftKnee,footWeight);
                animator.SetIKHintPositionWeight(AvatarIKHint.RightKnee,footWeight);
                animator.SetIKHintPosition(AvatarIKHint.LeftKnee,guide[9].position);
                animator.SetIKHintPosition(AvatarIKHint.RightKnee,guide[12].position);
            }
            var delta = sight - (guide == null ? origin + normal*1.6f : guide[1].position);
            float gaze = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.65f,.2f,Vector3.Dot(transform.forward,delta.normalized)));
            animator.SetLookAtWeight(.68f*gaze, .06f, .52f, .86f, .62f);
            animator.SetLookAtPosition(sight);
            Foot(AvatarIKGoal.LeftFoot,10,animator.leftFeetBottomHeight);
            Foot(AvatarIKGoal.RightFoot,13,animator.rightFeetBottomHeight);
            if (guide != null)
            {
                animator.SetIKPositionWeight(AvatarIKGoal.LeftHand,handWeight);
                animator.SetIKPositionWeight(AvatarIKGoal.RightHand,handWeight);
                animator.SetIKPosition(AvatarIKGoal.LeftHand,guide[4].position);
                animator.SetIKPosition(AvatarIKGoal.RightHand,guide[7].position);
            }
            solved = true;
        }

        private void Foot(AvatarIKGoal goal, int index, float sole)
        {
            // The stadium is a rendered plane, not a collider. Work in metres
            // against its actual normal, without hitting the other player's boot.
            Vector3 p = animator.GetIKPosition(goal);
            Quaternion q = animator.GetIKRotation(goal);
            float distance = Vector3.Dot(p-origin,normal) - sole;
            float plant = HumanoidMotion.Plant(distance);
            Vector3 grounded = p-normal*distance;
            var flat = Quaternion.FromToRotation(q*Vector3.up, normal)*q;
            float reach = guide == null ? 0 : footWeight;
            if (reach > 0)
            {
                Transform foot = guide[index];
                // Preserve both the lift and the instep of the measured action.
                Vector3 target = foot.position + normal*(sole-.075f*foot.lossyScale.y);
                target += normal*Mathf.Max(0,sole-Vector3.Dot(target-origin,normal));
                grounded = Vector3.Lerp(Vector3.Lerp(p,grounded,plant),target,reach);
                flat = Quaternion.Slerp(Quaternion.Slerp(q,flat,plant),foot.rotation,reach);
            }
            float weight = reach > 0 ? 1 : plant;
            animator.SetIKPositionWeight(goal, weight);
            animator.SetIKRotationWeight(goal, weight);
            animator.SetIKPosition(goal,grounded);
            animator.SetIKRotation(goal,flat);
        }

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
