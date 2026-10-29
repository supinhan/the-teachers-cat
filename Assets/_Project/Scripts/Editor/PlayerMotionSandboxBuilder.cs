using System;
using System.IO;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

namespace TeachersCat.Editor
{
    /// <summary>按需生成 S00 单路径试验场，不修改章节场景，也不覆盖已有试验场交付物。</summary>
    public static class PlayerMotionSandboxBuilder
    {
        private const string Root = "Assets/_Project/Scenes/Sandbox/PlayerMotion";
        private const string StraightScene = Root + "/PlayerMotionStraight.unity";
        private const string CurveScene = Root + "/PlayerMotionCurve.unity";
        private const string ConfigPath = Root + "/Data/GameConfig_PlayerMotion.asset";
        private const string DatabasePath = Root + "/Data/ChapterDatabase_PlayerMotion.asset";
        private const string CatTexturePath = "Assets/_Project/Art/Characters/Cat/T_Cat.png";

        [MenuItem("Tools/TeachersCat/Build PlayerMotion Sandbox")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("[PlayerMotionSandboxBuilder] 请退出运行模式后再生成试验场。");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // 工具仅新增内容；重复运行不得覆盖用户编辑过的场景或资产。
            if (Directory.Exists(Root))
                throw new InvalidOperationException("[PlayerMotionSandboxBuilder] 输出目录已存在，请先保留或迁移其中内容再生成：" + Root);
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(CatTexturePath);
            if (!texture) throw new InvalidOperationException("[PlayerMotionSandboxBuilder] 缺少已有的猫角色纹理：" + CatTexturePath);
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) throw new InvalidOperationException("[PlayerMotionSandboxBuilder] 未找到 URP Unlit 着色器，未生成场景。");

            PreflightFields();
            try
            {
            EnsureFolder(Root + "/Data");
            EnsureFolder(Root + "/Materials");
            var config = ScriptableObject.CreateInstance<GameConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            CreateAbilityAssets();
            Material floor = MaterialAsset("M_PlayerMotionFloor", shader, new Color(.3f, .38f, .42f));
            Material obstacle = MaterialAsset("M_PlayerMotionObstacle", shader, new Color(.75f, .4f, .22f));
            Material cat = MaterialAsset("M_PlayerMotionCat", shader, Color.white);
            cat.SetTexture("_BaseMap", texture);
            if (cat.HasProperty("_AlphaClip")) cat.SetFloat("_AlphaClip", 1f);
            cat.EnableKeyword("_ALPHATEST_ON");
            EditorUtility.SetDirty(cat);
            BuildScene(false, config, floor, obstacle, cat, StraightScene);
            BuildScene(true, config, floor, obstacle, cat, CurveScene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(StraightScene);
            Debug.Log("[PlayerMotionSandboxBuilder] 已生成两个单路径角色试验场；高级能力仍处于关闭且未配置状态。" +
                "生成不代表验收通过：请运行 EditMode/PlayMode 测试，并手工检查碰撞、显示和引用。");
            }
            catch (Exception exception)
            {
                Debug.LogError("[PlayerMotionSandboxBuilder] 试验场生成失败，部分输出可能保留在：" + Root +
                    "；未删除任何内容，请先保留或迁移输出后重试。" + exception.Message);
                throw;
            }
        }

