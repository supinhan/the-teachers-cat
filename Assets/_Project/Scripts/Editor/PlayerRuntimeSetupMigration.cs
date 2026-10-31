using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using TeachersCat.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>Reads obsolete Controller data without rewriting YAML; Unity owns all scene serialization.</summary>
    public static class PlayerRuntimeSetupMigration
    {
        private const string Prefix = "[PlayerRuntimeSetupMigration] ";
        private const string ControllerGuid = "359a1040271d4066af907224bba70250";
        private const string Chapters = "Assets/_Project/Scenes/Chapters/";
        private const string Sandbox = "Assets/_Project/Scenes/Sandbox/PlayerMotion/";
        private static readonly string[] ScenePaths =
        {
            Chapters + "Ch01_Funeral.unity", Chapters + "Ch02_Rain.unity",
            Chapters + "Ch03_PianoRoom.unity", Chapters + "Ch04_Classroom.unity",
            Chapters + "Ch05_LateNight.unity", Chapters + "Ch06_Student.unity",
            Chapters + "Ch07_End.unity", Sandbox + "PlayerMotionStraight.unity"
        };
        private static readonly string[] LegacyFloats = { "_runSpeed", "_jumpHeight", "_gravity", "_coyoteTime", "_jumpBufferTime" };
        private static readonly string[] DebugFlags = { "OverrideChapter", "Jump", "DoubleJump", "WallReset", "Dash", "AirDash", "Roll", "Crouch", "IdleStretch" };

        private sealed class LegacyData
        {
            public long GameObjectId;
            public readonly Dictionary<string, string> Values = new Dictionary<string, string>();
        }

        [MenuItem("Tools/TeachersCat/Player Runtime Setup/Migrate Loaded and Disk Scenes")]
        public static void MigrateLoadedAndDiskScenes() => MigrateDiskScenes(ScenePaths);

        // Explicit opt-in: this scene contains pre-existing user edits. Save through Unity but never stage it here.
        [MenuItem("Tools/TeachersCat/Player Runtime Setup/Migrate Curve (Preserve Disk Edits, Do Not Stage)")]
        public static void MigrateCurveSceneWithoutStaging() => MigrateDiskScenes(new[] { Sandbox + "PlayerMotionCurve.unity" });

        private static void RequireIdleEditor()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException(Prefix + "Wait for compilation/import and exit Play Mode.");
        }

        private static void MigrateDiskScenes(string[] paths)
        {
            RequireIdleEditor();
            // OpenScene(Single) must never discard unrelated, unsaved editor work.
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException(Prefix + "Unsaved scene: " + SceneManager.GetSceneAt(i).path + ". Use the Undo-enabled current-scene action instead.");
            var snapshots = new Dictionary<string, List<LegacyData>>();
            var sourceTexts = new Dictionary<string, string>();
            foreach (string path in paths)
            {
                if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path)) throw new FileNotFoundException(Prefix + "Missing scene", path);
                string text = File.ReadAllText(path);
                sourceTexts.Add(path, text);
                snapshots.Add(path, ReadLegacy(text));
            }
            SceneSetup[] previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                foreach (string path in paths)
                {
                    if (File.ReadAllText(path) != sourceTexts[path]) throw new IOException(Prefix + "Scene changed after preflight: " + path);
                    Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    int changed = MigrateScene(scene, snapshots[path], false);
                    if (changed != 0)
                    {
                        EditorSceneManager.MarkSceneDirty(scene);
                        if (!EditorSceneManager.SaveScene(scene)) throw new IOException(Prefix + "Cannot save " + path);
                    }
                    Debug.Log(Prefix + path + ": added " + changed + " Setup component(s); existing Setup data retained.");
                }
            }
            finally
            {
                if (!Application.isBatchMode) EditorSceneManager.RestoreSceneManagerSetup(previous);
            }
        }

        [MenuItem("Tools/TeachersCat/Player Runtime Setup/Migrate Current Scene Setup (Undo, No Save)")]
        public static void MigrateCurrentSceneSetup()
        {
            RequireIdleEditor();
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException(Prefix + "No active loaded scene.");
            // Fields removed from Controller no longer exist in SerializedObject. Read disk as a fallback;
            // any surviving live fields take precedence, and every editor modification is Undo-recorded.
            List<LegacyData> source = string.IsNullOrEmpty(scene.path) ? new List<LegacyData>() : ReadLegacy(File.ReadAllText(scene.path));
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Migrate Player Runtime Setup");
            int changed;
            try { changed = MigrateScene(scene, source, true); }
            finally { Undo.CollapseUndoOperations(group); }
            if (changed != 0) EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log(Prefix + "Current scene: added " + changed + " Setup component(s). Not saved; Undo is available.");
        }

        private static int MigrateScene(Scene scene, List<LegacyData> source, bool undo)
        {
            int changed = 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (PlayerController player in root.GetComponentsInChildren<PlayerController>(true))
            {
                if (player.GetComponent<PlayerRuntimeSetup>()) continue;
                long id = checked((long)GlobalObjectId.GetGlobalObjectIdSlow(player.gameObject).targetObjectId);
                LegacyData old = source.Find(item => item.GameObjectId == id);
                if (old == null)
                    throw new InvalidOperationException(Prefix + "Cannot match Controller to its original scene block: " + player.name + ". No scene was saved.");
                PlayerRuntimeSetup setup = undo ? Undo.AddComponent<PlayerRuntimeSetup>(player.gameObject) : player.gameObject.AddComponent<PlayerRuntimeSetup>();
                if (undo) Undo.RecordObject(setup, "Copy Player Runtime Setup Configuration");
                var data = new SerializedObject(setup);
                var live = new SerializedObject(player);
                foreach (string field in new[] { "_gameConfig", "_chapterDatabase" })
                {
                    SerializedProperty target = Required(data, field);
                    SerializedProperty surviving = live.FindProperty(field);
                    if (surviving != null) target.objectReferenceValue = surviving.objectReferenceValue;
                    else if (old.Values.TryGetValue(field, out string value)) target.objectReferenceValue = ReadAssetReference(value);
                }
                CopyScalar(data, live, old, "_chapterId", false);
                foreach (string field in LegacyFloats) CopyScalar(data, live, old, field, true);
                foreach (string flag in DebugFlags)
                {
                    string propertyPath = "_debugAbilities." + flag;
                    SerializedProperty target = Required(data, propertyPath);
                    SerializedProperty surviving = live.FindProperty(propertyPath);
                    if (surviving != null) target.boolValue = surviving.boolValue;
                    else if (old.Values.TryGetValue(propertyPath, out string value)) target.boolValue = value == "1";
                }
                if (undo) data.ApplyModifiedProperties(); else data.ApplyModifiedPropertiesWithoutUndo();
                changed++;
            }
            return changed;
        }

        private static void CopyScalar(SerializedObject data, SerializedObject live, LegacyData old, string field, bool isFloat)
        {
            SerializedProperty target = Required(data, field);
            SerializedProperty surviving = live.FindProperty(field);
            if (surviving != null)
            {
                if (isFloat) target.floatValue = surviving.floatValue; else target.intValue = surviving.intValue;
            }
            else if (old.Values.TryGetValue(field, out string value))
            {
                if (isFloat) target.floatValue = float.Parse(value, CultureInfo.InvariantCulture);
                else target.intValue = int.Parse(value, CultureInfo.InvariantCulture);
            }
            // Missing serialized fields deliberately keep the original component initializer defaults.
        }

        private static SerializedProperty Required(SerializedObject data, string field) => data.FindProperty(field)
            ?? throw new InvalidOperationException(Prefix + "PlayerRuntimeSetup is missing " + field);

        private static UnityEngine.Object ReadAssetReference(string value)
        {
            Match guid = Regex.Match(value, @"guid:\s*([0-9a-fA-F]{32})");
            if (!guid.Success)
            {
                if (Regex.IsMatch(value, @"fileID:\s*0\s*}")) return null;
                throw new InvalidOperationException(Prefix + "Unsupported non-asset legacy reference: " + value);
            }
            string path = AssetDatabase.GUIDToAssetPath(guid.Groups[1].Value);
            UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (!asset) throw new InvalidOperationException(Prefix + "Cannot resolve legacy asset GUID " + guid.Groups[1].Value);
            return asset;
        }

        private static List<LegacyData> ReadLegacy(string sceneText)
        {
            var result = new List<LegacyData>();
            // Read only the Controller component block. Never emit or replace YAML text.
            foreach (string block in Regex.Split(sceneText, @"(?m)^--- !u!"))
            {
                if (!Regex.IsMatch(block, @"(?m)^  m_Script:.*guid: " + ControllerGuid + @"[,}]") ) continue;
                Match owner = Regex.Match(block, @"(?m)^  m_GameObject: \{fileID: (\d+)\}");
                if (!owner.Success) throw new InvalidOperationException(Prefix + "Controller block has no GameObject reference.");
                var item = new LegacyData { GameObjectId = long.Parse(owner.Groups[1].Value, CultureInfo.InvariantCulture) };
                bool debug = false;
                foreach (string raw in block.Split('\n'))
                {
                    string line = raw.TrimEnd('\r');
                    if (line == "  _debugAbilities:") { debug = true; continue; }
                    Match field = Regex.Match(line, @"^  ([_A-Za-z][_A-Za-z0-9]*):\s*(.*)$");
                    if (field.Success)
                    {
                        debug = false;
                        item.Values[field.Groups[1].Value] = field.Groups[2].Value;
                    }
                    else if (debug)
                    {
                        Match flag = Regex.Match(line, @"^    (\w+):\s*([01])\s*$");
                        if (flag.Success) item.Values["_debugAbilities." + flag.Groups[1].Value] = flag.Groups[2].Value;
                    }
                }
                result.Add(item);
            }
            return result;
        }
    }
}
