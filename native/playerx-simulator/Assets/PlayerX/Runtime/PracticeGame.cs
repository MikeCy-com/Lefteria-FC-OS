using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using FingerTouch = UnityEngine.InputSystem.EnhancedTouch.Touch;

namespace PlayerX.Practice
{
    public sealed partial class PracticeGame : MonoBehaviour
    {
        [SerializeField, Tooltip("Optional reviewed PlayerX Humanoid prefab. Leave empty for the native academy squad.")]
        private PlayerAppearance reviewedOutfield;
        private readonly Session game = new Session();
        private readonly Hud hud = new Hud();
        private readonly ShotButton shot = new ShotButton();
        private MatchView view;
        private const int NoPointer = -2, MousePointer = -1, KeyShot = -3;
        private int stick = NoPointer, look = NoPointer;
        private Vector2 travel;
        private bool eye, closeReplay, paused, unfocused, credits;
        private Kick kick;
        private int target;
        private bool replay, reset, changeView, cut, changeLight, changeQuality;

#if UNITY_EDITOR
        internal static System.Func<FootballTakes> LoadTakes { get; set; }
        internal static System.Action<PracticeGame> StartCheck { get; set; }
        internal PlaySequence Review { get; private set; }
        internal int HudFrame { get; private set; } = -1;
        internal MatchView View => view;
        internal PlayerAppearance ReviewedOutfield => reviewedOutfield;
        private System.Action stopCheck;
        private Lighting originalLight;

        internal void BeginReview(PlaySequence sequence, System.Action stop)
        {
            Cancel();
            originalLight = view.Conditions;
            Review = sequence;
            stopCheck = stop;
        }

        internal void EndReview()
        {
            stopCheck = null;
            Review = null;
            Cancel();
            view.Conditions = originalLight;
            if (isActiveAndEnabled) view.Draw(game, eye, game.CameraYaw, closeReplay);
        }
#endif

        private void Awake()
        {
#if UNITY_EDITOR
            view = new MatchView(transform, LoadTakes?.Invoke(), reviewedOutfield);
#else
            view = new MatchView(transform, reviewedOutfield: reviewedOutfield);
#endif
            const string preference = "PlayerX.Practice.Quality";
            int stored = PlayerPrefs.GetInt(preference,0);
            SetQuality(stored >= 0 && stored <= (int)VisualMode.Ultra ? (VisualMode)stored : VisualMode.Auto);
            view.Draw(game, false, 0);
        }

        private void SetQuality(VisualMode mode)
        {
            view.Configure(mode);
            if (view.Budget.MobileFrames > 0) Application.targetFrameRate = view.Budget.MobileFrames;
        }

        private void OnEnable() => EnhancedTouchSupport.Enable();

        private void OnDisable()
        {
            Cancel();
            EnhancedTouchSupport.Disable();
        }

        private void OnDestroy() { arena?.Dispose(); view?.Dispose(); }
        private void OnApplicationPause(bool value) { paused = value; Cancel(); }
        private void OnApplicationFocus(bool value) { unfocused = !value; Cancel(); }

        private void Cancel()
        {
#if UNITY_EDITOR
            stopCheck?.Invoke();
#endif
            CloseWeekly();
            stick = look = NoPointer;
            travel = Vector2.zero;
            shot.Cancel();
            game.Interrupt();
            match?.ClearInput();
            if (match != null) matchPaused = true;
        }

