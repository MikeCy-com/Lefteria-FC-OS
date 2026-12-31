using System.IO;
using PlayerX.Practice;
using PlayerX.Simulation;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PlayerX.Editor
{
    // Development players only. No signing configuration, upload or school credentials.
    public static class PracticeBuild
    {
        internal const string ScenePath = "Assets/PlayerX/Scenes/Practice.unity";
        private const string PracticeId = "cy.lefteria.playerx.practice";

        [MenuItem("PlayerX/Validate practice")]
        public static void Validate()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new BuildFailedException("Practice check cancelled");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            if (roots.Length != 1 || !roots[0].TryGetComponent<PracticeGame>(out var game))
                throw new BuildFailedException("Missing practice component");
            if (game.ReviewedOutfield) HumanoidBuilder.Validate(game.ReviewedOutfield);
            VerifyResources();
        }

        internal static void VerifyResources()
        {
            var licence = Resources.Load<TextAsset>("SkillCorner-LICENSE");
            if (!licence || !licence.text.Contains("Copyright (c) 2020 SkillCorner") ||
                !licence.text.Contains("INCLUDING BUT NOT LIMITED TO"))
                throw new BuildFailedException("Missing SkillCorner MIT notice.");
            var scan = Resources.Load<TextAsset>("Scan-LICENSE");
            if (!scan || !scan.text.Contains("Lee Perry-Smith") ||
                !scan.text.Contains("The Database Center for Life Science") || !scan.text.Contains("NSF EIA-0196217"))
                throw new BuildFailedException("Missing scan or optical motion credits.");
            var notice = Resources.Load<TextAsset>("Boot-LICENSE");
            if (!notice || !notice.text.Contains("Football 3 Colors by f3c") ||
                !notice.text.Contains("991c204df0734daf8da4f4f9ebf74825") ||
                !notice.text.Contains("creativecommons.org/licenses/by/4.0/"))
                throw new BuildFailedException("Missing PlayerX boot attribution.");
            var boots = Resources.Load<Texture2D>(FootballerData.Decoded.BootMap);
            var pair = Resources.Load<TextAsset>(FootballerData.Decoded.BootPath);
            if (!boots || !pair || boots.mipmapCount < 2 || boots.isReadable || boots.width > 1024 || boots.height > 1024)
                throw new BuildFailedException("Check the PlayerX mesh packet and shared mipmapped boot texture.");
            var stadium = Resources.Load<TextAsset>("ModernStand");
            if (!stadium || !Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"))
                throw new BuildFailedException("Missing PlayerX stadium data or LED font.");
            VenueData.Read(stadium.bytes, (side, roof, xyz, rgb) => { });
            foreach (var name in new[] { "PlayerXMatch", "PlayerXLed", "PlayerXAthlete", "PlayerXSingle", "PlayerXContact" })
            {
                var shader = Resources.Load<Shader>(name);
                if (shader == null || ShaderUtil.ShaderHasError(shader))
                    throw new BuildFailedException("Missing or invalid practice shader " + name);
            }
            foreach (var map in new[] { "skin-light", "skin-dark", "hair-short", "portraits" })
                if (!Resources.Load<Texture2D>("Footballer/" + map))
                    throw new BuildFailedException("Missing player map " + map);
            var source = Resources.Load<TextAsset>("Footballer/player-mesh");
            if (!source) throw new BuildFailedException("Missing full player mesh");
            var model = JsonUtility.FromJson<FootballerData>(source.text);
            var athlete = new FootballerData.Decoded(model);
            Anatomy.SplitSpine(athlete, model.positionScale);
            _ = athlete.DetailedFace(model.positionScale).DetailedBody(model.positionScale,pair.bytes);
            var s = new Session();
            s.Advance(Pitch.Step, new Controls(default, action: Kick.Pass, receiver: 11));
            for (int i = 0; i < 40 && s.Live.Flying; i++) s.Advance(Pitch.Step, default);
            if (s.Live.Event != Moment.Received || Pitch.Number(s.Live.Controlled) != 11)
                throw new BuildFailedException("Practice pass failed");
            s = new Session();
            s.Advance(Pitch.Step, new Controls(default, action: Kick.Shot));
            for (int i = 0; i < 40 && s.Live.Flying; i++) s.Advance(Pitch.Step, default);
            if (s.Live.Event != Moment.Saved) throw new BuildFailedException("Central shot was not saved");
            int contact = s.Live.Tick;
            for (int i = 0; i <= Session.SaveTicks; i++) s.Advance(Pitch.Step,default);
            KeeperPose caught = KeeperPose.Sample(s.From,s.To,s.Blend);
            if (!caught.Held || s.Live.Tick != contact || s.From.Tick != contact + Session.SaveTicks ||
                Mathf.Abs(caught.Bank) > 1 || caught.Height < .8f)
                throw new BuildFailedException("The central save must settle upright at the chest");
            s = new Session();
            s.Advance(Pitch.Step, new Controls(default, action: Kick.Shot, aim: -2.25f / Mathf.Sqrt(2)));
            for (int i = 0; i < 40 && s.Live.Flying; i++) s.Advance(Pitch.Step, default);
            if (!s.Live.Loose || s.Live.CanKick) throw new BuildFailedException("Expected a live parry");
            for (int i = 0; i < 40 && s.Live.Loose; i++) s.Advance(Pitch.Step, default);
            if (s.Live.Event != Moment.Recovered || Pitch.Number(s.Live.Controlled) != 11)
                throw new BuildFailedException("Expected number 11 to reach the rebound");
            s.Advance(Pitch.Step, new Controls(default, action: Kick.Shot, aim: 2.25f));
            for (int i = 0; i < 40 && s.Live.Flying; i++) s.Advance(Pitch.Step, default);
            if (s.Live.Event != Moment.Goal) throw new BuildFailedException("Second strike failed");
            if (!s.Live.Net.Active) throw new BuildFailedException("Expected a goal net impact");
            for (int i = 0; i < 4; i++) s.Advance(Pitch.Step, default);
            var net = s.Live.Net;
            if (net.Displace(net.Impact, s.NetTime) == net.Impact)
                throw new BuildFailedException("Net stayed still after a goal");
            foreach (bool cut in new[] { false, true })
            {
                s = new Session();
                for (int i = 0; i < 40; i++)
                    s.Advance(Pitch.Step, new Controls(i < 12 ? new Point(1, -1) : new Point(0, -1),
                              true, cut: cut && i == 12));
                if (cut ? !s.Live.CanKick : s.Live.Tackler != 4)
                    throw new BuildFailedException("Unexpected dribble or tackle result");
            }
            Debug.Log("PlayerX scene, shaders, meshes, passing, keeper, second shot, net and duel checks passed.");
        }

        public static void Windows() => Build(BuildTarget.StandaloneWindows64, "Windows/PlayerXPractice.exe");
        public static void Android() => Build(BuildTarget.Android, "Android/PlayerXPractice.apk");
        public static void IOS() => Build(BuildTarget.iOS, "iOS");

        private static void Build(BuildTarget platform, string path)
        {
            if (EditorUserBuildSettings.activeBuildTarget != platform)
                throw new BuildFailedException("Start Unity with the requested -buildTarget");
            Validate();
            if (platform == BuildTarget.Android || platform == BuildTarget.iOS)
            {
                var target = platform == BuildTarget.Android ? NamedBuildTarget.Android : NamedBuildTarget.iOS;
                if (PlayerSettings.GetApplicationIdentifier(target) != PracticeId)
                    throw new BuildFailedException("Use only the separate PlayerX practice application identifier");
                PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
            }
            if (platform == BuildTarget.Android)
            {
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                EditorUserBuildSettings.buildAppBundle = false;
            }
            string destination = Path.Combine("Builds", path);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = destination,
                target = platform,
                options = BuildOptions.Development
            });
            if (result.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("PlayerX practice build failed. Check the Unity log.");
        }
    }
}
