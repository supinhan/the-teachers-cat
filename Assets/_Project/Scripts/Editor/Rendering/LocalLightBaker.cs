using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 局部光源烘焙：把场景里所有启用的点光源与聚光灯按美术像素（1/32 米）烘焙到使用 HD2D/EnvLit 的网格表面，
    /// 结果写入场景旁的 &lt;场景名&gt;_LocalLight.exr，由 [Lighting]/LocalLightBake 设为全局参数；之后 EnvLit 不再计算这些实时光源，实时光源只照精灵。
    /// 光照公式与 EnvLit 的实时局部光源一致（URP 的距离衰减与聚光角度衰减、法线朝向，不投影），只是每个美术像素取像素中心算一次，整格受光。
    /// 做法：网格按"共顶点、同一平面"分块，每块在自己的平面上按世界坐标 1/32 米划格（轴对齐的面与美术像素格对齐）；
    /// 超过 128 格的大块按 64 格切成小块并切开网格，只给有光源照到的块分配图集空间，没照到的块指向一格黑色；每块外围留 1 格延伸的边。
    /// 只处理网格为资源文件的渲染器（生成的房屋、地面）；TexelBlock 运行时网格没有第三套 UV，着色器对它们仍按实时光源计算。
    /// 网格会被改写（切分、加第三套 UV），重新生成房屋后须重新烘焙。
    /// </summary>
    public static class LocalLightBaker
    {
        private const string EnvLitShader = "HD2D/EnvLit";
        private const float DimLimit = .02f;
        private const int TexelsPerMeter = 32, TileSize = 64, BigChart = 128, AtlasWidth = 4096, MaxAtlasHeight = 16384;
        private static readonly Vector2 ZeroTexel = new(3.5f, 1.5f);   // 图集左下角保留区：(0,0) 为"未烘焙"，(2..4, 0..2) 为黑色已烘焙

        private struct LightInfo
        {
            public Vector3 Position;
            public float Range, InvRangeSqr;
            public Vector3 Color;
            public bool Spot;
            public Vector3 SpotDirection;
            public float A, B;
            public float WallReach;   // 大于 0 时，朝镜头的面只照到光源前后这么远（米）以内，后面的墙不照
        }

        // 平台提示光（[Lighting]/PlatformCues 的 Sides、Ends）只照平台：Sides 在平台朝街面前方 1.1 米，Ends 在平台两端、比平台中线靠前 0.5 米
        private static float WallReachFor(Light l)
        {
            var parent = l.transform.parent;
            if (!parent || !parent.parent || parent.parent.name != "PlatformCues") return 0;
            return parent.name switch { "Sides" => 1.25f, "Ends" => .3f, _ => 0 };
        }

        // 图集中的一块：平面基、块在平面纹素坐标里的范围（不含外围 1 格）与照到它的光源
        private sealed class Alloc
        {
            public Vector3 U, V, N;
            public float PlaneD;
            public Vector2Int Min, Size;
            public List<LightInfo> Lights;
            public Vector2Int Position;   // 打包后在图集中的左下角（含外围）
            public bool Dropped;
        }

        // 新网格的一个顶点：原始三个顶点的重心坐标插值；UV3 待打包后按所属块换算
        private struct NewVertex
        {
            public int I0, I1, I2;
            public Vector3 Bary;
            public int Alloc;      // -1 为黑色纹素
            public Vector2 Q;      // 平面纹素坐标
        }

        [MenuItem("Tools/TeachersCat/Bake Local Lights")]
        public static void BakeActiveScene() => Bake(EditorSceneManager.GetActiveScene());

        /// <summary>打开第 1 章并烘焙，供 BuildRequestRunner 调用。</summary>
        [MenuItem("Tools/TeachersCat/Bake Local Lights (Ch01)")]
        public static void BakeChapter1() => Bake(EditorSceneManager.OpenScene("Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity", OpenSceneMode.Single));

        public static void Bake(UnityEngine.SceneManagement.Scene scene)
        {
            var watch = Stopwatch.StartNew();
            var roots = scene.GetRootGameObjects();
            _occlude = UsesOcclusion(scene);
            _minDistanceSqr = _occlude ? .36f : 0;   // 灯贴着表面时不要照出一个刺眼的亮点：0.6 米以内亮度不再增加
            var lights = roots.SelectMany(r => r.GetComponentsInChildren<Light>(false))
                .Where(l => l.enabled && l.intensity > 0 && (l.type == LightType.Point || l.type == LightType.Spot))
                .Select(ToInfo).ToList();

            var renderers = roots.SelectMany(r => r.GetComponentsInChildren<MeshRenderer>(false))
                .Where(r => r.enabled && r.sharedMaterials.Any(m => m && m.shader && m.shader.name == EnvLitShader)).ToList();
            var byMesh = new Dictionary<Mesh, MeshRenderer>();
            int shared = 0;
            foreach (var r in renderers)
            {
                var filter = r.GetComponent<MeshFilter>();
                var mesh = filter ? filter.sharedMesh : null;
                if (!mesh || !AssetDatabase.Contains(mesh) || r.GetComponent<TexelBlock>()) continue;
                if (byMesh.ContainsKey(mesh)) { shared++; continue; }
                byMesh[mesh] = r;
            }

            var allocs = new List<Alloc>();
            var rebuilt = new List<(Mesh Mesh, Mesh Source, List<NewVertex> Vertices, List<int>[] Triangles)>();
            foreach (var (mesh, renderer) in byMesh)
            {
                var near = lights.Where(l => renderer.bounds.SqrDistance(l.Position) < l.Range * l.Range).ToList();
                rebuilt.Add((mesh, mesh, Split(mesh, renderer.transform.localToWorldMatrix, near, allocs), null));
            }

            // 照得太暗的块（粗取样最亮不到 DimLimit）不占图集，改指黑色纹素
            int dropped = 0;
            foreach (var a in allocs)
            {
                float peak = 0;
                for (int j = 0; j <= a.Size.y; j += 4)
                for (int i = 0; i <= a.Size.x; i += 4)
                {
                    Vector3 p = a.U * ((a.Min.x + Mathf.Min(i, a.Size.x - .5f)) / TexelsPerMeter) + a.V * ((a.Min.y + Mathf.Min(j, a.Size.y - .5f)) / TexelsPerMeter) + a.N * a.PlaneD;
                    Vector3 sum = Vector3.zero;
                    foreach (var l in a.Lights) sum += Shade(l, p, a.N);
                    peak = Mathf.Max(peak, Mathf.Max(sum.x, Mathf.Max(sum.y, sum.z)));
                }
                a.Dropped = peak < DimLimit;
                if (a.Dropped) dropped++;
            }

            // 打包：按高度从大到小排成横条
            int x = 5, y = 0, row = 3;   // 左下角 5 × 3 为保留区
            foreach (var a in allocs.Where(a => !a.Dropped).OrderByDescending(a => a.Size.y))
            {
                int w = a.Size.x + 2, h = a.Size.y + 2;
                if (x + w > AtlasWidth) { x = 0; y += row; row = 0; }
                a.Position = new Vector2Int(x, y);
                x += w;
                row = Mathf.Max(row, h);
            }
            int height = Mathf.Max(4, y + row);
            if (height > MaxAtlasHeight)
            {
                Debug.LogError($"[LocalLightBaker] 图集需要 {AtlasWidth} × {y + row}，超过 {MaxAtlasHeight}，未烘焙。");
                return;
            }

            var occluders = _occlude ? AddOccluders(renderers) : new List<GameObject>();

            // 计算光照
            // RGBAHalf：每纹素 4 个半精度，未用的纹素为 0（透明度 0 即"未烘焙"）
            var pixels = new ushort[AtlasWidth * height * 4];
            ushort one = Mathf.FloatToHalf(1);
            void Put(int px, int py, Vector3 c)
            {
                int o = (py * AtlasWidth + px) * 4;
                pixels[o] = Mathf.FloatToHalf(c.x);
                pixels[o + 1] = Mathf.FloatToHalf(c.y);
                pixels[o + 2] = Mathf.FloatToHalf(c.z);
                pixels[o + 3] = one;
            }
            for (int ty = 0; ty < 3; ty++)
            for (int tx = 2; tx < 5; tx++)
                Put(tx, ty, Vector3.zero);
            long texels = 0;
            foreach (var a in allocs)
            {
                if (a.Dropped) continue;
                int w = a.Size.x + 2, h = a.Size.y + 2;
                for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float qx = a.Min.x + i - 1 + .5f, qy = a.Min.y + j - 1 + .5f;
                    Vector3 p = a.U * (qx / TexelsPerMeter) + a.V * (qy / TexelsPerMeter) + a.N * a.PlaneD;
                    Vector3 sum = Vector3.zero;
                    foreach (var l in a.Lights) sum += ShadeOccluded(l, p, a.N);
                    Put(a.Position.x + i, a.Position.y + j, sum);
                }
                texels += w * h;
            }

            // 写回网格
            foreach (var go in occluders) UnityEngine.Object.DestroyImmediate(go);
            int vertexCount = 0;
            foreach (var (mesh, source, vertices, _) in rebuilt) vertexCount += Apply(mesh, vertices, allocs);

            string path = Path.Combine(Path.GetDirectoryName(scene.path) ?? "Assets", Path.GetFileNameWithoutExtension(scene.path) + "_LocalLight.exr").Replace('\\', '/');
            var texture = new Texture2D(AtlasWidth, height, TextureFormat.RGBAHalf, false, true);
            texture.SetPixelData(pixels, 0);
            texture.Apply(false);
            File.WriteAllBytes(path, texture.EncodeToEXR(Texture2D.EXRFlags.CompressZIP));
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Point;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.maxTextureSize = MaxAtlasHeight;
                var settings = importer.GetDefaultPlatformTextureSettings();
                settings.format = TextureImporterFormat.RGB9E5;   // 每纹素 4 字节的 HDR；"未烘焙"由第三套 UV 为 0 判断，不需要透明通道
                settings.maxTextureSize = MaxAtlasHeight;
                importer.SetPlatformTextureSettings(settings);
                importer.SaveAndReimport();
            }

            var lighting = roots.FirstOrDefault(r => r.name == "[Lighting]")?.transform ?? new GameObject("[Lighting]").transform;
            var holder = lighting.Find("LocalLightBake") ?? new GameObject("LocalLightBake").transform;
            holder.SetParent(lighting, false);
            var bake = holder.GetComponent<LocalLightBake>() ?? holder.gameObject.AddComponent<LocalLightBake>();
            bake.Atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            // 运行时只点亮猫与 NPC 附近的实时光源：指向猫身上的 SeeThroughFocus
            var focus = roots.SelectMany(r => r.GetComponentsInChildren<SeeThroughFocus>(true)).FirstOrDefault();
            var so = new SerializedObject(bake);
            so.FindProperty("_focus").objectReferenceValue = focus;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(bake);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LocalLightBaker] {scene.name}：{lights.Count} 个光源，{byMesh.Count} 个网格（{shared} 个共用网格的渲染器跳过），" +
                      $"{allocs.Count} 块（{dropped} 块太暗不占图集）、{texels} 纹素，图集 {AtlasWidth} × {height}，网格顶点 {vertexCount}，用时 {watch.Elapsed.TotalSeconds:0.0} 秒 → {path}");
        }

        private static LightInfo ToInfo(Light l)
        {
            Color c = l.color.linear * l.intensity;
            if (l.useColorTemperature) c *= Mathf.CorrelatedColorTemperatureToRGB(l.colorTemperature);
            var info = new LightInfo
            {
                Position = l.transform.position, Range = l.range, InvRangeSqr = 1f / Mathf.Max(l.range * l.range, 1e-4f),
                Color = new Vector3(c.r, c.g, c.b), Spot = l.type == LightType.Spot, SpotDirection = -l.transform.forward,
                WallReach = WallReachFor(l),
            };
            if (info.Spot)
            {
                float cosOuter = Mathf.Cos(Mathf.Deg2Rad * l.spotAngle * .5f), cosInner = Mathf.Cos(Mathf.Deg2Rad * l.innerSpotAngle * .5f);
                info.A = 1f / Mathf.Max(cosInner - cosOuter, .001f);
                info.B = -cosOuter * info.A;
            }
            return info;
        }

        // 与 EnvLit 的实时局部光源相同：color × (URP 距离衰减 × 聚光角度衰减) × saturate(N·L)
        // 挡光（第 2 章）：纹素到灯之间有不透明的模型就不算这盏灯，按美术像素成格。碰撞和裁切薄片（叶子、旗帜）不挡。
        // 第 1 章的灯都按房屋摆好，不开：多几千万条射线
        private const int OcclusionLayer = 31;
        private const float OcclusionOffset = .03f;
        private static bool _occlude;
        private static float _minDistanceSqr;

        private static bool UsesOcclusion(UnityEngine.SceneManagement.Scene scene) => scene.name == "Ch02_Rain";

        private static List<GameObject> AddOccluders(IEnumerable<MeshRenderer> renderers)
        {
            var created = new List<GameObject>();
            foreach (var r in renderers)
            {
                var filter = r.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh || r.GetComponent<TexelBlock>() || r.sharedMaterials.Any(m => m && m.IsKeywordEnabled("_ALPHATEST_ON"))) continue;
                var go = new GameObject("LocalLightOccluder") { hideFlags = HideFlags.HideAndDontSave, layer = OcclusionLayer };
                go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
                go.transform.localScale = r.transform.lossyScale;
                go.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                created.Add(go);
            }
            Physics.SyncTransforms();
            return created;
        }

        private static Vector3 ShadeOccluded(LightInfo l, Vector3 p, Vector3 n)
        {
            var color = Shade(l, p, n);
            if (!_occlude || color.sqrMagnitude < 1e-5f) return color;
            var from = p + n * OcclusionOffset;
            var d = l.Position - from;
            float distance = d.magnitude;
            return distance > .06f && Physics.Raycast(from, d / distance, distance - .05f, 1 << OcclusionLayer, QueryTriggerInteraction.Ignore) ? Vector3.zero : color;
        }

        private static Vector3 Shade(LightInfo l, Vector3 p, Vector3 n)
        {
            Vector3 d = l.Position - p;
            float distSqr = Mathf.Max(d.sqrMagnitude, 6.1e-5f);
            Vector3 dir = d / Mathf.Sqrt(distSqr);
            distSqr = Mathf.Max(distSqr, _minDistanceSqr);
            float ndl = Vector3.Dot(n, dir);
            if (ndl <= 0) return Vector3.zero;
            float factor = distSqr * l.InvRangeSqr, smooth = Mathf.Clamp01(1 - factor * factor);
            float atten = smooth * smooth / distSqr;
            if (l.Spot)
            {
                float s = Mathf.Clamp01(Vector3.Dot(l.SpotDirection, dir) * l.A + l.B);
                atten *= s * s;
            }
            return l.Color * (atten * ndl);
        }

        // 分块、切大块、分配图集；返回新网格的顶点（引用原始顶点的重心插值）与三角形（写在 vertices 之后由 Apply 生成）
        private static List<NewVertex> Split(Mesh mesh, Matrix4x4 toWorld, List<LightInfo> lights, List<Alloc> allocs)
        {
            var positions = mesh.vertices;
            var world = positions.Select(p => toWorld.MultiplyPoint3x4(p)).ToArray();
            var output = new List<NewVertex>();
            var subTriangles = new List<int>[mesh.subMeshCount];
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                subTriangles[sub] = new List<int>();
                var tris = mesh.GetTriangles(sub);
                int count = tris.Length / 3;
                // 并查集：共顶点且同一平面的三角形为一块
                var parent = Enumerable.Range(0, count).ToArray();
                int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
                var normals = new Vector3[count];
                var planes = new float[count];
                var valid = new bool[count];
                for (int t = 0; t < count; t++)
                {
                    Vector3 a = world[tris[t * 3]], b = world[tris[t * 3 + 1]], c = world[tris[t * 3 + 2]];
                    var n = Vector3.Cross(b - a, c - a);
                    valid[t] = n.sqrMagnitude > 1e-12f;
                    normals[t] = valid[t] ? n.normalized : Vector3.up;
                    planes[t] = Vector3.Dot(normals[t], a);
                }
                var byVertex = new Dictionary<int, List<int>>();
                for (int t = 0; t < count; t++)
                    for (int k = 0; k < 3; k++)
                    {
                        int v = tris[t * 3 + k];
                        if (!byVertex.TryGetValue(v, out var list)) byVertex[v] = list = new List<int>();
                        list.Add(t);
                    }
                foreach (var list in byVertex.Values)
                    for (int i = 1; i < list.Count; i++)
                    {
                        int a = list[0], b = list[i];
                        if (Vector3.Dot(normals[a], normals[b]) > .999f && Mathf.Abs(planes[a] - planes[b]) < 1e-3f)
                            parent[Find(a)] = Find(b);
                    }
                foreach (var chart in Enumerable.Range(0, count).GroupBy(Find))
                    EmitChart(chart.ToList(), tris, world, normals[chart.Key], planes[chart.Key], valid[chart.Key], lights, allocs, output, subTriangles[sub]);
            }
            _pendingTriangles[mesh] = subTriangles;
            return output;
        }

        private static readonly Dictionary<Mesh, List<int>[]> _pendingTriangles = new();

        private static void EmitChart(List<int> chart, int[] tris, Vector3[] world, Vector3 n, float planeD, bool valid,
            List<LightInfo> lights, List<Alloc> allocs, List<NewVertex> output, List<int> triangles)
        {
            // 平面基：轴对齐的面取世界轴，纹素格与美术像素对齐
            Vector3 u = Mathf.Abs(n.y) > .9f ? Vector3.right : Mathf.Abs(n.x) >= Mathf.Abs(n.z) ? Vector3.forward : Vector3.right;
            u = (u - n * Vector3.Dot(u, n)).normalized;
            Vector3 v = Vector3.Cross(n, u);
            Vector2 Q(Vector3 p) => new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v)) * TexelsPerMeter;

            var verts = chart.SelectMany(t => new[] { tris[t * 3], tris[t * 3 + 1], tris[t * 3 + 2] }).Distinct().ToList();
            Vector2 qMin = new(float.MaxValue, float.MaxValue), qMax = new(float.MinValue, float.MinValue);
            var bounds = new Bounds(world[verts[0]], Vector3.zero);
            foreach (int i in verts)
            {
                var q = Q(world[i]);
                qMin = Vector2.Min(qMin, q);
                qMax = Vector2.Max(qMax, q);
                bounds.Encapsulate(world[i]);
            }
            List<LightInfo> Reaching(Bounds b) => lights.Where(l => b.SqrDistance(l.Position) < l.Range * l.Range && Vector3.Dot(n, l.Position) - planeD > 0
                && !(l.WallReach > 0 && n.z < -.5f && -planeD > l.Position.z + l.WallReach)).ToList();   // 朝镜头的面 z = -planeD

            var chartLights = valid ? Reaching(bounds) : new List<LightInfo>();
            var min = new Vector2Int(Mathf.FloorToInt(qMin.x + 1e-3f), Mathf.FloorToInt(qMin.y + 1e-3f));
            var max = new Vector2Int(Mathf.CeilToInt(qMax.x - 1e-3f), Mathf.CeilToInt(qMax.y - 1e-3f));
            var size = Vector2Int.Max(max - min, Vector2Int.one);

            if (chartLights.Count == 0 || (size.x <= BigChart && size.y <= BigChart))
            {
                int alloc = -1;
                if (chartLights.Count > 0)
                {
                    allocs.Add(new Alloc { U = u, V = v, N = n, PlaneD = planeD, Min = min, Size = size, Lights = chartLights });
                    alloc = allocs.Count - 1;
                }
                var map = new Dictionary<int, int>();
                foreach (int t in chart)
                    for (int k = 0; k < 3; k++)
                    {
                        int i = tris[t * 3 + k];
                        if (!map.TryGetValue(i, out int index))
                        {
                            map[i] = index = output.Count;
                            output.Add(new NewVertex { I0 = i, I1 = i, I2 = i, Bary = new Vector3(1, 0, 0), Alloc = alloc, Q = Q(world[i]) });
                        }
                        triangles.Add(index);
                    }
                return;
            }

            // 大块：按 64 格的世界对齐网格切开，每格一块
            var tileAlloc = new Dictionary<Vector2Int, int>();
            int TileAlloc(Vector2Int tile)
            {
                if (tileAlloc.TryGetValue(tile, out int index)) return index;
                var tMin = tile * TileSize;
                Vector3 corner(float x, float y) => u * (x / TexelsPerMeter) + v * (y / TexelsPerMeter) + n * planeD;
                var b = new Bounds(corner(tMin.x, tMin.y), Vector3.zero);
                b.Encapsulate(corner(tMin.x + TileSize, tMin.y));
                b.Encapsulate(corner(tMin.x, tMin.y + TileSize));
                b.Encapsulate(corner(tMin.x + TileSize, tMin.y + TileSize));
                var tileLights = chartLights.Where(l => b.SqrDistance(l.Position) < l.Range * l.Range).ToList();
                index = -1;
                if (tileLights.Count > 0)
                {
                    allocs.Add(new Alloc { U = u, V = v, N = n, PlaneD = planeD, Min = tMin, Size = new Vector2Int(TileSize, TileSize), Lights = tileLights });
                    index = allocs.Count - 1;
                }
                return tileAlloc[tile] = index;
            }
            foreach (int t in chart)
            {
                int i0 = tris[t * 3], i1 = tris[t * 3 + 1], i2 = tris[t * 3 + 2];
                Vector2 q0 = Q(world[i0]), q1 = Q(world[i1]), q2 = Q(world[i2]);
                var tq = new[] { q0, q1, q2 };
                Vector2 lo = Vector2.Min(q0, Vector2.Min(q1, q2)), hi = Vector2.Max(q0, Vector2.Max(q1, q2));
                for (int ty = Mathf.FloorToInt(lo.y / TileSize); ty * TileSize < hi.y; ty++)
                for (int tx = Mathf.FloorToInt(lo.x / TileSize); tx * TileSize < hi.x; tx++)
                {
                    var tile = new Vector2Int(tx, ty);
                    var poly = new List<(Vector2 Q, Vector3 B)> { (q0, new Vector3(1, 0, 0)), (q1, new Vector3(0, 1, 0)), (q2, new Vector3(0, 0, 1)) };
                    poly = Clip(poly, 0, tx * TileSize, true);
                    poly = Clip(poly, 0, (tx + 1) * TileSize, false);
                    poly = Clip(poly, 1, ty * TileSize, true);
                    poly = Clip(poly, 1, (ty + 1) * TileSize, false);
                    if (poly.Count < 3) continue;
                    int alloc = TileAlloc(tile);
                    int first = output.Count;
                    foreach (var (q, b) in poly)
                        output.Add(new NewVertex { I0 = i0, I1 = i1, I2 = i2, Bary = b, Alloc = alloc, Q = q });
                    for (int k = 1; k + 1 < poly.Count; k++)
                    {
                        triangles.Add(first);
                        triangles.Add(first + k);
                        triangles.Add(first + k + 1);
                    }
                }
            }
        }

        // 多边形按 q[axis] >= value（keepAbove）或 <= value 裁剪，重心坐标随之插值
        private static List<(Vector2 Q, Vector3 B)> Clip(List<(Vector2 Q, Vector3 B)> poly, int axis, float value, bool keepAbove)
        {
            var result = new List<(Vector2, Vector3)>();
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % poly.Count];
                float da = keepAbove ? a.Q[axis] - value : value - a.Q[axis];
                float db = keepAbove ? b.Q[axis] - value : value - b.Q[axis];
                if (da >= 0) result.Add(a);
                if ((da >= 0) != (db >= 0))
                {
                    float t = da / (da - db);
                    result.Add((Vector2.Lerp(a.Q, b.Q, t), Vector3.Lerp(a.B, b.B, t)));
                }
            }
            return result;
        }

        // 按新顶点重建网格：所有顶点属性按重心插值，第三套 UV 写图集纹素坐标；返回顶点数
        private static int Apply(Mesh mesh, List<NewVertex> vertices, List<Alloc> allocs)
        {
            var subTriangles = _pendingTriangles[mesh];
            _pendingTriangles.Remove(mesh);
            var pos = mesh.vertices;
            var nor = mesh.normals;
            var tan = mesh.tangents;
            var col = mesh.colors;
            var uv0 = new List<Vector2>();
            var uv1 = new List<Vector2>();
            mesh.GetUVs(0, uv0);
            mesh.GetUVs(1, uv1);
            int count = vertices.Count;
            var oPos = new Vector3[count];
            var oNor = nor.Length > 0 ? new Vector3[count] : null;
            var oTan = tan.Length > 0 ? new Vector4[count] : null;
            var oCol = col.Length > 0 ? new Color[count] : null;
            var oUv0 = uv0.Count > 0 ? new Vector2[count] : null;
            var oUv1 = uv1.Count > 0 ? new Vector2[count] : null;
            var oUv2 = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                var v = vertices[i];
                Vector3 b = v.Bary;
                oPos[i] = pos[v.I0] * b.x + pos[v.I1] * b.y + pos[v.I2] * b.z;
                if (oNor != null) oNor[i] = (nor[v.I0] * b.x + nor[v.I1] * b.y + nor[v.I2] * b.z).normalized;
                if (oTan != null) oTan[i] = tan[v.I0] * b.x + tan[v.I1] * b.y + tan[v.I2] * b.z;
                if (oCol != null) oCol[i] = col[v.I0] * b.x + col[v.I1] * b.y + col[v.I2] * b.z;
                if (oUv0 != null) oUv0[i] = uv0[v.I0] * b.x + uv0[v.I1] * b.y + uv0[v.I2] * b.z;
                if (oUv1 != null) oUv1[i] = uv1[v.I0] * b.x + uv1[v.I1] * b.y + uv1[v.I2] * b.z;
                if (v.Alloc < 0 || allocs[v.Alloc].Dropped) oUv2[i] = ZeroTexel;
                else
                {
                    var a = allocs[v.Alloc];
                    oUv2[i] = a.Position + Vector2.one + (v.Q - a.Min);
                }
            }
            var name = mesh.name;
            mesh.Clear();
            mesh.name = name;
            mesh.indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = oPos;
            if (oNor != null) mesh.normals = oNor;
            if (oTan != null) mesh.tangents = oTan;
            if (oCol != null) mesh.colors = oCol;
            if (oUv0 != null) mesh.SetUVs(0, oUv0);
            if (oUv1 != null) mesh.SetUVs(1, oUv1);
            mesh.SetUVs(2, oUv2);
            mesh.subMeshCount = subTriangles.Length;
            for (int s = 0; s < subTriangles.Length; s++) mesh.SetTriangles(subTriangles[s], s);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return count;
        }
    }
}
