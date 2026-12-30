using PlayerX.Simulation;
using UnityEngine;

namespace PlayerX.Practice
{
    // One coordinate system for the markers, touch hit tests and safe-area overlay.
    internal sealed class Hud
    {
        private const int Dark = 0x091315, Card = 0x1b2d30, Accent = Ground.Lime, White = Ground.White;
        private static readonly string[] Names = { "9", "11", "7", "10", "2", "4", "5" };
        private static readonly string[] Events = {
            "Ελεύθερο παιχνίδι", "Στην κατοχή σου", "Πάσα", "Σέντρα", "Σουτ", "Υποδοχή",
            "ΓΚΟΛ!", "Άουτ", "Αναχαίτιση", "Μπλοκάρισμα", "Διεκδίκηση", "Δεύτερη ευκαιρία"
        };
        private GUIStyle label;
        private Rect safe;
        private float width, height;
        public float Scale { get; private set; }
        public Rect Info => new Rect(10, 10, 102, 52);
        public Rect Reset => new Rect(width - 104, 10, 94, 52);
        public Rect Replay => new Rect(width - 218, 10, 108, 52);
        public Rect Camera => new Rect(width - 355, 10, 131, 52);
        public Rect Light => new Rect(width - 506, 10, 145, 52);
        public Rect Quality => new Rect(144, 73, 186, 45);
        public Rect FaceGoal => new Rect(10, 73, 128, 52);
        public Vector2 Stick => new Vector2(90, height - 90);
        public Rect Map => new Rect(width - 186, height - 126, 174, 114);
        public Rect Pass => new Rect(width - 123, height - 194, 111, 58);
        public Rect Cross => new Rect(width - 123, height - 258, 111, 58);
        public Rect Cut => new Rect(width - 240, height - 194, 111, 58);
        public Rect Shot => new Rect(width - 123, height - 322, 111, 58);

        public void Layout()
        {
            safe = Screen.safeArea;
            if (safe.width < 1 || safe.height < 1) safe = new Rect(0, 0, Screen.width, Screen.height);
            Scale = Mathf.Max(.01f, Mathf.Min(safe.width / 848, safe.height / 412));
            width = safe.width / Scale;
            height = safe.height / Scale;
        }

        public Vector2 Local(Vector2 screen) => new Vector2(screen.x - safe.xMin, safe.yMax - screen.y) / Scale;
        private Vector2 Radar(Vector3 pos) => new Vector2(Map.x + pos.x / Pitch.Length * Map.width,
                                                         Map.y - pos.z / Pitch.Width * Map.height);

        public int FindPass(MatchView view, Vector2 p)
        {
            bool map = Map.Contains(p);
            float nearest = map ? 22 : 27;
            int number = 0;
            for (int i = 0; i < Pitch.Attackers; i++)
            {
                if (i == view.Display.Controlled) continue;
                float distance = Vector2.Distance(p, map ? Radar(view.Position(i)) : Local(view.Label(i)));
                if (distance < nearest) { number = Pitch.Number(i); nearest = distance; }
            }
            return number;
        }

        private static void Fill(Rect area, int rgb, int alpha = 255)
        {
            GUI.color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, (byte)alpha);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void Text(Rect area, string value, int size, int colour = White)
        {
            label.fontSize = size;
            label.normal.textColor = new Color32((byte)(colour >> 16), (byte)(colour >> 8), (byte)colour, 255);
            GUI.Label(area, value, label);
        }

        private void Button(Rect r, string text, bool bright = false)
        {
            Fill(r, bright ? Accent : Card, 244);
            Text(r, text, 15, bright ? Dark : White);
        }

        private static void Disc(Vector2 p, float radius, int rgb, int alpha = 255)
        {
            // Small horizontal slices avoid allocations for textures on each screen resize.
            const int rows = 16;
            for (int i = 0; i < rows; i++)
            {
                float y = (2 * i + 1f) / rows - 1;
                float w = radius * Mathf.Sqrt(1 - y * y);
                Fill(new Rect(p.x - w, p.y - radius + 2 * radius * i / rows, 2 * w, 2 * radius / rows + .25f), rgb, alpha);
            }
        }

