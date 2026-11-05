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
    /// 街上要走到挡路的墙（从立面往街上伸 3 米）前面。同时修正路线移到主街后还留在旧位置的 T5 路人、音符、注视点和 T7 的靠近触发区。
    /// 只改 Ch01_Funeral 和演出资源，可重复运行。
    /// </summary>
    public static class Ch01TeacherSetup
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string TexturePath = "Assets/_Project/Art/Characters/Teacher/T_Teacher.png";
        private const string StudentTexturePath = "Assets/_Project/Art/Characters/Student/T_Student.png";
        private const string MaterialPath = "Assets/_Project/Art/Characters/Teacher/M_Teacher.mat";
        private const float SpriteMeters = 70f / 32f;   // 贴图 70 像素，32 px/m
        private const float WalkZ = -10.2f;             // 街上：挡路的墙前面，前景房屋后面
        private const float LaneZ = -7.3f;              // 猫走的那条路上，比猫靠前一点

        private static float Center(float feet) => feet + SpriteMeters / 2;

        // 名字、起点（x、脚底 y、z）、走到的终点 x（与起点相同就是不走）
        private static readonly (string Name, float X, float Feet, float Z, float EndX)[] Teachers =
        {
            ("Teacher_Opening", -16, 0, .3f, -8),   // 墓地空地
            ("Teacher_T2", 30, 0, WalkZ, 35),       // 主街
            ("Teacher_T4", 78.9f, 13.37f, LaneZ, 78.9f),   // D 的屋面上，避开屋面的两根木柱
            ("Teacher_T7", 172.2f, 10, LaneZ, 172.2f),     // I 的侧墙左边，树枝上
            ("Teacher_T8", 209.5f, 13, LaneZ, 212.5f),     // K 的墙头，往楼外退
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
            MoveZ("T5_NPC_1", -8.3f);
            MoveZ("T5_NPC_2", -8.3f);
            if (path1)
            {
                foreach (string name in new[] { "Note_T4", "Focus_T5", "Focus_T1", "Trigger_7_Approach" })
                {
                    var t = Find(name);
                    if (t) MoveZ(name, RouteZ(path1, t.position.x));
                }
            }
            foreach (var trigger in all.Where(t => t.parent && t.parent.name == "Triggers" && t.GetComponent<BoxCollider>()))
            {
                var bounds = trigger.GetComponent<BoxCollider>().bounds;
                float route = path1 ? RouteZ(path1, trigger.position.x) : 0;
                if (route < bounds.min.z || route > bounds.max.z) Debug.LogWarning($"[Ch01TeacherSetup] 触发区 {trigger.name} z {bounds.min.z:0.#}…{bounds.max.z:0.#} 不包含路线 z {route:0.#}");
            }
            Debug.Log($"[Ch01TeacherSetup] 老师 {moved.Count} 个，改写走路片段 {clips} 个；{string.Join("，", log)}");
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
            var shader = Shader.Find("HD2D/GhostSprite");
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (!material)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath));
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