        private void Update()
        {
            // A paused final frame must still lose a withdrawn or expired sponsor.
            // These calls do not poll, rotate, advance the match or redraw the pitch.
            if (unfocused || paused || credits || choosing || weeklyOpen || waitForRelease || matchPaused ||
                match?.Finished == true || (match == null && game.WaitingForNeutral))
            {
                view?.RefreshStillSigns();
                arena?.RefreshStillSigns();
            }
            if (unfocused || paused) return;
            hud.Layout();
#if UNITY_EDITOR
            if (Review == null && !credits && HandleMatch()) return;
#else
            if (!credits && HandleMatch()) return;
#endif
            Keyboard keys = Keyboard.current;
            bool Held(Key key) => keys != null && keys[key].isPressed;
            bool Press(Key key) => keys != null && keys[key].wasPressedThisFrame;
#if UNITY_EDITOR
            if (!credits && Review == null && Press(Key.F8)) StartCheck?.Invoke(this);
            if (Review != null)
            {
                if (Press(Key.Escape)) { stopCheck(); return; }
                try
                {
                    Review.Step();
                    var session = Review.Game;
                    view.Conditions = Review.Light;
                    view.Draw(session, Review.Eye, session.CameraYaw, session.Watching, keeperReview:Review.IsKeeper,
                              receiverReview:Review.FollowReceiver ? Review.Actor : -1, receiverOffset:Review.ReceiverOffset);
                }
                catch { stopCheck(); throw; }
                return;
            }
#endif
            float Axis(Key plus, Key minus) => (Held(plus) ? 1 : 0) - (Held(minus) ? 1 : 0);
            float dt = Mathf.Min(.2f, Time.unscaledDeltaTime);
            var touches = FingerTouch.activeTouches;
            var mouse = Mouse.current;
            bool mouseDown = mouse != null && mouse.leftButton.isPressed;
            bool anyHeld = touches.Count != 0 || mouseDown || (keys != null && keys.anyKey.isPressed);

            bool info = Press(Key.F1) || (credits && Press(Key.Escape)) ||
                (mouse != null && mouse.leftButton.wasPressedThisFrame &&
                 (credits || hud.Info.Contains(hud.Local(mouse.position.ReadValue()))));
            for (int i = 0; i < touches.Count && !info; i++)
                info = touches[i].began && (credits || hud.Info.Contains(hud.Local(touches[i].screenPosition)));
            if (info)
            {
                credits = !credits;
                Cancel();
                return;
            }
            if (credits) return;

            // No new capture until all old touches/keys have cleared. Replay has its own exit.
            if (game.WaitingForNeutral && !game.Watching)
            {
                game.Advance(0, default, anyHeld);
                return;
            }

            reset = Press(Key.R);
            cut = Press(Key.Z);
            changeView = Press(Key.C);
            changeLight = Press(Key.L);
            changeQuality = Press(Key.H);
            replay = Press(Key.Tab);
            target = 0;
            kick = Press(Key.Space) ? Kick.Pass : Press(Key.X) ? Kick.Cross : Kick.None;
            shot.Advance(dt);
            if (Press(Key.F) && CanShoot) shot.Press(KeyShot);
            if (keys != null && keys.fKey.wasReleasedThisFrame && shot.Release(KeyShot, false)) kick = Kick.Shot;

            for (int i = 0; i < touches.Count; i++)
            {
                var touch = touches[i];
                Pointer(touch.touchId, hud.Local(touch.screenPosition), touch.delta.x / hud.Scale, touch.began, touch.ended,
                        touch.phase == UnityEngine.InputSystem.TouchPhase.Canceled);
            }
            if (mouse != null && (mouseDown || mouse.leftButton.wasReleasedThisFrame || mouse.leftButton.wasPressedThisFrame))
                Pointer(MousePointer, hud.Local(mouse.position.ReadValue()), mouse.delta.x.ReadValue() / hud.Scale,
                        mouse.leftButton.wasPressedThisFrame, mouse.leftButton.wasReleasedThisFrame);

            if (changeQuality)
            {
                SetQuality(VisualBudget.Next(view.Requested));
                PlayerPrefs.SetInt("PlayerX.Practice.Quality",(int)view.Requested);
            }
            if (changeLight)
                view.Conditions = view.Conditions == Lighting.Day ? Lighting.Sunset :
                                  view.Conditions == Lighting.Sunset ? Lighting.Floodlights : Lighting.Day;
            if (reset || (replay && game.CanWatch) || changeView)
            {
                if (reset) { game.Reset(); closeReplay = false; }
                else if (replay && game.CanWatch) { game.ToggleReplay(); closeReplay = game.Watching; }
                else if (game.Watching) closeReplay = !closeReplay;
                else { eye = !eye; FaceGoal(); }
                Cancel();
            }
            else
            {
                Vector2 direction = new Vector2(Axis(Key.D, Key.A) + Axis(Key.RightArrow, Key.LeftArrow),
                                                Axis(Key.W, Key.S) + Axis(Key.UpArrow, Key.DownArrow));
                bool sprint = Held(Key.LeftShift) || Held(Key.RightShift);
                if (stick != NoPointer) { direction = travel; sprint = travel.magnitude > .91f; }
                direction = Vector2.ClampMagnitude(direction, 1);
                if (eye && !closeReplay) game.CameraYaw += Axis(Key.E, Key.Q) * 2.45f * dt;
                if (!closeReplay && Press(Key.G)) FaceGoal();
                Point move = eye ? ControlView.Direction(game.CameraYaw, direction.x, direction.y)
                                 : new Point(direction.x, -direction.y);
                if (kick == Kick.Pass || kick == Kick.Cross) shot.Cancel();
                var command = new Controls(move, sprint, kick, target, -direction.y * 2.25f,
                                           eye ? game.CameraYaw : null, shot.Lift, shot.Held, cut && CanShoot && !shot.Held);
                game.Advance(dt, command, anyHeld);
                // A pass can already be queued on a sub-step when another
                // finger starts charging. Never carry that hold to a new owner.
                if (!game.Live.CanKick) shot.Cancel();
            }
            view.Draw(game, eye, game.CameraYaw, closeReplay);
        }