        private void Credits()
        {
            float x = (width-816)*.5f, y = (height-384)*.5f;
            Fill(new Rect(0,0,width,height), Dark, 212);
            Fill(new Rect(x,y,816,384), Card);
            Fill(new Rect(x,y,816,4), Accent);
            void Line(float top, string value, int size = 15, int tint = White) =>
                Text(new Rect(x+8,y+top,800,26), value, size, tint);

            Line(10, "PLAYERX    /    Πηγές και άδειες", 21, Accent);
            Line(42, "Infinite, 3D Head Scan by Lee Perry-Smith  ·  CC BY 3.0", 17);
            Line(62, "Morgan McGuire, Guedis Cardenas, Keijiro Takahashi  ·  github.com/keijiro/InfiniteScan", 14);
            Line(82, "Προσαρμογή ανάγλυφου προσώπου και θώρακα  ·  creativecommons.org/licenses/by/3.0/", 14);
            Line(110, "BodyParts3D, © The Database Center for Life Science licensed under CC Attribution 4.0 International", 14);
            Line(130, "dbarchive.biosciencedbc.jp  ·  Διατομές άκρων  ·  creativecommons.org/licenses/by/4.0/", 14);
            Line(158, "Κίνηση    /    Carnegie Mellon University Graphics Lab", 17);
            Line(178, "mocap.cs.cmu.edu  ·  NSF EIA-0196217  ·  BVH by Bruce Hahne", 14);
            Line(204, "Εκτιμήσεις στάσης από αγώνες    /    © 2020 SkillCorner  ·  MIT  ·  skillcorner.com", 15);
            Line(232, "Football 3 Colors by f3c  ·  CC BY 4.0  ·  creativecommons.org/licenses/by/4.0/", 15);
            Line(252, "sketchfab.com/3d-models/football-3-colors-991c204df0734daf8da4f4f9ebf74825", 14);
            Line(272, "Προσαρμογή πλέγματος και υφής, απλοποίηση, ευθυγράμμιση και κατοπτρισμός", 14);
            Button(new Rect(x+250,y+316,316,48), "Άγγιξε για επιστροφή    /    F1", true);
        }

        public void Draw(Session game, MatchView view, bool eye, float yaw, Vector2 travel, ShotButton shot,
                         bool credits = false)
        {
            label ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold,
                                                      padding = new RectOffset(0, 0, 0, 0), wordWrap = false };
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3(safe.xMin, Screen.height - safe.yMax, 0),
                                       Quaternion.identity, new Vector3(Scale, Scale, 1));
            if (credits)
            {
                Credits();
                GUI.matrix = old;
                return;
            }
            Frame frame = view.Display;
            for (int i = 0; i < Pitch.Count; i++)
            {
                if (view.CloseReplay || eye && i == frame.Controlled) continue;
                Vector3 worldLabel = view.Label(i);
                if (worldLabel.z < 0) continue;
                Vector2 p = Local(worldLabel);
                var r = new Rect(p.x - 12, p.y - 12, 24, 21);
                bool selected = i == frame.Controlled;
                Fill(r, selected ? Accent : Dark, 225);
                Text(r, Names[i], 13, selected ? Dark : White);
            }

