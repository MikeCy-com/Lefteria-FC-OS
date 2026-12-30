using System;
using System.IO;
using PlayerX.Practice;
using PlayerX.Simulation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PlayerX.Editor
{
    // Build new assets in a preview scene. Never edit the original FBX, its
    // importer, existing controllers, open scenes or the default practice.
    internal sealed class HumanoidBuilder : EditorWindow
    {
        private GameObject model;
        private Material shirt, shorts, socks;
        private readonly AnimationClip[] clips = new AnimationClip[PlayerAnimationController.Names.Length];

        [MenuItem("PlayerX/Humanoid/Create outfield prefab")]
        private static void Open() => GetWindow<HumanoidBuilder>("PlayerX Humanoid");

        private static T Field<T>(string label,T value) where T : Object =>
            (T)EditorGUILayout.ObjectField(label,value,typeof(T),false);

        private void OnGUI()
        {
            EditorGUILayout.HelpBox("Use a reviewed Humanoid with eyes, fingers, toes and kit-only materials. " +
                "Align the start of each in-place gait loop to the same planted foot.",MessageType.Info);
            model = Field("Model or prefab",model);
            shirt = Field("Shirt",shirt);
            shorts = Field("Shorts",shorts);
            socks = Field("Socks",socks);
            for (int i = 0; i < clips.Length; ++i)
                clips[i] = Field(PlayerAnimationController.Names[i],clips[i]);
            if (GUILayout.Button("Create controller and prefab"))
            {
                try { Create(); }
                catch (Exception e) { EditorUtility.DisplayDialog("PlayerX",e.Message,"OK"); }
            }
        }

        private void Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !model ||
                !PrefabUtility.IsPartOfPrefabAsset(model) || model.transform.parent)
                throw new InvalidOperationException("Choose the root of a project model or prefab outside Play mode.");
            PlayerAnimationController.CheckClips(clips);
            var path = EditorUtility.SaveFilePanelInProject("New outfield player","PlayerXOutfield","prefab",
                "Choose a new location for the prefab and its adjacent controller.");
            if (string.IsNullOrEmpty(path)) return;
            string control = Path.ChangeExtension(path,"controller");
            if (File.Exists(path) || File.Exists(control))
                throw new InvalidOperationException("Choose a new name. These assets already exist.");
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = (GameObject)PrefabUtility.InstantiatePrefab(model,scene);
                PrefabUtility.UnpackPrefabInstance(root,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                var animator = root.GetComponent<Animator>();
                if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman)
                    throw new InvalidOperationException("Configure the source model as Humanoid and apply a valid Avatar.");
                animator.applyRootMotion = false;
                animator.runtimeAnimatorController = Controller(control);
                if (!root.TryGetComponent<PlayerAppearance>(out var player)) player = root.AddComponent<PlayerAppearance>();
                player.shirt = shirt;
                player.shorts = shorts;
                player.socks = socks;
                Validate(player);
                player.Dress(false); // Validate the actual skinned meshes and material slots on this disposable copy.
                if (!PrefabUtility.SaveAsPrefabAsset(root,path)) throw new InvalidOperationException("Could not save player.");
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            catch
            {
                if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
                if (File.Exists(control)) AssetDatabase.DeleteAsset(control);
                throw;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        private AnimatorController Controller(string path)
        {
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter(PlayerAnimationController.Lateral,AnimatorControllerParameterType.Float);
            controller.AddParameter(PlayerAnimationController.Longitudinal,AnimatorControllerParameterType.Float);
            var layers = controller.layers;
            layers[0].iKPass = true;
            controller.layers = layers;
            var machine = layers[0].stateMachine;
            var state = machine.AddState(PlayerAnimationController.State);
            machine.defaultState = state;
            state.iKOnFeet = false; // The custom solver owns foot placement.
            var tree = new BlendTree {
                name = "PlayerX velocity", blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = PlayerAnimationController.Lateral,
                blendParameterY = PlayerAnimationController.Longitudinal
            };
            AssetDatabase.AddObjectToAsset(tree,controller);
            for (int i = 0; i < clips.Length; ++i)
                tree.AddChild(clips[i],PlayerAnimationController.Directions[i]);
            state.motion = tree;
            EditorUtility.SetDirty(tree);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
            return controller;
        }

        internal static void Validate(PlayerAppearance player)
        {
            player.CheckSource();
            var asset = player.GetComponent<Animator>().runtimeAnimatorController as AnimatorController;
            if (!asset || asset.layers.Length != 1 || !asset.layers[0].iKPass || asset.layers[0].name != "Base Layer")
                throw new InvalidOperationException("Expected a single Base Layer with IK Pass.");
            var state = asset.layers[0].stateMachine.defaultState;
            if (!state || state.name != PlayerAnimationController.State || state.iKOnFeet ||
                !(state.motion is BlendTree tree) || tree.blendType != BlendTreeType.FreeformDirectional2D ||
                tree.blendParameter != PlayerAnimationController.Lateral ||
                tree.blendParameterY != PlayerAnimationController.Longitudinal)
                throw new InvalidOperationException("Rebuild the PlayerX 2D Freeform Directional tree.");
            var children = tree.children;
            if (children.Length != PlayerAnimationController.Directions.Length)
                throw new InvalidOperationException("Expected six locomotion directions.");
            for (int i = 0; i < children.Length; ++i)
                if (children[i].position != PlayerAnimationController.Directions[i] || !(children[i].motion is AnimationClip))
                    throw new InvalidOperationException("Wrong motion or position for " + PlayerAnimationController.Names[i]);
        }

        [MenuItem("PlayerX/Humanoid/Check active outfield")]
        private static void CheckActive()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Enter Play mode in the practice scene.");
            var game = Object.FindFirstObjectByType<PracticeGame>();
            if (!game || !game.ReviewedOutfield) throw new InvalidOperationException("Assign a reviewed outfield prefab first.");
            Validate(game.ReviewedOutfield);
            var actors = game.GetComponentsInChildren<PlayerAppearance>();
            if (actors.Length != Pitch.Count) throw new InvalidOperationException("The selected squad fell back to the academy.");
            foreach (var actor in actors)
                if (!actor.Motion || !actor.Motion.Solved) throw new InvalidOperationException("Check IK Pass in TV view.");
            // Re-evaluate the same recorded interval after an unrelated seek.
            // A disposable copy keeps personal progress and the active game untouched.
            var copy = Instantiate(game.ReviewedOutfield);
            try
            {
                copy.Configure(9,false);
                var session = new Session();
                for (int i = 0; i < 10; ++i) session.Advance(Pitch.Step,new Controls(new Point(1,-1),true));
                Vector3 Sample(float t)
                {
                    if (!copy.Motion.Sample(session.From,session.To,t,0,null,Vector3.zero,
                                            Vector3.forward*3,Quaternion.identity))
                        throw new InvalidOperationException("The graph did not run OnAnimatorIK.");
                    return copy.Motion.Bones[10].position;
                }
                var boot = Sample(.75f);
                Sample(.1f);
                var afterSeek = Sample(.75f);
                var afterPause = Sample(.75f);
                if ((boot-afterSeek).sqrMagnitude > .000001f || (boot-afterPause).sqrMagnitude > .000001f)
                    throw new InvalidOperationException("The boot moved by more than 1 mm on a replay seek or pause.");
            }
            finally { copy.gameObject.SetActive(false); Destroy(copy.gameObject); }
            Debug.Log("PlayerX outfield, IK callbacks, pause and seek passed. Check visual contacts with F8.");
        }
    }
}
