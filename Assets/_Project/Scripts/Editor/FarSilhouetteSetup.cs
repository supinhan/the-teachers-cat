using System;
using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 1、2 章的远景剪影（可重复运行）：
    /// - 远处天际线（T_Far_Skyline）：立在草地（地面 Ground_ChNN）的远边上，从小镇开始（第 1 章过了泥土大道）沿 x 铺到地面尽头，
    ///   放在 [Environment]/Backdrop；原来的远景方块（[Environment]/Far 的 FarBlock_*）只停用；
    /// 天际线一张图里已有远山、树林、城镇三层，左右首尾相接、二方连续地铺。之前试过的房屋群、墓园门剪影已去掉，重跑会删掉场景里留下的。
    /// 都用 HD2D/FarProp（勾选 Alpha Clip）：简单漫反射加地平线雾气，不投影、不参与烘焙。网格按贴图像素尺寸生成（不用 Transform 缩放）。
    /// </summary>
    public static class FarSilhouetteSetup
    {
        private const string SharedDir = "Assets/_Project/Art/Environment/Shared/Far/";
        private static readonly string[] Scenes =
        {
            "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity",
            "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity",   // 最后打开第 1 章
        };

        // 天际线：每个美术像素多少米；贴图上方 60 行是剪影，下方 30 行是实心地带（剪影下沿落在地面上，实心地带埋进地下）
        private const float SkylineMeters = 1f;
        private const int SkylineBaseRows = 30;
        // 从小镇最左边的后景房屋往左多铺这么远（米），地面尽头往右多铺这么远
        private const float SkylineLead = 4f, SkylineTail = 40f;
        // 第 1 章房子都直接在 Town 下：取街道后面（z > BackZ）的当后景，决定天际线从哪里开始铺
        private const float BackZ = 5f;

        // 混向地平线雾色的比例：越远越淡
        private const float SkylineAtmosphere = .45f;

        private const string SkylineName = "FarSkyline", BackdropName = "Backdrop";

        [MenuItem("Tools/TeachersCat/Setup Far Silhouettes (Ch01, Ch02)")]
        public static void Run()
        {
            var skyline = Material("M_Far_Skyline", SharedDir + "T_Far_Skyline.png", SharedDir, SkylineAtmosphere);
            foreach (string path in Scenes)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var env = Root(scene, "[Environment]");
                var log = new List<string> { $"天际线 {Skyline(env, skyline)} 段" };
                var backdrop = env.Find(BackdropName);
                foreach (string old in new[] { "HouseClusters", "CemeteryGate" })
                    if (backdrop && backdrop.Find(old) is { } leftover) Object.DestroyImmediate(leftover.gameObject);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("[FarSilhouetteSetup] 无法保存 " + path);
                Debug.Log($"[FarSilhouetteSetup] {scene.name}：{string.Join("，", log)}");
            }
        }

        private static int Skyline(Transform env, Material material)
        {
            var far = env.Find("Far");
            if (far)
            {
                foreach (Transform child in far)
                    if (child.name.StartsWith("FarBlock_")) child.gameObject.SetActive(false);
                var old = far.Find(SkylineName);   // 之前放在远景层里的那一版
                if (old) Object.DestroyImmediate(old.gameObject);
            }
            var group = Fresh(Child(env, BackdropName), SkylineName);
            var ground = env.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith("Ground_Ch") && t.GetComponent<Renderer>());
            if (!ground) throw new InvalidOperationException("[FarSilhouetteSetup] 没有 [Environment]/Ground_ChNN");
            var edge = ground.GetComponent<Renderer>().bounds;
            var houses = BackHouses(env);
            float from = (houses.Count > 0 ? houses.Min(b => b.min.x) : edge.min.x) - SkylineLead, to = edge.max.x + SkylineTail;
            var texture = (Texture2D)material.GetTexture("_BaseMap");
            var mesh = Quad("Far_Skyline", texture, SkylineMeters, new Vector2(.5f, SkylineBaseRows / (float)texture.height));
            float width = texture.width * SkylineMeters;
            int count = Mathf.CeilToInt((to - from) / width);
            for (int i = 0; i < count; i++)
                Place(group, $"Skyline_{i:00}", mesh, material, new Vector3(from + width * (i + .5f), edge.max.y, edge.max.z));
            return count;
        }

        // 后景房屋显示出来的范围：第 2 章分了 Town/Front、Street、Back；第 1 章房子都直接在 Town 下，取街道后面（z > BackZ）的
        private static List<Bounds> BackHouses(Transform env)
        {
            var back = env.Find("Town/Back");
            var town = env.Find("Town");
            var houses = back ? back.Cast<Transform>() : town ? town.Cast<Transform>() : Enumerable.Empty<Transform>();
            return houses.Select(Bounds).Where(b => b.HasValue).Select(b => b.Value).Where(b => back || b.center.z > BackZ).ToList();
        }

        // 房屋显示出来的部分（生成的模型；关掉显示的白模不算）
        private static Bounds? Bounds(Transform house)
        {
            Bounds? result = null;
            foreach (var r in house.GetComponentsInChildren<Renderer>(false))
            {
                if (!r.enabled) continue;
                if (result is { } b) { b.Encapsulate(r.bounds); result = b; }
                else result = r.bounds;
            }
            return result;
        }

        private static void Place(Transform parent, string name, Mesh mesh, Material material, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            GameObjectUtility.SetStaticEditorFlags(go, 0);
        }

        // 朝 -z（镜头）的面片，尺寸 = 贴图像素 × 每像素米数；pivot 为面片上的锚点（0..1）
        private static Mesh Quad(string name, Texture2D texture, float metersPerPixel, Vector2 pivot, float skirt = 0)
        {
            string path = SharedDir + "Meshes/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh)
            {
                System.IO.Directory.CreateDirectory(SharedDir + "Meshes");
                mesh = new Mesh();
                AssetDatabase.CreateAsset(mesh, path);
            }
            float w = texture.width * metersPerPixel, h = texture.height * metersPerPixel;
            float x0 = -pivot.x * w, y0 = -pivot.y * h;
            mesh.Clear();
            mesh.name = name;
            // skirt：锚点以下再往下延伸这么多米，贴图取最下一行（实心地带）
            float bottom = Mathf.Min(y0, -skirt), v = .5f / texture.height;
            mesh.vertices = new[]
            {
                new Vector3(x0, y0), new Vector3(x0 + w, y0), new Vector3(x0, y0 + h), new Vector3(x0 + w, y0 + h),
                new Vector3(x0, bottom), new Vector3(x0 + w, bottom), new Vector3(x0, y0), new Vector3(x0 + w, y0),
            };
            mesh.normals = Enumerable.Repeat(Vector3.back, 8).ToArray();
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, v), new Vector2(1, v), new Vector2(0, v), new Vector2(1, v) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 6, 5, 5, 6, 7 };
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);
            return mesh;
        }

        private static Material Material(string name, string texturePath, string dir, float atmosphere)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath) ?? throw new InvalidOperationException("[FarSilhouetteSetup] 缺少 " + texturePath);
            string path = dir + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("HD2D/FarProp"));
                AssetDatabase.CreateAsset(material, path);
                material.SetColor("_BaseColor", Color.white);
            }
            material.SetTexture("_BaseMap", texture);
            material.SetFloat("_AlphaClip", 1);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Cutoff", .5f);
            material.SetFloat("_Unlit", 1);   // 照贴图原色画
            material.SetFloat("_Atmosphere", atmosphere);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static Transform Fresh(Transform parent, string name)
        {
            var old = parent.Find(name);
            if (old) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static Transform Child(Transform parent, string name)
        {
            var found = parent.Find(name);
            if (found) return found;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static Transform Root(Scene scene, string name) =>
            scene.GetRootGameObjects().FirstOrDefault(g => g.name == name)?.transform ?? throw new InvalidOperationException($"[FarSilhouetteSetup] {scene.name} 没有 {name}");
    }
}
