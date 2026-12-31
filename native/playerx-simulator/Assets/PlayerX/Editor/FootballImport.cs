using System;
using System.IO;
using PlayerX.Practice;
using PlayerX.Simulation;
using UnityEditor;
using UnityEngine;

namespace PlayerX.Editor
{
    internal sealed class FootballImport : EditorWindow
    {
        private const string Prefix = "PlayerX.Practice.Bvh.v1.";
        private static readonly Moment[] Actions = { Moment.Pass, Moment.Cross, Moment.Shot };
        private static readonly string[] Labels = { "Ground pass", "Cross", "Shot" };
        private int selected, frame;
        private bool left, permission;
        private FootballTakes active;
        private string error;

        [InitializeOnLoadMethod]
        private static void Register() => PracticeGame.LoadTakes = Current;

        [MenuItem("PlayerX/Football motion")]
        private static void Open() => GetWindow<FootballImport>("Football motion");

        private void OnEnable() => active = Current();

        private static FootballTakes Current()
        {
            FootballTakes.Take Load(Moment action)
            {
                string key = Prefix + action;
                string json = SessionState.GetString(key, "");
                if (json.Length == 0) return null;
                try
                {
                    var take = JsonUtility.FromJson<FootballBvh>(json);
                    if (take == null) throw new InvalidDataException();
                    return take.Build(action);
                }
                catch (Exception)
                {
                    SessionState.EraseString(key);
                    Debug.LogWarning("Invalid private " + action + " take. Using built-in motion.");
                    return null;
                }
            }
            return new FootballTakes(Load(Moment.Pass), Load(Moment.Cross), Load(Moment.Shot));
        }

        private void OnGUI()
        {
            GUILayout.Label("Play Mode recordings", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Session only. Raw files stay outside Unity. Closing the Editor clears the reduced samples. Player builds use built-in motion.", MessageType.Info);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                foreach (var action in Actions)
                {
                    using var line = new EditorGUILayout.HorizontalScope();
                    GUILayout.Label(action + " — " + active.Source(action), EditorStyles.wordWrappedLabel);
                    if (active.For(action) != null && GUILayout.Button("Clear", GUILayout.Width(54)))
                    {
                        SessionState.EraseString(Prefix + action);
                        active = Current();
                        error = null;
                    }
                }
                EditorGUILayout.Space();
                selected = EditorGUILayout.Popup("Action", selected, Labels);
                frame = EditorGUILayout.IntField("Contact frame (from 0)", frame);
                left = EditorGUILayout.ToggleLeft("Left-footed take (mirror onto right-footed rig)", left);
                permission = EditorGUILayout.ToggleLeft("I have permission to use this recording in PlayerX.", permission);
                using (new EditorGUI.DisabledScope(!permission || frame < 0))
                    if (GUILayout.Button("Load local BVH")) Import(Actions[selected]);
                if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
            }
        }

        private void Import(Moment action)
        {
            string path = EditorUtility.OpenFilePanel("Select a licensed Y-up football recording", "", "bvh");
            if (string.IsNullOrEmpty(path)) return;
            permission = false;
            try
            {
                string project = Path.GetFullPath(Path.Combine(Application.dataPath, "..")) + Path.DirectorySeparatorChar;
                if (Path.GetFullPath(path).StartsWith(project, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Choose a BVH outside this Unity project.");
                using var input = File.OpenRead(path);
                if (input.Length > FootballBvh.Limit) throw new InvalidDataException("Maximum recording size is 16 MiB.");
                using var reader = new StreamReader(input);
                var take = FootballBvh.Read(reader.ReadToEnd(), action, frame, left);
                string json = JsonUtility.ToJson(take);
                // Check the actual domain-reload representation before replacing anything.
                JsonUtility.FromJson<FootballBvh>(json).Build(action);
                SessionState.SetString(Prefix + action, json);
                active = Current();
                error = null;
            }
            catch (InvalidDataException ex) { error = ex.Message; }
            catch (Exception) { error = "Cannot read this recording. Check its format and file access."; }
        }
    }
}
