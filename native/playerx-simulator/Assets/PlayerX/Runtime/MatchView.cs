using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlayerX.Practice
{
    internal enum DetailView { Head, Hand, Stride, Profile }

    internal sealed class MatchView : System.IDisposable
    {
        private readonly Geometry shape = new Geometry();
        private readonly ViewAssets assets = new ViewAssets();
        private readonly Transform pitch, football;
        private readonly Mesh markers, net, contacts;
        private readonly ModernStadium stadium;
        internal void RefreshStillSigns() => stadium.RefreshStillSigns();
        private static readonly int BallCentre = Shader.PropertyToID("_BallCentre");
        private static readonly int Key = Shader.PropertyToID("_MatchKey");
        private static readonly int Air = Shader.PropertyToID("_MatchAir");
        public Lighting Conditions { get; set; }
        internal Camera Lens => lens;
        internal VisualBudget Budget { get; private set; }
        internal VisualMode Requested { get; private set; }

        internal void Configure(VisualMode mode)
        {
            Requested = mode;
            Budget = new VisualBudget(mode,Application.isMobilePlatform,
                                      SystemInfo.systemMemorySize,SystemInfo.graphicsMemorySize);
            team.Configure(Budget);
            lens.allowMSAA = Budget.Mode != VisualMode.Performance;
            grass.anisoLevel = Budget.Silhouette ? 8 : Budget.Limbs ? 4 : 1;
        }

        private readonly Texture2D grass;
        private readonly GoalMesh cords = new GoalMesh();
        private float lastTime = -1;
        private readonly Material material;
        private readonly Camera lens;
        private readonly Vector3[] positions = new Vector3[Pitch.Count];
        private readonly Team team;
        public bool CloseReplay { get; private set; }
        public Vector3 KeeperPosition { get; private set; }
        public Frame Display { get; private set; }
        public Vector3 Ball { get; private set; }
        public Vector3 Position(int slot) => positions[slot];
        public Vector3 Label(int slot) => lens.WorldToScreenPoint(positions[slot] + Vector3.up * 2.12f);

        internal FootballTakes Takes { get; }
        internal MatchMotion.Layer Movement(int slot) => team.Movement(slot);

        public MatchView(Transform root, FootballTakes takes = null, PlayerAppearance reviewedOutfield = null)
        {
            Takes = takes ?? new FootballTakes(null, null, null);
            try
            {
                pitch = assets.Keep(new GameObject("PlayerX view")).transform;
                pitch.SetParent(root, false);
                grass = assets.Keep(new Texture2D(TurfPattern.Size, TurfPattern.Size, TextureFormat.RGBA32, true, true));
                grass.wrapMode = TextureWrapMode.Repeat;
                grass.filterMode = FilterMode.Trilinear;
                // Supply only level zero. Apply builds all smaller levels.
                grass.SetPixelData(TurfPattern.Create(), 0);
                grass.Apply(true, true);
                material = assets.Keep(new Material(Resources.Load<Shader>("PlayerXMatch")));
                material.SetTexture("_FieldTex", grass);
                team = new Team(pitch, assets, grass, takes, reviewedOutfield);

                Ground.Build(shape);
                StaticLayer("Academy ground");
                stadium = new ModernStadium(pitch, assets, material,
                    new Vector3(Pitch.Length/2,0,-Pitch.Width/2), Pitch.Length, Pitch.Width);
                shape.Football();
                football = StaticLayer("Match ball").transform;
                net = Layer("Goal net", material, out _);
                markers = Layer("Control ring", material, out _);
                var shade = assets.Keep(new Material(Resources.Load<Shader>("PlayerXContact")));
                contacts = Layer("Ground contact", shade, out _);
                net.MarkDynamic();
                markers.MarkDynamic();
                contacts.MarkDynamic();
                var cameraObject = new GameObject("Match camera");
                cameraObject.transform.SetParent(pitch, false);
                lens = cameraObject.AddComponent<Camera>();
                lens.tag = "MainCamera";
                lens.clearFlags = CameraClearFlags.SolidColor;
                lens.backgroundColor = new Color32(178, 204, 220, 255);
                lens.nearClipPlane = .06f;
                lens.farClipPlane = 320;
                Configure(VisualMode.Auto);
            }
            catch
            {
                stadium?.Dispose();
                assets.Dispose();
                throw;
            }
        }

        private MeshRenderer StaticLayer(string name)
        {
            var mesh = Layer(name, material, out var renderer);
            shape.Write(mesh);
            mesh.UploadMeshData(true);
            shape.Clear();
            return renderer;
        }

        private Mesh Layer(string name, Material surface, out MeshRenderer renderer)
        {
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(pitch, false);
            renderer = obj.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = surface;
            var mesh = assets.Keep(new Mesh { name = name });
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            return mesh;
        }

        public void Dispose() { stadium.Dispose(); assets.Dispose(); }

        private static Vector3 World(Point p) => new Vector3(p.X, 0, -p.Y);

        public void Draw(Session game, bool firstPerson, float yaw, bool closeReplay = false, int portrait = -1,
                         DetailView framing = DetailView.Head, bool keeperReview = false, int receiverReview = -1,
                         Point receiverOffset = default)
        {
            if (portrait >= 0 && (portrait > Pitch.Count || firstPerson || closeReplay))
                throw new System.ArgumentException("Use a visible subject in a dedicated camera check.");
            CloseReplay = game.Watching && closeReplay;

            Frame a = game.From, b = game.To;
            float t = game.Blend;
            var light = StadiumLight.Sample(Conditions,a,b,t);
            var key = new Vector4(light.Key.X,light.Key.Y,light.Key.Z,light.Key.W);
            var air = new Vector4(light.Air.X,light.Air.Y,light.Air.Z,light.Air.W);
            material.SetVector(Key,key);
            material.SetVector(Air,air);
            team.Illuminate(Key,key,Air,air);
            Display = t < .5f ? a : b;
            bool tracking = CloseReplay || (firstPerson && Display.Controlled < 0);
            if (tracking) firstPerson = false;
            Ball = Vector3.Lerp(World(a.Ball), World(b.Ball), t) + Vector3.up * Mathf.Lerp(a.Height, b.Height, t);
            var spin = b.SpinFrom(a, t);
            float seconds = game.NetTime;
            GoalNet impact = game.Live.Net;
            if (seconds > 0)
            {
                var point = impact.Ball(seconds);
                Ball = new Vector3(point.X, point.Y, -point.Z);
                spin = impact.Spin(game.Live.Orientation, seconds);
            }
            // Skip all cord work while the net is at rest, including replays.
            float time = seconds <= impact.Arrival || seconds >= GoalNet.Duration ? 0 : seconds;
            if (time != lastTime)
            {
                shape.Clear();
                cords.Build(shape, impact, time);
                shape.Write(net);
                lastTime = time;
            }
            shape.Clear();
            for (int i = 0; i < Pitch.Count; i++)
                positions[i] = Vector3.Lerp(World(a.Position(i)), World(b.Position(i)), t);
            KeeperPose goalie = KeeperPose.Sample(a,b,t);
            KeeperPosition = new Vector3(Keeper.Line, 0, -goalie.Centre);
            if (goalie.Held) Ball = World(goalie.Ball) + Vector3.up * goalie.Height;
            FrameCamera(firstPerson, yaw, tracking);
#if UNITY_EDITOR
            if (receiverReview >= 0 && CloseReplay)
            {
                // Look across the passing lane. Never jump between players
                // when ownership changes at the centre of the review.
                Vector3 target = positions[receiverReview] + Vector3.up*.90f;
                lens.transform.position = target + World(receiverOffset) + Vector3.up*.80f;
                lens.fieldOfView = 38;
                lens.transform.LookAt(target);
            }
            if (keeperReview && CloseReplay)
            {
                // Keep both posts in shot throughout takeoff and first contact.
                Vector3 target = new Vector3(Keeper.Line, .98f, -Pitch.Width*.5f);
                lens.transform.position = target + new Vector3(-5.6f, .8f, 0);
                lens.fieldOfView = 40;
                lens.transform.LookAt(target);
            }
#endif
            for (int i = 0; i < Pitch.Count; i++)
            {
                bool hidden = firstPerson && i == Display.Controlled;
                team.Outfield(i, positions[i], a, b, t, hidden, Ball);
            }
            team.Goalkeeper(KeeperPosition, goalie, a,b,t);
            if (portrait >= 0) team.FrameDetail(lens, portrait, framing);
            stadium.Draw(lens, portrait < 0);
            if (portrait < 0 && !firstPerson && !CloseReplay && Display.Controlled >= 0)
                shape.Hoop(positions[Display.Controlled] + Vector3.up * .027f, .52f, .61f, Ground.Lime);
            shape.Write(markers);
            football.localPosition = Ball;
            football.localRotation = new Quaternion(spin.X, spin.Y, spin.Z, spin.W);
            material.SetVector(BallCentre, football.position);
            shape.Clear();
            team.Shadows(shape, pitch, light, Budget);
            float altitude = Mathf.Max(0, Ball.y - Pitch.Radius);
            float radius = .144f + altitude * .076f;
            Vector3 cast = Ball + new Vector3(light.Cast.X,0,light.Cast.Y) * Ball.y;
            shape.Contact(cast, radius*1.38f, radius*1.19f, .73f * light.Air.W / (1 + altitude*.87f));
            if (Budget.Limbs && light.Key.W > 0)
            {
                Vector3 opposite = Ball - (cast-Ball)*.59f;
                shape.Contact(opposite,radius*1.6f,radius*1.3f,.21f*light.Key.W/(1+altitude));
            }
            shape.Contact(Ball, .14f, .125f, .66f * Mathf.Clamp01(1 - altitude * 3));
            shape.Write(contacts);
        }

#if UNITY_EDITOR
        internal (int count,int triangles) Imported => team.Imported();
        internal int VerifyPlayers(bool firstPerson)
        {
            if (lens.allowMSAA != (Budget.Mode != VisualMode.Performance) ||
                grass.anisoLevel != (Budget.Silhouette ? 8 : Budget.Limbs ? 4 : 1))
                throw new System.InvalidOperationException("Camera or grass quality did not follow the graphics profile.");
            int hidden = firstPerson && !CloseReplay && Display.Controlled >= 0 ? Display.Controlled : -1;
            return team.Validate(hidden,Budget);
        }
#endif

        private void FrameCamera(bool eye, float yaw, bool tracking)
        {
            if (tracking)
            {
                // Replays and loose-ball cutaways use recorded positions.
                // Neither changes the first-person shooting direction.
                bool released = Display.Tackler < 0 && (Display.Flying || Display.Finished || Display.Loose ||
                                Display.Event == Moment.Received || Display.Event == Moment.Recovered);
                Vector3 target = new Vector3(Ball.x, Mathf.Max(.9f, Ball.y * .72f), Ball.z);
                Vector3 offset = released ? new Vector3(-3.3f, 1.8f, -2.35f) : new Vector3(2.6f, 1.48f, -3);
                Vector3 camera = new Vector3(Ball.x, 0, Ball.z) + offset;
                camera.x = Mathf.Clamp(camera.x, 1, Pitch.GoalLine - .55f);
                camera.z = Mathf.Max(-22.8f, camera.z);
                camera.y += Mathf.Max(0, Ball.y - 1.2f) * .68f;
                Point location = new Point(camera.x, -camera.z);
                Point focus = new Point(Ball.x, -Ball.z);
                float Clearance(Vector3 player) => ControlView.Clearance(location, focus, Ball.y,
                                                                         new Point(player.x, -player.z));
                foreach (var player in positions) camera.y = Mathf.Max(camera.y, Clearance(player));
                camera.y = Mathf.Max(camera.y, Clearance(KeeperPosition));
                lens.orthographic = false;
                lens.fieldOfView = 36;
                lens.transform.position = camera;
                lens.transform.LookAt(target);
                return;
            }
            if (eye)
            {
                Vector3 look = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
                lens.orthographic = false;
                lens.fieldOfView = 81;
                lens.transform.position = positions[Display.Controlled] + Vector3.up * 1.63f - look * .51f;
                lens.transform.rotation = Quaternion.LookRotation(look - Vector3.up * .43f);
                return;
            }

            // Fit the near touchline and both goals even on a narrow desktop window.
            float half = Mathf.Max(11.25f, 17.5f / lens.aspect);
            lens.orthographic = true;
            lens.orthographicSize = half;
            Vector3 centre = new Vector3(16, 0, -Pitch.Width / 2);
            lens.transform.position = centre + new Vector3(0, 29, -19);
            lens.transform.LookAt(centre);
        }
    }
}