        private static void BuildScene(bool curved, GameConfig config, Material floor, Material obstacle, Material cat, string scenePath)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                Application.isBatchMode ? NewSceneMode.Single : NewSceneMode.Additive);
            try
            {
            SceneManager.SetActiveScene(scene);
            var root = new GameObject(curved ? "PlayerMotionCurve" : "PlayerMotionStraight");
            Transform systems = Child(root.transform, "[System]");
            Transform paths = Child(root.transform, "[Paths]");
            Transform collision = Child(root.transform, "[Collision]");
            Child(root.transform, "[Gameplay]");
            Child(root.transform, "[Environment]");
            Transform lighting = Child(root.transform, "[Lighting]");
            Child(root.transform, "[Cutscenes]");

            var pathObject = new GameObject("P1_SinglePath");
            pathObject.transform.SetParent(paths, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            if (curved)
            {
                spline.Add(new BezierKnot(new Vector3(0, 0, 0)), TangentMode.AutoSmooth);
                spline.Add(new BezierKnot(new Vector3(9, 0, 0)), TangentMode.AutoSmooth);
                spline.Add(new BezierKnot(new Vector3(18, 0, 5)), TangentMode.AutoSmooth);
                spline.Add(new BezierKnot(new Vector3(30, 0, 5)), TangentMode.AutoSmooth);
            }
            else
            {
                spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
                spline.Add(new BezierKnot(new Vector3(30, 0, 0)), TangentMode.Linear);
            }
            container.Spline = spline;
            var path = pathObject.AddComponent<GameplayPath>();
            path.Rebuild();

            // 宽静态地面覆盖路径范围，远端刻意留出台边，且不设置自动路径连接。
            Box(collision, "Floor_EndsAtLedge", new Vector3(11, -.5f, 2), new Vector3(24, 1, 18), floor);
            var lowTop = path.Evaluate(6f);
            Box(collision, "LowCeiling_Test", lowTop + Vector3.up * 2.4f, new Vector3(3, .25f, 3), obstacle);
            var platform = path.Evaluate(10f);
            Box(collision, "RaisedPlatform_Test", platform + Vector3.up * .4f, new Vector3(2, .8f, 3), obstacle);
            var wall = path.Evaluate(16f);
            var thinWall = Box(collision, "ThinWall_Test_0.08m", wall + Vector3.up * .6f, new Vector3(.08f, 1.2f, 4), obstacle);
            Vector3 tangent = path.Tangent(16f);
            thinWall.transform.rotation = Quaternion.LookRotation(Vector3.Cross(tangent, Vector3.up), Vector3.up);
            Box(collision, "LowerLanding_BeyondLedge", new Vector3(27, -2.5f, 4), new Vector3(7, 1, 14), floor);
            // 路径端点限制水平移动；兜底地面防止端点测试时无限坠落。
            Box(collision, "CatchFloor_NoInfiniteFall", new Vector3(15, -6.5f, 2), new Vector3(40, 1, 24), floor);

            var cameraObject = new GameObject("Camera_PlayerMotion");
            cameraObject.transform.SetParent(systems, false);
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 30f;
            camera.farClipPlane = 150f;
            cameraObject.transform.position = new Vector3(14, 12, -35);
            cameraObject.transform.LookAt(new Vector3(14, 1, 2));
            cameraObject.AddComponent<AudioListener>();
            var lightObject = new GameObject("Directional Light");
            lightObject.transform.SetParent(lighting, false);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1f;
            lightObject.transform.rotation = Quaternion.Euler(45, -30, 0);

            var spawn = new GameObject("PlayerSpawn");
            spawn.transform.SetParent(systems, false);
            spawn.transform.position = path.Evaluate(2f) + Vector3.up * .03f;
            var player = new GameObject("Player");
            player.SetActive(false);
            player.transform.SetParent(systems, false);
            player.transform.position = spawn.transform.position;
            var controller = player.AddComponent<CharacterController>();
            controller.height = 1.5f;
            controller.radius = .28f;
            controller.center = Vector3.up * .75f;
            controller.skinWidth = .02f;
            controller.stepOffset = .15f;
            controller.minMoveDistance = 0f;
            var follower = player.AddComponent<PathFollower>();
            SetReference(follower, "_path", path, true);
            follower.Initialize(path, 2f);

            Transform visualRoot = Child(player.transform, "VisualRoot");
            Transform billboard = Child(visualRoot, "BillboardRoot");
            var facing = billboard.gameObject.AddComponent<SpriteBillboard>();
            SetReference(facing, "_camera", camera, true);
            Transform spin = Child(billboard, "SpinRoot");
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Sprite";
            quad.transform.SetParent(spin, false);
            UnityEngine.Object.DestroyImmediate(quad.GetComponent<Collider>());
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = cat;
            var texture = cat.GetTexture("_BaseMap");
            quad.transform.localScale = new Vector3(texture.width / 32f, texture.height / 32f, 1);
            quad.transform.localPosition = Vector3.up * texture.height / 64f;
            var visual = quad.AddComponent<PlayerVisual>();
            SetReference(visual, "_spriteRenderer", renderer, true);
            Child(player.transform, "FxRoot");
            var gameplay = player.AddComponent<PlayerController>();
            SetReference(gameplay, "_visual", visual, true);
            // S04 迁移期间由控制器确定序列化字段名，此处兼容两种约定写法。
            if (!SetReference(gameplay, "_gameConfig", config, false) && !SetReference(gameplay, "_config", config, false))
                throw new InvalidOperationException("[PlayerMotionSandboxBuilder] 生成试验场前，PlayerController 必须提供序列化字段 _gameConfig 或 _config。");
            SetReference(gameplay, "_chapterDatabase", AssetDatabase.LoadAssetAtPath<ChapterDatabase>(DatabasePath), true);
            var playerData = new SerializedObject(gameplay);
            playerData.FindProperty("_chapterId").intValue = 1;
            playerData.ApplyModifiedPropertiesWithoutUndo();
            player.SetActive(true);
            if (!EditorSceneManager.SaveScene(scene, scenePath)) throw new InvalidOperationException("[PlayerMotionSandboxBuilder] 无法保存场景：" + scenePath);
            }
            finally
            {
                // 仅关闭本工具创建的临时场景，不恢复、重载或丢弃用户场景。
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
        }

        private static void PreflightFields()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var probe = new GameObject("PlayerMotion_FieldPreflight");
                probe.SetActive(false);
                SceneManager.MoveGameObjectToScene(probe, preview);
                CheckFields(probe.AddComponent<PlayerController>(), "_visual", "_gameConfig", "_chapterDatabase", "_chapterId");
                CheckFields(probe.GetComponent<PathFollower>(), "_path");
                CheckFields(probe.AddComponent<PlayerVisual>(), "_spriteRenderer");
                CheckFields(probe.AddComponent<SpriteBillboard>(), "_camera");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
        }

