using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Catreen.Presentation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Catreen.Editor
{
    // Export into an isolated project. Unity otherwise includes every PlayerX Resources asset.
    public static class CatreenBuild
    {
        private const string SourceFolder = "Assets/Catreen";
        private const string StageDefinition = "catreen-definition.txt";
        private const string ScenePath = "Assets/Catreen/Generated/Catreen.unity";

        [MenuItem("Catreen/Validate selected avatar definition")]
        public static void ValidateSelected()
        {
            if (!(Selection.activeObject is CatreenAvatarDefinition definition))
                throw new BuildFailedException("Select a Catreen avatar definition asset first.");
            Validate(definition);
            Debug.Log("Catreen asset structure is valid. Visual, speech and device acceptance still require review.");
        }

        public static void Stage()
        {
            RequireVersion();
            string definitionPath = Argument("-catreenDefinition");
            string stage = Path.GetFullPath(Argument("-catreenStage"));
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (!definitionPath.StartsWith(SourceFolder + "/", StringComparison.Ordinal) ||
                !definitionPath.EndsWith(".asset", StringComparison.Ordinal) || definitionPath.Contains(".."))
                throw new BuildFailedException("Use a reviewed definition under Assets/Catreen.");
            if (stage == project || stage.StartsWith(project + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                Directory.Exists(stage))
                throw new BuildFailedException("The isolated staging directory must be new and outside the source project.");
            var definition = AssetDatabase.LoadAssetAtPath<CatreenAvatarDefinition>(definitionPath);
            Validate(definition);
            var dependencies = AssetDatabase.GetDependencies(definitionPath, true);
            foreach (string dependency in dependencies) ValidateDependency(dependency);
            Directory.CreateDirectory(stage);
            foreach (string file in new[]
            {
                "Runtime/CatreenProtocol.cs", "Runtime/CatreenAvatarDefinition.cs", "Runtime/CatreenBridge.cs",
                "Runtime/Catreen.Presentation.asmdef", "Runtime/link.xml", "Editor/CatreenBuild.cs", "Editor/Catreen.Editor.asmdef"
            })
            {
                // Only these reviewed source files. Unrelated avatar scripts never enter the export.
                Copy(SourceFolder + "/" + file, stage);
                Copy(SourceFolder + "/" + file + ".meta", stage);
            }
            foreach (string dependency in dependencies)
            {
                if (!dependency.StartsWith("Assets/", StringComparison.Ordinal) || Directory.Exists(dependency)) continue;
                Copy(dependency, stage);
                if (File.Exists(dependency + ".meta")) Copy(dependency + ".meta", stage);
            }
            Directory.CreateDirectory(Path.Combine(stage, "Packages"));
            File.WriteAllText(Path.Combine(stage, "Packages/manifest.json"),
                "{\"dependencies\":{\"com.unity.modules.animation\":\"1.0.0\",\"com.unity.modules.imageconversion\":\"1.0.0\",\"com.unity.modules.jsonserialize\":\"1.0.0\"}}\n");
            Directory.CreateDirectory(Path.Combine(stage, "ProjectSettings"));
            File.Copy("ProjectSettings/ProjectVersion.txt", Path.Combine(stage, "ProjectSettings/ProjectVersion.txt"));
            File.WriteAllText(Path.Combine(stage, StageDefinition), definitionPath);
            File.WriteAllText(Path.Combine(stage, "catreen-stage-v1"), "isolated-catreen-assets\n");
        }

        public static void Web()
        {
            RequireVersion();
            if (!File.Exists("catreen-stage-v1") || !File.Exists(StageDefinition) ||
                Directory.Exists("Assets/PlayerX") || Directory.EnumerateDirectories("Assets", "Resources", SearchOption.AllDirectories).Any())
                throw new BuildFailedException("Build Catreen only in the isolated project created by Stage.");
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                throw new BuildFailedException("Start Unity with -buildTarget WebGL.");
            var definition = AssetDatabase.LoadAssetAtPath<CatreenAvatarDefinition>(File.ReadAllText(StageDefinition));
            Validate(definition);
            Directory.CreateDirectory("Assets/Catreen/Generated");
            AssetDatabase.Refresh();
            var controller = AnimatorController.CreateAnimatorControllerAtPath("Assets/Catreen/Generated/Catreen.controller");
            var machine = controller.layers[0].stateMachine;
            foreach (var clip in new[] { definition.Idle, definition.Walk, definition.Talk })
            {
                string name = clip == definition.Idle ? "Idle" : clip == definition.Walk ? "Walk" : "Talk";
                var state = machine.AddState(name);
                state.motion = clip;
                state.writeDefaultValues = false;
                if (name == "Idle") machine.defaultState = state;
            }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Keep the operator's asset-review notes out of the client bundle.
            var runtimeDefinition = UnityEngine.Object.Instantiate(definition);
            runtimeDefinition.name = "CatreenAvatar";
            runtimeDefinition.AppearanceReviewNotes = "";
            runtimeDefinition.AppearanceReviewed = false;
            AssetDatabase.CreateAsset(runtimeDefinition, "Assets/Catreen/Generated/Avatar.asset");
            var bridge = new GameObject("CatreenBridge").AddComponent<CatreenBridge>();
            bridge.Definition = runtimeDefinition;
            bridge.Controller = controller;
            EditorSceneManager.SaveScene(scene, ScenePath);
            PlayerSettings.companyName = "Lefteria FC";
            PlayerSettings.productName = "Catreen";
            PlayerSettings.runInBackground = false;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.nameFilesAsHashes = false;
            PlayerSettings.WebGL.threadsSupport = false;
            PlayerSettings.WebGL.closeOnQuit = false;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.initialMemorySize = 32;
            PlayerSettings.WebGL.maximumMemorySize = 256;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.High);
            PlayerSettings.stripEngineCode = true;
            Directory.CreateDirectory("Export");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath }, target = BuildTarget.WebGL,
                locationPathName = "Export/Catreen", options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Catreen Web build failed. No export manifest was published.");
        }

        private static void Validate(CatreenAvatarDefinition definition)
        {
            if (!definition || !definition.AvatarPrefab || !definition.AppearanceReviewed ||
                string.IsNullOrWhiteSpace(definition.AppearanceReviewNotes) || definition.AppearanceReviewNotes.Length > 1000)
                throw new BuildFailedException("Supply and visually review the combined, clothed adult avatar first.");
            var root = definition.AvatarPrefab;
            var animator = root.GetComponent<Animator>();
            if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman ||
                root.transform.localScale != Vector3.one || root.transform.localPosition != Vector3.zero ||
                Quaternion.Angle(root.transform.localRotation, Quaternion.identity) > .01f)
                throw new BuildFailedException("Use a valid root Humanoid Animator at unit scale, origin and forward rotation.");
            if (animator.runtimeAnimatorController)
                throw new BuildFailedException("Leave the reviewed prefab's Animator Controller empty; the isolated build supplies its own three-state controller.");
            foreach (var component in root.GetComponentsInChildren<Component>(true))
                if (!component || !(component is Transform || component is Animator || component is SkinnedMeshRenderer ||
                    component is MeshRenderer || component is MeshFilter || component is LODGroup))
                    throw new BuildFailedException("The avatar must be a visual prefab: remove scripts, audio, cameras, colliders and missing components.");
            if (root.GetComponentsInChildren<Animator>(true).Length != 1)
                throw new BuildFailedException("Use exactly one Humanoid Animator per avatar.");
            var clips = new[] { definition.Idle, definition.Walk, definition.Talk };
            if (clips.Distinct().Count() != 3 || clips.Any(clip => !clip || !clip.isHumanMotion || clip.legacy ||
                !clip.isLooping || clip.length < .25f || clip.length > 30 || AnimationUtility.GetAnimationEvents(clip).Length != 0))
                throw new BuildFailedException("Supply three distinct looping, in-place Humanoid idle/walk/talk clips without animation events.");
            var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (renderers.Length == 0 || renderers.Length > 8 ||
                root.GetComponentsInChildren<Renderer>(true).Sum(r => r.sharedMaterials.Length) > 16)
                throw new BuildFailedException("Keep the avatar within eight skinned renderers and sixteen material slots.");
            var bounds = renderers[0].bounds;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true)) bounds.Encapsulate(renderer.bounds);
            if (bounds.size.y < 1.4f || bounds.size.y > 2.2f || Math.Abs(bounds.min.y) > .1f)
                throw new BuildFailedException("Use an adult avatar 1.4–2.2 metres tall with its soles at the origin.");
            long triangles = 0;
            foreach (var renderer in renderers)
            {
                if (!renderer.sharedMesh || renderer.bones.Length == 0)
                    throw new BuildFailedException("Every skinned renderer needs a valid weighted mesh.");
                triangles += Triangles(renderer.sharedMesh);
            }
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh) triangles += Triangles(filter.sharedMesh);
            if (triangles < 1000 || triangles > 120000)
                throw new BuildFailedException("Optimize the complete sidebar avatar to 1,000–120,000 triangles, including clothing and hair.");
            Binding(definition.Renderer(root.transform, definition.JawRendererPath), definition.JawBlendShape);
            var eyes = definition.Renderer(root.transform, definition.BlinkRendererPath);
            Binding(eyes, definition.LeftBlinkBlendShape);
            Binding(eyes, definition.RightBlinkBlendShape);
            if (definition.LeftBlinkBlendShape == definition.RightBlinkBlendShape)
                throw new BuildFailedException("Provide separate left and right eye blink bindings.");
        }

        private static void Binding(SkinnedMeshRenderer renderer, string name)
        {
            if (!renderer || !renderer.sharedMesh || string.IsNullOrWhiteSpace(name) ||
                renderer.sharedMesh.GetBlendShapeIndex(name) < 0)
                throw new BuildFailedException("Missing reviewed jaw or blink blend-shape binding.");
        }

        private static long Triangles(Mesh mesh)
        {
            long total = 0;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                if (mesh.GetTopology(i) != MeshTopology.Triangles)
                    throw new BuildFailedException("Avatar meshes must use triangle topology.");
                total += mesh.GetIndexCount(i) / 3;
            }
            return total;
        }

        private static void ValidateDependency(string path)
        {
            if (path == "Resources/unity_builtin_extra" || path == "Library/unity default resources") return;
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) || path.Contains("..") ||
                path.Split('/').Contains("Resources"))
                throw new BuildFailedException("Catreen dependencies must be local reviewed Assets, outside Resources.");
            if (Directory.Exists(path)) return;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (path == SourceFolder + "/Runtime/Catreen.Presentation.asmdef") return;
            if (extension == ".cs")
            {
                if (!path.StartsWith(SourceFolder + "/Runtime/", StringComparison.Ordinal))
                    throw new BuildFailedException("Avatar dependencies may not import external scripts.");
                return;
            }
            var allowed = new HashSet<string> { ".asset", ".prefab", ".fbx", ".anim", ".mat", ".shader", ".cginc", ".hlsl", ".png", ".jpg", ".jpeg", ".tga" };
            if (!allowed.Contains(extension))
                throw new BuildFailedException("Unsupported reviewed dependency: " + extension);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture && (texture.width > 2048 || texture.height > 2048 || texture.isReadable))
                throw new BuildFailedException("Use non-readable avatar textures no larger than 2048 × 2048.");
        }

        private static void Copy(string relative, string stage)
        {
            string destination = Path.Combine(stage, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Copy(relative, destination, true);
        }

        private static string Argument(string name)
        {
            var values = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(values, name);
            if (index < 0 || index + 1 >= values.Length || string.IsNullOrWhiteSpace(values[index + 1]))
                throw new BuildFailedException("Missing build argument " + name);
            return values[index + 1];
        }

        private static void RequireVersion()
        {
            if (Application.unityVersion != "6000.3.31f1")
                throw new BuildFailedException("Use the project's pinned Unity 6000.3.31f1 with Web Build Support.");
        }
    }
}