            Fill(new Rect(10, 10, 290, 52), Dark, 240);
            Fill(new Rect(10, 10, 4, 52), Accent);
            Text(new Rect(18, 10, 91, 52), "PLAYERX  ·  i", 15, Accent);
            Text(new Rect(113, 10, 178, 52), game.Watching ? "Επανάληψη  ×0,5" :
                 frame.Tackler >= 0 ? "#" + Names[frame.Tackler] + "   Τάκλιν" :
                 frame.Controlled < 0 ? Events[(int)frame.Event] :
                 "#" + Names[frame.Controlled] + "   " + Events[(int)frame.Event], 15);
            string normal = eye ? "Πρώτο πρόσωπο" : "Τηλεοπτική";
            string change = eye ? "Τηλεοπτική" : "Πρώτο πρόσωπο";
            Button(Camera, game.Watching ? (view.CloseReplay ? normal : "Κοντινό") : change);
            Button(Light, view.Conditions == Lighting.Day ? "Φως ημέρας" :
                   view.Conditions == Lighting.Sunset ? "Ηλιοβασίλεμα" : "Προβολείς");
            bool auto = view.Requested == VisualMode.Auto;
            Button(Quality,view.Budget.Mode == VisualMode.Ultra ? (auto ? "Αυτόμ. · Ultra" : "Γραφικά · Ultra") :
                   view.Budget.Mode == VisualMode.Performance ? (auto ? "Αυτόμ. · Απόδοση" : "Γραφικά · Απόδοση") :
                   (auto ? "Αυτόμ. · Ισορροπία" : "Γραφικά · Ισορροπία"));
            if (game.CanWatch) Button(Replay, game.Watching ? "Επιστροφή" : "Επανάληψη", game.Watching);
            else Text(Replay, "4 v 3 + Τ/Φ", 14);
            Button(Reset, "Από αρχή", !game.Watching && game.Live.Finished);
            if (eye && !view.CloseReplay && frame.Controlled >= 0) Button(FaceGoal, "Προς το τέρμα");

            if (game.Watching)
            {
                Fill(new Rect(20, height - 32, width - 235, 6), Dark);
                Fill(new Rect(20, height - 32, (width - 235) * game.Progress, 6), Accent);
            }
            else if (!game.Live.Finished && !game.Live.Loose)
            {
                Disc(Stick, 67, Dark, 155);
                Disc(Stick, 49, Card, 150);
                Disc(Stick + new Vector2(travel.x, -travel.y) * 46, 22, Accent, 230);
                if (game.Live.CanKick && !shot.Held)
                {
                    int step = game.Live.DuelAt(game.Live.Controlled).CutTick;
                    Button(Cut, step == 0 ? "Τρίπλα" : step <= 8 ? "Προσποίηση" : "Επαναφορά", step > 0 && step <= 8);
                }
                Button(Pass, "Πάσα", true);
                Button(Cross, "Σέντρα");
                Button(Shot, shot.Held ? "Ύψος" : "Σουτ");
                if (shot.Held)
                {
                    Fill(new Rect(Shot.x + 7, Shot.yMax - 10, Shot.width - 14, 4), Dark);
                    Fill(new Rect(Shot.x + 7, Shot.yMax - 10, (Shot.width - 14) * shot.Lift, 4),
                         shot.Lift >= .61f ? 0xff755f : Accent);
                }
                if (!Application.isMobilePlatform)
                {
                    Rect keys = new Rect((width - 452) / 2, height - 39, 452, 29);
                    Fill(keys, Dark, 206);
                    Text(keys, eye ? "WASD  ·  Q/E  Στροφή  ·  G  Τέρμα  ·  Z  Τρίπλα  ·  Space/X/F" :
                         "WASD  ·  Shift  ·  Z  Τρίπλα  ·  Space  Πάσα  ·  X  Σέντρα  ·  F  Σουτ", 13);
                }
            }
            DrawMap(view, eye && !view.CloseReplay, yaw);
            GUI.matrix = old;
        }

        private void DrawMap(MatchView view, bool eye, float yaw)
        {
            Rect r = Map;
            Fill(r, White, 155);
            Fill(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), 0x123b2c, 210);
            Fill(new Rect(r.center.x, r.y, 1, r.height), White, 126);
            Fill(new Rect(r.xMax - 3, r.center.y - 14, 4, 28), Accent);
            for (int i = 0; i < Pitch.Count; i++)
            {
                Vector2 p = Radar(view.Position(i));
                bool own = i == view.Display.Controlled;
                var marker = new Rect(p.x - 8, p.y - 8, 16, 16);
                Fill(marker, own ? Accent : i < Pitch.Attackers ? White : 0xff755f);
                Text(marker, Names[i], 11, Dark);
                if (eye && own)
                    Disc(p + new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw)) * 13, 3, Accent);
            }
            Vector2 keeper = Radar(view.KeeperPosition);
            Fill(new Rect(keeper.x - 6, keeper.y - 6, 12, 12), 0x53d5ff);
            Vector2 ball = Radar(view.Ball);
            Disc(ball + new Vector2(0, -6), 3.8f, 0xffde68);
        }
    }
}
