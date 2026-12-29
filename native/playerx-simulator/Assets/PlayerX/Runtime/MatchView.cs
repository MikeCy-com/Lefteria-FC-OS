using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlayerX.Practice
{
    internal sealed class MatchView
    {
        private readonly Geometry shape = new Geometry();
        private readonly Mesh ground, players, net;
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

        public MatchView(Transform root)
        {
            material = new Material(Resources.Load<Shader>("PlayerXMatch"));
            team = new Team(root);
            ground = Layer("Academy ground", root);
            Ground.Build(shape);
            shape.Write(ground);
            net = Layer("Goal net", root);
            net.MarkDynamic();
            players = Layer("Practice", root);
            players.MarkDynamic();
            lens = new GameObject("Match camera", typeof(Camera)).GetComponent<Camera>();
            lens.transform.SetParent(root, false);
            lens.tag = "MainCamera";
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color32(159, 200, 222, 255);
            lens.nearClipPlane = .06f;
            lens.farClipPlane = 125;
        }

        private Mesh Layer(string name, Transform root)
        {
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(root, false);
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;
            var mesh = new Mesh { name = name };
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            return mesh;
        }

        public void Dispose()
        {
            team.Dispose();
            Object.Destroy(ground);
            Object.Destroy(net);
            Object.Destroy(players);
            Object.Destroy(material);
        }

        private static Vector3 World(Point p) => new Vector3(p.X, 0, -p.Y);

        public void Draw(Session game, bool firstPerson, float yaw, bool closeReplay = false)
        {
            CloseReplay = game.Watching && closeReplay;

            Frame a = game.From, b = game.To;
            float t = game.Blend;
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
            Keeper goalie = Keeper.Between(a.Keeper, b.Keeper, t);
            KeeperPosition = new Vector3(Keeper.Line, 0, -goalie.Y);
            FrameCamera(firstPerson, yaw, tracking);
            Vector3 eye = lens.transform.position;
            bool Close(Vector3 point) => (firstPerson || tracking) && (point - eye).sqrMagnitude < 12f * 12f;
            for (int i = 0; i < Pitch.Count; i++)
            {
                bool hidden = firstPerson && i == Display.Controlled;
                team.Outfield(i, positions[i], a, b, t, hidden, Close(positions[i]));
                if (!hidden) shape.Hoop(positions[i] + Vector3.up * .017f, 0, .386f, 0x175137, .66f);
            }
            team.Goalkeeper(KeeperPosition, goalie, Close(KeeperPosition));
            shape.Hoop(KeeperPosition + Vector3.up * .017f, 0, .43f, 0x175137, .8f);
            if (!firstPerson && !CloseReplay && Display.Controlled >= 0)
                shape.Hoop(positions[Display.Controlled] + Vector3.up * .027f, .52f, .61f, Ground.Lime);
            shape.Hoop(new Vector3(Ball.x, .021f, Ball.z), 0, .146f, 0x143d2b, .8f);
            shape.Football(Ball, new Quaternion(spin.X, spin.Y, spin.Z, spin.W));
            shape.Write(players);
        }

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
            float half = Mathf.Max(14.5f, 21f / lens.aspect);
            lens.orthographic = true;
            lens.orthographicSize = half;
            Vector3 centre = new Vector3(16, 0, -Pitch.Width / 2);
            lens.transform.position = centre + new Vector3(0, 29, -19);
            lens.transform.LookAt(centre);
        }
    }
}
