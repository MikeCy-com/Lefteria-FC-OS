using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using PlayerX.Practice;
using PlayerX.Simulation;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PlayerX.Editor
{
    // One command for a licensed graphics-enabled Editor. Capture the real
    // practice camera without starting a game, saving or replacing open scenes.
    public static class PracticeCapture
    {
        private const string Menu = "PlayerX/Capture visual check";
        [Serializable]
        private sealed class Report
        {
            public string utc, unity, graphics, colourSpace;
            public string scope = "Editor camera renders only. Excludes HUD, input, device builds and FPS.";
            public List<Sample> samples = new List<Sample>();
            public List<Sample> comparison = new List<Sample>();
        }

        [Serializable]
        private sealed class Sample
        {
            public string file, moment, quality;
            public int visiblePlayers, bodyTriangles, hairTriangles;
            public int width, height, tick;
            public float netSeconds, pitchFraction, contrast, centreContrast, warmFraction;
        }

        [MenuItem(Menu, true)]
        private static bool Available() => !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isCompiling && !EditorApplication.isUpdating;

        [MenuItem(Menu)]
        public static void Run()
        {
            if (!Available()) throw new BuildFailedException("Wait for Edit mode and project import to finish.");
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new BuildFailedException("PlayerX needs a graphics-enabled Editor. Omit -nographics.");
            PracticeBuild.VerifyResources();
            VerifyShaders();

            DateTime now = DateTime.UtcNow;
            var report = new Report {
                utc = now.ToString("O"), unity = Application.unityVersion,
                graphics = SystemInfo.graphicsDeviceType.ToString(), colourSpace = QualitySettings.activeColorSpace.ToString()
            };
            string folder = Path.Combine(Application.dataPath, "..", "Builds", "VisualChecks");
            string id = "PlayerX-" + now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0,8);
            string zip = Path.GetFullPath(Path.Combine(folder, id + ".zip"));
            Directory.CreateDirectory(folder);
            bool asyncCompilation = ShaderUtil.allowAsyncCompilation;
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = default;
            string temporary = zip + ".partial";
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                scene = EditorSceneManager.OpenPreviewScene(PracticeBuild.ScenePath);
                if (!scene.IsValid() || !scene.isLoaded || !EditorSceneManager.IsPreviewScene(scene))
                    throw new BuildFailedException("Cannot open a private preview of the practice scene.");
                var roots = scene.GetRootGameObjects();
                if (roots.Length != 1 || !roots[0].TryGetComponent<PracticeGame>(out var game) || !game.enabled || !game.gameObject.activeInHierarchy)
                    throw new BuildFailedException("The saved scene needs one active PracticeGame.");
                using (var view = new MatchView(game.transform))
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    view.Lens.enabled = false;
                    view.Lens.scene = scene;
                    Capture(view, report, archive);
                    VerifyShaders();
                    Write(archive, "report.json", System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(report, true)));
                    WriteNotice(archive);
                }
                File.Move(temporary, zip);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = asyncCompilation;
                if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
                if (previous.IsValid() && previous.isLoaded && previous != SceneManager.GetActiveScene())
                    SceneManager.SetActiveScene(previous);
                if (File.Exists(temporary)) File.Delete(temporary);
            }
            Debug.Log("PlayerX captured " + (report.samples.Count + report.comparison.Count) + " camera frames. " + zip);
            if (!Application.isBatchMode) EditorUtility.RevealInFinder(zip);
        }

        internal static void VerifyShaders()
        {
            foreach (var name in new[] { "PlayerXMatch", "PlayerXLed", "PlayerXContact", "PlayerXAthlete", "PlayerXSingle" })
            {
                var shader = Resources.Load<Shader>(name);
                if (!shader || !shader.isSupported || ShaderUtil.ShaderHasError(shader))
                    throw new BuildFailedException("Unsupported or failed shader " + name);
            }
        }

        internal static void VerifyViews(MatchView view)
        {
            var probe = new Session();
            for (int j = 0; j < 20; j++) probe.Advance(Pitch.Step,new Controls(new Point(1,0),true));
            void Test(bool eye, bool following, int expected)
            {
                view.Draw(probe,eye,0,following);
                if (view.CloseReplay != following || view.VerifyPlayers(eye) != expected)
                    throw new BuildFailedException("Incorrect full-detail player count.");
            }
            var saved = view.Requested;
            try
            {
                foreach (var level in new[] { VisualMode.Performance, VisualMode.Balanced, VisualMode.Ultra, VisualMode.Auto })
                {
                    view.Configure(level);
                    Test(false,false,8);
                    Test(true,false,7);
                    probe.ToggleReplay();
                    Test(true,true,8);
                    probe.ToggleReplay();
                    Test(false,false,8);
                }
            }
            finally { view.Configure(saved); }
        }

        private static void Capture(MatchView view, Report report, ZipArchive archive)
        {
            var samples = new List<byte[]>();
            void Render(string name, Session s, bool eye = false, bool close = false, int portrait = -1,
                        DetailView framing = DetailView.Head, bool comparison = false)
            {
                Camera lens = view.Lens;
                int width = eye ? 1560 : 1600, height = eye ? 720 : 900;
                var before = RenderTexture.active;
                var target = lens.targetTexture;
                var buffer = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32,
                                                         RenderTextureReadWrite.sRGB, 1);
                Texture2D image = null;
                try
                {
                    lens.targetTexture = buffer;
                    lens.aspect = width / (float)height;
                    view.Draw(s, eye, s.CameraYaw, close, portrait, framing);
                    lens.Render();
                    RenderTexture.active = buffer;
                    image = new Texture2D(width, height, TextureFormat.RGBA32, false);
                    image.ReadPixels(new Rect(0,0,width,height),0,0,false);
                    image.Apply(false, false);
                    int visible = view.VerifyPlayers(eye);
                    var sample = new Sample {
                        quality = view.Budget.Mode.ToString(), visiblePlayers = visible,
                        bodyTriangles = visible*VisualBudget.BodyTriangles, hairTriangles = visible*VisualBudget.HairTriangles,
                        file = name + ".png", width = width, height = height, tick = view.Display.Tick,
                        moment = view.Display.Event.ToString(), netSeconds = s.NetTime
                    };
                    bool skin = portrait >= 0 && framing != DetailView.Stride;
                    var scan = new CaptureScan(image.GetRawTextureData(), width, height, skin);
                    // The comparison renders the very same instant on purpose.
                    // Keep the 20 different scene checks independent of it.
                    if (!comparison)
                    {
                        foreach (var previous in samples)
                            if (!scan.Distinct(previous)) throw new BuildFailedException("Repeated frame " + name);
                        samples.Add(scan.Preview);
                    }
                    sample.pitchFraction = scan.PitchFraction;
                    sample.contrast = scan.Contrast;
                    sample.centreContrast = scan.CentreContrast;
                    sample.warmFraction = scan.WarmFraction;
                    Write(archive, sample.file, image.EncodeToPNG());
                    (comparison ? report.comparison : report.samples).Add(sample);
                }
                finally
                {
                    lens.targetTexture = target;
                    RenderTexture.active = before;
                    RenderTexture.ReleaseTemporary(buffer);
                    if (image) Object.DestroyImmediate(image);
                }
            }

            // Exercise the real bindings on this camera. Changing the quality
            // or the view must never replace a mesh or lose the keeper.
            VerifyViews(view);
            var play = new Session();
            Render("01-tv", play);
            var fixedPlay = new Session();
            for (int j = 0; j < 12; j++)
                fixedPlay.Advance(Pitch.Step,new Controls(new Point(1,-1),true));
            var userMode = view.Requested;
            try
            {
                foreach (var level in new[] { VisualMode.Performance, VisualMode.Balanced, VisualMode.Ultra })
                {
                    view.Configure(level);
                    Render("compare-" + level + "-tv",fixedPlay,comparison: true);
                    Render("compare-" + level + "-face",fixedPlay,portrait: 0,comparison: true);
                }
            }
            finally { view.Configure(userMode); }
            Render("02-first-person", play, true);
            foreach (bool cut in new[] { true, false })
            {
                var duel = new Session();
                for (int i = 0; i < 40; i++)
                    duel.Advance(Pitch.Step, new Controls(i < 12 ? new Point(1,-1) : new Point(0,-1),
                                                         true, cut: cut && i == 12));
                if (cut ? !duel.Live.CanKick : duel.Live.Tackler != 4)
                    throw new BuildFailedException("Unexpected possession before replay.");
                duel.ToggleReplay();
                for (int i = 0; i < (cut ? 40 : 36); i++) duel.Advance(Pitch.Step, default);
                Render(cut ? "03-cut" : "04-tackle", duel, close: true);
            }
            play.Advance(Pitch.Step, new Controls(default, action: Kick.Shot, aim: 2.25f));
            for (int i = 0; i < 40 && play.Live.Flying; i++) play.Advance(Pitch.Step, default);
            if (!play.Live.Net.Active) throw new BuildFailedException("No recorded goal.");
            play.ToggleReplay();
            for (int i = 0; i < (play.Live.Tick + 2) * 2; i++) play.Advance(Pitch.Step, default);
            Render("05-net", play, close: true);
            for (int i = 0; i < 22; i++) play.Advance(Pitch.Step, default);
            Render("06-recoil", play, close: true);
            var squad = new Session();
            Render("07-striker", squad, portrait: 0);
            Render("08-wing", squad, portrait: 1);
            Render("09-keeper", squad, portrait: Pitch.Count);
            for (int i = 0; i < 12; i++)
                squad.Advance(Pitch.Step, new Controls(new Point(1,-1),true));
            Render("10-effort", squad, portrait: 0);

            foreach (bool hold in new[] { true, false })
            {
                var save = new Session();
                save.Advance(Pitch.Step,new Controls(default,action: Kick.Shot,aim: hold ? -1.75f : 2f));
                for (int i = 0; i < 40 && save.Live.Flying; i++) save.Advance(Pitch.Step,default);
                if (save.Live.Event != (hold ? Moment.Saved : Moment.Parried))
                    throw new BuildFailedException("Unexpected keeper contact.");
                int contact = save.Live.Tick;
                if (!hold)
                    for (int i = 0; i < 5; i++) save.Advance(Pitch.Step,default);
                save.ToggleReplay();
                for (int i = 0; i < 2 * contact; i++) save.Advance(Pitch.Step,default);
                if (hold) Render("11-catch",save,close: true);
                for (int i = 0; i < (hold ? 14 : 4); i++) save.Advance(Pitch.Step,default);
                Render(hold ? "12-landing" : "13-parry",save,close: true);
            }
            var run = new Session();
            Render("14-rest-hand",run,portrait: 0,framing: DetailView.Hand);
            for (int i = 0; i < 18; i++)
                run.Advance(Pitch.Step,new Controls(new Point(1,0),true));
            if (run.From.Velocity(0).Length < 6.7f) throw new BuildFailedException("Expected full running cycle.");
            Render("15-run-hand",run,portrait: 0,framing: DetailView.Hand);
            for (int i = 0; i < 2; i++)
                run.Advance(Pitch.Step,new Controls(new Point(1,0),true));
            Render("16-stride",run,portrait: 0,framing: DetailView.Stride);
            foreach (var kick in new[] { Kick.Pass, Kick.Cross })
            {
                var delivery = new Session();
                delivery.Advance(Pitch.Step,new Controls(default,action:kick,receiver:11));
                for (int i = 0; i < 4; i++) delivery.Advance(Pitch.Step,default);
                Render(kick == Kick.Pass ? "17-pass" : "18-cross",delivery,portrait:0,framing:DetailView.Stride);
            }
            view.Conditions = Lighting.Sunset;
            Render("19-sunset-profile",new Session(),portrait:0,framing:DetailView.Profile);
            view.Conditions = Lighting.Floodlights;
            Render("20-floodlights",new Session(),eye:true);
        }

        internal static void WriteNotice(ZipArchive zip)
        {
            Write(zip, "SkillCorner-LICENSE.txt", Resources.Load<TextAsset>("SkillCorner-LICENSE").bytes);
            Write(zip, "Scan-LICENSE.txt", Resources.Load<TextAsset>("Scan-LICENSE").bytes);
        }

        internal static void Write(ZipArchive zip, string name, byte[] data)
        {
            if (data == null || data.Length == 0) throw new BuildFailedException("Empty output " + name);
            using (var stream = zip.CreateEntry(name, System.IO.Compression.CompressionLevel.NoCompression).Open())
                stream.Write(data, 0, data.Length);
        }
    }
}
