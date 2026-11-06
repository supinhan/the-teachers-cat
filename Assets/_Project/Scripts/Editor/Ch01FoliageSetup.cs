using System.Collections.Generic;
using System.IO;
using System.Linq;
using TeachersCat.Core;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 1 章起点一带的树和草：路线两旁都有，离路线和泥土大道越远越密，密度随距离连续变化。
    /// 路线后面的树和草用 HD2D/EnvLit；路线前面的树和前景房子一样用 HD2D/GrayboxOccluder，并加进猫身上 SeeThroughFocus 的遮挡物列表，挡住猫时半透明。
    /// 树用现有贴图，草丛是这里画的像素贴图。放在 [Environment]/Foliage。只改 Ch01_Funeral 和自己的资源，可重复运行。
    /// 注意：Ch01GroundRebuild 会重写遮挡物列表，重跑后要再跑一次这里。
    /// </summary>
    public static class Ch01FoliageSetup
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string Dir = "Assets/_Project/Art/Environment/Ch01_Funeral/Foliage";
        private const string TreeDir = "Assets/_Project/Art/Environment/Ch01_Funeral/Tree";
        private const string BaseMaterial = "Assets/_Project/Art/Environment/Ch01_Funeral/Houses/Materials/M_House_Tree1_Front.mat";
        private const string FrontTreePrefix = "FrontTree_";
        private const float PixelsPerMeter = 32;
        private const int Seed = 20261105;

        // 范围：泥土大道两边（见 Ch01AvenueSetup），z 到地面后沿；大道和小镇之间的草地见 GapX
        private const float XMin = -66, AvenueMin = Ch01AvenueSetup.AvenueMin, AvenueMax = Ch01AvenueSetup.AvenueMax, TownEdge = Ch01AvenueSetup.TownEdge;
        private const float AvenueMargin = 1.6f;   // 树冠离大道边界至少这么远（大道边界有摆动）
        private const float GrassBack = 26, GrassFront = 14, GrassCell = .7f;

        // 路线后面的树：离路 BackNear 米处一格长树的概率是 BackSparse，到 BackFar 米处线性增加到 BackDense
        private const float TreeBack = 46, BackCell = 2.2f;
        private const float BackNear = 2, BackFar = 28, BackSparse = .1f, BackDense = .95f;

        // 路线前面的树：同样越远越密，但整体更疏（离镜头近，占的画面大；镜头在路线前方约 38 米）
        private const float FrontCell = 4;
        private const float FrontNear = 5, FrontFar = 20, FrontSparse = .1f, FrontDense = .45f;
        // 大道和最左边的房子之间 6 米宽的草地：一排 3 棵，大小和大道左边的树一样，一排排往后种
        private static readonly float[] GapX = { 19.3f, 21, 22.7f };
        private const float GapRowSpacing = 5, GapDensity = .85f, GapFrontGap = 9;
        // 猫站着说话或出生的地方前面不放树：起点和 T1 对话
        private static readonly float[] KeepClearX = { -12, 6.85f };
        private const float KeepClearRadius = 2.5f;

        // 草：离路多远最密；路边和最密时一格长草的概率；紧贴路线不长草
        private const float GrassFull = 9, GrassNearRoad = .05f, GrassDeep = .9f, GrassClear = .7f;

        private static readonly string[] TreeTextures = { "T_Ch01_Tree_Dark_01", "T_Ch01_Tree_Dark_02", "T_Ch01_Tree_Dark_03", "T_Ch01_Tree_Dark_04" };
        private static readonly Color32[] GrassPalette =
        {
            new(38, 56, 32, 255), new(54, 76, 38, 255), new(74, 96, 46, 255), new(98, 116, 56, 255),
        };

        private struct Quad
        {
            public Vector3 Foot;
            public Vector2 Size;
            public bool Mirror;
        }

        [MenuItem("Tools/TeachersCat/Setup Ch01 Foliage")]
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
            Directory.CreateDirectory(Dir);
            var roots = scene.GetRootGameObjects();
            var environment = roots.First(g => g.name == "[Environment]").transform;
            var path = roots.SelectMany(g => g.GetComponentsInChildren<GameplayPath>(true)).First(p => p.name == "P1");
            var old = environment.Find("Foliage");
            if (old) Object.DestroyImmediate(old.gameObject);
            var parent = new GameObject("Foliage").transform;
            parent.SetParent(environment, false);

            var routeZ = new Dictionary<int, float>();
            float RouteZ(float x)
            {
                int key = Mathf.RoundToInt(x * 2);
                if (!routeZ.TryGetValue(key, out float z))
                    routeZ[key] = z = path.Evaluate(path.Project(new Vector3(x, 0, 0))).z;
                return z;
            }
            float DistanceToRoad(float x, float z)
            {
                float avenue = x < AvenueMin ? AvenueMin - x : x > AvenueMax ? x - AvenueMax : 0;
                return Mathf.Min(Mathf.Abs(z - RouteZ(x)), avenue);
            }

            var random = new System.Random(Seed);
            float Next() => (float)random.NextDouble();
            var treeTextures = TreeTextures.Select(n => AssetDatabase.LoadAssetAtPath<Texture2D>($"{TreeDir}/{n}.png")).ToArray();

            // 路线后面的树
            var trees = treeTextures.Select(_ => new List<Quad>()).ToArray();
            for (float x = XMin; x < AvenueMin; x += BackCell)
            {
                for (float z = -10; z < TreeBack; z += BackCell)
                {
                    float px = x + Next() * BackCell, pz = z + Next() * BackCell;
                    float side = pz - RouteZ(px);
                    if (side < BackNear) continue;
                    float density = Mathf.Lerp(BackSparse, BackDense, Mathf.InverseLerp(BackNear, BackFar, DistanceToRoad(px, pz)));
                    if (Next() > density) continue;
                    int kind = random.Next(trees.Length);
                    float scale = side > 20 ? 3 : 2;
                    var texture = treeTextures[kind];
                    if (px + texture.width * scale / PixelsPerMeter / 2 > AvenueMin - AvenueMargin) continue;
                    trees[kind].Add(new Quad { Foot = new Vector3(px, 0, pz), Size = new Vector2(texture.width, texture.height) * scale / PixelsPerMeter, Mirror = Next() < .5f });
                }
            }

            // 大道和房子之间的草地
            for (float back = BackNear + 1; back < TreeBack; back += GapRowSpacing)
            {
                foreach (float slot in GapX)
                {
                    if (Next() > GapDensity) continue;
                    float along = Next(), pz = RouteZ(slot) + back + (Next() - .5f) * 1.5f;
                    int kind = random.Next(trees.Length);
                    var texture = treeTextures[kind];
                    float scale = back > 20 ? 3 : 2;
                    trees[kind].Add(new Quad { Foot = new Vector3(GapTreeX(texture, scale, along), 0, pz), Size = new Vector2(texture.width, texture.height) * scale / PixelsPerMeter, Mirror = Next() < .5f });
                }
            }

            // 草
            var grassTextures = Enumerable.Range(1, 3).Select(GrassTexture).ToArray();
            var grass = grassTextures.Select(_ => new List<Quad>()).ToArray();
            for (float x = XMin; x < TownEdge; x += GrassCell)
            {
                for (float z = -22; z < GrassBack; z += GrassCell)
                {
                    float px = x + Next() * GrassCell, pz = z + Next() * GrassCell;
                    float side = pz - RouteZ(px);
                    if (side < -GrassFront || Mathf.Abs(side) < GrassClear) continue;
                    if (px >= AvenueMin - AvenueMargin && px <= AvenueMax + AvenueMargin) continue;
                    if (px > AvenueMax && pz > Ch01AvenueSetup.StreetZMin - 1 && pz < Ch01AvenueSetup.StreetZMax + 1) continue;   // 接到主街的那段路
                    float density = Mathf.Lerp(GrassNearRoad, GrassDeep, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(GrassClear, GrassFull, DistanceToRoad(px, pz))));
                    if (side < 0) density *= .5f;   // 路线前面贴近镜头，再疏一点，不挡猫
                    if (Next() > density) continue;
                    int kind = random.Next(grass.Length);
                    var texture = grassTextures[kind];
                    grass[kind].Add(new Quad { Foot = new Vector3(px, 0, pz), Size = new Vector2(texture.width, texture.height) / PixelsPerMeter, Mirror = Next() < .5f });
                }
            }

            int treeCount = 0, grassCount = 0;
            for (int i = 0; i < trees.Length; i++)
            {
                Build(parent, $"Trees_{i + 1}", treeTextures[i], trees[i], true);
                treeCount += trees[i].Count;
            }
            for (int i = 0; i < grass.Length; i++)
            {
                Build(parent, $"Grass_{i + 1}", grassTextures[i], grass[i], false);
                grassCount += grass[i].Count;
            }

            // 路线前面的树：每棵一个物体，遮挡透视按物体的包围盒判断视线
            var frontMeshes = treeTextures.Select((t, i) => MakeMesh($"Mesh_Foliage_FrontTree_{i + 1}",
                new List<Quad> { new() { Foot = Vector3.zero, Size = new Vector2(t.width, t.height) / PixelsPerMeter } })).ToArray();
            var frontMaterials = treeTextures.Select(FrontMaterial).ToArray();
            var frontParent = new GameObject("FrontTrees").transform;
            frontParent.SetParent(parent, false);
            var frontTrees = new List<Transform>();
            void AddFrontTree(float px, float z, float scale, int kind)
            {
                var go = new GameObject($"{FrontTreePrefix}{frontTrees.Count + 1}");
                go.transform.SetParent(frontParent, false);
                go.transform.position = new Vector3(px, 0, z);
                go.transform.localScale = new Vector3(scale, scale, 1);
                go.AddComponent<MeshFilter>().sharedMesh = frontMeshes[kind];
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = frontMaterials[kind];
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                frontTrees.Add(go.transform);
            }
            for (float x = XMin; x < AvenueMin; x += FrontCell)
            {
                for (float gap = FrontNear; gap < FrontFar; gap += FrontCell)
                {
                    float px = x + Next() * FrontCell, pg = gap + Next() * FrontCell;
                    if (KeepClearX.Any(c => Mathf.Abs(px - c) < KeepClearRadius)) continue;
                    if (Next() > Mathf.Lerp(FrontSparse, FrontDense, Mathf.InverseLerp(FrontNear, FrontFar, pg))) continue;
                    int kind = random.Next(treeTextures.Length);
                    float scale = pg > 13 ? 3 : 2;
                    if (px + treeTextures[kind].width * scale / PixelsPerMeter / 2 > AvenueMin - AvenueMargin) continue;
                    AddFrontTree(px, RouteZ(px) - pg, scale, kind);
                }
            }
            // 主街前面的间隙也种一排
            for (int i = 0; i < GapX.Length; i++)
            {
                if (Next() > GapDensity) continue;
                float z = Ch01AvenueSetup.StreetZMin - GapFrontGap + (Next() - .5f) * 1.5f;
                int kind = random.Next(treeTextures.Length);
                AddFrontTree(GapTreeX(treeTextures[kind], 2, i / (GapX.Length - 1f)), z, 2, kind);
            }
            RegisterOccluders(roots, frontTrees);
            Debug.Log($"[Ch01FoliageSetup] 后面的树 {treeCount} 棵，草 {grassCount} 丛，前面的树 {frontTrees.Count} 棵");
        }

        // 大道和房子之间的树的 x：右边不碰房子，放得下时左边不盖大道；放不下时贴着房子，树冠伸到大道上方
        private static float GapTreeX(Texture2D texture, float scale, float along)
        {
            float half = texture.width * scale / PixelsPerMeter / 2;
            float right = TownEdge - half - .1f, left = AvenueMax + .5f + half;
            return left < right ? Mathf.Lerp(left, right, along) : right;
        }

        // 换掉遮挡物列表里上次的树（已删除的引用也去掉），保留前景房子
        private static void RegisterOccluders(GameObject[] roots, List<Transform> trees)
        {
            var focus = roots.SelectMany(g => g.GetComponentsInChildren<SeeThroughFocus>(true)).FirstOrDefault();
            if (!focus)
            {
                Debug.LogError("[Ch01FoliageSetup] 场景里没有 SeeThroughFocus");
                return;
            }
            var so = new SerializedObject(focus);
            var list = so.FindProperty("_occluders");
            var keep = new List<Object>();
            for (int i = 0; i < list.arraySize; i++)
            {
                var entry = list.GetArrayElementAtIndex(i).objectReferenceValue;
                if (entry && !entry.name.StartsWith(FrontTreePrefix, System.StringComparison.Ordinal)) keep.Add(entry);
            }
            keep.AddRange(trees);
            list.arraySize = keep.Count;
            for (int i = 0; i < keep.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = keep[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Build(Transform parent, string name, Texture2D texture, List<Quad> quads, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = MakeMesh($"Mesh_Foliage_{name}", quads);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = BackMaterial(texture);
            renderer.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        }

        private static Mesh MakeMesh(string name, List<Quad> quads)
        {
            var vertices = new List<Vector3>(quads.Count * 4);
            var uvs = new List<Vector2>(quads.Count * 4);
            var indices = new List<int>(quads.Count * 6);
            foreach (var q in quads)
            {
                int start = vertices.Count;
                float half = q.Size.x / 2, u0 = q.Mirror ? 1 : 0, u1 = 1 - u0;
                vertices.Add(q.Foot + new Vector3(-half, 0, 0));
                vertices.Add(q.Foot + new Vector3(half, 0, 0));
                vertices.Add(q.Foot + new Vector3(half, q.Size.y, 0));
                vertices.Add(q.Foot + new Vector3(-half, q.Size.y, 0));
                uvs.Add(new Vector2(u0, 0));
                uvs.Add(new Vector2(u1, 0));
                uvs.Add(new Vector2(u1, 1));
                uvs.Add(new Vector2(u0, 1));
                indices.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
            }
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(indices, 0);
            mesh.SetNormals(Enumerable.Repeat(Vector3.back, vertices.Count).ToList());
            mesh.SetTangents(Enumerable.Repeat(new Vector4(1, 0, 0, 1), vertices.Count).ToList());
            mesh.RecalculateBounds();
            string meshPath = $"{Dir}/{name}.asset";
            AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);
            return mesh;
        }

        // 和房屋上的树同一套设置（HD2D/EnvLit，透明裁切）
        private static Material BackMaterial(Texture2D texture)
        {
            string path = $"{Dir}/M_Foliage_{texture.name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(AssetDatabase.LoadAssetAtPath<Material>(BaseMaterial));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", texture);
            EditorUtility.SetDirty(material);
            return material;
        }

        // 和前景房子的裁切部件同一套设置（HD2D/GrayboxOccluder，透明裁切）
        private static Material FrontMaterial(Texture2D texture)
        {
            string path = $"{Dir}/M_Foliage_{texture.name}_Occluder.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("HD2D/GrayboxOccluder"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetFloat("_AlphaClip", 1);
            material.SetFloat("_Cutoff", .5f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(material);
            return material;
        }

        // 一丛草：几片从底边长出来的草叶，越往上越亮，叶尖向两边歪；每种固定种子，重跑结果相同
        private static Texture2D GrassTexture(int variant)
        {
            string path = $"{Dir}/T_Ch01_Grass_{variant:00}.png";
            const int width = 26, height = 18;
            var random = new System.Random(Seed + variant);
            var pixels = new Color32[width * height];
            int blades = 8 + variant * 2;
            for (int b = 0; b < blades; b++)
            {
                float x = 4 + (float)random.NextDouble() * (width - 8);
                int h = 5 + random.Next(height - 6);
                float lean = ((float)random.NextDouble() - .5f) * 1.2f;
                int shade = random.Next(2);
                for (int y = 0; y < h; y++)
                {
                    float t = y / (float)h;
                    int px = Mathf.Clamp(Mathf.RoundToInt(x + lean * t * t * h), 0, width - 1);
                    int tone = Mathf.Clamp(Mathf.FloorToInt(t * 3) + shade, 0, GrassPalette.Length - 1);
                    pixels[y * width + px] = GrassPalette[tone];
                    if (y < h / 2 && px + 1 < width) pixels[y * width + px + 1] = GrassPalette[Mathf.Max(0, tone - 1)];
                }
            }
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
