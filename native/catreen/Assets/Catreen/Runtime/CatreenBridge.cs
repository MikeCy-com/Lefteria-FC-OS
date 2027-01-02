using UnityEngine;
using UnityEngine.Rendering;

namespace Catreen.Presentation
{
    // The host owns speech, permissions and the AI. This scene owns only a reviewed visual.
    public sealed class CatreenBridge : MonoBehaviour
    {
        public CatreenAvatarDefinition Definition;
        public RuntimeAnimatorController Controller;
        private readonly PresentationState state = new PresentationState();
        private Transform avatar;
        private Animator animator;
        private Camera view;
        private SkinnedMeshRenderer mouth, eyes;
        private int jawIndex = -1, leftBlinkIndex = -1, rightBlinkIndex = -1;
        private readonly int[] visemeIndices = new int[5];
        private float entryTime, jawWeight, nextBlink = 3.1f, blinkStarted = -1;
        private string animationState = "";
        private bool walking;
        private float lastEnvelope;

        private void Awake()
        {
            Application.runInBackground = false;
            QualitySettings.vSyncCount = 0;
            if (!Definition || !Definition.AvatarPrefab || !Controller)
            {
                enabled = false;
                Debug.LogError("Catreen has no reviewed avatar definition.");
                return;
            }
            avatar = Instantiate(Definition.AvatarPrefab).transform;
            avatar.name = "CatreenVisual";
            avatar.position = Vector3.zero;
            avatar.rotation = Quaternion.identity;
            animator = avatar.GetComponent<Animator>();
            if (!animator || !animator.isHuman)
            {
                avatar.gameObject.SetActive(false);
                enabled = false;
                Debug.LogError("Catreen requires the reviewed Humanoid rig.");
                return;
            }
            animator.runtimeAnimatorController = Controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullCompletely;
            mouth = Definition.Renderer(avatar, Definition.JawRendererPath);
            eyes = Definition.Renderer(avatar, Definition.BlinkRendererPath);
            jawIndex = Index(mouth, Definition.JawBlendShape);
            visemeIndices[0] = Index(mouth, Definition.VisemeA);
            visemeIndices[1] = Index(mouth, Definition.VisemeE);
            visemeIndices[2] = Index(mouth, Definition.VisemeI);
            visemeIndices[3] = Index(mouth, Definition.VisemeO);
            visemeIndices[4] = Index(mouth, Definition.VisemeU);
            leftBlinkIndex = Index(eyes, Definition.LeftBlinkBlendShape);
            rightBlinkIndex = Index(eyes, Definition.RightBlinkBlendShape);
            view = new GameObject("CatreenCamera").AddComponent<Camera>();
            view.orthographic = false;
            view.fieldOfView = 32;
            view.nearClipPlane = .1f;
            view.farClipPlane = 12;
            view.transform.position = new Vector3(0, 1.05f, 4);
            view.transform.LookAt(new Vector3(0, 1.05f, 0));
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(.035f, .045f, .06f, 1);
            view.allowHDR = false;
            view.allowMSAA = false;
            var key = new GameObject("CatreenKey").AddComponent<Light>();
            key.type = LightType.Directional;
            key.transform.rotation = Quaternion.Euler(35, -150, 0);
            key.intensity = 1.05f;
            key.shadows = LightShadows.None;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.43f, .46f, .52f);
            Visibility();
        }

