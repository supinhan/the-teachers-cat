using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TeachersCat.Editor
{
    /// <summary>正式单路径章装配。默认只报告；执行入口可用于 -executeMethod，不生成或改写场景文本。</summary>
    public static class PlayerChapterIntegrationBuilder
    {
        private const string Source = "Assets/_Project/Scenes/Sandbox/PlayerMotion/Data";
        private const string Destination = "Assets/_Project/Data/Player";
        private const string ConfigPath = Destination + "/GameConfig_Player.asset";
        private const string DatabasePath = Destination + "/ChapterDatabase_Player.asset";
        private const string Prefix = "[PlayerChapterIntegrationBuilder] ";
        private static readonly string[] Names = { "Ch02_Rain", "Ch03_PianoRoom", "Ch04_Classroom", "Ch05_LateNight", "Ch06_Student", "Ch07_End" };
        private static readonly string[] Guids = { "0e30acbfb8eece845b2e1d106e9ed384", "63c30f661bdec624a8e4d1b0adfeeaa6", "69f734ab584dccd44b5b8afb310ff007", "e0f24092ebf3dc54cb1a856610b5a87b", "c3e698755fe6abd46b61743d5de4bd73", "71f5c1868a329424d88320ecd5e4b2e9" };

        private sealed class AssetPlan : IDisposable
        {
            public GameConfig SourceConfig;
            public ChapterDatabase SourceDatabase;
            public readonly Dictionary<string, Object> Sources = new Dictionary<string, Object>();
            public readonly Dictionary<string, Object> Effective = new Dictionary<string, Object>();
            public readonly List<Object> Temporary = new List<Object>();
            public readonly StringBuilder Report = new StringBuilder();
            public GameConfig Config => AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath) ?? (GameConfig)Effective[ConfigPath];
            public ChapterDatabase Database => AssetDatabase.LoadAssetAtPath<ChapterDatabase>(DatabasePath) ?? (ChapterDatabase)Effective[DatabasePath];
            public void Dispose() { foreach (Object item in Temporary) if (item) Object.DestroyImmediate(item); }
        }

        private sealed class ScenePlan
        {
            public string Path;
            public int Chapter;
            public string Skip;
            public readonly List<string> Changes = new List<string>();
            public DateTime WriteTime;
        }

        [MenuItem("Tools/TeachersCat/Player Chapters/Validate and Summary (Dry Run)")]
        public static void ValidateSinglePathChapters() => Run(false);

        [MenuItem("Tools/TeachersCat/Player Chapters/Execute Migration (Save Assets and Scenes)")]
        public static void MigrateSinglePathChapters() => Run(true);

        private static void Run(bool execute)
        {
            RequireCleanEditor();
            using (AssetPlan assets = PrepareAssets())
            {
                var scenes = new List<ScenePlan>();
                // 全部资源及白名单场景先完成预检；这里没有 SaveScene/SaveAssets 或目录创建。
                for (int i = 0; i < Names.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(Guids[i]);
                    var plan = new ScenePlan { Path = path, Chapter = i + 2 };
                    scenes.Add(plan);
                    string expected = "Assets/_Project/Scenes/Chapters/" + Names[i] + ".unity";
                    if (path != expected || !AssetDatabase.LoadAssetAtPath<SceneAsset>(path))
                    {
                        plan.Path = expected;
                        plan.Skip = "场景路径/GUID 不匹配或缺失";
                        continue;
                    }
                    plan.WriteTime = File.GetLastWriteTimeUtc(path);
                    Scene preview = EditorSceneManager.OpenPreviewScene(path);
                    try { InspectScene(preview, plan, assets, false); }
                    finally { EditorSceneManager.ClosePreviewScene(preview); }
                }
                string frozen = FormatReport(assets, scenes, execute);
                Debug.Log(Prefix + "冻结预检报告（以下计划不会在执行中扩展）：\n" + frozen);
                if (!execute) return;
                RequireCleanEditor();
                foreach (ScenePlan plan in scenes)
                    if (plan.Skip == null && File.GetLastWriteTimeUtc(plan.Path) != plan.WriteTime)
                        throw new InvalidOperationException(Prefix + "预检后场景已变化，全部中止：" + plan.Path);
                CreateMissingAssets(assets);
                // 落盘后的正式资源再次整体校验，任何失败均早于第一份场景保存。
                ValidateFormalAssets(assets);
                SceneSetup[] setup = EditorSceneManager.GetSceneManagerSetup();
                try
                {
                    foreach (ScenePlan plan in scenes)
                    {
                        if (plan.Skip != null) { Debug.Log(Prefix + "跳过 " + plan.Path + "：" + plan.Skip); continue; }
                        if (plan.Changes.Count == 0) { Debug.Log(Prefix + "跳过 " + plan.Path + "：已符合正式配置，无变化。"); continue; }
                        RequireCleanEditor();
                        Scene scene = EditorSceneManager.OpenScene(plan.Path, OpenSceneMode.Single);
                        var actual = new ScenePlan { Path = plan.Path, Chapter = plan.Chapter };
                        InspectScene(scene, actual, assets, false);
                        if (actual.Skip != null || string.Join("\n", actual.Changes) != string.Join("\n", plan.Changes))
                            throw new InvalidOperationException(Prefix + "冻结计划与实际场景不符，未保存：" + plan.Path + "；" + actual.Skip + "；计划=" + string.Join("；", plan.Changes) + "；实际=" + string.Join("；", actual.Changes));
                        InspectScene(scene, actual, assets, true);
                        EditorSceneManager.MarkSceneDirty(scene);
                        if (!EditorSceneManager.SaveScene(scene)) throw new IOException(Prefix + "场景保存失败：" + plan.Path);
                        Debug.Log(Prefix + "已保存 " + plan.Path + "：" + string.Join("；", plan.Changes));
                    }
                }
                finally
                {
                    // 原场景均已确认 clean；只在本工具改动失败时丢弃本工具的未保存改动。
                    if (!Application.isBatchMode) EditorSceneManager.RestoreSceneManagerSetup(setup);
                }
                Debug.Log(Prefix + "执行结束。Ch01_Funeral 为多路径章，始终排除；未运行游戏或验收测试。\n" + frozen);
            }
        }

        private static void RequireCleanEditor()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException(Prefix + "请等待编译/导入结束并退出运行模式。");
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isDirty) throw new InvalidOperationException(Prefix + "已有未保存编辑器场景，拒绝迁移且不会弹窗保存或覆盖：" + scene.name);
            }
        }

        private static T UniqueSource<T>() where T : Object
        {
            string[] guids = AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { Source });
            if (guids.Length != 1) throw new InvalidOperationException(Prefix + Source + " 必须恰好有一个 " + typeof(T).Name);
            T asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guids[0]));
            if (!asset) throw new InvalidOperationException(Prefix + "无法读取源资源 " + typeof(T).Name);
            return asset;
        }

        private static AssetPlan PrepareAssets()
        {
            var plan = new AssetPlan();
            try
            {
                plan.SourceConfig = UniqueSource<GameConfig>();
                plan.SourceDatabase = UniqueSource<ChapterDatabase>();
                AddAsset(plan, ConfigPath, plan.SourceConfig);
                string[] skillGuids = AssetDatabase.FindAssets("t:SkillDefinition", new[] { Source });
                if (skillGuids.Length != SkillIds.All.Count || skillGuids.Length != 8)
                    throw new InvalidOperationException(Prefix + "源目录必须恰好有八份技能资源。");
                var byId = new Dictionary<string, SkillDefinition>();
                foreach (string guid in skillGuids)
                {
                    SkillDefinition skill = AssetDatabase.LoadAssetAtPath<SkillDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                    if (!skill || string.IsNullOrEmpty(skill.Id) || byId.ContainsKey(skill.Id))
                        throw new InvalidOperationException(Prefix + "源技能为空或标识重复。");
                    byId.Add(skill.Id, skill);
                }
                foreach (string id in SkillIds.All)
                {
                    if (!byId.TryGetValue(id, out SkillDefinition source)) throw new InvalidOperationException(Prefix + "缺少源技能：" + id);
                    string path = SkillPath(id);
                    AddAsset(plan, path, source);
                    var effective = (SkillDefinition)plan.Effective[path];
                    if (effective.Id != id) throw new InvalidOperationException(Prefix + "已有正式技能 ID 与路径不符：" + path);
                    plan.Report.AppendLine("技能 " + id + " 解锁章=" + effective.UnlockChapter + "（保留实际配置）");
                }
                AddAsset(plan, DatabasePath, plan.SourceDatabase);
                if (!AssetDatabase.LoadMainAssetAtPath(DatabasePath)) ConfigureNewDatabase(plan.Database, plan);
                ValidateData(plan);
                return plan;
            }
            catch { plan.Dispose(); throw; }
        }

        private static string SkillPath(string id) => Destination + "/Skill_" + id + ".asset";

        private static void AddAsset(AssetPlan plan, string path, Object source)
        {
            Object existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (!existing && (File.Exists(path) || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path))))
                throw new InvalidOperationException(Prefix + "目标路径存在无法读取的资源，拒绝覆盖：" + path);
            if (existing && existing.GetType() != source.GetType()) throw new InvalidOperationException(Prefix + "目标资源类型错误：" + path);
            if (existing && EditorUtility.IsDirty(existing)) throw new InvalidOperationException(Prefix + "正式资源存在未保存修改：" + path);
            Object effective = existing ? existing : Object.Instantiate(source);
            if (!existing) plan.Temporary.Add(effective);
            plan.Sources.Add(path, source);
            plan.Effective.Add(path, effective);
            plan.Report.AppendLine((existing ? "保留已有 " : "复制新增 ") + path);
        }

        private static void ConfigureNewDatabase(ChapterDatabase database, AssetPlan plan)
        {
            var data = new SerializedObject(database);
            SerializedProperty chapters = Field(data, "_chapters");
            chapters.arraySize = 7;
            for (int i = 0; i < 7; i++)
            {
                SerializedProperty chapter = chapters.GetArrayElementAtIndex(i);
                chapter.FindPropertyRelative("_chapterId").intValue = i + 1;
                chapter.FindPropertyRelative("_playerInputEnabled").boolValue = i != 4 && i != 6;
            }
            SerializedProperty skills = Field(data, "_skills");
            skills.arraySize = SkillIds.All.Count;
            for (int i = 0; i < SkillIds.All.Count; i++) skills.GetArrayElementAtIndex(i).objectReferenceValue = plan.Effective[SkillPath(SkillIds.All[i])];
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ValidateData(AssetPlan plan)
        {
            plan.Config.CreateMotionConfig();
            var errors = plan.Database.Validate();
            if (errors.Count != 0) throw new InvalidOperationException(Prefix + "正式数据库无效：\n" + string.Join("\n", errors));
            var serialized = new SerializedObject(plan.Database);
            if (Field(serialized, "_chapters").arraySize != 7) throw new InvalidOperationException(Prefix + "正式数据库必须包含完整七章。");
            for (int id = 1; id <= 7; id++)
                if (!plan.Database.TryGetChapter(id, out ChapterDefinition chapter) || chapter.PlayerInputEnabled != (id != 5 && id != 7))
                    throw new InvalidOperationException(Prefix + "正式数据库章节输入不符合约定：" + id + "；已有资源不覆盖，请手工修正。");
            SerializedProperty skills = Field(serialized, "_skills");
            var expected = new HashSet<Object>();
            foreach (string id in SkillIds.All) expected.Add(plan.Effective[SkillPath(id)]);
            if (skills.arraySize != expected.Count) throw new InvalidOperationException(Prefix + "正式数据库必须引用完整八份正式技能。");
            for (int i = 0; i < skills.arraySize; i++)
                if (!expected.Remove(skills.GetArrayElementAtIndex(i).objectReferenceValue))
                    throw new InvalidOperationException(Prefix + "正式数据库技能引用不是本目录的唯一克隆；已有资源不覆盖。");
            foreach (var pair in plan.Effective)
            {
                string assetPath = AssetDatabase.GetAssetPath(pair.Value);
                if (string.IsNullOrEmpty(assetPath)) continue;
                foreach (string dependency in AssetDatabase.GetDependencies(assetPath, true))
                    if (dependency.StartsWith("Assets/_Project/Scenes/Sandbox/", StringComparison.Ordinal))
                        throw new InvalidOperationException(Prefix + "正式资产仍直接或间接引用 Sandbox：" + pair.Key + " -> " + dependency);
            }
        }

        private static void CreateMissingAssets(AssetPlan plan)
        {
            EnsureFolder(Destination);
            // 技能先落盘，随后新数据库才绑定正式资源；CopyAsset 保留技能的全部用户配置。
            foreach (string id in SkillIds.All) CopyMissing(plan, SkillPath(id));
            CopyMissing(plan, ConfigPath);
            bool newDatabase = !AssetDatabase.LoadMainAssetAtPath(DatabasePath);
            CopyMissing(plan, DatabasePath);
            if (newDatabase)
            {
                ConfigureNewDatabase(plan.Database, plan);
                EditorUtility.SetDirty(plan.Database);
                AssetDatabase.SaveAssetIfDirty(plan.Database);
            }
        }

        private static void CopyMissing(AssetPlan plan, string path)
        {
            if (!AssetDatabase.LoadMainAssetAtPath(path))
            {
                if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(plan.Sources[path]), path))
                    throw new IOException(Prefix + "复制资源失败，未保存任何场景：" + path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            Object result = AssetDatabase.LoadMainAssetAtPath(path);
            if (!result || result.GetType() != plan.Sources[path].GetType()) throw new IOException(Prefix + "无法读回正式资源：" + path);
            plan.Effective[path] = result;
        }

        private static void ValidateFormalAssets(AssetPlan plan) => ValidateData(plan);

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(path))))
                throw new IOException(Prefix + "创建正式资源目录失败：" + path);
        }

        private static List<T> Components<T>(Scene scene) where T : Component
        {
            var result = new List<T>();
            foreach (GameObject root in scene.GetRootGameObjects()) result.AddRange(root.GetComponentsInChildren<T>(true));
            return result;
        }

        private static void InspectScene(Scene scene, ScenePlan plan, AssetPlan assets, bool apply)
        {
            List<PlayerController> players = Components<PlayerController>(scene);
            List<GameplayPath> paths = Components<GameplayPath>(scene);
            List<ChapterDirector> directors = Components<ChapterDirector>(scene);
            var spawns = Components<Transform>(scene).FindAll(t => t.name == "PlayerSpawn");
            if (players.Count != 1 || paths.Count != 1 || spawns.Count != 1 || directors.Count > 1)
            {
                plan.Skip = "要求唯一 PlayerController / GameplayPath / PlayerSpawn，且 ChapterDirector 至多一个；实际=" + players.Count + "/" + paths.Count + "/" + spawns.Count + "/" + directors.Count;
                return;
            }
            PlayerController player = players[0];
            GameplayPath path = paths[0];
            Transform spawn = spawns[0];
            if (!path.IsValid || !Finite(spawn.position) || !Finite(path.Project(spawn.position))) { plan.Skip = "路径或出生位置无效"; return; }
            if (!player.GetComponent<CharacterController>() || !player.GetComponent<PathFollower>()) { plan.Skip = "角色缺少 CharacterController / PathFollower"; return; }
            var runtimeSetup = player.GetComponent<PlayerRuntimeSetup>();
            if (!runtimeSetup)
            {
                plan.Skip = "缺少 PlayerRuntimeSetup；请先运行 Player Runtime Setup/Migrate Loaded and Disk Scenes，再执行正式章节装配。";
                return;
            }
            var playerData = new SerializedObject(runtimeSetup);
            if (!CheckBinding(playerData, "角色", plan, assets)) return;
            SerializedProperty debug = Field(playerData, "_debugAbilities").FindPropertyRelative("OverrideChapter");
            if (debug == null) throw new InvalidOperationException(Prefix + "未找到隐藏调试字段 _debugAbilities.OverrideChapter。");
            ChapterDirector director = directors.Count == 1 ? directors[0] : null;
            SerializedObject directorData = director ? new SerializedObject(director) : null;
            if (director)
            {
                if (!director.enabled || !director.gameObject.activeInHierarchy) { plan.Skip = "已有 Director 被手工停用"; return; }
                if (!CheckBinding(directorData, "Director", plan, assets)) return;
                if (!ReferenceAllowed(directorData, "_player", player) || !ReferenceAllowed(directorData, "_path", path) || !ReferenceAllowed(directorData, "_spawnTransform", spawn))
                { plan.Skip = "已有 Director 引用了其他角色/路径/出生点，保留手工配置"; return; }
            }
            else
            {
                if (Components<Transform>(scene).Exists(t => t.name == "ChapterDirector")) { plan.Skip = "ChapterDirector 名称已由其他对象占用"; return; }
                Change(plan, apply, "新增 ChapterDirector");
            }
            Bind(playerData, "_gameConfig", assets.Config, "角色 GameConfig", plan, apply);
            Bind(playerData, "_chapterDatabase", assets.Database, "角色 ChapterDatabase", plan, apply);
            SetChapter(playerData, plan, apply, "角色");
            if (debug.boolValue) { Change(plan, apply, "关闭 _debugAbilities.OverrideChapter"); if (apply) debug.boolValue = false; }
            if (apply) playerData.ApplyModifiedPropertiesWithoutUndo();
            if (!director && apply)
            {
                var go = new GameObject("ChapterDirector");
                SceneManager.MoveGameObjectToScene(go, scene);
                director = go.AddComponent<ChapterDirector>();
                directorData = new SerializedObject(director);
            }
            if (directorData == null)
            {
                Change(plan, false, "Director 绑定角色/正式配置/数据库/章ID/单路径/出生点");
                return;
            }
            if (director.name != "ChapterDirector") { Change(plan, apply, "Director 对象命名 ChapterDirector"); if (apply) director.gameObject.name = "ChapterDirector"; }
            Bind(directorData, "_player", player, "Director Player", plan, apply);
            Bind(directorData, "_gameConfig", assets.Config, "Director GameConfig", plan, apply);
            Bind(directorData, "_chapterDatabase", assets.Database, "Director ChapterDatabase", plan, apply);
            SetChapter(directorData, plan, apply, "Director");
            Bind(directorData, "_path", path, "Director Path", plan, apply);
            Bind(directorData, "_spawnTransform", spawn, "Director Spawn", plan, apply);
            if (apply) directorData.ApplyModifiedPropertiesWithoutUndo();
        }

        private static bool CheckBinding(SerializedObject data, string label, ScenePlan plan, AssetPlan assets)
        {
            assets.SourceConfig = UniqueSource<GameConfig>();
            assets.SourceDatabase = UniqueSource<ChapterDatabase>();
            Object config = Field(data, "_gameConfig").objectReferenceValue;
            Object database = Field(data, "_chapterDatabase").objectReferenceValue;
            bool old = (!config || config == assets.SourceConfig) && (!database || database == assets.SourceDatabase);
            if ((config && config != assets.SourceConfig && config != assets.Config) || (database && database != assets.SourceDatabase && database != assets.Database))
            { plan.Skip = label + "存在其他手工配置/数据库引用，保留"; return false; }
            int id = Field(data, "_chapterId").intValue;
            if (id != plan.Chapter && !(old && (id == 0 || id == 1)))
            { plan.Skip = label + "已有非迁移旧值的章ID=" + id + "，保留"; return false; }
            return true;
        }

        private static bool ReferenceAllowed(SerializedObject data, string field, Object expected)
        {
            Object current = Field(data, field).objectReferenceValue;
            return !current || current == expected;
        }
        private static void Bind(SerializedObject data, string field, Object value, string label, ScenePlan plan, bool apply)
        {
            if (!value) throw new InvalidOperationException(Prefix + "装配引用已失效，拒绝保存：" + label);
            SerializedProperty property = Field(data, field);
            if (property.objectReferenceValue == value) return;
            Change(plan, apply, label);
            if (apply) property.objectReferenceValue = value;
        }
        private static void SetChapter(SerializedObject data, ScenePlan plan, bool apply, string label)
        {
            SerializedProperty property = Field(data, "_chapterId");
            if (property.intValue == plan.Chapter) return;
            Change(plan, apply, label + " ChapterId=" + plan.Chapter);
            if (apply) property.intValue = plan.Chapter;
        }
        private static void Change(ScenePlan plan, bool apply, string label) { if (!apply) plan.Changes.Add(label); }
        private static SerializedProperty Field(SerializedObject data, string field)
        {
            SerializedProperty property = data.FindProperty(field);
            if (property == null) throw new InvalidOperationException(Prefix + data.targetObject.GetType().Name + " 缺少序列化字段 " + field);
            return property;
        }
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        private static string FormatReport(AssetPlan assets, List<ScenePlan> scenes, bool execute)
        {
            var report = new StringBuilder(execute ? "模式：明确执行迁移\n" : "模式：仅校验/摘要，不创建目录、不改资源、不保存场景\n");
            report.Append(assets.Report);
            report.AppendLine("Ch01_Funeral：跳过，多路径章不在白名单。");
            foreach (ScenePlan scene in scenes)
                report.AppendLine(scene.Path + " [章" + scene.Chapter + "]：" + (scene.Skip != null ? "跳过：" + scene.Skip : scene.Changes.Count == 0 ? "跳过：无变化" : string.Join("；", scene.Changes)));
            report.AppendLine("范围冻结：仅正式数据克隆及上述装配字段；不改 CC 形状、路径几何、材质、相机。已有正式资源不覆盖。实际迁移不等于运行验收。");
            return report.ToString();
        }
    }
}