        private void FaceGoal() => game.CameraYaw = ControlView.GoalYaw(game.Watching ? view.Display.Ball : game.Live.Ball);

        private bool CanShoot => !game.Watching && game.Live.CanKick;

        private void Pointer(int id, Vector2 p, float dx, bool began, bool ended, bool cancelled = false)
        {
            if (began)
            {
                if (hud.Reset.Contains(p)) reset = true;
                else if (hud.Replay.Contains(p)) replay = true;
                else if (hud.Camera.Contains(p)) changeView = true;
                else if (hud.Light.Contains(p)) changeLight = true;
                else if (hud.Quality.Contains(p)) changeQuality = true;
                else if (eye && !closeReplay && view.Display.Controlled >= 0 && hud.FaceGoal.Contains(p)) FaceGoal();
                else if (hud.Map.Contains(p))
                {
                    if (!game.Watching && game.Live.CanKick && view.Display.Controlled >= 0)
                    {
                        target = hud.FindPass(view, p);
                        if (target > 0) kick = Kick.Pass;
                    }
                }
                else if (game.Watching && eye && !closeReplay && look == NoPointer) look = id;
                else if (!game.Watching && !game.Live.Finished && !game.Live.Loose)
                {
                    if (hud.Cut.Contains(p)) cut = !cancelled && CanShoot;
                    else if (hud.Pass.Contains(p)) kick = Kick.Pass;
                    else if (hud.Cross.Contains(p)) kick = Kick.Cross;
                    else if (hud.Shot.Contains(p) && CanShoot) shot.Press(id);
                    else if (stick == NoPointer && Vector2.Distance(p, hud.Stick) < 75) stick = id;
                    else if (eye && look == NoPointer) look = id;
                    else if (!eye)
                    {
                        target = hud.FindPass(view, p);
                        if (target > 0) kick = Kick.Pass;
                    }
                }
            }
            if (ended && shot.Release(id, cancelled)) kick = Kick.Shot;
            if (stick == id)
            {
                if (ended) { stick = NoPointer; travel = default; }
                else
                {
                    Vector2 drag = (p - hud.Stick) / 53;
                    travel = drag.magnitude < .12f ? default : Vector2.ClampMagnitude(new Vector2(drag.x, -drag.y), 1);
                }
            }
            if (look == id)
            {
                if (ended) look = NoPointer;
                else if (!began) game.CameraYaw += dx * .009f;
            }
        }

        private void OnGUI()
        {
            if ((view == null && arena == null) || Event.current.type != EventType.Repaint) return;
            hud.Layout();
#if UNITY_EDITOR
            if (Review != null)
            {
                hud.Draw(Review.Game, view, Review.Eye, Review.Game.CameraYaw, Vector2.zero, shot);
                HudFrame = Time.frameCount;
                return;
            }
#endif
            if (match == null) hud.Draw(game, view, eye, game.CameraYaw, travel, shot, credits);
            if (!credits) DrawMatch();
        }
    }
}
