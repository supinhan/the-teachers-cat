using System.Collections.Generic;
using System.Diagnostics;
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
    /// 分层体积雾的自动烘焙：场景打开或几何、光源方向、雾层设置改变后（停止编辑约 1 秒），
    /// 在静态阴影方块的范围内，按雾层 z 与烘焙密度（默认 8 px/m）在每格中心朝光源发射线，编码与静态阴影相同（受光位 + 翻转时刻）；
    /// 另在玩法平面（z = 0）上记录每格离最近地面的高度，供雾贴地淡出。结果写入场景旁的 &lt;场景名&gt;_FogShafts.png（单通道），
    /// 自下而上依次为各雾层与高度层。输入未变时不重复烘焙；运行模式下不烘焙。
    /// </summary>
    [InitializeOnLoad]
    public static class VolumetricFogBaker
    {
        private const string Version = "1";
        private const int MaxAtlasSize = 16384;
        private const float Padding = 2f;
        private const float HeightRange = 8f;   // 高度层 0–254 对应 0–8 米，255 为附近没有地面
        private const byte NoGround = 255;
        private const byte AlwaysLit = 128 | 127;
        private const int RayChunk = 1 << 18;
        private const double Debounce = 1.0;

        private static double _bakeAt = -1;

        static VolumetricFogBaker()
        {
            EditorSceneManager.sceneOpened += (_, _) => Schedule(.4);
            ObjectChangeEvents.changesPublished += OnChangesPublished;
            EditorApplication.update += Tick;
            Schedule(1.2);
        }

        private static void OnChangesPublished(ref ObjectChangeEventStream stream) => Schedule(Debounce);

        private static void Schedule(double delay) => _bakeAt = EditorApplication.timeSinceStartup + delay;

        private static void Tick()
        {
            if (_bakeAt < 0 || EditorApplication.timeSinceStartup < _bakeAt) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            _bakeAt = -1;
            foreach (var fog in Object.FindObjectsByType<VolumetricFog>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!fog.UsesBake) continue;
                var scene = fog.gameObject.scene;
                if (string.IsNullOrEmpty(scene.path)) continue;
                if (!TryRegion(StaticShadowBaker.CollectBlocks(scene), fog.ShaftTexelsPerMeter, out Vector2 origin, out Vector2Int size)) continue;
                string hash = ComputeHash(fog, origin, size);
                if (fog.ShaftAtlas && hash == fog.BakedHash) continue;
                Bake(fog, origin, size, hash);
            }
        }

        // 烘焙范围：参与静态阴影的方块在 xy 上的包围盒，四周留 2 米、上方多留淡出所需的高度，对齐到烘焙格
        private static bool TryRegion(List<TexelBlock> blocks, int texelsPerMeter, out Vector2 origin, out Vector2Int size)
        {
            origin = default;
            size = default;
            if (blocks.Count == 0) return false;
            Bounds bounds = blocks[0].GetComponent<Renderer>().bounds;
            foreach (var block in blocks) bounds.Encapsulate(block.GetComponent<Renderer>().bounds);
            Vector2 min = new Vector2(bounds.min.x, bounds.min.y) - Vector2.one * Padding;
            Vector2 max = new Vector2(bounds.max.x + Padding, bounds.max.y + HeightRange);
            origin = new Vector2(Mathf.Floor(min.x), Mathf.Floor(min.y));
            size = new Vector2Int(Mathf.CeilToInt((max.x - origin.x) * texelsPerMeter), Mathf.CeilToInt((max.y - origin.y) * texelsPerMeter));
            return true;
        }

        private static string ComputeHash(VolumetricFog fog, Vector2 origin, Vector2Int size)
        {
            var text = new StringBuilder(Version);
            foreach (float z in fog.Slices) text.Append('|').Append(z.ToString("F3"));
            text.Append('|').Append(fog.ShaftTexelsPerMeter).Append('|').Append(origin).Append(size);
            if (fog.ShadowBake)
            {
                StaticShadowBaker.Append(text, fog.ShadowBake.ToLightA);
                StaticShadowBaker.Append(text, fog.ShadowBake.ToLightB);
            }
            StaticShadowBaker.AppendOccluders(text, fog.gameObject.scene);
            return Hash128.Compute(text.ToString()).ToString();
        }

        private static void Bake(VolumetricFog fog, Vector2 origin, Vector2Int size, string hash)
        {
            var timer = Stopwatch.StartNew();
            float[] slices = fog.Slices;
            int tpm = fog.ShaftTexelsPerMeter, width = size.x, rows = size.y, height = rows * (slices.Length + 1);
            string scenePath = fog.gameObject.scene.path;
            if (width > MaxAtlasSize || height > MaxAtlasSize)
            {
                Debug.LogError($"[VolumetricFogBaker] 雾层数据 {width}×{height} 超过 {MaxAtlasSize}，未烘焙：{scenePath}");
                return;
            }

            var pixels = new byte[width * height];
            int rays = 0;
            var disabled = StaticShadowBaker.DisableMovingColliders();
            try
            {
                // 1. 各雾层的光束：每格中心朝光源的受光状态与翻转时刻
                var origins = new List<Vector3>(width * rows);
                var codes = new byte[width * rows];
                for (int band = 0; band < slices.Length; band++)
                {
                    EditorUtility.DisplayProgressBar("体积雾", $"烘焙雾层 {band + 1}/{slices.Length}", (band + .5f) / (slices.Length + 1));
                    int start = band * rows * width;
                    if (!fog.ShadowBake)
                    {
                        for (int i = 0; i < width * rows; i++) pixels[start + i] = AlwaysLit;
                        continue;
                    }
                    origins.Clear();
                    for (int y = 0; y < rows; y++)
                    for (int x = 0; x < width; x++)
                        origins.Add(Center(origin, tpm, x, y, slices[band]));
                    rays += StaticShadowBaker.TraceCodes(fog.ShadowBake, origins, null, codes);
                    System.Array.Copy(codes, 0, pixels, start, codes.Length);
                }

                // 2. 高度层：玩法平面上每格离最近地面的高度。位于实体内部的格取离上表面的深度，雾带因此跨在地面两侧
                EditorUtility.DisplayProgressBar("体积雾", "烘焙贴地高度", slices.Length / (slices.Length + 1f));
                rays += BakeHeights(origin, tpm, width, rows, pixels, slices.Length * rows * width);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                StaticShadowBaker.RestoreColliders(disabled);
            }

            string pngPath = System.IO.Path.GetDirectoryName(scenePath)!.Replace('\\', '/') + "/" +
                             System.IO.Path.GetFileNameWithoutExtension(scenePath) + "_FogShafts.png";
            StaticShadowBaker.WriteR8(pngPath, pixels, width, height);
            fog.SetBakeResult(AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath), origin, size, tpm, slices, hash);
            EditorUtility.SetDirty(fog);
            EditorSceneManager.MarkSceneDirty(fog.gameObject.scene);
            Debug.Log($"[VolumetricFogBaker] {scenePath}：{slices.Length} 个雾层、每层 {width}×{rows}（{tpm} px/m）、{rays} 条射线，用时 {timer.ElapsedMilliseconds} ms");
        }

        private static Vector3 Center(Vector2 origin, int tpm, int x, int y, float z) =>
            new(origin.x + (x + .5f) / tpm, origin.y + (y + .5f) / tpm, z);

        private static int BakeHeights(Vector2 origin, int tpm, int width, int rows, byte[] pixels, int start)
        {
            var query = new QueryParameters(Physics.DefaultRaycastLayers, false, QueryTriggerInteraction.Ignore, false);
            var commands = new NativeArray<RaycastCommand>(RayChunk, Allocator.Persistent);
            var results = new NativeArray<RaycastHit>(RayChunk, Allocator.Persistent);
            var inside = new bool[RayChunk];
            var points = new Vector3[RayChunk];
            int total = width * rows;
            try
            {
                for (int first = 0; first < total; first += RayChunk)
                {
                    int count = Mathf.Min(RayChunk, total - first);
                    for (int i = 0; i < count; i++)
                    {
                        int index = first + i;
                        Vector3 p = Center(origin, tpm, index % width, index / width, 0);
                        bool solid = Physics.CheckBox(p, Vector3.one * .005f, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                        points[i] = p;
                        inside[i] = solid;
                        commands[i] = solid
                            ? new RaycastCommand(p + Vector3.up * HeightRange, Vector3.down, query, HeightRange)
                            : new RaycastCommand(p, Vector3.down, query, HeightRange);
                    }
                    RaycastCommand.ScheduleBatch(commands.GetSubArray(0, count), results.GetSubArray(0, count), 256, 1).Complete();
                    for (int i = 0; i < count; i++)
                    {
                        RaycastHit hit = results[i];
                        byte value = NoGround;
                        if (hit.collider)
                        {
                            float h = inside[i] ? hit.point.y - points[i].y : points[i].y - hit.point.y;
                            value = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0, h) / HeightRange * 254), 0, 254);
                        }
                        pixels[start + first + i] = value;
                    }
                }
            }
            finally
            {
                commands.Dispose();
                results.Dispose();
            }
            return total;
        }
    }
}
