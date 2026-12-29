using PlayerX.Simulation;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlayerX.Practice
{
    internal sealed class MatchView
    {
        private readonly Geometry shape = new Geometry();
        private readonly Mesh ground, players;
        private readonly Material material;
        private readonly Camera lens;
        private readonly Vector3[] positions = new Vector3[Pitch.Count];
        private readonly int[] skin = { 0xc98d68, 0x995937, 0xa96448, 0xe9b58e, 0x995937, 0xe5a075, 0x8c4f39 };
        public Frame Display { get; private set; }
        public Vector3 Ball { get; private set; }
        public Vector3 Position(int slot) => positions[slot];
        public Vector3 Label(int slot) => lens.WorldToScreenPoint(positions[slot] + Vector3.up * 2.12f);

        public MatchView(Transform root)
        {
            material = new Material(Resources.Load<Shader>("PlayerXMatch"));
            ground = Layer("Academy ground", root);
            Ground.Build(shape);
            shape.Write(ground);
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
            Object.Destroy(ground);
            Object.Destroy(players);
            Object.Destroy(material);
        }

        private static Vector3 World(Point p) => new Vector3(p.X, 0, -p.Y);

        public void Draw(Session game, bool firstPerson, float yaw)
        {
            Frame a = game.From, b = game.To;
            float t = game.Blend;
            Display = t < .5f ? a : b;
            float tick = Mathf.Lerp(a.Tick, b.Tick, t);
            Ball = Vector3.Lerp(World(a.Ball), World(b.Ball), t) + Vector3.up * Mathf.Lerp(a.Height, b.Height, t);
            shape.Clear();
            for (int i = 0; i < Pitch.Count; i++)
            {
                positions[i] = Vector3.Lerp(World(a.Position(i)), World(b.Position(i)), t);
                if (firstPerson && i == Display.Controlled) continue;
                Vector3 velocity = Vector3.Lerp(World(a.Velocity(i)), World(b.Velocity(i)), t);
                Vector3 heading = velocity.sqrMagnitude > .06f ? velocity.normalized :
                    i < Pitch.Attackers ? Vector3.right : Vector3.left;
                bool kicking = Display.Flying && i == Display.Controlled;
                float age = tick - Display.EventTick;
                float strike = kicking ? Mathf.Sin(Mathf.Clamp01(age / 5f) * Mathf.PI) : 0;
                if (kicking && age < 5)
                {
                    Vector3 towards = Ball - positions[i];
                    towards.y = 0;
                    if (towards.sqrMagnitude > .01f) heading = towards.normalized;
                }
                Athlete(i, heading, velocity.magnitude, tick, strike);
            }
            if (!firstPerson) shape.Hoop(positions[Display.Controlled] + Vector3.up * .027f, .52f, .61f, Ground.Lime);
            shape.Hoop(new Vector3(Ball.x, .021f, Ball.z), 0, .146f, 0x143d2b, .8f);
            Vector3 up = Vector3.up;
            shape.Section(Ball - up * .105f, Ball - up * .05f, .04f, .101f, Ground.White);
            shape.Section(Ball - up * .05f, Ball + up * .05f, .101f, .101f, Ground.White);
            shape.Section(Ball + up * .05f, Ball + up * .105f, .101f, .04f, Ground.White);
            float roll = (Ball.x + Ball.z) / Pitch.Radius;
            Vector3 axis = new Vector3(Mathf.Sin(roll), Mathf.Cos(roll), 0);
            shape.Section(Ball - axis * .112f, Ball + axis * .112f, .043f, .043f, Ground.Ink);
            shape.Write(players);
            FrameCamera(firstPerson, yaw);
        }

        private void FrameCamera(bool eye, float yaw)
        {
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

        private void Athlete(int slot, Vector3 forward, float speed, float tick, float strike)
        {
            const int dark = 0x14202c;
            int jersey = slot < Pitch.Attackers ? 0x68f932 : 0xff694e;
            int shorts = slot < Pitch.Attackers ? dark : 0x7d2530;
            Vector3 foot = positions[slot], up = Vector3.up, side = Vector3.Cross(up, forward);
            float phase = tick * .52f + slot * 1.4f, travel = Mathf.Clamp01(speed / 5.2f);
            float lean = .1f * travel;
            Vector3 hip = foot + up * (.90f + Mathf.Abs(Mathf.Sin(phase)) * travel * .046f);
            Vector3 shoulder = hip + up * .52f + forward * lean;
            Vector3 head = shoulder + up * .215f + forward * .025f;
            shape.Hoop(foot + up * .017f, 0, .386f, 0x175137, .66f);
            shape.Section(hip - up * .11f, hip + up * .08f, .164f, .148f, shorts);
            shape.Section(hip + up * .055f, shoulder, .155f, .207f, jersey);
            shape.Section(shoulder, shoulder + up * .083f, .203f, .072f, jersey);
            shape.Section(shoulder + up * .061f, head, .070f, .078f, skin[slot]);
            shape.Section(head - up * .088f, head + up * .094f, .103f, .129f, skin[slot]);
            shape.Section(head + up * .065f, head + up * .162f, .137f, .087f, 0x33231e);

            for (int s = -1; s <= 1; s += 2)
            {
                float swing = Mathf.Sin(phase) * travel * s;
                Vector3 joint = hip + side * (.098f * s);
                float kick = s > 0 ? strike : 0;
                Vector3 knee = joint - up * .42f + forward * (.055f + swing * .18f + kick * .2f);
                Vector3 ankle = foot + side * (.126f * s) + forward * (.32f * swing + kick * .5f)
                                + up * (.107f + .185f * Mathf.Max(0, -swing) + kick * .16f);
                Vector3 mid = Vector3.Lerp(joint, knee, .54f);
                shape.Section(joint, mid, .107f, .09f, shorts);
                shape.Section(mid, knee, .085f, .064f, skin[slot]);
                shape.Section(knee, ankle, .068f, .042f, Ground.White);
                shape.Section(ankle - up * .04f - forward * .04f, ankle - up * .05f + forward * .145f,
                              .064f, .058f, dark);
                Vector3 arm = shoulder + side * (.186f * s);
                Vector3 elbow = arm + side * (.095f * s) - up * .27f - forward * (.16f * swing);
                Vector3 hand = elbow - up * (.25f - travel * .145f) + forward * (.065f + travel * .14f - swing * .065f);
                shape.Section(arm, Vector3.Lerp(arm, elbow, .65f), .085f, .065f, jersey);
                shape.Section(Vector3.Lerp(arm, elbow, .65f), elbow, .057f, .05f, skin[slot]);
                shape.Section(elbow, hand, .05f, .036f, skin[slot]);
            }
        }
    }
}
