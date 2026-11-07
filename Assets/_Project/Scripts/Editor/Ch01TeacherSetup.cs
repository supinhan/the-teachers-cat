using System.Collections.Generic;
using System.Linq;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Narrative;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 1 章的老师：把黑色方片换成贴图（HD2D/GhostSprite，腿部模糊），演出里的位置和走路路径改到街上和猫走的那条路上，不穿过房屋。
    /// 街上要走到挡路的墙（从立面往街上伸 3 米）前面。同时修正路线移到主街后还留在旧位置的音符、注视点和 T7 的靠近触发区，并把 T5 的路人换成巷子深处的全黑人影。
    /// 只改 Ch01_Funeral 和演出资源，可重复运行。
    /// </summary>
    public static class Ch01TeacherSetup
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string TexturePath = "Assets/_Project/Art/Characters/Teacher/T_Teacher.png";
        // 第 1 章的老师都往右飘（领着猫往右走），用左右镜像的贴图面朝右边（11-06 测试反馈）
        private const string RightTexturePath = "Assets/_Project/Art/Characters/Teacher/T_Teacher_Right.png";
        private const string StudentTexturePath = "Assets/_Project/Art/Characters/Student/T_Student.png";
        private const string MaterialPath = "Assets/_Project/Art/Characters/Teacher/M_Teacher.mat";
        private const float SpriteMeters = 70f / 32f;   // 贴图 70 像素，32 px/m
        private const float WalkZ = -10.2f;             // 街上：挡路的墙前面，前景房屋后面
        private const float LaneZ = -7.3f;              // 猫走的那条路上，比猫靠前一点
        private const string SilhouetteDir = "Assets/_Project/Art/Characters/Silhouettes";
        private const float PixelsPerMeter = 32;
        private const float T5Z = 2.5f;                 // D、E 之间的巷子深处，院墙（z 约 4.25）前面

        private static float Center(float feet) => feet + SpriteMeters / 2;

        // 名字、起点（x、脚底 y、z）、走到的终点 x（与起点相同就是不走）
        private static readonly (string Name, float X, float Feet, float Z, float EndX)[] Teachers =
        {
            ("Teacher_Opening", -36, 0, .3f, 11),   // 进入实机时跑在猫前面，跑出画面
            ("Teacher_T2", 30, 0, WalkZ, 35),       // 主街
            ("Teacher_T4", 78.9f, 13.37f, LaneZ, 78.9f),   // D 的屋面上，避开屋面的两根木柱
            ("Teacher_T7", 172.2f, 10, LaneZ, 172.2f),     // I 的侧墙左边，树枝上
            ("Teacher_T8", 208.8f, 13, LaneZ, 212.5f),     // 平台右端旁边，飘在平台和 K 墙头之间，往楼外退
        };

        [MenuItem("Tools/TeachersCat/Setup Ch01 Teacher")]
        private static void FromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        public static void Apply(Scene scene)
        {
            ImportPixelTexture(StudentTexturePath);
            var material = TeacherMaterial();
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            Transform Find(string name) => all.FirstOrDefault(t => t.name == name);
            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var moved = new Dictionary<Transform, (Vector3 From, Vector3 To)>();

            foreach (var (name, x, feet, z, endX) in Teachers)
            {
                var teacher = Find(name);
                if (!teacher) { Debug.LogError($"[Ch01TeacherSetup] 缺少 {name}"); continue; }
                if (teacher.TryGetComponent(out TexelBlock block)) Object.DestroyImmediate(block);
                teacher.GetComponent<MeshFilter>().sharedMesh = quad;
                teacher.GetComponent<MeshRenderer>().sharedMaterial = material;
                teacher.localScale = new Vector3(SpriteMeters, SpriteMeters, 1);
                var from = new Vector3(x, Center(feet), z);
                teacher.position = from;
                moved[teacher] = (from, new Vector3(endX, Center(feet), z));
                EditorUtility.SetDirty(teacher.gameObject);
            }

            int clips = 0;
            foreach (var director in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<PlayableDirector>(true)))
            {
                if (director.playableAsset is not TimelineAsset timeline) continue;
                foreach (var track in timeline.GetOutputTracks().OfType<TransformMoveTrack>())
                {
                    if (director.GetGenericBinding(track) is not Transform target || !moved.TryGetValue(target, out var path)) continue;
                    foreach (var clip in track.GetClips())
                    {
                        var move = (TransformMoveClip)clip.asset;
                        move.From = path.From;
                        move.To = path.To;
                        EditorUtility.SetDirty(move);
                        clips++;
                    }
                }
            }

            // 路线移到主街后留在旧位置的东西
            var path1 = all.Select(t => t.GetComponent<GameplayPath>()).FirstOrDefault(p => p && p.name == "P1");
            var log = new List<string>();
            void MoveZ(string name, float z)
            {
                var t = Find(name);
                if (!t) { log.Add($"{name} 不存在"); return; }
                t.position = new Vector3(t.position.x, t.position.y, z);
                EditorUtility.SetDirty(t);
                log.Add($"{name} z={z:0.##}");
            }
            Silhouette(Find("T5_NPC_1"), "Woman", 86.2f);
            Silhouette(Find("T5_NPC_2"), "Man", 87.4f);
            RegisterActors(all, Find);
            if (path1)
            {
                foreach (string name in new[] { "Note_T4", "Focus_T5", "Focus_T1", "Trigger_7_Approach" })
                {
                    var t = Find(name);
                    if (t) MoveZ(name, RouteZ(path1, t.position.x));
                }
            }
            SetupEnding(scene, all, Find, path1);
            foreach (var trigger in all.Where(t => t.parent && t.parent.name == "Triggers" && t.GetComponent<BoxCollider>()))
            {
                var bounds = trigger.GetComponent<BoxCollider>().bounds;
                float route = path1 ? RouteZ(path1, trigger.position.x) : 0;
                if (route < bounds.min.z || route > bounds.max.z) Debug.LogWarning($"[Ch01TeacherSetup] 触发区 {trigger.name} z {bounds.min.z:0.#}…{bounds.max.z:0.#} 不包含路线 z {route:0.#}");
            }
            Debug.Log($"[Ch01TeacherSetup] 老师 {moved.Count} 个，改写走路片段 {clips} 个；{string.Join("，", log)}");
        }

        // 触发点 5 的路人：对应龙套的全黑人影，站在巷子深处，脚底落地
        private static void Silhouette(Transform npc, string name, float x)
        {
            if (!npc) { Debug.LogError($"[Ch01TeacherSetup] 缺少 {name} 的人影物体"); return; }
            string path = $"{SilhouetteDir}/T_Silhouette_{name}.png";
            ImportPixelTexture(path);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            string materialPath = $"{SilhouetteDir}/M_Silhouette_{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (!material)
            {
                material = new Material(Shader.Find("HD2D/CutoutSprite"));
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.black);
            EditorUtility.SetDirty(material);
            if (npc.TryGetComponent(out TexelBlock block)) Object.DestroyImmediate(block);
            npc.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            npc.GetComponent<MeshRenderer>().sharedMaterial = material;
            float w = texture.width / PixelsPerMeter, h = texture.height / PixelsPerMeter;
            npc.localScale = new Vector3(w, h, 1);
            npc.position = new Vector3(x, h / 2, T5Z);
            EditorUtility.SetDirty(npc.gameObject);
        }

        // 老师和路人显示在画面里时，挡住他们的前景房子也变半透明（重建流程后列表里的旧引用会失效）
        private static void RegisterActors(List<Transform> all, System.Func<string, Transform> find)
        {
            var focus = all.Select(t => t.GetComponent<SeeThroughFocus>()).FirstOrDefault(f => f);
            if (!focus) return;
            var so = new SerializedObject(focus);
            var list = so.FindProperty("_actors");
            var actors = Teachers.Select(t => t.Name).Concat(new[] { "T5_NPC_1", "T5_NPC_2" }).Select(find).Where(t => t).ToList();
            list.arraySize = actors.Count;
            for (int i = 0; i < actors.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = actors[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // 结尾：猫落地后先走到老师身边的固定位置再开始演出；镜头不跟着老师往右移，注视点固定在墙头
        private const float EndingCatX = 207.7f, EndingFocusX = 205.5f, EndingFeet = 14;   // Platform_206_33（x 206…208，顶面 14 米）的右端

        private static void SetupEnding(Scene scene, List<Transform> all, System.Func<string, Transform> find, GameplayPath path)
        {
            var trigger = all.FirstOrDefault(t => t.name.StartsWith("Trigger_207_32", System.StringComparison.Ordinal));   // 名字后面还有中文后缀
            if (!trigger || !path)
            {
                Debug.LogError("[Ch01TeacherSetup] 缺少结尾触发区或路径 P1");
                return;
            }
            Transform Marker(string name, Vector3 position)
            {
                var t = find(name);
                if (!t)
                {
                    t = new GameObject(name).transform;
                    t.SetParent(trigger.parent, false);
                }
                t.position = position;
                return t;
            }
            var walk = Marker("Walk_T8", new Vector3(EndingCatX, EndingFeet, RouteZ(path, EndingCatX)));
            var focus = Marker("Focus_T8", new Vector3(EndingFocusX, EndingFeet + .5f, RouteZ(path, EndingFocusX)));

            var so = new SerializedObject(trigger.GetComponent<ChapterTrigger>());
            so.FindProperty("_walkTo").objectReferenceValue = walk;
            so.FindProperty("_requireGrounded").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            // 触发区盖住平台到 K 的墙头（x 206…210）：要等落地才开演，跳过平台直接落到墙头也不会错过结尾
            var zone = trigger.GetComponent<BoxCollider>();
            zone.size = new Vector3(4, zone.size.y, zone.size.z);
            zone.center = new Vector3(208 - trigger.position.x, zone.center.y, zone.center.z);
            EditorUtility.SetDirty(zone);

            foreach (var director in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<PlayableDirector>(true)))
            {
                if (director.playableAsset is not TimelineAsset timeline || timeline.name != "TL_Ch01_T8") continue;
                foreach (var track in timeline.GetOutputTracks().OfType<CameraFocusTrack>())
                    foreach (var clip in track.GetClips())
                        director.SetReferenceValue(((CameraFocusClip)clip.asset).Target.exposedName, focus);
                EditorUtility.SetDirty(director);
            }
        }

        private static float RouteZ(GameplayPath path, float x)
        {
            float best = float.MaxValue, z = 0;
            for (float t = 0; t <= path.Length; t += .25f)
            {
                var p = path.Evaluate(t);
                if (Mathf.Abs(p.x - x) < best) { best = Mathf.Abs(p.x - x); z = p.z; }
            }
            return z;
        }

        private static Material TeacherMaterial()
        {
            ImportPixelTexture(TexturePath);
            ImportPixelTexture(RightTexturePath);
            var shader = Shader.Find("HD2D/GhostSprite");
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (!material)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(RightTexturePath));
            // 灵魂：暗淡、略透明，全身都有一点模糊
            material.SetFloat("_BlurMin", 1.2f);
            material.SetFloat("_Dim", .6f);
            material.SetFloat("_Opacity", .8f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void ImportPixelTexture(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }
    }
}
