using System;
using System.Collections.Generic;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TeachersCat.Editor
{
    /// <summary>第一章多路径的最小装配；不迁移资源，不调整路径、旧参数或场景几何。</summary>
    public static class PlayerMultiPathChapterBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string ConfigPath = "Assets/_Project/Data/Player/GameConfig_Player.asset";
        private const string DatabasePath = "Assets/_Project/Data/Player/ChapterDatabase_Player.asset";
        private const string Prefix = "[PlayerMultiPathChapterBuilder] ";

        private sealed class FormalData
        {
            public GameConfig Config;
            public ChapterDatabase Database;
        }

        private sealed class Plan
        {
            public readonly List<string> Changes = new List<string>();
            public readonly List<Action> Writes = new List<Action>();
            public string Summary => string.Join("；", Changes);
            public void Add(string description, Action write)
            {
                Changes.Add(description);
                Writes.Add(write);
            }
        }

        [MenuItem("Tools/TeachersCat/Player Chapters/Validate Chapter One (Dry Run)")]
        public static void ValidateChapterOne() => Run(false);

        [MenuItem("Tools/TeachersCat/Player Chapters/Migrate Chapter One (Save Scene)")]
        public static void MigrateChapterOne() => Run(true);

        private static void Run(bool execute)
        {
            try
            {
                RequireCleanEditor();
                RequireUniqueScene();
                FormalData formal = LoadFormalData();
                string fingerprint = Fingerprint();
                string frozen;
                int count;
                // 只校验磁盘快照；不会复用当前已加载场景或修改其对象。
                Scene preview = EditorSceneManager.OpenPreviewScene(ScenePath);
                try
                {
                    Plan plan = Inspect(preview, formal);
                    frozen = plan.Summary;
                    count = plan.Changes.Count;
                    Debug.Log(Prefix + "全部预检通过：唯一角色/装配/PlayerSpawn，两个有效路径，三个连接均配置有效；出生路径严格取自现有 PathFollower.Path。\n冻结保存计划：" +
                        (count == 0 ? "无变化，不调用任何保存 API。" : frozen) +
                        "\n正式配置和数据库仅校验不改写；第一章允许输入并具有 Jump；WallReset/IdleStretch 等现有解锁配置全部保留。\n范围：仅 Setup 正式引用/章ID/关闭调试覆盖及 Director 装配；不碰 legacy、几何、碰撞、相机、路径和连接。");
                }
                finally { EditorSceneManager.ClosePreviewScene(preview); }

                if (!execute)
                {
                    Debug.Log(Prefix + "只读预检结束；未打开 Single 场景、未改资源、未保存。未运行游戏或验收测试。");
                    return;
                }
                if (count == 0)
                {
                    Debug.Log(Prefix + "已符合第一章正式装配；幂等跳过，无保存、无重开场景。");
                    return;
                }

                RequireCleanEditor();
                if (fingerprint != Fingerprint()) Fail("预检后场景或正式资源依赖已变化，拒绝执行冻结计划。");
                Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                // OpenScene(Single) 可能卸载预检时持有的 Unity 资源，禁止复用旧引用（fake-null）。
                formal = LoadFormalData();
                if (fingerprint != Fingerprint()) Fail("打开场景后资源依赖已变化，未修改或保存。");
                Plan actual = Inspect(scene, formal);
                if (actual.Summary != frozen || actual.Changes.Count != count)
                    Fail("磁盘场景与冻结保存计划不一致，未修改或保存。");
                foreach (Action write in actual.Writes) write();
                Plan remaining = Inspect(scene, LoadFormalData());
                if (remaining.Changes.Count != 0) Fail("装配后复检仍存在变更，拒绝保存：" + remaining.Summary);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) Fail("Unity 场景保存失败；保留编辑器现场供检查。");
                Debug.Log(Prefix + "已通过 Unity API 保存唯一目标场景：" + ScenePath + "\n已执行：" + frozen +
                    "\n未保存或改写任何数据资产，未运行游戏/Unity 验收测试。再次执行无变化时不保存。");
            }
            catch (Exception exception)
            {
                Debug.LogError(Prefix + "第一章装配已中止：" + exception.Message + "\n不会自动保存其他场景或资源；若执行阶段异常，请检查编辑器现场。");
                throw;
            }
        }

        private static void RequireCleanEditor()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                Fail("请退出运行模式并等待编译、导入完成。");
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && scene.isDirty)
                    Fail("已有加载场景存在未保存修改，拒绝打开或迁移，不弹窗保存：" + scene.name);
            }
        }

        private static void RequireUniqueScene()
        {
            var matches = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("Ch01_Funeral t:Scene", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == "Ch01_Funeral") matches.Add(path);
            }
            if (matches.Count != 1 || matches[0] != ScenePath || !AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath))
                Fail("必须存在唯一 Ch01_Funeral 场景且位于约定正式路径；实际：" + string.Join("；", matches));
        }

        private static FormalData LoadFormalData()
        {
            var data = new FormalData
            {
                Config = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath),
                Database = AssetDatabase.LoadAssetAtPath<ChapterDatabase>(DatabasePath)
            };
            if (!data.Config || !data.Database) Fail("正式 GameConfig 或 ChapterDatabase 缺失/类型错误；本工具不创建或覆盖资源。");
            // 依赖同样必须 clean，避免用未保存的技能配置验证后写入场景。
            foreach (string path in AssetDatabase.GetDependencies(new[] { ConfigPath, DatabasePath }, true))
            {
                if (path.StartsWith("Assets/_Project/Scenes/Sandbox/", StringComparison.Ordinal))
                    Fail("正式资源仍依赖 Sandbox，拒绝迁移：" + path);
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (asset && EditorUtility.IsDirty(asset)) Fail("正式资源或其依赖尚未保存：" + path);
            }
            data.Config.CreateMotionConfig();
            if (!data.Database.TryGetChapter(1, out ChapterDefinition chapter) || !chapter.PlayerInputEnabled)
                Fail("正式数据库第一章缺失、重复或不允许玩家输入。");
            if (!data.Database.TryGetSkillsFor(1, out ChapterAbilitySet abilities, out var errors))
                Fail("正式数据库校验失败：" + string.Join("；", errors));
            if (!abilities.Contains(SkillIds.Jump)) Fail("第一章必须具有初始 Jump 技能；不会改写已有技能解锁章。");
            return data;
        }

        private static string Fingerprint() => AssetDatabase.GetAssetDependencyHash(ScenePath) + "/" +
            AssetDatabase.GetAssetDependencyHash(ConfigPath) + "/" + AssetDatabase.GetAssetDependencyHash(DatabasePath);

        private static Plan Inspect(Scene scene, FormalData formal)
        {
            var players = Components<PlayerController>(scene);
            var setups = Components<PlayerRuntimeSetup>(scene);
            var paths = Components<GameplayPath>(scene);
            var links = Components<PathLink>(scene);
            var directors = Components<ChapterDirector>(scene);
            var spawns = Components<Transform>(scene).FindAll(t => t.name == "PlayerSpawn");
            if (players.Count != 1 || setups.Count != 1 || spawns.Count != 1 || paths.Count != 2 || links.Count != 3 || directors.Count > 1)
                Fail("要求唯一角色/Setup/PlayerSpawn、恰好两个路径/三个连接、至多一个 Director；实际=" +
                    players.Count + "/" + setups.Count + "/" + spawns.Count + "/" + paths.Count + "/" + links.Count + "/" + directors.Count);
            PlayerController player = players[0];
            PlayerRuntimeSetup setup = setups[0];
            PathFollower follower = player.GetComponent<PathFollower>();
            if (setup.gameObject != player.gameObject || !follower || !player.GetComponent<CharacterController>())
                Fail("唯一 Setup 必须属于唯一角色，角色必须已有 PathFollower/CharacterController。");
            if (!player.isActiveAndEnabled || !setup.isActiveAndEnabled || !follower.isActiveAndEnabled)
                Fail("角色、装配或路径跟随器已停用，拒绝覆盖手工状态。");
            foreach (GameplayPath path in paths)
                if (!path.isActiveAndEnabled || !path.IsValid) Fail("场景路径无效或已停用：" + path.name);
            GameplayPath birthPath = follower.Path;
            if (!birthPath || !paths.Contains(birthPath)) Fail("现有 PathFollower.Path 未指向本场景两个路径之一，不能猜测出生路径。");
            Transform spawn = spawns[0];
            if (!Finite(spawn.position) || !Finite(birthPath.Project(spawn.position)) || !Finite(birthPath.Evaluate(birthPath.Project(spawn.position))))
                Fail("出生点或出生路径投影无效。");
            foreach (PathLink link in links)
            {
                if (!paths.Contains(link.From) || !paths.Contains(link.To)) Fail("连接引用了本场景之外的路径：" + link.name);
                if (!link.IsConfigurationValid(out string reason)) Fail("连接配置无效：" + link.name + "；" + reason);
                if (!link.isActiveAndEnabled) Fail("连接已停用，拒绝覆盖手工状态：" + link.name);
            }

            var plan = new Plan();
            var setupData = new SerializedObject(setup);
            CheckFormalBinding(setupData, formal, true);
            Bind(plan, setupData, "_gameConfig", formal.Config, "Setup 绑定正式配置");
            Bind(plan, setupData, "_chapterDatabase", formal.Database, "Setup 绑定正式数据库");
            SetInteger(plan, setupData, "_chapterId", 1, "Setup 章ID=1");
            SerializedProperty debug = Field(setupData, "_debugAbilities").FindPropertyRelative("OverrideChapter");
            if (debug == null) Fail("缺少 Setup 调试覆盖字段。");
            if (debug.boolValue) plan.Add("关闭 Setup 调试章节覆盖", () =>
            {
                debug.boolValue = false;
                setupData.ApplyModifiedPropertiesWithoutUndo();
            });

            if (directors.Count == 0)
            {
                if (Components<Transform>(scene).Exists(t => t.name == "ChapterDirector")) Fail("ChapterDirector 名称被无 Director 组件的对象占用。");
                plan.Add("新增唯一 Director 并绑定角色/Setup/正式配置/数据库/章1/现有出生路径/PlayerSpawn", () =>
                {
                    var go = new GameObject("ChapterDirector");
                    SceneManager.MoveGameObjectToScene(go, scene);
                    var data = new SerializedObject(go.AddComponent<ChapterDirector>());
                    Field(data, "_player").objectReferenceValue = player;
                    Field(data, "_setup").objectReferenceValue = setup;
                    Field(data, "_gameConfig").objectReferenceValue = formal.Config;
                    Field(data, "_chapterDatabase").objectReferenceValue = formal.Database;
                    Field(data, "_chapterId").intValue = 1;
                    Field(data, "_path").objectReferenceValue = birthPath;
                    Field(data, "_spawnTransform").objectReferenceValue = spawn;
                    data.ApplyModifiedPropertiesWithoutUndo();
                });
            }
            else
            {
                ChapterDirector director = directors[0];
                if (!director.isActiveAndEnabled) Fail("已有 Director 已停用，拒绝覆盖。");
                var data = new SerializedObject(director);
                CheckFormalBinding(data, formal, false);
                Bind(plan, data, "_player", player, "Director 绑定角色");
                Bind(plan, data, "_setup", setup, "Director 绑定 Setup");
                Bind(plan, data, "_gameConfig", formal.Config, "Director 绑定正式配置");
                Bind(plan, data, "_chapterDatabase", formal.Database, "Director 绑定正式数据库");
                SetInteger(plan, data, "_chapterId", 1, "Director 章ID=1");
                Bind(plan, data, "_path", birthPath, "Director 绑定现有出生路径");
                Bind(plan, data, "_spawnTransform", spawn, "Director 绑定 PlayerSpawn");
            }
            return plan;
        }

        private static void CheckFormalBinding(SerializedObject data, FormalData formal, bool legacySetup)
        {
            CheckReference(data, "_gameConfig", formal.Config);
            CheckReference(data, "_chapterDatabase", formal.Database);
            int id = Field(data, "_chapterId").intValue;
            bool legacy = legacySetup && Field(data, "_gameConfig").objectReferenceValue == null;
            if (id != 1 && !(legacy && id == 0)) Fail(data.targetObject.GetType().Name + " 已有冲突章ID=" + id + "，不覆盖。");
        }

        private static void CheckReference(SerializedObject data, string field, Object expected)
        {
            SerializedProperty property = Field(data, field);
            Object current = property.objectReferenceValue;
            if ((!current && property.objectReferenceInstanceIDValue != 0) || (current && current != expected))
                Fail(data.targetObject.GetType().Name + " 字段 " + field + " 已有非正式/冲突/丢失引用，拒绝覆盖。");
        }

        private static void Bind(Plan plan, SerializedObject data, string field, Object value, string description)
        {
            if (!value) Fail("目标绑定引用失效：" + description);
            CheckReference(data, field, value);
            SerializedProperty property = Field(data, field);
            if (property.objectReferenceValue == value) return;
            plan.Add(description, () =>
            {
                property.objectReferenceValue = value;
                data.ApplyModifiedPropertiesWithoutUndo();
            });
        }

        private static void SetInteger(Plan plan, SerializedObject data, string field, int value, string description)
        {
            SerializedProperty property = Field(data, field);
            if (property.intValue == value) return;
            plan.Add(description, () =>
            {
                property.intValue = value;
                data.ApplyModifiedPropertiesWithoutUndo();
            });
        }

        private static SerializedProperty Field(SerializedObject data, string name)
        {
            SerializedProperty property = data.FindProperty(name);
            if (property == null) Fail(data.targetObject.GetType().Name + " 缺少序列化字段：" + name);
            return property;
        }

        private static List<T> Components<T>(Scene scene) where T : Component
        {
            var result = new List<T>();
            foreach (GameObject root in scene.GetRootGameObjects()) result.AddRange(root.GetComponentsInChildren<T>(true));
            return result;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        private static void Fail(string message) => throw new InvalidOperationException(Prefix + message);
    }
}
