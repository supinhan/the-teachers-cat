using System;
using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第 1 章无内饰房屋的立面规划（纯 C#，不访问场景）：按尺寸与配额分配房屋类型，宽房子再拆成 2–3 栋层高、屋顶各不相同的并排小楼；
    /// 每栋按楼层切成层带、按开间开出凹进的门窗洞，输出以房屋本地坐标表示的部件列表（x 居中，y 自地面，z 居中，朝镜头的正面在 -z）。
    /// 规律取自 1868–1871 年格拉斯哥旧城照片：窗少墙多（窗洞约占墙面 1/5），越老越穷越不整齐，底层不与上层对齐，住宅多为平过梁，
    /// 拱窗只在店面与较体面的楼上；山墙与侧墙为实墙，屋顶有粗烟囱、阶梯山墙与冲破檐口的老虎窗。
    /// 建筑补充的整件贴图（另一路随机数）：部分窗换成百叶窗、底层窗与店面雨棚加条纹垂边、店面二层挂招牌旗、住宅上层少数开阳台。
    /// </summary>
    public static class FacadePlanner
    {
        public struct HouseInput
        {
            public string Name;
            public float Width, Depth, BodyHeight;
            public bool Pitched;      // 灰盒有坡屋顶
            public bool Front;        // 游戏平面前方（遮挡物）
            public HouseType? Override;
            public int SeedOffset;

            // 以下只用于可穿过的房屋（Hollow）：不做实心体量，侧墙、后墙、屋顶板照灰盒外壳复制（保留猫穿过的开口）
            public bool Hollow;
            public float Stack;                                  // 立面墙顶高度，层高按比例缩放到正好；有山墙时由山墙推出
            public List<(Vector3 Center, Vector3 Size)> Shell;   // 要复制的外壳方块（本地坐标）
            public GableSpec? Gable;                             // 朝街山墙屋顶，坡面与可踩的碰撞三角形重合
            public Vector2 Band;                                 // 游戏平面前后的碰撞带（本地 z），烟囱不放进去

            // 不进入的房屋：立面前方的平台占的墙面（窗不开）与窗台花槽要求开的窗（本地 x、y），见 FacadeLedgePlanner
            public List<Rect> Reserved, Windows;
            public bool Canopied;     // 一楼已有平台做的雨棚：店面不再加自己的雨棚
            public List<Vector3> Entrances;   // 沿街房屋：立面把一楼入口的灯位写到这里（本地坐标），门边同时放一盏小壁灯
            // 不进入的房屋：楼层地面尽量对齐立面前方平台的顶面（FloorTargets：顶面高度 x、权重 y，见 PassableLevels，结果存在 FloorHeights）；
            // Courses 为阳台所在的楼板高度，立面在阳台石板下沿加一道横贯整面的石带
            public List<Vector2> FloorTargets;
            public float[] FloorHeights;
            public List<float> Courses;
        }

        /// <summary>可踩的山墙屋顶：碰撞三角形的顶点高度、坡度（高/水平距离）、总跨度、屋顶后端（本地 z），
        /// 以及前檐挑出立面的长度（猫走在立面前方时挑到路的前沿，0 为默认 0.3 米）。</summary>
        public struct GableSpec
        {
            public float Apex, Slope, Span, Back, FrontOverhang;
        }

        public struct Part
        {
            public TexelBlock.Shape Shape;
            public Vector3 Size;
            public Vector3 Center;
            public TexelBlock.Corner Corner;
            public Vector3 Euler;     // 旋转（度）：(0, 90, 0) 让三棱柱的屋脊改为沿 z、楔形的斜面改为朝 -z；坡屋面另绕 x 倾斜
            public string Key;
        }

        private enum Floor { Ground, Principal, Standard, Top, WarehouseUpper, ShackUpper }
        private enum Head { Plain, Flat, Keystone, Arch, Pediment }
        private enum RoofKind { Ridge, GableFront, Flat }

        private const float GroundHeight = 3.8f, PrincipalHeight = 3.6f, StandardHeight = 3.2f, TopHeight = 2.8f, AtticHeight = 1.6f;
        private const float CorniceHeight = .8f, Wall = .35f, Recess = .25f;

        // 配额：前景临街多店面，后景多居住与作坊
        private static readonly Dictionary<HouseType, int> FrontQuota = new()
        {
            [HouseType.ShopDwelling] = 9, [HouseType.PublicHouse] = 2, [HouseType.Undertaker] = 1,
            [HouseType.LodgingHouse] = 6, [HouseType.Tenement] = 6, [HouseType.Terrace] = 3, [HouseType.Shack] = 1,
        };
        private static readonly Dictionary<HouseType, int> BackQuota = new()
        {
            [HouseType.Terrace] = 7, [HouseType.Tenement] = 7, [HouseType.LodgingHouse] = 5, [HouseType.Warehouse] = 5, [HouseType.Shack] = 3,
        };

        // ---------- 类型分配 ----------

        /// <summary>按排列顺序分配类型：先扣除手动指定的，其余在尺寸允许的类型里取剩余配额最多的，相邻两栋不重复。</summary>
        public static HouseType[] Assign(IReadOnlyList<HouseInput> houses)
        {
            var front = new Dictionary<HouseType, int>(FrontQuota);
            var back = new Dictionary<HouseType, int>(BackQuota);
            foreach (var h in houses)
                if (h.Override is { } t)
                {
                    var q = h.Front ? front : back;
                    if (q.ContainsKey(t)) q[t]--;
                }

            var result = new HouseType[houses.Count];
            HouseType? previous = null;
            for (int i = 0; i < houses.Count; i++)
            {
                var h = houses[i];
                if (h.Override is { } fixedType)
                {
                    result[i] = fixedType;
                    previous = fixedType;
                    continue;
                }
                var quota = h.Front ? front : back;
                var options = Eligible(h.Width, FloorsFor(h.BodyHeight)).Where(quota.ContainsKey).ToList();
                if (options.Count == 0) options.Add(Fallback(h.Width, FloorsFor(h.BodyHeight)));
                var pick = options
                    .OrderBy(t => t == previous ? 1 : 0)
                    .ThenByDescending(t => quota.TryGetValue(t, out int left) ? left : 0)
                    .ThenBy(t => StableHash(h.Name + t))
                    .First();
                if (quota.ContainsKey(pick)) quota[pick]--;
                result[i] = pick;
                previous = pick;
            }
            return result;
        }

        private static List<HouseType> Eligible(float w, int n)
        {
            var list = new List<HouseType>();
            if (n <= 2 && w <= 12) list.Add(HouseType.Shack);
            if (n is >= 2 and <= 3 && w >= 8) list.Add(HouseType.Terrace);
            if (n >= 4 && w >= 10) list.Add(HouseType.Tenement);
            if (n >= 3 && w <= 10) list.Add(HouseType.LodgingHouse);
            if (n >= 3 && w is >= 6 and <= 14) list.Add(HouseType.ShopDwelling);
            if (n is >= 3 and <= 4 && w is >= 8 and <= 16) list.Add(HouseType.PublicHouse);
            if (n is >= 2 and <= 4 && w <= 12) list.Add(HouseType.Undertaker);
            if (n >= 3 && w >= 12) list.Add(HouseType.Warehouse);
            return list;
        }

        private static HouseType Fallback(float w, int n) =>
            n <= 2 ? (w >= 8 ? HouseType.Terrace : HouseType.Shack) : w <= 10 ? HouseType.LodgingHouse : HouseType.Tenement;

        /// <summary>按灰盒高度吸附的层数（不含阁楼）：底层 3.8、二层 3.6、标准层 3.2、顶层 2.8，加檐口 0.8。</summary>
        public static int FloorsFor(float bodyHeight)
        {
            int best = 1;
            float bestError = float.MaxValue;
            for (int n = 1; n <= 6; n++)
            {
                float error = Mathf.Abs(StackHeight(n) + CorniceHeight - bodyHeight);
                if (error < bestError) { bestError = error; best = n; }
            }
            return best;
        }

        private static float StackHeight(int n) =>
            n <= 1 ? GroundHeight : n == 2 ? GroundHeight + StandardHeight : GroundHeight + PrincipalHeight + StandardHeight * (n - 3) + TopHeight;

        // ---------- 立面 ----------

        /// <summary>规划整栋：宽房子拆成并排小楼（第一栋为分配的类型，其余在相近类型里随机），各自层数 ±1、屋顶各异；高低相邻处的侧墙可能刷广告。</summary>
        public static List<Part> Plan(HouseInput house, HouseType type)
        {
            var random = new System.Random(StableHash(house.Name) + house.SeedOffset * 7919);
            var parts = new List<Part>();
            int floors = FloorsFor(house.BodyHeight);
            var widths = SplitWidths(house.Width, type, random);
            float x = -house.Width / 2;
            var segments = new List<(float X0, float X1, float Top)>();
            for (int i = 0; i < widths.Count; i++)
            {
                float w = widths[i];
                int n = i == 0 ? floors : Mathf.Clamp(floors + random.Next(-1, 2), 1, 6);
                var segType = i == 0 ? type : SegmentType(house.Front, w, n, random);
                bool pitched = i == 0 ? house.Pitched : random.NextDouble() < .7;
                var builder = new Builder(parts, house, segType, w, x + w / 2, n, pitched, random.Next(), widths.Count == 1);
                segments.Add((x, x + w, builder.Build()));
                x += w;
            }

            // 高低相邻处露出的侧墙：刷一块广告
            for (int i = 0; i + 1 < segments.Count; i++)
            {
                var (a, b) = (segments[i], segments[i + 1]);
                float low = Mathf.Min(a.Top, b.Top), high = Mathf.Max(a.Top, b.Top);
                if (high - low < 2.5f || random.NextDouble() > .5) continue;
                bool leftTaller = a.Top > b.Top;
                float h = Mathf.Min(high - low - .8f, 4f), y = low + .4f + h / 2;
                float px = a.X1 + (leftTaller ? .02f : -.02f);
                parts.Add(new Part { Shape = TexelBlock.Shape.Box, Size = new Vector3(.03f, h, Mathf.Min(house.Depth * .6f, 5f)), Center = new Vector3(px, y, -house.Depth * .15f), Key = "Poster" });
            }
            return parts;
        }

        /// <summary>
        /// 规划一栋可穿过的房屋（不拆分）：立面同普通房屋，体量为空心外壳；levels 返回各层地面高度（含 0），最后一项为立面墙顶。
        /// 有山墙时墙顶取山墙屋架底再减檐口 0.3 米，使坡面正好落在碰撞三角形上。
        /// </summary>
        public static List<Part> PlanPassable(HouseInput house, HouseType type, out List<float> levels)
        {
            if (house.FloorHeights == null) PassableLevels(ref house, type);
            var random = new System.Random(StableHash(house.Name) + house.SeedOffset * 7919);
            var parts = new List<Part>();
            var builder = new Builder(parts, house, type, house.Width, 0, house.FloorHeights.Length, house.Gable != null, random.Next(), true);
            builder.Build();
            levels = builder.Levels;
            return parts;
        }

        /// <summary>
        /// 可穿过房屋的层高（PlanPassable 之前调用，立面前方的平台据此分类）：有山墙时先由山墙推出墙顶。
        /// 没有 FloorTargets 时按常规层高等比缩放到墙顶；有时在 n−1…n+1 层里按动态规划（0.05 米一格）选各层层高——底层 3–4.4 米（店面不低于 3.6 米、棚屋 2.6 米）、
        /// 楼上 2.8–4 米——让楼层地面尽量落在平台顶面上（离得越近得分越高，0.35 米外不算，按平台宽加权），偏离常规层高扣分；层数不变时略加分。
        /// 结果写入 house.FloorHeights（与 house.Stack），返回各层地面高度（含 0）与墙顶。
        /// </summary>
        public static List<float> PassableLevels(ref HouseInput house, HouseType type)
        {
            if (house.Gable is { } g)
            {
                float lift = .18f / Mathf.Cos(Mathf.Atan(g.Slope));
                house.Stack = g.Apex - lift - g.Slope * house.Width / 2 - .3f;
            }
            float stack = house.Stack;
            int n0 = FloorsFor(stack + CorniceHeight);
            float[] heights = ScaledHeights(type, n0, stack);
            if (house.FloorTargets is { Count: > 0 } targets)
            {
                float bestScore = float.MinValue;
                for (int n = Mathf.Max(1, n0 - 1); n <= n0 + 1; n++)
                {
                    var aligned = AlignFloors(type, n, stack, targets, out float score);
                    if (aligned == null) continue;
                    if (n == n0) score += .5f;
                    if (score > bestScore) { bestScore = score; heights = aligned; }
                }
            }
            house.FloorHeights = heights;
            var levels = new List<float> { 0 };
            float y = 0;
            foreach (float h in heights) levels.Add(y += h);
            levels[^1] = stack;
            return levels;
        }

        private static float[] ScaledHeights(HouseType type, int n, float stack)
        {
            var nominal = Sequence(type, n).Select(f => NominalHeight(type, f)).ToArray();
            float k = stack / nominal.Sum();
            return nominal.Select(h => h * k).ToArray();
        }

        private static float[] AlignFloors(HouseType type, int n, float stack, List<Vector2> targets, out float score)
        {
            const float step = .05f, lambda = .15f, reach = .35f;
            score = float.MinValue;
            var nominal = ScaledHeights(type, n, stack);
            bool shop = type is HouseType.ShopDwelling or HouseType.PublicHouse or HouseType.Undertaker;
            Vector2 Limits(int i) => i == 0 ? new Vector2(type == HouseType.Shack ? 2.6f : shop ? 3.6f : 3f, 4.4f) : new Vector2(2.8f, 4f);
            bool Fits(int i, float h) { var l = Limits(i); return h >= l.x - 1e-3f && h <= l.y + 1e-3f; }
            float Cost(int i, float h) => lambda * (h - nominal[i]) * (h - nominal[i]);
            float Gain(float l) => targets.Sum(t => t.y * Mathf.Max(0, 1 - Mathf.Abs(t.x - l) / reach));
            if (n == 1)
            {
                if (!Fits(0, stack)) return null;
                score = -Cost(0, stack);
                return new[] { stack };
            }
            int m = Mathf.FloorToInt(stack / step);
            var dp = new float[n, m + 1];
            var from = new int[n, m + 1];
            for (int k = 0; k < n; k++)
                for (int j = 0; j <= m; j++) dp[k, j] = float.MinValue;
            // dp[k, j]：第 k 层地面（k ≥ 1）在第 j 格时，前 k 层的最高得分
            for (int j = 1; j <= m; j++)
                if (Fits(0, j * step)) dp[1, j] = Gain(j * step) - Cost(0, j * step);
            for (int k = 2; k < n; k++)
                for (int j = 1; j <= m; j++)
                {
                    float gain = Gain(j * step);
                    for (int i = 1; i < j; i++)
                    {
                        if (dp[k - 1, i] == float.MinValue) continue;
                        float h = (j - i) * step;
                        if (!Fits(k - 1, h)) continue;
                        float v = dp[k - 1, i] + gain - Cost(k - 1, h);
                        if (v > dp[k, j]) { dp[k, j] = v; from[k, j] = i; }
                    }
                }
            int last = -1;
            for (int j = 1; j <= m; j++)
            {
                if (dp[n - 1, j] == float.MinValue) continue;
                float h = stack - j * step;
                if (!Fits(n - 1, h)) continue;
                float v = dp[n - 1, j] - Cost(n - 1, h);
                if (v > score) { score = v; last = j; }
            }
            if (last < 0) return null;
            var levels = new float[n + 1];
            levels[n] = stack;
            for (int k = n - 1, j = last; k >= 1; k--) { levels[k] = j * step; j = from[k, j]; }
            return Enumerable.Range(0, n).Select(i => levels[i + 1] - levels[i]).ToArray();
        }

        private static List<Floor> Sequence(HouseType type, int floors)
        {
            var list = new List<Floor> { Floor.Ground };
            for (int i = 1; i < floors; i++)
            {
                list.Add(type switch
                {
                    HouseType.Shack => Floor.ShackUpper,
                    HouseType.Warehouse => Floor.WarehouseUpper,
                    HouseType.Terrace => Floor.Standard,
                    _ => floors == 2 ? Floor.Standard : i == 1 ? Floor.Principal : i == floors - 1 ? Floor.Top : Floor.Standard,
                });
            }
            return list;
        }

        private static float NominalHeight(HouseType type, Floor floor) => floor switch
        {
            Floor.Ground => type == HouseType.Shack ? 3f : GroundHeight,
            Floor.Principal => PrincipalHeight,
            Floor.Top => TopHeight,
            Floor.ShackUpper => 2.6f,
            _ => StandardHeight,
        };

        private static List<float> SplitWidths(float width, HouseType type, System.Random random)
        {
            bool split = type switch
            {
                HouseType.Warehouse or HouseType.PublicHouse or HouseType.Undertaker or HouseType.Terrace => false,
                HouseType.Tenement => width >= 16,
                _ => width >= 12,
            };
            if (!split) return new List<float> { width };
            int count = Mathf.Clamp(Mathf.RoundToInt(width / 7f), 2, 3);
            var list = new List<float>();
            float rest = width;
            for (int i = 0; i < count - 1; i++)
            {
                float w = Mathf.Clamp(Mathf.Round(width / count + (float)(random.NextDouble() * 3 - 1.5)), 4, 9);
                list.Add(w);
                rest -= w;
            }
            if (rest < 4 || rest > 10) return Enumerable.Repeat(width / count, count).ToList();
            list.Add(rest);
            return list;
        }

        private static HouseType SegmentType(bool front, float w, int n, System.Random random)
        {
            HouseType[] options = n <= 2 ? new[] { HouseType.Shack, HouseType.Terrace }
                : front ? new[] { HouseType.ShopDwelling, HouseType.LodgingHouse, HouseType.LodgingHouse }
                : n >= 4 && w >= 6 ? new[] { HouseType.LodgingHouse, HouseType.Tenement } : new[] { HouseType.LodgingHouse };
            return options[random.Next(options.Length)];
        }

        private sealed class Builder
        {
            private readonly List<Part> _parts;
            private readonly HouseInput _h;
            private readonly HouseType _type;
            private readonly System.Random _random;
            private readonly float _w, _d, _zf, _face, _offset, _regularity;
            private readonly int _floors;
            private readonly bool _pitched, _better, _whole;
            private readonly string _main;
            private readonly List<Rect> _allHoles = new();
            // 建筑补充（百叶窗、条纹雨棚、招牌旗、阳台）另用一路随机数，不打乱原有立面；_panels 为这些整件贴图占的墙面，_blocked 为封死的窗洞
            private readonly System.Random _extra;
            private readonly List<Rect> _panels = new(), _blocked = new();
            private float[] _bays = Array.Empty<float>();
            private float _bayWidth, _stack;
            private readonly float _scale = 1;

            /// <summary>各层地面高度（含 0），最后一项为立面墙顶。</summary>
            public readonly List<float> Levels = new();

            public Builder(List<Part> parts, HouseInput house, HouseType type, float width, float offset, int floors, bool pitched, int seed, bool whole)
            {
                _parts = parts;
                _h = house;
                _type = type;
                _random = new System.Random(seed);
                _extra = new System.Random(seed ^ 0x2545F491);
                _w = width;
                _d = house.Depth;
                _zf = -_d / 2;
                _face = _zf - Wall;
                _offset = offset;
                _floors = floors;
                _pitched = pitched;
                _whole = whole;
                _main = type == HouseType.Shack ? "Timber" : Chance(.5) ? "Ashlar" : "AshlarB";
                // 规整度：新建公寓与仓库最整齐，寄宿屋与棚屋最乱；少数公寓、店铺是较体面的楼（拱窗、齿饰檐口、圆窗阁楼）
                _regularity = type switch
                {
                    HouseType.Tenement or HouseType.Warehouse => .85f,
                    HouseType.Terrace => .75f,
                    HouseType.ShopDwelling or HouseType.PublicHouse or HouseType.Undertaker => .6f,
                    HouseType.LodgingHouse => .35f,
                    _ => .2f,
                };
                _better = type is HouseType.Tenement or HouseType.ShopDwelling or HouseType.PublicHouse && Chance(.2);
                if (house.Hollow) _scale = house.Stack / StackHeight(floors);
            }

            private bool Chance(double p) => _random.NextDouble() < p;
            private float Range(float a, float b) => a + (float)_random.NextDouble() * (b - a);
            private float Jitter(float amount) => (1 - _regularity) * Range(-amount, amount);
            private T Pick<T>(params T[] items) => items[_random.Next(items.Length)];
            private bool IsShop => _type is HouseType.ShopDwelling or HouseType.PublicHouse or HouseType.Undertaker;
            private bool Residential => _type is HouseType.Terrace or HouseType.Tenement or HouseType.LodgingHouse or HouseType.ShopDwelling;

            /// <summary>生成本栋，返回墙顶高度（不含屋顶）。</summary>
            public float Build()
            {
                float stack = _stack = StackHeight(_floors) * _scale;
                bool attic = !_h.Hollow && _better && _floors >= 3 && _whole && _h.BodyHeight - (stack + CorniceHeight) > 1.2f;
                var floors = FloorSequence();
                SetupBays();

                float top = stack + (attic ? AtticHeight : 0);
                if (_h.Hollow)
                    foreach (var (center, size) in _h.Shell) Box(size, center, "AshlarSide");
                else Box(new Vector3(_w, top, _d), new Vector3(0, top / 2, 0), _type == HouseType.Shack ? "Timber" : "AshlarSide");

                float y = 0;
                Head? below = null;
                int stairBay = _type == HouseType.Tenement && _bays.Length >= 3 ? _random.Next(_bays.Length) : -1;
                for (int f = 0; f < floors.Count; f++)
                {
                    float height = _h.FloorHeights != null && _h.FloorHeights.Length == floors.Count ? _h.FloorHeights[f] : HeightOf(floors[f]);
                    Levels.Add(y);
                    if (f == 0) GroundFloor(height);
                    else below = UpperFloor(floors[f], y, height, below, f == floors.Count - 1, stairBay);
                    if (f == 1 && !IsShop && (_better || Chance(.6))) Course(y, .3f);
                    else if (f > 1 && _better) Course(y, .18f);
                    y += height;
                }
                if (attic)
                {
                    AtticBand(y);
                    Course(y, .18f);
                    y += AtticHeight;
                }
                Levels.Add(y);
                // 阳台的楼板：石板下沿一道横贯整面的石带，阳台像是从楼板伸出来的
                if (_h.Courses != null)
                    foreach (float c in _h.Courses) Course(c - .26f, .16f);
                Cornice(y);
                Roof(y + (_type == HouseType.Shack ? 0 : .3f));
                Quoins(y);
                Details(y);
                return y;
            }

            private List<Floor> FloorSequence() => Sequence(_type, _floors);

            private float HeightOf(Floor floor) => _scale * NominalHeight(_type, floor);

            // 开间 3.5–4.5 米；联排每户两个开间；公寓与仓库取奇数开间
            private void SetupBays()
            {
                int count = _type switch
                {
                    HouseType.Terrace => Mathf.Max(1, Mathf.RoundToInt(_w / 4.5f)) * 2,
                    HouseType.Shack => Mathf.Max(1, Mathf.RoundToInt(_w / 3.5f)),
                    _ => Mathf.Max(1, Mathf.RoundToInt(_w / 4f)),
                };
                if (_type is HouseType.Tenement or HouseType.Warehouse && count % 2 == 0 && count > 1) count--;
                _bayWidth = _w / count;
                _bays = Enumerable.Range(0, count).Select(i => -_w / 2 + _bayWidth * (i + .5f)).ToArray();
            }

            private float WindowWidth => Mathf.Clamp(_bayWidth * .26f, .75f, 1f);

            // ---------- 底层（不与上层开间对齐） ----------

            private void GroundFloor(float height)
            {
                switch (_type)
                {
                    case HouseType.ShopDwelling:
                    case HouseType.Undertaker:
                        ShopFront(height, _type == HouseType.Undertaker ? "WoodBlack" : "WoodDark", false);
                        break;
                    case HouseType.PublicHouse:
                        ShopFront(height, "WoodDark", true);
                        break;
                    case HouseType.Warehouse:
                        WarehouseGround(height);
                        break;
                    case HouseType.Shack:
                        ShackGround(height);
                        break;
                    case HouseType.Terrace:
                        TerraceGround(height);
                        break;
                    default:
                        ResidentialGround(height, _type == HouseType.Tenement ? "Rubble" : _main);
                        break;
                }
            }

            // 公寓与寄宿屋：一个通向后院的巷口（或一扇门），其余位置随意开 1–3 扇小窗
            private void ResidentialGround(float height, string wallKey)
            {
                var holes = new List<Rect>();
                bool close = _type == HouseType.Tenement || Chance(.4);
                float doorW = close ? 1.3f : 1f;
                float doorX = Range(-_w / 2 + doorW / 2 + .5f, _w / 2 - doorW / 2 - .5f);
                // 较体面的楼或少数寄宿屋用圆顶木门：洞口顶部半圆由墙体圆角补上，门板贴图的圆顶藏在其后
                bool arched = !close && (_better || Chance(.25));
                if (close) Opening(holes, doorX, doorW, 0, 2.7f, Head.Arch, "Close", false, wallKey, Wall - .02f);
                else if (arched) Opening(holes, doorX, doorW, 0, 2.6f, Head.Arch, "DoorArch", false, wallKey);
                else Opening(holes, doorX, doorW, 0, 2.3f, Pick(Head.Plain, Head.Flat), "Door", false, wallKey);
                if (!close && !holes.Any(r => r.yMin < .05f)) { }
                else if (!close) Step(doorX, doorW);
                EnsureDoor(holes, wallKey);
                GroundWindows(holes, wallKey, _random.Next(1, Mathf.Max(2, Mathf.RoundToInt(_w / 3f))));
                Band(0, height, holes, wallKey);
                Plinth(wallKey == "Rubble" ? .9f : .6f);
            }

            // 联排：每户一门一窗，相邻两户门对门
            private void TerraceGround(float height)
            {
                var holes = new List<Rect>();
                for (int i = 0; i < _bays.Length; i++)
                {
                    int unit = i / 2;
                    bool doorBay = (i % 2 == 0) == (unit % 2 == 0);
                    float x = _bays[i] + (doorBay ? (i % 2 == 0 ? .3f : -.3f) : 0);
                    if (doorBay)
                    {
                        Opening(holes, x, 1f, 0, 2.3f, Pick(Head.Plain, Head.Flat), "Door", false, _main);
                        Step(x, 1f);
                    }
                    else Opening(holes, x, WindowWidth, 1f, 1.4f, Pick(Head.Plain, Head.Flat), FillFor(), true, _main);
                }
                EnsureDoor(holes, _main);
                Band(0, height, holes, _main);
                Plinth(.6f);
            }

            // 沿街房屋的门可能被立面前的平台挤掉：从中间往两边找一处空的墙开门，保证每栋楼一楼都有入口
            private void EnsureDoor(List<Rect> holes, string wallKey)
            {
                if (_h.Entrances == null || holes.Any(r => r.yMin < .05f)) return;
                const float w = 1f, h = 2.3f;
                for (float d = 0; d <= _w / 2 - w / 2 - .4f; d += .25f)
                    foreach (float x in new[] { d, -d })
                    {
                        var rect = new Rect(x - w / 2 - .1f, -.1f, w + .2f, h + .2f);
                        if (ReservedHit(rect) || holes.Any(r => r.Overlaps(rect))) continue;
                        Opening(holes, x, w, 0, h, Head.Flat, "Door", false, wallKey);
                        Step(x, w);
                        return;
                    }
            }

            // 底层小窗：按自己的位置均分再抖动，避开已有洞口
            private void GroundWindows(List<Rect> holes, string wallKey, int count)
            {
                for (int k = 0; k < count; k++)
                {
                    float w = WindowWidth * .9f;
                    float x = -_w / 2 + _w * (k + .5f) / count + Range(-.6f, .6f);
                    x = Mathf.Clamp(x, -_w / 2 + w / 2 + .4f, _w / 2 - w / 2 - .4f);
                    var probe = new Rect(x - w / 2 - .4f, 0, w + .8f, 3);
                    if (holes.Any(r => r.Overlaps(probe))) continue;
                    Opening(holes, x, w, 1.3f + Range(-.15f, .15f), 1.2f, Head.Flat, Chance(.3) ? "Boarded" : "Window", true, wallKey);
                }
            }

            // 店面：两端木壁柱、通长招牌带、大橱窗与一扇店门；酒馆为两扇橱窗夹中门，加挂灯与吊牌；一半店面有雨棚
            // 一楼入口：门边一盏小壁灯，灯位在门前上方，照亮门和门前的路
            private void Entrance(float cx, float w, float h)
            {
                if (_h.Entrances == null) return;
                float x = cx + w / 2 + .3f;
                if (x > _w / 2 - .2f) x = cx - w / 2 - .3f;
                float y = Mathf.Min(h + .1f, 2.8f);
                if (x > -_w / 2 + .2f && !ReservedHit(new Rect(x - .2f, y - .2f, .4f, .5f)))
                {
                    Box(new Vector3(.04f, .04f, .3f), new Vector3(x, y + .18f, _face - .15f), "Pipe");
                    Box(new Vector3(.2f, .3f, .2f), new Vector3(x, y, _face - .3f), "Lamp");
                }
                _h.Entrances.Add(new Vector3(cx + _offset, y + .2f, _face - 1.2f));
            }

            private bool ReservedHit(Rect rect) => _h.Reserved != null && _h.Reserved.Any(r => r.Overlaps(rect));

            // 从 preferred 开始往两边找门的位置：门和两侧留出的距离都不碰立面前的构件（挡路的墙深 3 米，紧贴它的门会被挡住）；都不行就用 preferred
            private float FreeDoorX(float preferred, float min, float max, float width, float height)
            {
                const float clearance = .6f;
                for (float d = 0; d <= max - min + 1e-3f; d += .25f)
                    foreach (float x in new[] { preferred + d, preferred - d })
                        if (x >= min - 1e-3f && x <= max + 1e-3f && !ReservedHit(new Rect(x - clearance, 0, width + 2 * clearance, height)))
                            return x;
                return preferred;
            }

            private void ShopFront(float height, string wood, bool pub)
            {
                const float fasciaBottom = 3f, pier = .35f;
                var holes = new List<Rect>();
                float x0 = -_w / 2 + pier, x1 = _w / 2 - pier;
                holes.Add(new Rect(x0, 0, x1 - x0, fasciaBottom));
                Band(0, height, holes, _main);

                float glassZ = _face + Recess + .02f;
                float doorStart = float.NaN, doorEnd = float.NaN;
                if (pub)
                {
                    float door = 1.3f, mid = 0;
                    Fill(x0, mid - door / 2 - .2f, .6f, fasciaBottom - .1f, _h.Canopied ? "ShopGlassGlow" : "ShopGlass", glassZ);
                    Fill(mid + door / 2 + .2f, x1, .6f, fasciaBottom - .1f, _h.Canopied ? "ShopGlassGlow" : "ShopGlass", glassZ);
                    Fill(mid - door / 2, mid + door / 2, 0, 2.5f, "Door", glassZ + .1f);
                    Entrance(mid, door, 2.5f);
                    foreach (float s in new[] { mid - door / 2 - .1f, mid + door / 2 + .1f })
                        Box(new Vector3(.2f, fasciaBottom, .3f), new Vector3(s, fasciaBottom / 2, _face + .1f), wood);
                    foreach (float s in new[] { -_w / 2 + pier / 2, _w / 2 - pier / 2 })
                        Box(new Vector3(.3f, .45f, .3f), new Vector3(s, 2.6f, _face - .4f), "Lamp");
                    if (!ReservedHit(new Rect(_w / 2 - 1f, 3.9f, .8f, 1.1f)))
                    {
                        Box(new Vector3(.06f, .7f, .9f), new Vector3(_w / 2 - .6f, 4.4f, _face - .55f), "SignHang");
                        Box(new Vector3(.1f, .1f, 1.1f), new Vector3(_w / 2 - .6f, 4.85f, _face - .55f), "Pipe");
                    }
                }
                else
                {
                    bool doorLeft = Chance(.5);
                    float doorW = 1.1f;
                    // 门优先在随机选的一侧；那里被挡路的墙或平台占了，就往店面中间挪到空处。门两边是橱窗
                    float dx0 = FreeDoorX(doorLeft ? x0 : x1 - doorW, x0, x1 - doorW, doorW, 2.5f), dx1 = dx0 + doorW;
                    doorStart = dx0;
                    doorEnd = dx1;
                    Fill(dx0, dx1, 0, 2.5f, "Door", glassZ + .1f);
                    Entrance((dx0 + dx1) / 2, doorW, 2.5f);
                    string glass = _h.Canopied ? "ShopGlassGlow" : "ShopGlass";
                    if (dx0 - x0 > .4f)
                    {
                        Fill(x0, dx0 - .15f, .7f, fasciaBottom - .1f, glass, glassZ);
                        Box(new Vector3(.15f, fasciaBottom, .3f), new Vector3(dx0 - .075f, fasciaBottom / 2, _face + .1f), wood);
                    }
                    if (x1 - dx1 > .4f)
                    {
                        Fill(dx1 + .15f, x1, .7f, fasciaBottom - .1f, glass, glassZ);
                        Box(new Vector3(.15f, fasciaBottom, .3f), new Vector3(dx1 + .075f, fasciaBottom / 2, _face + .1f), wood);
                    }
                    if (_type == HouseType.Undertaker)
                        Box(new Vector3(.65f, 1.9f, .3f), new Vector3(dx0 < 0 ? x1 - .6f : x0 + .6f, .95f, _face - .3f), "WoodBlack");
                    if (_type == HouseType.ShopDwelling && Chance(.5) && !_h.Canopied)
                    {
                        Add(TexelBlock.Shape.Wedge, new Vector3(1.3f, .55f, _w - .4f), new Vector3(0, 2.45f + .275f, _face - .65f), "Awning", TexelBlock.Corner.BottomLeft, true);
                        // 雨棚前沿一排条纹垂边
                        bool second = _extra.NextDouble() < .5;
                        float sw = second ? 1.25f : 1.16f, sh = second ? .84f : .78f;
                        int count = Mathf.FloorToInt((_w - .4f) / sw);
                        for (int i = 0; i < count; i++)
                            Box(new Vector3(sw, sh, .02f), new Vector3(-sw * count / 2 + sw * (i + .5f), 2.45f - sh / 2 + .06f, _face - 1.31f), second ? "SpriteStripe2" : "SpriteStripe1");
                    }
                }
                // 橱窗下的木板：在门洞处断开，门不能被挡住
                float riserEnd = float.IsNaN(doorStart) ? x1 : doorStart;
                Box(new Vector3(riserEnd - x0, .7f, .1f), new Vector3((x0 + riserEnd) / 2, .35f, glassZ), wood);
                if (!float.IsNaN(doorEnd)) Box(new Vector3(x1 - doorEnd, .7f, .1f), new Vector3((doorEnd + x1) / 2, .35f, glassZ), wood);
                foreach (float s in new[] { -_w / 2 + pier / 2, _w / 2 - pier / 2 })
                    Box(new Vector3(pier + .1f, fasciaBottom, .25f), new Vector3(s, fasciaBottom / 2, _face - .1f), wood);
                Box(new Vector3(_w + .1f, height - fasciaBottom, .3f), new Vector3(0, (fasciaBottom + height) / 2, _face - .15f), wood);
                if (!ReservedHit(new Rect(-Mathf.Min(_w * .6f, 6f) / 2, (fasciaBottom + height) / 2 - .25f, Mathf.Min(_w * .6f, 6f), .5f)))
                    Box(new Vector3(Mathf.Min(_w * .6f, 6f), .45f, .05f), new Vector3(0, (fasciaBottom + height) / 2, _face - .32f), "Sign");
                Box(new Vector3(_w + .3f, .12f, .45f), new Vector3(0, height + .06f, _face - .2f), wood);
            }

            private void WarehouseGround(float height)
            {
                var holes = new List<Rect>();
                int center = _bays.Length / 2;
                Opening(holes, _bays[center], Mathf.Min(3f, _bayWidth - .6f), 0, 3.3f, Head.Arch, "WoodDark", false, "Rubble");
                if (_bays.Length > 1) Opening(holes, _bays[(center + 1) % _bays.Length], .9f, 0, 2.1f, Head.Flat, "Door", false, "Rubble");
                Band(0, height, holes, "Rubble");
            }

            private void ShackGround(float height)
            {
                var holes = new List<Rect>();
                float doorX = Range(-_w / 2 + 1f, _w / 2 - 1f);
                Opening(holes, doorX, .9f, 0, 2f, Head.Plain, "Door", false, "Timber");
                GroundWindows(holes, "Timber", 1);
                Band(0, height, holes, "Timber");
                Box(new Vector3(_w, 1f, .12f), new Vector3(0, .5f, _face - .06f), "Rubble");   // 石墙残段
            }

            // ---------- 上层 ----------

            // 每个开间按窗墙比决定开窗、封死或留实墙；位置、窗台与尺寸按规整度抖动；每层窗楣与下一层不同
            private Head UpperFloor(Floor floor, float y0, float height, Head? below, bool last, int stairBay)
            {
                Head head = floor switch
                {
                    Floor.Principal when IsShop || _better => Pick(Head.Arch, Head.Keystone, Head.Flat),
                    Floor.Standard when _better => Pick(Head.Keystone, Head.Pediment, Head.Flat),
                    Floor.Top or Floor.WarehouseUpper or Floor.ShackUpper => Pick(Head.Plain, Head.Flat),
                    _ => Pick(Head.Plain, Head.Flat, Head.Flat, Head.Keystone),
                };
                if (head == below) head = head == Head.Flat ? Head.Plain : Head.Flat;

                string wallKey = _type == HouseType.LodgingHouse && last && Chance(.5) ? (_main == "Ashlar" ? "AshlarB" : "Ashlar") : _main;
                var holes = new List<Rect>();
                float baseSill = floor == Floor.Top ? .65f : .8f;
                float baseH = floor switch { Floor.Principal => 1.7f, Floor.Top => 1.25f, Floor.ShackUpper => .9f, _ => 1.5f };
                float scale = 1 + Jitter(.2f);
                float sillShift = Jitter(.2f);
                float density = .55f + .35f * _regularity;

                // 窗台花槽要求的窗先开，其它窗避开它们
                if (_h.Windows != null)
                    foreach (var d in _h.Windows.Where(d => d.yMin >= y0 && d.yMin < y0 + height && d.yMax <= y0 + height - .15f))
                        Opening(holes, d.center.x - _offset, d.width, d.yMin, d.height, Head.Plain, "WindowGlow", false, wallKey, Recess, true);   // 亮着的窗：平台的提示光由它解释

                for (int i = 0; i < _bays.Length; i++)
                {
                    if (_type == HouseType.Warehouse)
                    {
                        if (i == _bays.Length / 2) Opening(holes, _bays[i], 1.2f, y0 + .8f, 1.3f, Head.Flat, "WoodDark", false, wallKey);   // 货窗：门只开在一楼
                        else if (Chance(.5)) Opening(holes, _bays[i], .7f, y0 + 1.1f, 1f, Head.Plain, FillFor(), true, wallKey);
                        continue;
                    }
                    if (i == stairBay)
                    {
                        // 楼梯间：错开半层的小窗
                        Opening(holes, _bays[i], .6f, y0 + 1.75f, .9f, Head.Plain, FillFor(), true, wallKey);
                        continue;
                    }
                    double roll = _random.NextDouble();
                    if (roll > density + .12) continue;   // 实墙
                    float w = WindowWidth * scale * (1 + Jitter(.1f));
                    float h = Mathf.Min(baseH * scale * (1 + Jitter(.1f)), height - baseSill - .5f);
                    float limit = Mathf.Max(0, _bayWidth / 2 - w / 2 - .25f);
                    float x = _bays[i] + Mathf.Clamp(Jitter(.6f), -limit, limit);
                    float sill = y0 + baseSill + sillShift + Jitter(.12f);
                    string fill = roll > density ? "Blocked" : FillFor();
                    Opening(holes, x, w, sill, h, fill == "Blocked" ? Head.Flat : head, fill, true, wallKey);
                }
                if (holes.Count == 0)
                    Opening(holes, _bays[_bays.Length / 2], WindowWidth, y0 + baseSill, baseH, head, FillFor(), true, wallKey);
                Band(y0, y0 + height, holes, wallKey);
                return head;
            }

            private void AtticBand(float y0)
            {
                var holes = new List<Rect>();
                foreach (float cx in _bays) Oculus(holes, cx, y0 + AtticHeight / 2, .7f, _main);
                Band(y0, y0 + AtticHeight, holes, _main);
            }

            // ---------- 横向分隔、檐口、屋顶 ----------

            private void Course(float y, float height) =>
                Box(new Vector3(_w + .1f, height, .12f), new Vector3(0, y, _face - .06f), "Trim");

            // 勒脚：在落地的门洞处断开，门不能被挡住
            private void Plinth(float height)
            {
                float x = -_w / 2;
                foreach (var door in _allHoles.Where(r => r.yMin < .05f).OrderBy(r => r.xMin))
                {
                    if (door.xMin > x) Box(new Vector3(door.xMin - x, height, .08f), new Vector3((x + door.xMin) / 2, height / 2, _face - .04f), "Rubble");
                    x = Mathf.Max(x, door.xMax);
                }
                if (x < _w / 2) Box(new Vector3(_w / 2 - x, height, .08f), new Vector3((x + _w / 2) / 2, height / 2, _face - .04f), "Rubble");
            }

            private void Cornice(float y)
            {
                if (_type == HouseType.Shack)
                {
                    Box(new Vector3(_w + .3f, .15f, .4f), new Vector3(0, y - .075f, _face - .1f), "Timber");
                    return;
                }
                Box(new Vector3(_w, .3f, _d), new Vector3(0, y + .15f, 0), "AshlarSide");
                Box(new Vector3(_w + .15f, .22f, .25f), new Vector3(0, y + .08f, _face - .12f), "Trim");
                if (_better || _type == HouseType.PublicHouse)
                {
                    int count = Mathf.FloorToInt(_w / .4f);
                    for (int i = 0; i < count; i++)
                        Box(new Vector3(.14f, .14f, .12f), new Vector3(-_w / 2 + .2f + i * .4f, y - .07f, _face - .06f), "Trim");
                    Box(new Vector3(_w + .4f, .16f, .45f), new Vector3(0, y + .28f, _face - .2f), "Trim");
                }
            }

            private RoofKind ChooseRoof()
            {
                if (_type == HouseType.Warehouse) return _pitched ? RoofKind.GableFront : RoofKind.Flat;
                if (_type == HouseType.PublicHouse || !_pitched) return RoofKind.Flat;
                if (_type == HouseType.Terrace) return RoofKind.Ridge;
                double r = _random.NextDouble();
                return _w <= 8 ? (r < .45 ? RoofKind.GableFront : r < .85 ? RoofKind.Ridge : RoofKind.Flat) : (r < .65 ? RoofKind.Ridge : RoofKind.Flat);
            }

            private void Roof(float y)
            {
                if (_h.Hollow && _h.Gable is { } g)
                {
                    HollowGable(y, g);
                    return;
                }
                var kind = _h.Hollow ? RoofKind.Flat : ChooseRoof();
                if (kind == RoofKind.Flat)
                {
                    Box(new Vector3(_w, .8f, .3f), new Vector3(0, y + .4f, _zf + .15f), _main);
                    Box(new Vector3(_w + .1f, .12f, .4f), new Vector3(0, y + .86f, _zf + .15f), "Trim");
                    foreach (float cx in EndStacks()) Chimney(cx, _d * .2f, y, y + Range(1.6f, 2.4f));
                    return;
                }

                if (kind == RoofKind.GableFront)
                {
                    float rise = Mathf.Clamp(_w * .5f, 1.5f, _type == HouseType.Warehouse ? 4.5f : 3.8f);
                    bool crow = _type != HouseType.Warehouse && Chance(.5);
                    // 屋脊沿 z：山墙朝镜头，坡面挑出两侧墙与前后山墙；阶梯山墙时前端不挑出，由石阶压住
                    PitchedRoof(0, 0, y, _w, _d, rise, true, _main, .35f, crow ? 0 : .3f, .35f, crow ? 0 : Wall);
                    if (crow) CrowSteps(y, rise);
                    if (_type == HouseType.Warehouse)
                    {
                        Box(new Vector3(.25f, .25f, 1.6f), new Vector3(0, y + rise * .55f, _face - .8f), "WoodDark");   // 吊臂
                        Box(new Vector3(.22f, .45f, .22f), new Vector3(0, y + rise * .55f - .35f, _face - 1.45f), "Pipe");
                    }
                    else if (rise >= 2.2f) Box(new Vector3(.6f, .8f, .06f), new Vector3(Jitter(.4f), y + rise * .3f, _face - .03f), "Window");
                    Chimney(_w * .25f * (Chance(.5) ? 1 : -1), _d * .25f, y, y + rise * .5f + Range(1.2f, 1.8f));
                    return;
                }

                // 屋脊沿街：两端三角形山墙为墙面，坡面挑出山墙 0.35 米、前檐挑出立面 0.3 米
                float ridgeRise = Mathf.Clamp(_d * .3f, 2f, 4.5f);
                PitchedRoof(0, 0, y, _d, _w, ridgeRise, false, "AshlarSide", .35f, Wall + .3f, .3f);
                if (_type is HouseType.Terrace or HouseType.LodgingHouse or HouseType.Tenement && Chance(.65)) WallDormers(y);
                if (_better && ridgeRise >= 2.5f) SlopeDormers(y, ridgeRise);

                var stacks = new List<float>();
                if (_type == HouseType.Terrace)
                    for (int u = 0; u <= _bays.Length / 2; u++) stacks.Add(Mathf.Clamp(-_w / 2 + _bayWidth * 2 * u, -_w / 2 + .7f, _w / 2 - .7f));
                else stacks.AddRange(EndStacks());
                foreach (float cx in stacks) Chimney(cx, 0, y, y + ridgeRise + Range(1f, 1.6f));
            }

            /// <summary>
            /// 坡屋顶：屋架三棱柱用墙面材质（两端的三角形即山墙），上面两片石板坡面各自挑出——沿屋脊方向挑出山墙 overSide，
            /// 垂直屋脊方向前后檐分别挑出 overFront、overBack。屋顶本地坐标的屋脊沿 x、跨度沿 z（前为 -z），turned 时整体绕 Y 转 90°（屋脊沿 z，本地 +x 端朝镜头）。
            /// frontGable 大于 0 时在朝镜头的一端补一片该厚度的三角山墙，与立面墙面平齐。
            /// </summary>
            private void PitchedRoof(float cx, float cz, float y, float span, float length, float rise, bool turned, string wallKey,
                float overSide, float overFront, float overBack, float frontGable = 0)
            {
                const float thickness = .18f;
                float half = span / 2, theta = Mathf.Atan2(rise, half), yaw = turned ? 90 : 0;
                Vector3 Place(Vector3 local) => new Vector3(cx, 0, cz) + (turned ? new Vector3(local.z, local.y, -local.x) : local);

                Add(TexelBlock.Shape.Prism, new Vector3(length, rise, span), Place(new Vector3(0, y + rise / 2, 0)), wallKey, euler: new Vector3(0, yaw, 0));
                if (frontGable > 0)
                    Add(TexelBlock.Shape.Prism, new Vector3(frontGable, rise, span), Place(new Vector3(length / 2 + frontGable / 2, y + rise / 2, 0)), wallKey, euler: new Vector3(0, yaw, 0));

                // 屋顶本地：屋脊两端（-x、+x）与两侧檐口（-z、+z）各自的挑出量
                float endNeg = turned ? overBack : overSide, endPos = turned ? overFront + frontGable : overSide;
                float eaveNeg = turned ? overSide : overFront, eavePos = turned ? overSide : overBack;
                foreach (float side in new[] { -1f, 1f })
                {
                    float run = half + (side < 0 ? eaveNeg : eavePos);
                    var mid = new Vector3((endPos - endNeg) / 2, y + rise - run * Mathf.Tan(theta) / 2, side * run / 2)
                              + new Vector3(0, Mathf.Cos(theta), side * Mathf.Sin(theta)) * (thickness / 2);
                    Add(TexelBlock.Shape.Box, new Vector3(length + endNeg + endPos, thickness, run / Mathf.Cos(theta)), Place(mid), "Roof",
                        euler: new Vector3(side * theta * Mathf.Rad2Deg, yaw, 0));
                }
            }

            // 可踩的山墙屋顶：屋架贴着碰撞三角形下方（坡面板厚 0.18 米，板面正好是猫踩的面），檐口挑出到三角形两端；
            // 烟囱放在碰撞带之外（优先后端），不挡猫在屋面上走
            private void HollowGable(float y, GableSpec g)
            {
                float rise = g.Slope * _w / 2, cz = (_zf + g.Back) / 2;
                PitchedRoof(0, cz, y, _w, g.Back - _zf, rise, true, _main, Mathf.Max(.35f, (g.Span - _w) / 2 + .05f), Mathf.Max(.3f, g.FrontOverhang), .35f, Wall);
                if (_type == HouseType.Warehouse)
                {
                    Box(new Vector3(.25f, .25f, 1.6f), new Vector3(0, y + rise * .55f, _face - .8f), "WoodDark");   // 吊臂
                    Box(new Vector3(.22f, .45f, .22f), new Vector3(0, y + rise * .55f - .35f, _face - 1.45f), "Pipe");
                }
                float chimneyZ = g.Back - .7f > _h.Band.y + .3f ? g.Back - .7f : _zf + .9f;
                float chimneyX = _w * .3f * (Chance(.5) ? 1 : -1);
                Chimney(chimneyX, chimneyZ, y, y + rise * (1 - Mathf.Abs(chimneyX) / (_w / 2)) + Range(1.2f, 1.8f));
            }

            private IEnumerable<float> EndStacks()
            {
                var list = new[] { -_w / 2 + .8f, _w / 2 - .8f }.Where(_ => Chance(.7)).ToList();
                if (list.Count == 0) list.Add(Chance(.5) ? -_w / 2 + .8f : _w / 2 - .8f);
                return list;
            }

            // 阶梯山墙：正面山墙做成逐级收窄的石块，压住屋顶前端
            private void CrowSteps(float y, float rise)
            {
                int steps = Mathf.Clamp(Mathf.RoundToInt(_w / 1.2f), 3, 6);
                float stepW = _w / 2 / steps, stepH = rise / steps;
                for (int i = 0; i < steps; i++)
                {
                    float w = _w - 2 * stepW * i;
                    Box(new Vector3(w, stepH + .3f, Wall + .05f), new Vector3(0, y + stepH * i + (stepH + .3f) / 2, _face + (Wall + .05f) / 2 - .05f), _main);
                    Box(new Vector3(w + .1f, .12f, Wall + .15f), new Vector3(0, y + stepH * (i + 1) + .3f, _face + Wall / 2 - .05f), "Trim");
                }
            }

            // 冲破檐口的老虎窗：立面墙直接升高成小山墙，位置与下面的窗不对齐
            private void WallDormers(float y)
            {
                int count = Mathf.Min(_random.Next(1, 4), Mathf.Max(1, Mathf.FloorToInt(_w / 3f)));
                var used = new List<float>();
                for (int k = 0, tries = 0; k < count && tries < 20; tries++)
                {
                    float x = Range(-_w / 2 + 1.2f, _w / 2 - 1.2f);
                    if (used.Any(u => Mathf.Abs(u - x) < 2.4f)) continue;
                    used.Add(x);
                    k++;
                    const float dw = 1.7f, dh = 1.8f;
                    Box(new Vector3(dw, dh, Wall + .6f), new Vector3(x, y + dh / 2, _zf - Wall / 2 + .3f), _main);
                    PitchedRoof(x, (_face + _zf + .6f) / 2, y + dh, dw, Wall + .6f, .8f, true, _main, .15f, .12f, .12f);
                    Box(new Vector3(.75f, 1f, .05f), new Vector3(x, y + .85f, _face - .025f), "Window");
                    Box(new Vector3(.95f, .1f, .2f), new Vector3(x, y + .3f, _face - .1f), "Trim");
                }
            }

            private void SlopeDormers(float y, float rise)
            {
                float z = _zf + .9f, baseY = y + rise * (1 - (-z) / (_d / 2));
                for (int i = 0; i < _bays.Length; i += 2)
                {
                    Box(new Vector3(1.2f, 1.3f, 1.2f), new Vector3(_bays[i], baseY + .35f, z + .3f), _main);
                    Box(new Vector3(.7f, .8f, .04f), new Vector3(_bays[i], baseY + .45f, z - .32f), "Window");
                    PitchedRoof(_bays[i], z + .3f, baseY + 1f, 1.2f, 1.2f, .6f, true, _main, .12f, .1f, .1f);
                }
            }

            // 烟囱：粗石砌筒身，顶上一排 3–7 只烟囱帽
            private void Chimney(float cx, float cz, float bottom, float top)
            {
                int pots = _type is HouseType.Tenement or HouseType.Terrace ? _random.Next(4, 8) : _random.Next(2, 5);
                float width = .4f + pots * .3f;
                cx = Mathf.Clamp(cx, -_w / 2 + width / 2, _w / 2 - width / 2);
                Box(new Vector3(width, top - bottom, .9f), new Vector3(cx, (top + bottom) / 2, cz), "AshlarSide");
                Box(new Vector3(width + .2f, .15f, 1.1f), new Vector3(cx, top + .075f, cz), "Trim");
                for (int i = 0; i < pots; i++)
                    Box(new Vector3(.2f, Range(.35f, .55f), .2f), new Vector3(cx - width / 2 + .35f + i * .3f, top + .35f, cz), "Pot");
            }

            // ---------- 隅石与生活细节 ----------

            private void Quoins(float top)
            {
                if (_type is HouseType.Shack or HouseType.Warehouse || !Chance(.6)) return;
                for (float y = .6f; y + .36f <= top; y += .4f)
                {
                    bool longStone = Mathf.RoundToInt(y / .4f) % 2 == 0;
                    float qw = longStone ? .6f : .35f;
                    foreach (float s in new[] { -1f, 1f })
                        Box(new Vector3(qw, .36f, .06f), new Vector3(s * (_w / 2 - qw / 2), y + .18f, _face - .03f), "Trim");
                }
            }

            // 阳台：住宅上层（不含顶层）约三成的房子挑一个空着的开间（或封死的窗）贴一整件阳台门，下面一块挑出的石板与两只石托
            // 招牌旗：店面、酒馆、殡葬店二层，约六成在空墙上平挂一面（自带挂杆），两只铁钩挂在墙上
            private void Banner()
            {
                if (!IsShop || Levels.Count < 3 || _extra.NextDouble() > .65) return;
                float y0 = Levels[1], top = Levels[2] - .25f;
                bool second = _extra.NextDouble() < .5;
                float bw = 1.69f, bh = second ? 1.78f : 1.84f;
                if (top - bh < y0 + .1f) return;
                var xs = new List<float>();
                for (float d = 0; d <= _w / 2 - bw / 2 - .3f; d += .25f) { xs.Add(-_w / 2 + bw / 2 + .3f + d); xs.Add(_w / 2 - bw / 2 - .3f - d); }
                foreach (float x in xs)
                {
                    var rect = new Rect(x - bw / 2 - .1f, top - bh - .1f, bw + .2f, bh + .2f);
                    if (_allHoles.Concat(_panels).Concat(_h.Reserved ?? new List<Rect>()).Any(r => r.Overlaps(rect))) continue;
                    Box(new Vector3(bw, bh, .02f), new Vector3(x, top - bh / 2, _face - .05f), second ? "SpriteBanner2" : "SpriteBanner1");
                    foreach (float s in new[] { -1f, 1f })
                        Box(new Vector3(.05f, .05f, .08f), new Vector3(x + s * (bw / 2 - .2f), top - .03f, _face - .04f), "Pipe");
                    _panels.Add(rect);
                    return;
                }
            }

            private void Details(float wallTop)
            {
                Banner();
                float pipeX = Chance(.5) ? _w / 2 - .25f : -_w / 2 + .25f;
                Box(new Vector3(.12f, wallTop - .2f, .12f), new Vector3(pipeX, (wallTop - .2f) / 2, _face - .14f), "Pipe");

                // 补砌
                int patches = _type == HouseType.Shack ? 0 : _random.Next(1, 4);
                for (int i = 0, tries = 0; i < patches && tries < 30; tries++)
                {
                    float pw = Range(.6f, 1.8f), ph = Range(.5f, 1.4f);
                    float px = Range(-_w / 2 + pw / 2, _w / 2 - pw / 2);
                    float py = GroundHeight + .3f + ph / 2 + Range(0, Mathf.Max(0, wallTop - GroundHeight - ph - 1f));
                    var rect = new Rect(px - pw / 2 - .1f, py - ph / 2 - .1f, pw + .2f, ph + .2f);
                    if (py + ph / 2 > wallTop - .3f || _allHoles.Any(r => r.Overlaps(rect))) continue;
                    Box(new Vector3(pw, ph, .03f), new Vector3(px, py, _face - .015f), "Patch");
                    i++;
                }

                // 晾衣杆：从楼上窗台伸出，挂两件衣物
                if (Residential && Chance(.45) && _h.Reserved == null)
                {
                    var windows = _allHoles.Where(r => r.yMin > GroundHeight && r.width < 1.3f).ToList();
                    int poles = Mathf.Min(windows.Count, _random.Next(1, 4));
                    for (int k = 0; k < poles; k++)
                    {
                        var r = windows[_random.Next(windows.Count)];
                        float y = r.yMin + .05f;
                        Box(new Vector3(.04f, .04f, 1.6f), new Vector3(r.center.x, y, _face - .8f), "Pipe");
                        for (int c = 0; c < 2; c++)
                            Box(new Vector3(.4f, .55f, .02f), new Vector3(r.center.x, y - .3f, _face - .55f - c * .6f), "Laundry");
                    }
                }

                // 煤气灯：墙上铁臂挑出
                if (_h.Front && _type != HouseType.PublicHouse && Chance(.3))
                {
                    float x = Range(-_w / 2 + .6f, _w / 2 - .6f);
                    if (!_allHoles.Any(r => r.Overlaps(new Rect(x - .3f, 2.6f, .6f, 1f))))
                    {
                        Box(new Vector3(.06f, .06f, .8f), new Vector3(x, 3.25f, _face - .4f), "Pipe");
                        Box(new Vector3(.3f, .45f, .3f), new Vector3(x, 2.95f, _face - .8f), "Lamp");
                    }
                }

                // 铁皮烟管
                if (_type is HouseType.Shack or HouseType.LodgingHouse && Chance(.7))
                {
                    float x = Range(-_w / 2 + .5f, _w / 2 - .5f), y = _type == HouseType.Shack ? 2.2f : GroundHeight + 2.6f;
                    Box(new Vector3(.12f, .12f, .6f), new Vector3(x, y, _face - .3f), "Pipe");
                    Box(new Vector3(.12f, 1.6f, .12f), new Vector3(x, y + .8f, _face - .6f), "Pipe");
                }

                // 侧墙广告（可穿过的房屋侧墙有开口，不贴）
                if (_whole && !_h.Hollow && Chance(.25))
                {
                    float s = Chance(.5) ? 1 : -1, h = Mathf.Min(4f, wallTop - 1.5f);
                    if (h > 1.5f) Box(new Vector3(.03f, h, Mathf.Min(_d * .6f, 5f)), new Vector3(s * (_w / 2 + .015f), 1.2f + h / 2, -_d * .15f), "Poster");
                }
            }

            // ---------- 基本件 ----------

            private string FillFor() => Chance(_type is HouseType.Shack or HouseType.Tenement or HouseType.LodgingHouse ? .15 : .08) ? "Boarded" : "Window";

            // 一个凹进的洞口：登记到层带（墙体碎块据此留空），洞内放玻璃、门或封死的石块，洞口上下加过梁与窗台
            private void Opening(List<Rect> holes, float cx, float w, float yb, float h, Head head, string fill, bool sill, string wallKey, float recess = Recess, bool forced = false)
            {
                // 立面前方平台占的墙面不开窗（门窗都让位；窗台花槽要求的窗 forced）
                var wanted = new Rect(cx - w / 2 - .1f, yb - .1f, w + .2f, h + .2f);
                if (!forced && _h.Reserved != null && _h.Reserved.Any(r => r.Overlaps(wanted))) return;
                if (!forced && holes.Any(r => r.Overlaps(wanted))) return;
                // 约三成的窗换成百叶窗（整件贴图自带窗楣与窗台，洞口按贴图里的玻璃缩到 0.84 × 1 米）
                bool shutter = false;
                if (fill == "Window" && sill && yb > .5f && _type is not (HouseType.Warehouse or HouseType.Shack) && _extra.NextDouble() < .3)
                {
                    var panel = new Rect(cx - .64f, yb - .22f, 1.28f, 1.31f);
                    if (panel.xMin > -_w / 2 + .1f && panel.xMax < _w / 2 - .1f && !_allHoles.Concat(_panels).Any(r => r.Overlaps(panel)))
                    {
                        shutter = true;
                        w = .84f;
                        h = 1f;
                        head = Head.Plain;
                        sill = false;
                        _panels.Add(panel);
                    }
                }
                float yt = yb + h;
                var hole = new Rect(cx - w / 2, yb, w, h);
                holes.Add(hole);
                if (yb < .05f && !sill) Entrance(cx, w, h);
                _allHoles.Add(hole);
                if (fill == "Blocked") _blocked.Add(hole);
                if (fill == "Blocked") Fill(cx - w / 2, cx + w / 2, yb, yt, "Patch", _face + .06f);
                else Fill(cx - w / 2, cx + w / 2, yb, yt, fill, _face + recess + .02f);
                if (shutter) Box(new Vector3(1.28f, 1.31f, .02f), new Vector3(cx, yb + .44f, _face - .03f), "SpriteShutter");

                // 底层的窗约三成加一个条纹小雨棚：斜面贴墙，前沿挂一片条纹垂边
                if (fill == "Window" && yb > .5f && yb < GroundHeight * _scale - 1.2f && (IsShop || Residential) && _extra.NextDouble() < .3 && !_h.Canopied &&
                    (_h.Reserved == null || !_h.Reserved.Any(r => r.Overlaps(new Rect(cx - .7f, yt - .7f, 1.4f, 1.4f)))))
                {
                    bool second = _extra.NextDouble() < .5;
                    float aw = second ? 1.25f : 1.16f, ah = second ? .84f : .78f, ay = shutter ? yb + 1.1f : yt + .25f;
                    if (aw >= w + .1f)
                    {
                        Add(TexelBlock.Shape.Wedge, new Vector3(.55f, .35f, aw), new Vector3(cx, ay + .175f, _face - .275f), "Awning", TexelBlock.Corner.BottomLeft, true);
                        Box(new Vector3(aw, ah, .02f), new Vector3(cx, ay - ah / 2 + .06f, _face - .56f), second ? "SpriteStripe2" : "SpriteStripe1");
                    }
                }

                switch (head)
                {
                    case Head.Arch:
                        float r = w / 2;
                        Add(TexelBlock.Shape.Fillet, new Vector3(r, r, Wall), new Vector3(cx - r / 2, yt - r / 2, _zf - Wall / 2), wallKey, TexelBlock.Corner.TopLeft);
                        Add(TexelBlock.Shape.Fillet, new Vector3(r, r, Wall), new Vector3(cx + r / 2, yt - r / 2, _zf - Wall / 2), wallKey, TexelBlock.Corner.TopRight);
                        Box(new Vector3(.26f, .36f, .14f), new Vector3(cx, yt - .05f, _face - .07f), "Trim");
                        break;
                    case Head.Keystone:
                        Box(new Vector3(w + .2f, .22f, .1f), new Vector3(cx, yt + .11f, _face - .05f), "Trim");
                        Box(new Vector3(.28f, .4f, .14f), new Vector3(cx, yt + .15f, _face - .07f), "Trim");
                        break;
                    case Head.Pediment:
                        Box(new Vector3(w + .3f, .18f, .12f), new Vector3(cx, yt + .09f, _face - .06f), "Trim");
                        float half = w / 2 + .15f;
                        Add(TexelBlock.Shape.Wedge, new Vector3(half, .4f, .12f), new Vector3(cx - half / 2, yt + .18f + .2f, _face - .06f), "Trim", TexelBlock.Corner.BottomRight);
                        Add(TexelBlock.Shape.Wedge, new Vector3(half, .4f, .12f), new Vector3(cx + half / 2, yt + .18f + .2f, _face - .06f), "Trim", TexelBlock.Corner.BottomLeft);
                        break;
                    case Head.Flat:
                        Box(new Vector3(w + .2f, .22f, .08f), new Vector3(cx, yt + .11f, _face - .04f), "Trim");
                        break;
                }
                if (sill && yb > .3f) Box(new Vector3(w + .2f, .1f, .2f), new Vector3(cx, yb - .05f, _face - .08f), "Trim");
            }

            private void Oculus(List<Rect> holes, float cx, float cy, float d, string wallKey)
            {
                var hole = new Rect(cx - d / 2, cy - d / 2, d, d);
                holes.Add(hole);
                _allHoles.Add(hole);
                Fill(cx - d / 2, cx + d / 2, cy - d / 2, cy + d / 2, "Window", _face + Recess + .02f);
                float q = d / 4, s = d / 2;
                Add(TexelBlock.Shape.Fillet, new Vector3(s, s, Wall), new Vector3(cx - q, cy + q, _zf - Wall / 2), wallKey, TexelBlock.Corner.TopLeft);
                Add(TexelBlock.Shape.Fillet, new Vector3(s, s, Wall), new Vector3(cx + q, cy + q, _zf - Wall / 2), wallKey, TexelBlock.Corner.TopRight);
                Add(TexelBlock.Shape.Fillet, new Vector3(s, s, Wall), new Vector3(cx - q, cy - q, _zf - Wall / 2), wallKey, TexelBlock.Corner.BottomLeft);
                Add(TexelBlock.Shape.Fillet, new Vector3(s, s, Wall), new Vector3(cx + q, cy - q, _zf - Wall / 2), wallKey, TexelBlock.Corner.BottomRight);
            }

            // 层带墙体：在 y0..y1 之间、洞口以外的部分铺满墙块
            private void Band(float y0, float y1, List<Rect> holes, string key)
            {
                float x = -_w / 2;
                foreach (var hole in holes.OrderBy(r => r.xMin))
                {
                    if (hole.xMin > x + .01f) WallPiece(x, hole.xMin, y0, y1, key);
                    if (hole.yMin > y0 + .01f) WallPiece(hole.xMin, hole.xMax, y0, hole.yMin, key);
                    if (hole.yMax < y1 - .01f) WallPiece(hole.xMin, hole.xMax, hole.yMax, y1, key);
                    x = Mathf.Max(x, hole.xMax);
                }
                if (x < _w / 2 - .01f) WallPiece(x, _w / 2, y0, y1, key);
            }

            private void WallPiece(float x0, float x1, float y0, float y1, string key) =>
                Box(new Vector3(x1 - x0, y1 - y0, Wall), new Vector3((x0 + x1) / 2, (y0 + y1) / 2, _zf - Wall / 2), key);

            private void Fill(float x0, float x1, float y0, float y1, string key, float z) =>
                Box(new Vector3(x1 - x0, y1 - y0, .04f), new Vector3((x0 + x1) / 2, (y0 + y1) / 2, z), key);

            private void Step(float cx, float w) =>
                Box(new Vector3(w + .4f, .18f, .45f), new Vector3(cx, .09f, _face - .225f), "Trim");

            private void Box(Vector3 size, Vector3 center, string key) => Add(TexelBlock.Shape.Box, size, center, key);

            private void Add(TexelBlock.Shape shape, Vector3 size, Vector3 center, string key, TexelBlock.Corner corner = TexelBlock.Corner.BottomRight, bool turned = false, Vector3? euler = null)
            {
                if (size.x <= .001f || size.y <= .001f || size.z <= .001f) return;
                center.x += _offset;
                _parts.Add(new Part { Shape = shape, Size = size, Center = center, Key = key, Corner = corner, Euler = euler ?? (turned ? new Vector3(0, 90, 0) : Vector3.zero) });
            }
        }

        public static int StableHash(string s)
        {
            unchecked
            {
                int h = (int)2166136261;
                foreach (char c in s) h = (h ^ c) * 16777619;
                return h & int.MaxValue;
            }
        }
    }
}