        // The host sends only bounded presentation state and timed viseme weights.
        public void ApplyState(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > PresentationState.MaximumMessageCharacters) return;
            FrameMessage message;
            try { message = JsonUtility.FromJson<FrameMessage>(json); }
            catch { return; }
            bool wasVisible = state.Visible, wasReduced = state.ReducedMotion, wasSpeaking = state.Speaking;
            if (!state.Accept(message)) return;
            lastEnvelope = Time.unscaledTime;
            if ((!state.Visible && wasVisible) || (state.ReducedMotion && !wasReduced))
            {
                walking = false;
                if (avatar) avatar.localPosition = Vector3.zero;
                ResetFace();
            }
            if (!state.Speaking && wasSpeaking) ResetMouth();
            if (wasVisible != state.Visible || wasReduced != state.ReducedMotion || wasSpeaking != state.Speaking)
                Visibility();
        }

        public void Enter(string command)
        {
            if (!state.Enter(command) || !avatar) return;
            walking = true;
            entryTime = Time.unscaledTime;
            avatar.localPosition = new Vector3(0, 0, -.5f);
            Visibility();
            Play("Walk");
        }

        private void Visibility()
        {
            if (!view || !avatar || !animator) return;
            view.enabled = state.Visible;
            animator.enabled = state.Visible && !state.ReducedMotion;
            Application.targetFrameRate = !state.Visible ? 1 : state.ReducedMotion ? 5 :
                state.Speaking || walking ? 30 : 15;
            OnDemandRendering.renderFrameInterval = 1;
            if (state.ReducedMotion && state.Visible)
            {
                animator.enabled = true;
                animator.Play("Idle", 0, 0);
                animator.Update(0);
                animator.enabled = false;
                animationState = "";
            }
        }

        private void Update()
        {
            if (!state.Visible || !avatar || !animator) return;
            float now = Time.unscaledTime;
            if (walking)
            {
                float progress = Mathf.Clamp01((now - entryTime) / 1.6f);
                avatar.localPosition = new Vector3(0, 0, Mathf.Lerp(-.5f, 0, progress));
                if (progress >= 1) { walking = false; Visibility(); }
            }
            if (!state.ReducedMotion)
                Play(walking ? "Walk" : state.Speaking ? "Talk" : "Idle");
        }

        private void LateUpdate()
        {
            if (!state.Visible || !avatar) return;
            float now = Time.unscaledTime;
            if (!state.ReducedMotion) Blink(now);
            bool freshSpeech = state.Speaking && now - lastEnvelope <= .3f;
            float target = freshSpeech ? state.Jaw * 72 : 0;
            jawWeight = Mathf.MoveTowards(jawWeight, target, Time.unscaledDeltaTime * 700);
            Set(mouth, jawIndex, jawWeight);
            Set(mouth, visemeIndices[0], freshSpeech ? state.VisemeA * 100 : 0);
            Set(mouth, visemeIndices[1], freshSpeech ? state.VisemeE * 100 : 0);
            Set(mouth, visemeIndices[2], freshSpeech ? state.VisemeI * 100 : 0);
            Set(mouth, visemeIndices[3], freshSpeech ? state.VisemeO * 100 : 0);
            Set(mouth, visemeIndices[4], freshSpeech ? state.VisemeU * 100 : 0);
        }

        private void Play(string target)
        {
            if (animationState == target || !animator || !animator.enabled) return;
            animator.CrossFadeInFixedTime(target, .18f);
            animationState = target;
        }

        private void Blink(float now)
        {
            if (blinkStarted < 0 && now >= nextBlink) blinkStarted = now;
            if (blinkStarted < 0) return;
            float elapsed = now - blinkStarted;
            float weight = elapsed < .22f ? Mathf.Sin(elapsed / .22f * Mathf.PI) * 100 : 0;
            Set(eyes, leftBlinkIndex, weight);
            Set(eyes, rightBlinkIndex, weight);
            if (elapsed >= .22f) { blinkStarted = -1; nextBlink = now + 3.1f; }
        }

        private void ResetMouth()
        {
            jawWeight = 0;
            Set(mouth, jawIndex, 0);
            for (int i = 0; i < visemeIndices.Length; i++) Set(mouth, visemeIndices[i], 0);
        }

        private void ResetFace()
        {
            ResetMouth();
            blinkStarted = -1;
            Set(eyes, leftBlinkIndex, 0);
            Set(eyes, rightBlinkIndex, 0);
        }

        private void OnDisable() { ResetFace(); if (view) view.enabled = false; }
        private static int Index(SkinnedMeshRenderer renderer, string name) =>
            renderer && renderer.sharedMesh ? renderer.sharedMesh.GetBlendShapeIndex(name) : -1;
        private static void Set(SkinnedMeshRenderer renderer, int index, float value)
        { if (renderer && index >= 0) renderer.SetBlendShapeWeight(index, value); }
    }
}