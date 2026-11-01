using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using TeachersCat.Rendering;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 静态像素阴影的自动烘焙：场景打开或几何、光源方向改变后（停止编辑约 1 秒），
    /// 对使用 HD2D/EnvLit 的静止 TexelBlock 每个可见面的每个美术像素中心朝光源发射线，
    /// 两端光源方向状态不同的像素再沿光源转动路径二分查找进出影子的时刻；结果写入场景旁的 &lt;场景名&gt;_StaticShadow.png（单通道），
    /// 并把各面在图集中的位置写回 TexelBlock。与其他方块贴住而看不见的面不进图集。
    /// 每个面外围留 1 格复制边、面内多边形以外的纹素用相邻值填满，着色器在像素交界处做 2×2 混合时不会混入其他面。
    /// 输入未变时不重复烘焙；运行模式下不烘焙。
    /// </summary>
    [InitializeOnLoad]
    public static class StaticShadowBaker
    {
        private const string Version = "3";
        private const string EnvLitShader = "HD2D/EnvLit";
        private const int AtlasWidth = 4096;
        private const int MaxAtlasSize = 16384;
        private const int BatchSize = 1 << 18;
        private const float RayDistance = 300f;
        private const float SurfaceOffset = .01f;
        private const double Debounce = 1.0;

        private static double _bakeAt = -1;

        private struct Chart
        {
            public TexelBlock Block;
            public int Index;
            public RectInt Rect;      // 面内纹素范围
            public Vector2Int Offset; // 图集中的位置
        }

        static StaticShadowBaker()
        {
            EditorSceneManager.sceneOpened += (_, _) => Schedule(.2);
            ObjectChangeEvents.changesPublished += OnChangesPublished;
            EditorApplication.update += Tick;
            Schedule(1);
        }

        private static void OnChangesPublished(ref ObjectChangeEventStream stream) => Schedule(Debounce);

        private static void Schedule(double delay) => _bakeAt = EditorApplication.timeSinceStartup + delay;

        private static void Tick()
        {
            if (_bakeAt < 0 || EditorApplication.timeSinceStartup < _bakeAt) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            _bakeAt = -1;
            foreach (var bake in Object.FindObjectsByType<StaticShadowBake>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (string.IsNullOrEmpty(bake.gameObject.scene.path)) continue;
                List<TexelBlock> blocks = CollectBlocks(bake.gameObject.scene);
                string hash = ComputeHash(bake, blocks);
                if (bake.Atlas && hash == bake.BakedHash) continue;
                Bake(bake, blocks, hash);
            }
        }

        /// <summary>场景中参与静态阴影的方块：使用 HD2D/EnvLit、静止的 TexelBlock，按层级路径排序。</summary>
        internal static List<TexelBlock> CollectBlocks(UnityEngine.SceneManagement.Scene scene)
        {
            var result = new List<TexelBlock>();
            foreach (var block in Object.FindObjectsByType<TexelBlock>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (block.gameObject.scene != scene || !block.isActiveAndEnabled) continue;
                if (block.GetComponentInParent<Rigidbody>()) continue;   // 移动平台等由实时阴影处理
                var renderer = block.GetComponent<MeshRenderer>();
                if (!renderer || !renderer.enabled || !renderer.sharedMaterial || renderer.sharedMaterial.shader.name != EnvLitShader) continue;
                result.Add(block);
            }
            result.Sort((a, b) => string.CompareOrdinal(Path(a.transform), Path(b.transform)));
            return result;
        }

        // 输入：版本、两组光源方向、参与烘焙的方块与所有可能遮挡的静止碰撞体
        private static string ComputeHash(StaticShadowBake bake, List<TexelBlock> blocks)
        {
            var text = new StringBuilder(Version);
            Append(text, bake.ToLightA);
            Append(text, bake.ToLightB);
            foreach (var block in blocks)
            {
                text.Append(Path(block.transform)).Append((int)block.BlockShape).Append((int)block.SolidCorner);
                Append(text, block.Size);
                Append(text, block.transform.position);
                Append(text, block.transform.eulerAngles);
            }
            AppendOccluders(text, bake.gameObject.scene);
            return Hash128.Compute(text.ToString()).ToString();
        }

        /// <summary>把场景中所有可能遮挡的静止碰撞体写入哈希输入。</summary>
        internal static void AppendOccluders(StringBuilder text, UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var collider in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID))
            {
                if (collider.gameObject.scene != scene || !IsStaticOccluder(collider)) continue;
                Append(text, collider.bounds.center);
                Append(text, collider.bounds.size);
            }
        }

        internal static void Append(StringBuilder text, Vector3 v) =>
            text.Append('|').Append(v.x.ToString("F3")).Append(',').Append(v.y.ToString("F3")).Append(',').Append(v.z.ToString("F3"));

        private static bool IsStaticOccluder(Collider collider) =>
            collider.enabled && !collider.isTrigger && !collider.attachedRigidbody && collider is not CharacterController;

        private static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name + t.GetSiblingIndex() : t.name + t.GetSiblingIndex();

        private static void Bake(StaticShadowBake bake, List<TexelBlock> blocks, string hash)
        {
            var timer = Stopwatch.StartNew();
            // 1. 暂时关闭会动的碰撞体，只让静止几何遮挡；收集可见面并装箱
            var disabled = DisableMovingColliders();
            var charts = new List<Chart>();
            var shifts = new Dictionary<TexelBlock, Vector2[]>();
            int hidden = 0, width = AtlasWidth, height = 0, rays = 0;
            byte[] pixels;
            try
            {
                EditorUtility.DisplayProgressBar("像素阴影", $"烘焙 {bake.gameObject.scene.name}", .1f);
                var mesh = new MeshData();
                foreach (var block in blocks)
                {
                    block.Rebuild();
                    mesh.Load(block);
                    var rects = block.ChartTexelRects;
                    var blockShifts = new Vector2[rects.Count];
                    for (int c = 0; c < rects.Count; c++)
                    {
                        blockShifts[c] = TexelBlock.SkippedChart;
                        Vector3 normal = block.transform.TransformDirection(block.ChartNormals[c]).normalized;
                        if (normal.z > .5f || normal.y < -.5f) continue;   // 背面与底面在固定侧视相机下不可见
                        var chart = new Chart { Block = block, Index = c, Rect = rects[c] };
                        if (IsBuried(chart, mesh, normal)) { hidden++; continue; }
                        charts.Add(chart);
                    }
                    shifts[block] = blockShifts;
                }

                charts.Sort((a, b) => b.Rect.height.CompareTo(a.Rect.height));
                int x = 0, y = 0, shelf = 0;
                foreach (var chart in charts) width = Mathf.Max(width, chart.Rect.width + 2);
                for (int i = 0; i < charts.Count; i++)
                {
                    var chart = charts[i];
                    int slotWidth = chart.Rect.width + 2, slotHeight = chart.Rect.height + 2;   // 四周各 1 格复制边
                    if (x + slotWidth > width) { x = 0; y += shelf; shelf = 0; }
                    chart.Offset = new Vector2Int(x + 1, y + 1);
                    charts[i] = chart;
                    x += slotWidth;
                    shelf = Mathf.Max(shelf, slotHeight);
                    shifts[chart.Block][chart.Index] = chart.Offset - chart.Rect.min;
                }
                height = Mathf.Max(4, (y + shelf + 3) / 4 * 4);
                if (width > MaxAtlasSize || height > MaxAtlasSize)
                {
                    Debug.LogError($"[StaticShadowBaker] 图集 {width}×{height} 超过 {MaxAtlasSize}，未烘焙：{bake.gameObject.scene.path}");
                    return;
                }

                // 2. 两端光源方向的受光状态，再对两端不同的像素二分查找进出影子的时刻
                EditorUtility.DisplayProgressBar("像素阴影", $"烘焙 {bake.gameObject.scene.name}（{charts.Count} 个面）", .3f);
                pixels = new byte[width * height];
                var located = new bool[width * height];
                rays = Trace(charts, bake, pixels, located, width);
                foreach (var chart in charts) FillChartBorder(chart, pixels, located, width);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                RestoreColliders(disabled);
            }

            // 3. 写入贴图与方块
            string scenePath = bake.gameObject.scene.path;
            string pngPath = System.IO.Path.GetDirectoryName(scenePath)!.Replace('\\', '/') + "/" +
                             System.IO.Path.GetFileNameWithoutExtension(scenePath) + "_StaticShadow.png";
            WriteR8(pngPath, pixels, width, height);

            foreach (var pair in shifts)
            {
                pair.Key.SetShadowChartShifts(pair.Value);
                EditorUtility.SetDirty(pair.Key);
            }
            bake.SetBakeResult(AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath), hash);
            EditorUtility.SetDirty(bake);
            EditorSceneManager.MarkSceneDirty(bake.gameObject.scene);
            Debug.Log($"[StaticShadowBaker] {scenePath}：{blocks.Count} 个方块、{charts.Count} 个面（跳过 {hidden} 个被贴住的面）、图集 {width}×{height}、{rays} 条射线，用时 {timer.ElapsedMilliseconds} ms");
        }

        /// <summary>烘焙期间暂时关闭会动的碰撞体（刚体、角色控制器），只让静止几何遮挡。</summary>
        internal static List<Collider> DisableMovingColliders()
        {
            var disabled = new List<Collider>();
            foreach (var collider in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (collider.enabled && (collider.attachedRigidbody || collider is CharacterController)) { collider.enabled = false; disabled.Add(collider); }
            Physics.SyncTransforms();
            return disabled;
        }

        internal static void RestoreColliders(List<Collider> disabled)
        {
            foreach (var collider in disabled) collider.enabled = true;
            Physics.SyncTransforms();
        }

        /// <summary>把单通道数据写成 PNG，并按 R8、点采样、不压缩导入。</summary>
        internal static void WriteR8(string pngPath, byte[] pixels, int width, int height)
        {
            var colors = new Color32[pixels.Length];
            for (int i = 0; i < pixels.Length; i++) colors[i] = new Color32(pixels[i], 0, 0, 255);
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            texture.SetPixels32(colors);
            File.WriteAllBytes(pngPath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
            ConfigureImporter(pngPath);
        }

        private sealed class MeshData
        {
            public readonly List<Vector3> Vertices = new();
            public readonly List<Vector2> Uvs = new();
            public readonly List<int> Triangles = new();
            public TexelBlock Block;

            public void Load(TexelBlock block)
            {
                Block = block;
                block.BuiltMesh.GetVertices(Vertices);
                block.BuiltMesh.GetUVs(0, Uvs);
                block.BuiltMesh.GetTriangles(Triangles, 0);
            }

            public List<int> ChartTriangles(int chart)
            {
                var result = new List<int>();
                for (int t = 0; t < Triangles.Count; t += 3)
                    if (Block.ChartOfVertex[Triangles[t]] == chart) result.Add(t);
                return result;
            }

            /// <summary>纹素中心（面内纹素坐标）在世界中的位置。</summary>
            public bool TryLocate(List<int> chartTriangles, float texelX, float texelY, out Vector3 world)
            {
                var uv = new Vector2(texelX, texelY) / TexelBlock.TexelsPerMeter;
                bool found = StaticShadowBaker.TryLocate(uv, chartTriangles, Triangles, Vertices, Uvs, out Vector3 local);
                world = found ? Block.transform.TransformPoint(local) : default;
                return found;
            }
        }

        // 面的正前方被其他静止碰撞体占满（相邻方块互相贴住的面）时永远看不见，不进图集。
        // 取面中心与四角内缩约 1 格的点，全部位于其他碰撞体内部才判为被贴住；凹面网格碰撞体内部无法检测，按可见处理
        private static bool IsBuried(Chart chart, MeshData mesh, Vector3 normal)
        {
            var triangles = mesh.ChartTriangles(chart.Index);
            RectInt r = chart.Rect;
            float ix = Mathf.Min(1.5f, r.width * .5f), iy = Mathf.Min(1.5f, r.height * .5f);
            var samples = new[]
            {
                new Vector2(r.center.x, r.center.y),
                new Vector2(r.xMin + ix, r.yMin + iy), new Vector2(r.xMax - ix, r.yMin + iy),
                new Vector2(r.xMin + ix, r.yMax - iy), new Vector2(r.xMax - ix, r.yMax - iy),
            };
            int tested = 0;
            foreach (var sample in samples)
            {
                if (!mesh.TryLocate(triangles, sample.x, sample.y, out Vector3 world)) continue;
                tested++;
                if (!Physics.CheckBox(world + normal * .02f, Vector3.one * .005f, Quaternion.identity,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            }
            return tested > 0;
        }

        // 图集纹素编码：最高位为光源方向 A 时是否受光，低 7 位为由 A 转向 B 时状态翻转的时刻（0–126），127 表示全程不变
        private const int NeverSwitches = 127;
        private const int SearchSteps = 6;

        private static int Trace(List<Chart> charts, StaticShadowBake bake, byte[] pixels, bool[] located, int width)
        {
            var mesh = new MeshData();
            var origins = new List<Vector3>();
            var normals = new List<Vector3>();
            var targets = new List<int>();
            foreach (var chart in charts)
            {
                if (mesh.Block != chart.Block) mesh.Load(chart.Block);
                var triangles = mesh.ChartTriangles(chart.Index);
                Vector3 normal = chart.Block.transform.TransformDirection(chart.Block.ChartNormals[chart.Index]).normalized;
                for (int ty = 0; ty < chart.Rect.height; ty++)
                for (int tx = 0; tx < chart.Rect.width; tx++)
                {
                    int pixel = (chart.Offset.y + ty) * width + chart.Offset.x + tx;
                    if (!mesh.TryLocate(triangles, chart.Rect.x + tx + .5f, chart.Rect.y + ty + .5f, out Vector3 world)) continue;
                    located[pixel] = true;
                    origins.Add(world + normal * SurfaceOffset);
                    normals.Add(normal);
                    targets.Add(pixel);
                }
            }
            var codes = new byte[origins.Count];
            int rays = TraceCodes(bake, origins, normals, codes);
            for (int i = 0; i < targets.Count; i++) pixels[targets[i]] = codes[i];
            return rays;
        }

        /// <summary>
        /// 一组采样点的编码：先求两端光源方向的受光状态，两端不同的点再沿光源转动路径二分查找翻转时刻（假设途中只翻转一次）。
        /// normals 为 null 时不做朝向判断（雾层中的点）；背对光源的点不发射线，直接记为影子。返回射线数。
        /// </summary>
        internal static int TraceCodes(StaticShadowBake bake, List<Vector3> origins, List<Vector3> normals, byte[] codes)
        {
            int count = origins.Count;
            Vector3 toLightA = bake.ToLightAt(0), toLightB = bake.ToLightAt(1);
            var litA = new bool[count];
            var litB = new bool[count];
            var low = new float[count];
            var high = new float[count];
            bool Faces(int i, Vector3 toLight) => normals == null || Vector3.Dot(normals[i], toLight) > 1e-3f;
            void Settle(int p, bool lit)
            {
                float m = (low[p] + high[p]) * .5f;
                if (lit == litA[p]) low[p] = m; else high[p] = m;
            }
            System.Action<int, bool> setA = (p, hit) => litA[p] = !hit;
            System.Action<int, bool> setB = (p, hit) => litB[p] = !hit;
            System.Action<int, bool> settle = (p, hit) => Settle(p, !hit);
            var batch = new RayBatch();
            int total = 0;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    if (Faces(i, toLightA)) total += batch.Add(origins[i], toLightA, i, setA);
                    if (Faces(i, toLightB)) total += batch.Add(origins[i], toLightB, i, setB);
                }
                batch.Flush();

                var changing = new List<int>();
                for (int i = 0; i < count; i++)
                {
                    if (litA[i] == litB[i]) continue;
                    changing.Add(i);
                    high[i] = 1;
                }
                for (int step = 0; step < SearchSteps; step++)
                {
                    foreach (int i in changing)
                    {
                        Vector3 toLight = bake.ToLightAt((low[i] + high[i]) * .5f);
                        if (!Faces(i, toLight)) Settle(i, false);
                        else total += batch.Add(origins[i], toLight, i, settle);
                    }
                    batch.Flush();
                }

                for (int i = 0; i < count; i++)
                {
                    int code = litA[i] == litB[i] ? NeverSwitches : Mathf.Clamp(Mathf.RoundToInt(high[i] * (NeverSwitches - 1)), 0, NeverSwitches - 1);
                    codes[i] = (byte)((litA[i] ? 128 : 0) | code);
                }
            }
            finally
            {
                batch.Dispose();
            }
            return total;
        }

        /// <summary>分批执行射线，逐条回调是否被挡住。</summary>
        internal sealed class RayBatch : System.IDisposable
        {
            private readonly QueryParameters _query = new(Physics.DefaultRaycastLayers, false, QueryTriggerInteraction.Ignore, false);
            private NativeArray<RaycastCommand> _commands = new(BatchSize, Allocator.Persistent);
            private NativeArray<RaycastHit> _results = new(BatchSize, Allocator.Persistent);
            private readonly int[] _tags = new int[BatchSize];
            private readonly System.Action<int, bool>[] _callbacks = new System.Action<int, bool>[BatchSize];
            private int _count;

            public int Add(Vector3 origin, Vector3 direction, int tag, System.Action<int, bool> onResult)
            {
                _commands[_count] = new RaycastCommand(origin, direction, _query, RayDistance);
                _tags[_count] = tag;
                _callbacks[_count] = onResult;
                if (++_count == BatchSize) Flush();
                return 1;
            }

            public void Flush()
            {
                if (_count == 0) return;
                RaycastCommand.ScheduleBatch(_commands.GetSubArray(0, _count), _results.GetSubArray(0, _count), 256, 1).Complete();
                for (int i = 0; i < _count; i++) _callbacks[i](_tags[i], _results[i].collider);
                _count = 0;
            }

            public void Dispose()
            {
                _commands.Dispose();
                _results.Dispose();
            }
        }

        // 面内未落在多边形上的纹素与外围 1 格：逐圈取相邻已有值，直到整个槽位填满
        private static void FillChartBorder(Chart chart, byte[] pixels, bool[] located, int width)
        {
            int x0 = chart.Offset.x - 1, y0 = chart.Offset.y - 1;
            int x1 = chart.Offset.x + chart.Rect.width, y1 = chart.Offset.y + chart.Rect.height;
            var filled = new List<int>();
            for (bool changed = true; changed;)
            {
                filled.Clear();
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int pixel = y * width + x;
                    if (located[pixel]) continue;
                    int source = -1;
                    if (x > x0 && located[pixel - 1]) source = pixel - 1;
                    else if (x < x1 && located[pixel + 1]) source = pixel + 1;
                    else if (y > y0 && located[pixel - width]) source = pixel - width;
                    else if (y < y1 && located[pixel + width]) source = pixel + width;
                    if (source < 0) continue;
                    pixels[pixel] = pixels[source];
                    filled.Add(pixel);
                }
                foreach (int pixel in filled) located[pixel] = true;
                changed = filled.Count > 0;
            }
        }

        private static bool TryLocate(Vector2 uv, List<int> chartTriangles, List<int> triangles, List<Vector3> vertices, List<Vector2> uvs, out Vector3 local)
        {
            foreach (int t in chartTriangles)
            {
                int i0 = triangles[t], i1 = triangles[t + 1], i2 = triangles[t + 2];
                Vector2 a = uvs[i0], b = uvs[i1], c = uvs[i2];
                float det = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float u = ((uv.x - a.x) * (c.y - a.y) - (c.x - a.x) * (uv.y - a.y)) / det;
                float v = ((b.x - a.x) * (uv.y - a.y) - (uv.x - a.x) * (b.y - a.y)) / det;
                if (u < -1e-4f || v < -1e-4f || u + v > 1 + 1e-4f) continue;
                local = vertices[i0] + (vertices[i1] - vertices[i0]) * u + (vertices[i2] - vertices[i0]) * v;
                return true;
            }
            local = default;
            return false;
        }

        internal static void ConfigureImporter(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer) return;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = MaxAtlasSize;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.isReadable = false;
            // 单通道（状态 1 位 + 时刻 7 位）
            var settings = importer.GetDefaultPlatformTextureSettings();
            settings.format = TextureImporterFormat.R8;
            settings.maxTextureSize = MaxAtlasSize;
            importer.SetPlatformTextureSettings(settings);
            importer.SaveAndReimport();
        }
    }
}