        private static void CheckFields(UnityEngine.Object target, params string[] fields)
        {
            var serialized = new SerializedObject(target);
            foreach (string field in fields)
                if (serialized.FindProperty(field) == null)
                    throw new InvalidOperationException("[PlayerMotionSandboxBuilder] " + target.GetType().Name + " 缺少序列化字段 " + field + "；未生成输出。");
        }

        private static void CreateAbilityAssets()
        {
            var chapter = ScriptableObject.CreateInstance<ChapterDefinition>();
            var chapterData = new SerializedObject(chapter);
            chapterData.FindProperty("_chapterId").intValue = 1;
            chapterData.FindProperty("_nameKey").stringValue = "chapter.01.name";
            chapterData.FindProperty("_playerInputEnabled").boolValue = true;
            chapterData.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(chapter, Root + "/Data/Chapter_PlayerMotion.asset");
            var skills = new SkillDefinition[SkillIds.All.Count];
            for (int i = 0; i < skills.Length; i++)
            {
                string id = SkillIds.All[i];
                var skill = ScriptableObject.CreateInstance<SkillDefinition>();
                var serialized = new SerializedObject(skill);
                serialized.FindProperty("_id").stringValue = id;
                serialized.FindProperty("_enabled").boolValue = id == SkillIds.Jump;
                serialized.FindProperty("_unlockChapter").intValue = id == SkillIds.Jump ? 1 : 0;
                string keyId = LocalizationId(id);
                serialized.FindProperty("_nameKey").stringValue = "skill." + keyId + ".name";
                serialized.FindProperty("_descriptionKey").stringValue = "skill." + keyId + ".description";
                SerializedProperty deps = serialized.FindProperty("_dependencies");
                string[] ids = id == SkillIds.DoubleJump || id == SkillIds.WallReset ? new[] { SkillIds.Jump }
                    : id == SkillIds.AirDash ? new[] { SkillIds.Jump, SkillIds.Dash }
                    : id == SkillIds.Roll ? new[] { SkillIds.Dash } : Array.Empty<string>();
                deps.arraySize = ids.Length;
                for (int d = 0; d < ids.Length; d++) deps.GetArrayElementAtIndex(d).stringValue = ids[d];
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(skill, Root + "/Data/Skill_" + id + ".asset");
                skills[i] = skill;
            }
            var database = ScriptableObject.CreateInstance<ChapterDatabase>();
            var data = new SerializedObject(database);
            SerializedProperty chapters = data.FindProperty("_chapters");
            chapters.arraySize = 1;
            chapters.GetArrayElementAtIndex(0).objectReferenceValue = chapter;
            SerializedProperty definitions = data.FindProperty("_skills");
            definitions.arraySize = skills.Length;
            for (int i = 0; i < skills.Length; i++) definitions.GetArrayElementAtIndex(i).objectReferenceValue = skills[i];
            data.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(database, DatabasePath);
            if (database.Validate().Count != 0) throw new InvalidOperationException("[PlayerMotionSandboxBuilder] 章节数据库校验失败：\n" + string.Join("\n", database.Validate()));
        }

        private static string LocalizationId(string id)
        {
            switch (id)
            {
                case SkillIds.DoubleJump: return "double_jump";
                case SkillIds.WallReset: return "wall_reset";
                case SkillIds.AirDash: return "air_dash";
                case SkillIds.IdleStretch: return "idle_stretch";
                default: return id.ToLowerInvariant();
            }
        }

        private static bool SetReference(UnityEngine.Object target, string field, UnityEngine.Object value, bool required)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null)
            {
                if (required) throw new InvalidOperationException("[PlayerMotionSandboxBuilder] " + target.GetType().Name + " 缺少序列化字段 " + field);
                return false;
            }
            property.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static GameObject Box(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.position = position;
            box.transform.localScale = scale;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            return box;
        }

        private static Material MaterialAsset(string name, Shader shader, Color color)
        {
            var material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, Root + "/Materials/" + name + ".mat");
            return material;
        }

        private static void EnsureFolder(string path)
        {
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
