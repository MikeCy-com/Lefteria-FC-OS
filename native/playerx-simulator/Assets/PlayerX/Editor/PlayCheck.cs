using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using PlayerX.Practice;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PlayerX.Editor
{
    // F8 is handled by the focused Game view, not a global Editor shortcut.
    // Wait for this camera and the IMGUI overlay on the same frame. Never
    // read a desktop, open a network connection or include the source BVH.
    internal sealed class PlayCheck
    {
        [Serializable]
        private sealed class Report
        {
            public string scope = "Scripted Play Mode, Game view with HUD. Editor intervals exclude image readback. No hardware-input or device test.";
            public string utc, unity, graphics, colourSpace;
            public int width, height, timingIntervals;
            public float medianMs, p95Ms;
            public List<Sample> samples = new List<Sample>();
        }

        [Serializable]
        private sealed class Sample
        {
            public string file, stage, camera, light, moment, source;
            public int unityFrame, tick, fromTick, toTick, actor;
            public string quality;
            public int visiblePlayers, bodyTriangles, hairTriangles, importedPlayers, importedTriangles;
            public float blend, pitchFraction, contrast, matchWeight;
            public bool contact, preparing, mirrored;
        }

        private readonly PlaySequence sequence = new PlaySequence();
        private ZipArchive archive;
        private string destination, partial;
        private readonly Report report = new Report();
        private readonly double[] times = new double[PlaySequence.Intervals];
        private PracticeGame owner;
        private int rendered = -1, lastFrame = -1;
        private bool observed;
        private double lastTime, deadline;
        private byte[] reference;
        private bool stopped;
        private Texture2D buffer;

        [InitializeOnLoadMethod]
        private static void Register() => PracticeGame.StartCheck = Start;

        private static bool PracticeOnly(PracticeGame game) => game && game.isActiveAndEnabled &&
            SceneManager.sceneCount == 1 && game.gameObject.scene == SceneManager.GetActiveScene() &&
            game.gameObject.scene.path == PracticeBuild.ScenePath && Camera.allCamerasCount == 1 &&
            game.View.Lens.isActiveAndEnabled && !game.View.Lens.targetTexture;

        private static void Start(PracticeGame game)
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
                !Application.isFocused || !PracticeOnly(game) || Screen.width < 848 || Screen.height < 412 ||
                Screen.width <= Screen.height || Screen.width > 2560 || Screen.height > 1440)
            {
                Debug.LogWarning("Open only Practice.unity and focus a landscape Game view at 1280 × 720 or 1920 × 1080.");
                return;
            }
            PracticeCapture.VerifyShaders();
            var check = new PlayCheck { owner = game };
            var report = check.report;
            report.utc = DateTime.UtcNow.ToString("O");
            report.unity = Application.unityVersion;
            report.graphics = SystemInfo.graphicsDeviceType.ToString();
            report.colourSpace = QualitySettings.activeColorSpace.ToString();
            report.width = Screen.width;
            report.height = Screen.height;
            game.BeginReview(check.sequence, check.Abort);
            check.deadline = EditorApplication.timeSinceStartup + 15;
            Camera.onPostRender += check.Painted;
            EditorApplication.update += check.Watch;
            AssemblyReloadEvents.beforeAssemblyReload += check.Abort;
            game.StartCoroutine(check.Collect());
        }

        private void Painted(Camera camera)
        {
            if (owner && camera == owner.View.Lens) rendered = Time.frameCount;
        }

        private bool Valid() => !EditorApplication.isPaused && !EditorApplication.isCompiling &&
            EditorApplication.isPlaying && Application.isFocused && PracticeOnly(owner) &&
            Screen.width == report.width && Screen.height == report.height;

        private void Watch()
        {
            if (!Valid() || EditorApplication.timeSinceStartup > deadline) Abort();
        }

        private void Abort() => Stop(null);

        private void Stop(string output)
        {
            if (stopped) return;
            stopped = true;
            EditorApplication.update -= Watch;
            Camera.onPostRender -= Painted;
            AssemblyReloadEvents.beforeAssemblyReload -= Abort;
            try
            {
                if (buffer) UnityEngine.Object.Destroy(buffer);
                if (owner && owner.Review == sequence) owner.EndReview();
            }
            finally
            {
                try { archive?.Dispose(); }
                finally { if (partial != null) File.Delete(partial); }
            }
            if (output == null) Debug.LogWarning("PlayerX Play check interrupted. No archive created.");
            else
            {
                Debug.Log("PlayerX Play check saved to " + output);
                EditorUtility.RevealInFinder(output);
            }
        }

        private IEnumerator Collect()
        {
            var end = new WaitForEndOfFrame();
            while (!stopped)
            {
                yield return end;
                if (stopped) yield break;
                try
                {
                    if (!Valid() || rendered != Time.frameCount || owner.HudFrame != rendered ||
                        (lastFrame >= 0 && rendered != lastFrame + 1) || owner.View.Display != sequence.Display ||
                        owner.View.CloseReplay != sequence.Game.Watching || owner.View.Conditions != sequence.Light)
                        throw new InvalidDataException("Game camera, session and HUD must match every frame.");
                    lastFrame = rendered;
                    if (sequence.Timed) Measure();
                    if (sequence.Capture) Record();
                    if (sequence.Done) Stop(Save());
                    deadline = EditorApplication.timeSinceStartup + 15;
                }
                catch (Exception ex)
                {
                    Abort();
                    Debug.LogException(ex);
                }
            }
        }

        private void Measure()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (sequence.Index > PlaySequence.Warmup)
            {
                if (now <= lastTime) throw new InvalidDataException("Invalid frame interval.");
                times[report.timingIntervals++] = (now - lastTime) * 1000;
            }
            lastTime = now;
        }

        private void Record()
        {
            int w = report.width, h = report.height;
            if (!buffer) buffer = new Texture2D(w,h,TextureFormat.RGBA32,false);
            buffer.ReadPixels(new Rect(0,0,w,h),0,0,false);
            byte[] raw = buffer.GetRawTextureData();
            var scan = new CaptureScan(raw,w,h);
            var safe = Screen.safeArea;
            if (safe.width < 1 || safe.height < 1) safe = new Rect(0,0,w,h);
            scan.RequireHud(raw,w,h,safe.xMin,safe.yMax,Mathf.Min(safe.width/848,safe.height/412));
            // Adjacent subframes can be almost identical. Test the ends of
            // each motion instead of rejecting a real pause in a keeper catch.
            if (sequence.Stage >= 2 && sequence.Index == 0) reference = scan.Preview;
            else if (sequence.Index == (sequence.IsReception ? sequence.Contact : sequence.Last))
            {
                if (reference != null && !scan.Distinct(reference))
                    throw new InvalidDataException("Repeated camera output for " + sequence.Name);
                reference = scan.Preview;
            }

            var game = sequence.Game;
            var current = sequence.Display;
            var applied = sequence.Eye ? default : owner.View.Movement(sequence.Actor);
            if (sequence.Index == 0) observed = false;
            var expected = sequence.Expected(owner.View.Takes);
            if (expected != MatchMotion.Move.None)
            {
                observed |= applied.Action == expected && applied.Weight >= .5f &&
                            (!sequence.IsTurnPass || (sequence.Index == sequence.Contact &&
                             current.TurningRelease && current.Controlled == sequence.Actor)) &&
                            (!sequence.IsPivot || (sequence.Index == sequence.Contact &&
                             current.Pivot.Tick == current.Pivot.PlantTick && current.Pivot.Slot == sequence.Actor)) &&
                            (!sequence.IsReception || (sequence.Index == sequence.Contact && !applied.Preparing &&
                             current.Reception.Confirmed && current.Controlled == sequence.Actor));
                if (!observed && sequence.Index == sequence.Last)
                    throw new InvalidDataException("Missing match movement for " + sequence.Name);
            }
            if (archive == null) OpenArchive();
            string file = sequence.Name + "-" + (report.samples.Count + 1).ToString("D3") + ".jpg";
            PracticeCapture.Write(archive, file, buffer.EncodeToJPG(94));
            int visible = owner.View.VerifyPlayers(sequence.Eye);
            var imported = owner.View.Imported;
            int native = visible-imported.count;
            string source = sequence.Source(owner.View.Takes,applied);
            if (imported.count != 0 && !sequence.IsKeeper && !sequence.Eye)
                source = "Mecanim · στόχοι επαφής · " + source;
            report.samples.Add(new Sample
            {
                quality = owner.View.Budget.Mode.ToString(), visiblePlayers = visible,
                bodyTriangles = native*VisualBudget.BodyTriangles, hairTriangles = native*VisualBudget.HairTriangles,
                importedPlayers = imported.count, importedTriangles = imported.triangles,
                file = file, stage = sequence.Name,
                camera = sequence.FollowReceiver ? "Receiver" : sequence.IsKeeper ? "Goalkeeper" :
                         game.Watching ? "Replay" : sequence.Eye ? "First person" : "TV",
                preparing = applied.Preparing, mirrored = applied.Mirrored,
                light = sequence.Light.ToString(), moment = current.Event.ToString(),
                actor = sequence.Actor, source = source, matchWeight = applied.Weight,
                unityFrame = rendered, tick = current.Tick, fromTick = game.From.Tick, toTick = game.To.Tick,
                blend = game.Blend, pitchFraction = scan.PitchFraction, contrast = scan.Contrast,
                contact = game.Watching && sequence.Index == sequence.Contact
            });
        }

        // Stream the JPEGs into a temporary archive after the timing sample.
        // Only a complete review gets a .zip name.
        private void OpenArchive()
        {
            string folder = Path.GetFullPath("Builds/PlayChecks");
            Directory.CreateDirectory(folder);
            destination = Path.Combine(folder, "PlayerX-Play-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") +
                "-" + Guid.NewGuid().ToString("N").Substring(0,8) + ".zip");
            var stream = new FileStream(destination + ".partial",FileMode.CreateNew,FileAccess.Write);
            partial = destination + ".partial";
            try { archive = new ZipArchive(stream,ZipArchiveMode.Create); }
            catch { stream.Dispose(); throw; }
        }

        private string Save()
        {
            PracticeCapture.VerifyShaders();
            if (!Valid() || report.timingIntervals != times.Length || report.samples.Count != PlaySequence.ImageCount ||
                report.samples.FindAll(s => s.contact).Count != PlaySequence.ReplayCount)
                throw new InvalidDataException("Incomplete Play check.");
            Array.Sort(times);
            int centre = times.Length / 2;
            report.medianMs = (float)((times[centre-1] + times[centre]) * .5);
            report.p95Ms = (float)times[(int)Math.Ceiling(times.Length * .95) - 1];
            string json = JsonUtility.ToJson(report, true);
            string viewer = File.ReadAllText("Tools/PlayReview.html").Replace("/*REPORT*/null", json.Replace("<", "\\u003c"));
            PracticeCapture.Write(archive, "report.json", Encoding.UTF8.GetBytes(json));
            PracticeCapture.Write(archive, "review.html", Encoding.UTF8.GetBytes(viewer));
            PracticeCapture.WriteNotice(archive);
            archive.Dispose();
            archive = null;
            File.Move(partial,destination);
            partial = null;
            return destination;
        }
    }
}
