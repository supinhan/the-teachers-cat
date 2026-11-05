using System;
using System.Threading.Tasks;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    [Serializable]
    public struct GroundStyle
    {
        [Tooltip("荒草泥土侵入砖路的最远距离（米）")]
        [Min(.5f)] public float Reach;
        [Tooltip("房子四周退化为泥土的一圈宽度（米）")]
        [Min(.1f)] public float Ring;

        public static GroundStyle Default => new() { Reach = 3.8f, Ring = .9f };
    }

    /// <summary>GroundPainter 的结果：反照率、烘焙阴影（255 受光 / 0 在房影里）、闪点占位（255 为闪点），均按世界方向逐行。</summary>
    public sealed class GroundImage
    {
        public int Width, Height;
        public Color32[] Albedo;
        public byte[] Shadow;
        public byte[] Sparkle;
        public float RoadLoss;
    }

    /// <summary>
    /// 按 TownLayout 逐美术像素（32 px/m）画出地面，结果按世界方向排列：第 0 行为 −Z 边，像素 (x, z) 对应世界 (x / 32, z / 32)。
    /// - 草 / 泥土：颜色取自美术地砖，各为两档相近颜色细碎混合（修剪过的草坪、平整的泥地）；大尺度噪声分区，成丛的草打散大片泥土；窄缝中间、门前踩成泥土；房子四周一圈退化为泥土。
    /// - 砖路：美术 03 / 04 按全局列号交替，东西向的路整体转 90°；按「层 + 竖缝」得到每块砖，每块砖坚固程度不同。
    ///   侵入值 P = 离荒草泥土越近越大 + 成团噪声 + 路段噪声 + 细噪声（缺口切进砖内）+ 路宽修正 + 贴墙退化 + 路面坑洼；超过阈值的像素露出地面。
    /// - 砖面按约 4 米尺度的灰尘明暗起伏。
    /// - 阴影：太阳方向固定，逐像素烘焙房子投在地面上的影子（整格美术像素），小光源由引擎实时计算。
    /// - 闪点：完整砖面上随机少量像素，只输出遮罩，效果留给着色器。
    /// - 房子地块：章节建筑（指定了墙高，猫可穿过）在给出单块砖图时按错缝砌法铺满（每栋从自己的西南角起砌），每块砖明暗略有差异；
    ///   其它房子画成周围的泥土（这些房子在第 1 章作为遮挡物淡出时露出的是普通地面）；没有砖图时画暗泥土，由房子占位体遮住。
    /// 噪声为整数格点哈希的值噪声，同一组参数与种子总是得到同样的结果。
    /// </summary>
    public static class GroundPainter
    {
        public const int Px = 32;

        // 调色板（取自 T_Ch01_Ground_01–04）
        private static readonly Color32[] Dirt = { C(58, 52, 47), C(66, 60, 52), C(74, 67, 56), C(81, 73, 62), C(88, 78, 65), C(97, 87, 72) };
        private static readonly Color32[] Pebble = { C(64, 66, 60), C(78, 84, 78), C(90, 98, 90) };
        private static readonly Color32[] Grass = { C(42, 50, 41), C(50, 59, 45), C(58, 68, 50), C(67, 77, 55), C(76, 84, 60), C(86, 90, 63) };
        // 房屋地基：比灰盒墙面更暗的房屋色，透过半透明房屋看上去是房子自己的暗面；最后一档为边缘一圈接地阴影
        private static readonly Color32[] HouseBase = { C(38, 35, 40), C(43, 40, 45), C(30, 28, 32) };
        // 每张砖图上下两层砖的竖缝位置（像素，自左起），由灰缝分布量得
        private static readonly int[,] Joint = { { 18, 16 }, { 0, 15 } };

        private const float Gone = .62f, Chip = .54f, Crack = .46f;

        /// <param name="tile03">32×32，自下而上逐行</param>
        /// <param name="houseHeights">每栋房子的高度（米），顺序同 town.Houses</param>
        /// <param name="toSun">指向太阳的单位向量（y &gt; 0），用于烘焙房子投在地面上的像素阴影</param>
        /// <param name="floorBrick">房子地块铺的单块砖（自下而上逐行，宽 floorBrickWidth）；为空时画暗泥土</param>
        public static GroundImage Paint(TownLayout town, Color32[] tile03, Color32[] tile04, int seed, GroundStyle style,
            float[] houseHeights, Vector3 toSun, Color32[] floorBrick = null, int floorBrickWidth = 0)
        {
            int w = town.Width * Px, h = town.Depth * Px, n = w * h;
            var image = new GroundImage { Width = w, Height = h, Shadow = BakeShadow(town, houseHeights, toSun, w, h), Sparkle = new byte[n] };
            const int s = 4;                     // 距离场网格：4 像素
            int bw = w / s, bh = h / s;
            float[] dWall = Distance(town, bw, bh, s, (x, z) => town[x, z] == TownCell.House);
            float[] dSoft = Distance(town, bw, bh, s, (x, z) => town[x, z] == TownCell.Soft);
            var doors = new bool[town.Width * town.Depth];
            foreach (var house in town.Houses) doors[house.Door.y * town.Width + house.Door.x] = true;
            float[] dDoor = Distance(town, bw, bh, s, (x, z) => doors[z * town.Width + x]);
            var houseAt = new int[town.Width * town.Depth];
            Array.Fill(houseAt, -1);
            for (int k = 0; k < town.Houses.Count; k++)
            {
                var rect = town.Houses[k].Rect;
                for (int cz = rect.yMin; cz < rect.yMax; cz++)
                for (int cx = rect.xMin; cx < rect.xMax; cx++)
                    houseAt[cz * town.Width + cx] = k;
            }
            int brickW = floorBrick != null ? floorBrickWidth : 0, brickH = brickW > 0 ? floorBrick.Length / brickW : 0;

            var ground = new Color32[n];
            var bricks = new Color32[n];
            var grassy = new bool[n];
            var road = new bool[n];
            var grout = new bool[n];
            var p = new float[n];

            Parallel.For(0, h, z =>
            {
                for (int x = 0; x < w; x++)
                {
                    int i = z * w + x, cx = x / Px, cz = z / Px, ci = cz * town.Width + cx;
                    float wall = dWall[z / s * bw + x / s];
                    var kind = town.Cells[ci];
                    var zoneKind = town.Zone[ci];

                    // ---- 泥土 ----
                    // 与草坪同一做法：两档相近的颜色按 2 米噪声与逐像素随机混合，不再成片变色，透视下不显斑驳
                    Color32 dirt = Ramp(Dirt, 2, 2, Fbm(x, z, 2 * Px, 3, seed + 3) * .6f + Rand(x, z, seed + 20) * .4f);
                    if (Rand(x, z, seed + 25) < .003f || Rand(x - 1, z, seed + 25) < .003f) dirt = Pebble[2];
                    else if (Rand(x, z + 1, seed + 25) < .003f || Rand(x - 1, z + 1, seed + 25) < .003f) dirt = Pebble[0];

                    // ---- 草 ----
                    // 修剪过的草坪：单一绿色、起伏很小，只留细碎笔触；墓地与小镇同色，跨区不出现色差直线
                    Color32 grass = Ramp(Grass, 3, 2, Fbm(x, z, 2 * Px, 3, seed + 19) * .6f + Rand(x, z, seed + 21) * .4f);
                    if (Rand(x, z - 1, seed + 23) < .04f) grass = Mul(grass, 1.08f);
                    if (Rand(x, z, seed + 23) < .04f) grass = Mul(grass, .92f);

                    // ---- 草的多少 ----
                    int alley = town.AlleyWidth[ci];
                    float zone = Fbm(x, z, 6 * Px, 4, seed + 1) + (Fbm(x, z, 6, 2, seed + 2) - .5f) * .22f;
                    float gw = zone - .5f;
                    if (alley == 1) gw -= .25f;                                         // 1 格窄缝多为泥土小径
                    if (kind == TownCell.Soft && alley > 0)
                        gw -= Mathf.Clamp01(1 - Mathf.Abs(wall - (alley == 3 ? 1.5f : .5f))) * .25f;   // 缝正中踩出泥路
                    gw -= Mathf.Clamp(1.8f - dDoor[z / s * bw + x / s], 0, 1.8f) * .35f;   // 门前踩成泥土
                    gw += (Fbm(x, z, 6, 2, seed + 14) - .5f) * .25f;
                    gw += Mathf.Clamp01(Fbm(x, z, 26, 3, seed + 15) - .44f) * 1.6f;       // 成丛荒草打散大片泥土
                    if (Fbm(x, z, 8, 2, seed + 16) > .64f) gw += .5f;                     // 零星草点
                    float ring = Mathf.Clamp01(1 - wall / style.Ring);
                    gw -= ring * 1.2f;                                                     // 房子四周一圈泥土
                    if (zoneKind == GroundZone.Cemetery) gw = Mathf.Max(gw, .1f);          // 墓地：全为草坪
                    // 大道：路面为泥土；两侧边界随 2 米尺度的噪声前后摆动约 ±1.2 米，再叠细碎的交错，草地一侧（墓地与小镇）同样被泥土侵入
                    float edge = Mathf.Min(x - TownLayout.CemeteryWidth * Px, (TownLayout.CemeteryWidth + TownLayout.AvenueWidth) * Px - 1 - x) / (float)Px;
                    if (edge > -3)
                    {
                        float wobble = (Fbm(x, z, 2 * Px, 3, seed + 18) - .5f) * 2.4f + (Fbm(x, z, 6, 2, seed + 27) - .5f) * .6f;
                        gw = Mathf.Min(gw, (wobble - edge) * 1.5f);
                    }
                    bool isGrass = gw > 0;
                    bool fringe = isGrass && gw < .06f && Rand(x, z, seed + 24) < (.06f - gw) / .06f;
                    grassy[i] = isGrass;
                    int owner = houseAt[ci];
                    ground[i] = kind != TownCell.House ? isGrass && !fringe ? grass : dirt
                              : brickW <= 0 || owner < 0 ? Mul(dirt, .7f)
                              : town.Houses[owner].Height > 0 ? FloorBrick(floorBrick, brickW, brickH, town.Houses[owner].Rect, x, z, seed)
                              : Foundation(town.Houses[owner].Rect, x, z, seed);

                    if (kind != TownCell.Road) continue;

                    // ---- 砖 ----
                    road[i] = true;
                    // 砖的层横跨道路：南北向路直接用世界坐标，东西向路转 90°（砖坐标 bx 沿 +Z，bz 沿 −X）
                    bool rotated = !town.RoadAlongZ[ci];
                    int bx = rotated ? z : x, bz = rotated ? w - 1 - x : z;
                    int u = bx % Px, v = bz % Px, r = Px - 1 - v;   // r：贴图自上而下的行
                    int tx = bx / Px, tz = bz / Px, type = tx % 2;
                    Color32 b = (type == 0 ? tile03 : tile04)[v * Px + u];
                    grout[i] = b.r * .299f + b.g * .587f + b.b * .114f < 62;
                    int k = (r + 1) / 16;                            // 0 上层、1 下层、2 属于下一张图的上层
                    int course = k == 2 ? (tz - 1) * 2 : tz * 2 + k;
                    int part = k % 2;
                    int seg = tx + (u >= Joint[type, part] ? 1 : 0);
                    int stoneSeed = seed + (rotated ? 31 : 30);
                    float stoneBias = (Rand(course, seg, stoneSeed) - .5f) * .3f;
                    // 灰尘：约 4 米尺度的明暗起伏，亮处偏暖（积灰），暗处偏冷（干净或潮湿）；每块砖再有 ±3% 的差异
                    float dust = Mathf.Lerp(.84f, 1.14f, Fbm(x, z, 4 * Px, 3, seed + 50)) * (1 + (Rand(course, seg, stoneSeed + 20) - .5f) * .06f);
                    bricks[i] = Tint(b, dust >= 1 ? new Vector3(dust, dust * .99f, dust * .95f) : new Vector3(dust, dust, dust * 1.02f));
                    // 闪点占位：完整砖面上约 0.4% 的像素，留给着色器按视角闪烁
                    if (!grout[i] && Rand(x, z, seed + 60) < .004f) image.Sparkle[i] = 255;

                    int rw = town.RoadWidth[ci];
                    float classBias = rw == 7 ? -.22f : rw == 6 ? -.06f : rw == 4 ? .12f : 0;
                    float wallDecay = Mathf.Pow(ring, .8f) * 1.0f;
                    float holes = Mathf.Clamp01((Fbm(x, z, 40, 3, seed + 17) - .6f) * 4) * (rw == 7 ? .7f : rw == 6 ? .85f : 1);
                    float soft = dSoft[z / s * bw + x / s];
                    p[i] = Mathf.Pow(Mathf.Clamp01(1 - soft / style.Reach), 1.2f) * .95f
                         + (Fbm(x, z, 2 * Px, 4, seed + 7) - .5f)
                         + (Fbm(x, z, 8 * Px, 4, seed + 6) - .5f) * .5f
                         + stoneBias + (Fbm(x, z, 6, 3, seed + 13) - .5f) * .45f
                         + classBias + wallDecay + holes;
                }
            });

            // ---- 缺砖与断口 ----
            var gone = new bool[n];
            Parallel.For(0, n, i => gone[i] = road[i] && p[i] >= (grout[i] ? Gone - .08f : Gone));
            var remain = new bool[n];
            Parallel.For(0, n, i => remain[i] = road[i] && !gone[i]);
            for (int pass = 0; pass < 2; pass++)
            {
                // 清掉孤立残砖（四邻接中只剩 0–1 个砖像素）
                var lonely = new bool[n];
                Parallel.For(0, h, z =>
                {
                    for (int x = 0; x < w; x++)
                    {
                        int i = z * w + x;
                        lonely[i] = remain[i] && Count(remain, x, z, w, h) <= 1;
                    }
                });
                Parallel.For(0, n, i =>
                {
                    if (!lonely[i]) return;
                    gone[i] = true;
                    remain[i] = false;
                });
            }

            var output = new Color32[n];
            int lost = 0, roadPixels = 0;
            object sync = new();
            Parallel.For(0, h, () => (0, 0), (z, _, acc) =>
            {
                for (int x = 0; x < w; x++)
                {
                    int i = z * w + x;
                    if (!road[i])
                    {
                        output[i] = ground[i];
                        continue;
                    }
                    acc.Item2++;
                    if (gone[i])
                    {
                        acc.Item1++;
                        image.Sparkle[i] = 0;
                        // 缺口紧贴残砖处压暗（凹陷）
                        output[i] = Count(remain, x, z, w, h) > 0 ? Mul(ground[i], .85f) : ground[i];
                        continue;
                    }
                    Color32 c = bricks[i];
                    if (Count(gone, x, z, w, h) > 0)
                    {
                        c = Mul(c, .72f);                                                      // 断口阴影
                        image.Sparkle[i] = 0;
                    }
                    else if (p[i] >= Chip && Rand(x, z, seed + 26) < .2f)
                    {
                        c = Ramp(Dirt, 1, 3, Rand(x, z, seed + 27));                           // 快碎的砖：泥点
                        image.Sparkle[i] = 0;
                    }
                    if (grout[i] && p[i] >= Crack && grassy[i] && Rand(x, z, seed + 28) < .6f)
                        c = Ramp(Grass, 1, 3, Rand(x, z, seed + 29));                          // 灰缝长草
                    output[i] = c;
                }
                return acc;
            }, acc =>
            {
                lock (sync)
                {
                    lost += acc.Item1;
                    roadPixels += acc.Item2;
                }
            });
            image.Albedo = output;
            image.RoadLoss = roadPixels > 0 ? (float)lost / roadPixels : 0;
            return image;
        }

        // 房屋地基：两档暗色按 2 米噪声与逐像素随机细碎混合，距地块边缘 6 像素内为接地阴影
        private static Color32 Foundation(RectInt rect, int x, int z, int seed)
        {
            int edge = Mathf.Min(Mathf.Min(x - rect.xMin * Px, rect.xMax * Px - 1 - x), Mathf.Min(z - rect.yMin * Px, rect.yMax * Px - 1 - z));
            if (edge < 6) return HouseBase[2];
            return Ramp(HouseBase, 0, 2, Fbm(x, z, 2 * Px, 3, seed + 71) * .6f + Rand(x, z, seed + 72) * .4f);
        }

        // 错缝砌法：每层砖错开半块；层号、块号决定每块砖 ±4% 的明暗
        private static Color32 FloorBrick(Color32[] brick, int bw, int bh, RectInt rect, int x, int z, int seed)
        {
            int lx = x - rect.xMin * Px, lz = z - rect.yMin * Px;
            int course = lz / bh, shifted = lx + (course % 2) * (bw / 2);
            var c = brick[lz % bh * bw + shifted % bw];
            return Mul(c, 1 + (Rand(course, shifted / bw, seed + 70) - .5f) * .08f);
        }

        // ---------- 像素阴影：固定太阳方向，逐像素判断是否落在房子的投影里 ----------
        // 方块房子在地面上的影子 = 占地矩形沿「背离太阳」方向扫过的区域（矩形 ⊕ 线段 [0, s]），
        // s = −(L.x, L.z) / L.y × 房高。像素中心落在该区域内即为阴影，边缘按美术像素整格。
        private static byte[] BakeShadow(TownLayout town, float[] heights, Vector3 toSun, int w, int h)
        {
            var shadow = new byte[w * h];
            for (int i = 0; i < shadow.Length; i++) shadow[i] = 255;
            if (toSun.y <= .01f) return shadow;
            Parallel.For(0, town.Houses.Count, k =>
            {
                var rect = town.Houses[k].Rect;
                float height = heights != null && k < heights.Length ? heights[k] : 3;
                float sx = -toSun.x / toSun.y * height * Px, sz = -toSun.z / toSun.y * height * Px;
                float x0 = rect.xMin * Px, x1 = rect.xMax * Px, z0 = rect.yMin * Px, z1 = rect.yMax * Px;
                int px0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(x0, x0 + sx))), px1 = Mathf.Min(w, Mathf.CeilToInt(Mathf.Max(x1, x1 + sx)));
                int pz0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(z0, z0 + sz))), pz1 = Mathf.Min(h, Mathf.CeilToInt(Mathf.Max(z1, z1 + sz)));
                for (int z = pz0; z < pz1; z++)
                for (int x = px0; x < px1; x++)
                {
                    float qx = x + .5f, qz = z + .5f;
                    // 求 t ∈ [0, 1]，使 q − t·s 落在矩形内
                    if (!Span(qx, x0, x1, sx, out float a0, out float a1) || !Span(qz, z0, z1, sz, out float b0, out float b1)) continue;
                    float lo = Mathf.Max(0, Mathf.Max(a0, b0)), hi = Mathf.Min(1, Mathf.Min(a1, b1));
                    if (lo <= hi) shadow[z * w + x] = 0;   // 不同房子写同一像素也只写 0，无需加锁
                }
            });
            return shadow;
        }

        private static bool Span(float q, float min, float max, float s, out float t0, out float t1)
        {
            if (Mathf.Abs(s) < 1e-5f)
            {
                t0 = 0;
                t1 = 1;
                return q >= min && q <= max;
            }
            float a = (q - max) / s, b = (q - min) / s;
            t0 = Mathf.Min(a, b);
            t1 = Mathf.Max(a, b);
            return true;
        }

        private static Color32 Tint(Color32 c, Vector3 k) =>
            new((byte)Mathf.Min(255, c.r * k.x), (byte)Mathf.Min(255, c.g * k.y), (byte)Mathf.Min(255, c.b * k.z), 255);

        // ---------- 距离场：两遍倒角距离，结果为米 ----------
        private static float[] Distance(TownLayout town, int bw, int bh, int s, Func<int, int, bool> source)
        {
            var d = new float[bw * bh];
            for (int z = 0; z < bh; z++)
            for (int x = 0; x < bw; x++)
                d[z * bw + x] = source(x * s / Px, z * s / Px) ? 0 : 1e9f;
            for (int z = 0; z < bh; z++)
            for (int x = 0; x < bw; x++)
            {
                int i = z * bw + x;
                if (z > 0) d[i] = Mathf.Min(d[i], d[i - bw] + 1);
                if (x > 0) d[i] = Mathf.Min(d[i], d[i - 1] + 1);
            }
            for (int z = bh - 1; z >= 0; z--)
            for (int x = bw - 1; x >= 0; x--)
            {
                int i = z * bw + x;
                if (z < bh - 1) d[i] = Mathf.Min(d[i], d[i + bw] + 1);
                if (x < bw - 1) d[i] = Mathf.Min(d[i], d[i + 1] + 1);
            }
            float scale = (float)s / Px;
            for (int i = 0; i < d.Length; i++) d[i] *= scale;
            return d;
        }

        private static int Count(bool[] mask, int x, int z, int w, int h)
        {
            int c = 0;
            if (x > 0 && mask[z * w + x - 1]) c++;
            if (x < w - 1 && mask[z * w + x + 1]) c++;
            if (z > 0 && mask[(z - 1) * w + x]) c++;
            if (z < h - 1 && mask[(z + 1) * w + x]) c++;
            return c;
        }

        // ---------- 噪声 ----------
        private static float Rand(int x, int z, int seed)
        {
            unchecked
            {
                uint hsh = (uint)x * 374761393u + (uint)z * 668265263u + (uint)seed * 2246822519u;
                hsh = (hsh ^ (hsh >> 13)) * 1274126177u;
                hsh ^= hsh >> 16;
                return (hsh & 0xFFFFFF) / 16777216f;
            }
        }

        private static float Value(int x, int z, int cell, int seed)
        {
            int x0 = FloorDiv(x, cell), z0 = FloorDiv(z, cell);
            float fx = (x - x0 * cell) / (float)cell, fz = (z - z0 * cell) / (float)cell;
            fx = fx * fx * (3 - 2 * fx);
            fz = fz * fz * (3 - 2 * fz);
            float a = Rand(x0, z0, seed), b = Rand(x0 + 1, z0, seed);
            float c = Rand(x0, z0 + 1, seed), d = Rand(x0 + 1, z0 + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
        }

        /// <summary>多层值噪声，cell 为最粗一层的格距（像素），每层减半。</summary>
        private static float Fbm(int x, int z, int cell, int octaves, int seed)
        {
            float total = 0, amp = 1, norm = 0;
            for (int o = 0; o < octaves; o++)
            {
                total += Value(x, z, Mathf.Max(1, cell >> o), seed + o * 101) * amp;
                norm += amp;
                amp *= .5f;
            }
            return total / norm;
        }

        private static int FloorDiv(int a, int b) => a >= 0 ? a / b : (a - b + 1) / b;

        private static Color32 Ramp(Color32[] palette, int start, int count, float t) =>
            palette[start + Mathf.Clamp((int)(t * count), 0, count - 1)];

        private static Color32 Mul(Color32 c, float k) =>
            new((byte)Mathf.Min(255, c.r * k), (byte)Mathf.Min(255, c.g * k), (byte)Mathf.Min(255, c.b * k), 255);

        private static Color32 C(byte r, byte g, byte b) => new(r, g, b, 255);
    }
}
