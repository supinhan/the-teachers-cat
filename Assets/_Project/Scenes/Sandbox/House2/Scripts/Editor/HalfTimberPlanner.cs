using System.Collections.Generic;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 半木构（德瑞式 Fachwerk，参考蒙德城）房屋的程序化规划（纯 C#，不访问场景），输出与 FacadePlanner 相同的部件列表：
    /// 本地坐标 x 居中、y 自地面、z 居中，朝镜头的正面在 -z。
    /// 体量：2–4 层，楼上逐层向前挑出 Jetty；屋顶为朝街山墙（45°，宽为偶数米，正面铺封檐板切片）或顺街坡顶（端头三角山墙，
    /// 坡上开老虎窗或朝街加一座小山墙），屋脊加脊瓦。
    /// 立面：正面与两侧按同一套规则贴木构——每层地梁、顶梁，约 1 米（侧面约 1.2 米）一根立柱、上下对齐，开间填窗、木构图案
    /// （单斜撑、交叉撑、人字撑）、门或凸窗；体面的房子左右对称，其余随机；窗下矮墙可加小交叉撑，窗下可挂花箱。
    /// 细部：悬挑处檐板与每根柱下的托架，中间跨 1–2 层的凸窗（Erker），底层毛石墙配拱门、门阶、百叶窗与隅石，或木构底层配矮石基。
    /// 防重叠：木构件按层次错开凸出墙面的厚度（地梁顶梁 Plate &gt; 立柱 Stud &gt; 斜撑 Brace &gt; 第二根交叉撑 &gt; 横档 Rail），
    /// 前后交叠的构件正面不共面；同一位置只放一根构件（山墙底梁与顶层顶梁不重复、中柱从系梁上沿起）。
    /// HT 开头的键用半木构贴图（House2Builder 负责材质、染色与 UV），其余键（Rubble、Trim、DoorArch、Door、SpriteShutter、Pot）沿用第 1 章石屋材质。
    /// </summary>
    public static class HalfTimberPlanner
    {
        public enum RoofType { FrontGable, SideGable }
        public enum Figure { Brace, Cross, Chevron }

        public struct Spec
        {
            public int Width;          // 米；朝街山墙取偶数（山墙 45°，封檐板贴图按整米铺）
            public float Depth;
            public int Floors;         // 含底层；随机为 2–4，第 2 章沿街房屋按高度给到 8
            public RoofType Roof;
            public bool CrossGable;    // 顺街坡顶：朝街加一座小山墙（否则开老虎窗）
            public int Dormers;
            public bool Oriel;         // 凸窗
            public bool StoneGround;   // 底层为毛石墙；否则底层也为木构
            public bool Arcade;        // 骑楼：底层墙退进 ArcadeDepth，楼上正面之下是一排石砌拱廊（维多利亚式：墩柱、拱、拱心石、檐口），廊下有吊灯
            public bool Symmetric;
            public Figure Pattern;
            public bool ParapetCross, FlowerBoxes;
            public int Seed;
            public int PlasterTint, RoofTint;   // 由 House2Builder 映射为材质颜色
            public List<Rect> Reserved;   // 立面前方构件（带托架的平台、伸出墙）占的墙面（本地 x、y）：这里的开间只留抹灰，不贴木构、不开窗
            public float[] Levels;     // 各层地面高度（含 0）与顶层墙顶，共 Floors + 1 项；null 为常规层高（底层 3、楼上 2.7），见 AlignLevels
        }

        public const float GroundHeight = 3f, UpperHeight = 2.7f, Jetty = .35f;
        public const float ArcadeDepth = 1.8f;
        public const int MaxGableWidth = 10;   // 朝街山墙最宽 10 米（再宽山墙太高），更宽的用顺街坡顶

        /// <summary>挑出的楼层：第 1 层，6 层以上的房子再在第 4 层挑一次。两次挑出之间的几层正面同一墙面，木构跨层贯通（见 BandFrame）。</summary>
        public static bool IsJetty(Spec spec, int floor) => floor == 1 || floor == 4 && spec.Floors >= 6;

        private static int Jetties(Spec spec, int floor)
        {
            int n = 0;
            for (int f = 1; f <= floor; f++) if (IsJetty(spec, f)) n++;
            return n;
        }

        /// <summary>高度 y 处正面墙（抹灰面）的 z，房屋中心为原点。</summary>
        public static float FrontAt(Spec spec, float y) => -spec.Depth / 2 - Jetty * Jetties(spec, FloorAt(spec, y));

        /// <summary>高度 y 所在的楼层（0 为底层）。</summary>
        public static int FloorAt(Spec spec, float y)
        {
            var lv = Levels(spec);
            int f = 0;
            while (f < spec.Floors - 1 && y >= lv[f + 1]) f++;
            return f;
        }

        public static float[] Levels(Spec spec)
        {
            if (spec.Levels != null) return spec.Levels;
            var lv = new float[spec.Floors + 1];
            for (int f = 1; f <= spec.Floors; f++) lv[f] = GroundHeight + UpperHeight * (f - 1);
            return lv;
        }

        /// <summary>
        /// 层高对齐立面前方的平台（动态规划，0.05 米一格）：底层 3–4 米、楼上 2.5–3.2 米，顶层墙顶落在 eave ± 0.3 米内；
        /// 楼层地面离平台顶面 0.35 米内得分最高（按平台宽加权），其次是窗台（楼层地面 + 1 米），偏离常规层高略扣分。
        /// </summary>
        public static float[] AlignLevels(int floors, float eave, List<Vector2> targets)
        {
            const float step = .05f;
            int Q(float v) => Mathf.RoundToInt(v / step);
            float LineScore(float y)
            {
                float score = 0;
                foreach (var t in targets)
                {
                    float floor = Mathf.Abs(t.x - y), sill = Mathf.Abs(t.x - (y + 1f));
                    if (floor <= LevelReach) score += (1 - floor / LevelReach) * t.y;
                    else if (sill <= LevelReach) score += .4f * (1 - sill / LevelReach) * t.y;
                }
                return score;
            }
            int max = Q(eave + .3f);
            var best = new float[floors + 1, max + 1];
            var from = new int[floors + 1, max + 1];
            for (int f = 0; f <= floors; f++) for (int h = 0; h <= max; h++) best[f, h] = float.MinValue;
            best[0, 0] = 0;
            for (int f = 0; f < floors; f++)
            {
                int lo = Q(f == 0 ? 3f : 2.5f), hi = Q(f == 0 ? 4f : 3.2f), nominal = Q(f == 0 ? GroundHeight : UpperHeight);
                for (int h = 0; h <= max; h++)
                {
                    if (best[f, h] == float.MinValue) continue;
                    for (int dh = lo; dh <= hi && h + dh <= max; dh++)
                    {
                        int top = h + dh;
                        float score = best[f, h] - .02f * Mathf.Abs(dh - nominal) + (f + 1 < floors ? LineScore(top * step) : 0);
                        if (score > best[f + 1, top]) { best[f + 1, top] = score; from[f + 1, top] = h; }
                    }
                }
            }
            int end = -1;
            for (int h = Q(eave - .3f); h <= max; h++)
                if (best[floors, h] != float.MinValue && (end < 0 || best[floors, h] > best[floors, end])) end = h;
            if (end < 0) return null;
            var levels = new float[floors + 1];
            for (int f = floors, h = end; f > 0; h = from[f, h], f--) levels[f] = h * step;
            return levels;
        }

        private const float LevelReach = .35f;
        public const float Beam = .25f, Post = .1875f, Fascia = .375f, FloorRail = .4375f;   // 木构件截面：与贴图中木头的像素宽度一致（8、6、12 像素）
        // 木构件凸出墙面的厚度（层次）：越靠前的构件越厚，交叠处正面相差至少 5 毫米
        private const float Plate = .085f, Stud = .08f, BraceD = .075f, Brace2D = .07f, Rail = .065f;   // 楼层横梁与窗台梁在斜撑之后，跨层长斜撑不被横梁截断
        private const float RoofThick = .15f;

        /// <summary>按种子与宽度随机一套规格；朝街山墙只给偶数宽。</summary>
        public static Spec RandomSpec(int seed, int width, float depth)
        {
            var r = new System.Random(seed * 92821 + width);
            var spec = new Spec { Width = width, Depth = depth, Seed = seed };
            spec.Floors = width <= 5 ? r.Next(2, 4) : r.Next(2, 5);
            spec.Roof = width % 2 == 0 && width <= MaxGableWidth && r.NextDouble() < .55 ? RoofType.FrontGable : RoofType.SideGable;
            spec.CrossGable = spec.Roof == RoofType.SideGable && width >= 7 && r.NextDouble() < .6;
            spec.Dormers = spec.Roof == RoofType.SideGable && !spec.CrossGable ? r.Next(1, width >= 7 ? 3 : 2) : 0;
            spec.Oriel = spec.Floors >= 3 && width >= 6 && r.NextDouble() < .5;
            spec.StoneGround = r.NextDouble() < .6;
            r.NextDouble();   // 原随机是否对称：保留这次取数，其余规格不变
            spec.Symmetric = true;   // 参考图：半木构立面一律左右对称
            spec.Pattern = (Figure)r.Next(3);
            spec.ParapetCross = r.NextDouble() < .5;
            spec.FlowerBoxes = r.NextDouble() < .55;
            spec.PlasterTint = r.Next(4);
            spec.RoofTint = r.Next(3);
            return spec;
        }

        private enum Bay { Window, Figure, Solid, Door, Oriel }

        // 一面墙：正面（朝 -z，沿 x 展开）或侧面（朝 ±x，沿 z 展开）。u 为墙面横向坐标，构件按凸出厚度 depth 放在墙面外侧
        private readonly struct Wall
        {
            public readonly int Side;      // 0 正面，-1 / +1 左右侧面
            public readonly float Plane;   // 正面为墙面 z，侧面为墙面 x 的绝对值
            public Wall(int side, float plane) { Side = side; Plane = plane; }

            public Vector3 At(float u, float y, float depth) =>
                Side == 0 ? new Vector3(u, y, Plane - depth / 2) : new Vector3(Side * (Plane + depth / 2), y, u);

            public Vector3 Size(float along, float height, float depth) =>
                Side == 0 ? new Vector3(along, height, depth) : new Vector3(depth, height, along);
        }

        public static List<FacadePlanner.Part> Plan(Spec spec)
        {
            var parts = new List<FacadePlanner.Part>();
            var random = new System.Random(spec.Seed);
            float w = spec.Width, d = spec.Depth, back = d / 2;
            int bays = Mathf.Max(3, Mathf.RoundToInt(w));
            float bay = w / bays;
            float Face(int floor) => -d / 2 - Jetty * Jetties(spec, floor);
            var lv = Levels(spec);
            float Y0(int floor) => lv[floor];
            float Y1(int floor) => lv[floor + 1];

            int orielBays = bays % 2 == 0 ? 2 : bays >= 7 ? 3 : 1, orielStart = (bays - orielBays) / 2;   // 凸窗居中
            int orielTop = Mathf.Min(2, spec.Floors - 1);
            bool InOriel(int b) => spec.Oriel && b >= orielStart && b < orielStart + orielBays;

            // ---------- 底层 ----------
            float g0 = Face(0);
            if (spec.Arcade)
            {
                g0 += ArcadeDepth;
                ArcadeFront(parts, w, Face(1) + .02f, g0, Y1(0));
            }
            if (spec.StoneGround) StoneGround(parts, spec, bays, bay, g0, Y1(0));
            else
            {
                float gd = back - g0, gz = (g0 + back) / 2;
                Box(parts, "Rubble", new Vector3(w + .1f, .45f, gd + .1f), new Vector3(0, .225f, gz));
                float g1 = Y1(0);
                Box(parts, "HTPlaster", new Vector3(w, g1 - .45f, gd), new Vector3(0, .45f + (g1 - .45f) / 2, gz));
                BandFrame(parts, spec, Pattern(spec, bays, 0, InOriel, orielTop), bay, new[] { .45f, g1 }, g0, 0);
                foreach (int s in new[] { -1, 1 }) SideFrame(parts, s, w, g0, back, .45f, g1, windows: false);
            }

            // ---------- 楼上：逐层挑出 ----------
            for (int f = 1; f < spec.Floors; f++)
            {
                float face = Face(f), y0 = Y0(f), y1 = Y1(f);
                Box(parts, "HTPlaster", new Vector3(w, y1 - y0, back - face), new Vector3(0, (y0 + y1) / 2, (face + back) / 2));
                // 悬挑：檐板挂在楼板前沿；托架从下层木构（或石墙）前面伸到檐板背面，不插进下层的顶梁
                // 悬挑：檐板挂在楼板前沿，不加托架（参考图）
                if (IsJetty(spec, f))
                    Box(parts, "HTFascia", new Vector3(w + .1f, Fascia, Plate + .04f), new Vector3(0, y0 + Fascia / 2 - .1f, face - Plate / 2 - .02f));
                foreach (int s in new[] { -1, 1 }) SideFrame(parts, s, w, face, back, y0, y1, windows: true);
                if (spec.Oriel && f <= orielTop) Oriel(parts, orielStart, orielBays, bay, w, y0, y1, face, f == orielTop, spec.FlowerBoxes);
            }

            // 正面木构按段贴：每段从一次挑出到下一次挑出（或墙顶）
            for (int f = 1; f < spec.Floors;)
            {
                int end = f + 1;
                while (end < spec.Floors && !IsJetty(spec, end)) end++;
                var ys = new float[end - f + 1];
                for (int k = 0; k <= end - f; k++) ys[k] = Y0(f + k);
                ys[0] += Fascia - .1f;
                BandFrame(parts, spec, Pattern(spec, bays, f, InOriel, orielTop), bay, ys, Face(f), f);
                f = end;
            }

            // ---------- 屋顶 ----------
            int top = spec.Floors - 1;
            float topFace = Face(top), topY = Y1(top), topDepth = back - topFace, topZ = (topFace + back) / 2;
            if (spec.Roof == RoofType.FrontGable)
            {
                // 山墙底梁压在顶层顶梁之上，宽到侧墙木构外沿
                Box(parts, "HTBeam", new Vector3(w + Plate * 2, Beam, Plate), new Vector3(0, topY + Beam / 2, topFace - Plate / 2));
                Box(parts, "HTPlaster", new Vector3(w, Beam, topDepth), new Vector3(0, topY + Beam / 2, topZ));   // 底梁那一段的墙体，山墙三棱柱坐在它上面
                FrontGable(parts, 0, w, topY + Beam, topFace, back + .3f, topZ, topDepth, chimney: true, random);
            }
            else
            {
                float h = topDepth / 2;
                parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Prism, Size = new Vector3(w, h, topDepth), Center = new Vector3(0, topY + h / 2, topZ), Key = "HTPlaster" });
                Box(parts, "HTFascia", new Vector3(w + .3f, Fascia, Plate + .04f), new Vector3(0, topY - .05f, topFace - Plate / 2 - .04f));
                SideSlopes(parts, w + .5f, topY, topFace, back, h);
                foreach (int s in new[] { -1, 1 }) SideGableEnd(parts, s, w, topY, topFace, back, h);
                if (spec.CrossGable)
                {
                    // 小山墙正面前移到主屋檐之前，主坡面从它后面穿过
                    int g = Mathf.Max(2, Mathf.Min(spec.Width - 2 - spec.Width % 2, Mathf.FloorToInt(h) * 2));
                    float gFace = topFace - .18f, ridgeZ = topZ;
                    Box(parts, "HTBeam", new Vector3(g, Beam, Plate), new Vector3(0, topY + Beam / 2, gFace - Plate / 2));
                    Box(parts, "HTPlaster", new Vector3(g, Beam, ridgeZ - gFace), new Vector3(0, topY + Beam / 2, (gFace + ridgeZ) / 2));
                    FrontGable(parts, 0, g, topY + Beam, gFace, ridgeZ + .2f, (gFace + ridgeZ) / 2, ridgeZ - gFace, chimney: false, random);
                }
                else
                {
                    for (int i = 0; i < spec.Dormers; i++)
                        Dormer(parts, spec.Dormers == 1 ? 0 : (i == 0 ? -1 : 1) * w / 4, topY, topFace);
                }
                float cx = (random.NextDouble() < .5 ? -1 : 1) * (w / 2 - 1f);
                Chimney(parts, new Vector3(cx, topY + h, topZ + .4f), topY + h - .6f);
            }
            return parts;
        }

        private static float PostX(int i, int bays, float bay, float w)
        {
            float x = -w / 2 + i * bay;
            return i == 0 ? x + Post : i == bays ? x - Post : x;
        }

        // ---------- 开间分配 ----------
        // 窗户成组（2–3 扇），组与组之间隔 1–2 个木构开间，转角开间一律木构；对称时中间一格为木构。窗组位置每层相同（只由种子与开间数决定），
        // 第 5 层起每隔一组窗改成木构（越高窗越少）；木构组按组轮换三种图案，组内左右两半互为镜像，拼成人字或八字
        private struct Layout
        {
            public Bay[] Types;
            public Figure[] Figures;
            public bool[] Mirror;
            public int OrielTop;   // 凸窗开间只到这一层，更高的楼层改为窗
        }

        private static Layout Pattern(Spec spec, int bays, int floor, System.Func<int, bool> inOriel, int orielTop)
        {
            // 楼上各段的窗组位置相同（窗列上下对齐，立面不乱），底层另排；木构组的图案逐组随机，多数用这栋的主图案
            int key = floor == 0 ? 0 : 1;
            var r = new System.Random(spec.Seed * 7919 + bays + key * 104729);
            var rf = new System.Random(spec.Seed * 131 + key * 17 + bays + floor * 3);
            var types = new Bay[bays];
            var figures = new Figure[bays];
            var mirror = new bool[bays];
            int span = spec.Symmetric ? (bays + 1) / 2 : bays;
            var groups = new List<(int Start, int Count, bool Window)> { (0, 1, false) };
            bool window = true;
            for (int b = 1; b < span;)
            {
                int n = window ? (r.NextDouble() < .4 ? 1 : 2) : (r.NextDouble() < .6 ? 2 : 3);   // 窗组 1–2 扇、木构 2–3 开间：窗约占三分之一
                n = Mathf.Min(n, span - b);
                groups.Add((b, n, window));
                b += n;
                window = !window;
            }
            foreach (var (start, count, isWindow) in groups)
            {
                bool open = isWindow;
                var figure = rf.NextDouble() < .7 ? spec.Pattern : (Figure)rf.Next(3);
                for (int b = start; b < start + count; b++)
                {
                    types[b] = open ? Bay.Window : Bay.Figure;
                    figures[b] = figure;
                    mirror[b] = count == 1 ? b >= bays / 2 : b - start >= count / 2f;
                }
            }
            if (spec.Symmetric)
            {
                if (bays >= 3) { types[span - 1] = Bay.Figure; figures[span - 1] = spec.Pattern; mirror[span - 1] = bays % 2 == 0; }
                for (int b = span; b < bays; b++)
                {
                    types[b] = types[bays - 1 - b];
                    figures[b] = figures[bays - 1 - b];
                    mirror[b] = !mirror[bays - 1 - b];
                }
            }
            types[bays - 1] = Bay.Figure;
            mirror[bays - 1] = true;
            // 门居中：单数开间放正中一格，双数开间正中两格为双扇门
            if (floor == 0) { types[bays / 2] = Bay.Door; if (bays % 2 == 0) types[bays / 2 - 1] = Bay.Door; }
            if (floor >= 1 && spec.Oriel && floor <= orielTop)
                for (int b = 0; b < bays; b++) if (inOriel(b)) types[b] = Bay.Oriel;
            return new Layout { Types = types, Figures = figures, Mirror = mirror, OrielTop = orielTop };
        }

        // ---------- 正面一段木构 ----------
        // 一段（两次挑出之间、正面同一墙面的几层）一起贴：上下梁与转角柱贯通整段，层间一道楼层横梁（在立柱与斜撑之后）；
        // 立柱跨层贯通，窗列各层对齐；相邻的木构开间连成一组，每两层画一个跨层的大图案（长斜撑、大交叉或人字），
        // 太窄（宽不到段高的 0.35）或只有一层可用时逐层画。ys 为段底（梁下沿）、各层楼面与段顶
        private static void BandFrame(List<FacadePlanner.Part> parts, Spec spec, Layout layout, float bay, float[] ys, float face, int firstFloor)
        {
            var types = layout.Types;
            int bays = types.Length, n = ys.Length - 1;
            float w = bay * bays;
            var wall = new Wall(0, face);
            // 地梁、顶梁两端各伸出侧墙木构的厚度，盖住转角
            Member(parts, wall, "HTBeam", 0, ys[0] + Beam / 2, w + Plate * 2, Beam, Plate);
            Member(parts, wall, "HTBeam", 0, ys[n] - Beam / 2, w + Plate * 2, Beam, Plate);
            // 层间楼层横梁加粗（FloorRail），把楼层分清楚
            for (int k = 1; k < n; k++) Member(parts, wall, "HTBeam", 0, ys[k], w, FloorRail, Rail);
            float Lo(int k) => ys[k] + (k == 0 ? Beam : FloorRail / 2);
            float Hi(int k) => ys[k + 1] - (k == n - 1 ? Beam : FloorRail / 2);
            float X0(int b) => -w / 2 + b * bay;
            bool Reserved(float a, float b, float lo, float hi) => spec.Reserved != null && spec.Reserved.Exists(r =>
                Mathf.Min(b, r.xMax) - Mathf.Max(a, r.xMin) > .05f && Mathf.Min(hi, r.yMax) - Mathf.Max(lo, r.yMin) > .02f);
            Bay Base(int b, int k) => types[b] == Bay.Oriel && firstFloor + k > layout.OrielTop ? Bay.Window : types[b];
            // 构件后面的开间不开窗，照常贴木构（窗改为木构开间）
            var plain = new bool[bays, n];
            var run = new int[bays, n];
            for (int b = 0; b < bays; b++)
                for (int k = 0; k < n; k++)
                {
                    plain[b, k] = Base(b, k) == Bay.Window && Reserved(X0(b), X0(b) + bay, Lo(k), Hi(k));
                    run[b, k] = -1;
                }
            Bay TypeAt(int b, int k) => plain[b, k] ? Bay.Figure : Base(b, k);
            bool Free(int b, int k) => TypeAt(b, k) == Bay.Figure && run[b, k] < 0;
            // R0、R1 为切分前整组的开间范围：同一组切出的几段用同一种图案、以整组中线左右镜像
            var figures = new List<(int B0, int B1, int K0, int K1, int R0, int R1)>();
            void Add(int b0, int b1, int k0, int k1, int r0, int r1)
            {
                for (int b = b0; b <= b1; b++) for (int k = k0; k <= k1; k++) run[b, k] = figures.Count;
                figures.Add((b0, b1, k0, k1, r0, r1));
            }
            // 一组太宽时按开间均分成几段（左右对称地分）：斜撑长不超过层高的 3 倍，宽也不超过图案高的 0.8 倍，不画扁平的长斜撑
            void AddSplit(int b0, int b1, int k0, int k1)
            {
                float h = Hi(k1) - Lo(k0), storey = (ys[k1 + 1] - ys[k0]) / (k1 - k0 + 1), maxLen = storey * 3;
                float maxW = Mathf.Min(Mathf.Sqrt(Mathf.Max(0, maxLen * maxLen - h * h)), h * .8f);
                int nb = b1 - b0 + 1, m = Mathf.Max(1, Mathf.CeilToInt(nb * bay / Mathf.Max(bay, maxW) - .01f));
                m = Mathf.Min(m, nb);
                var sizes = new int[m];
                for (int i = 0; i < m; i++) sizes[i] = nb / m;
                int rem = nb % m;
                if (rem % 2 == 1 && m % 2 == 1) { sizes[m / 2]++; rem--; }
                for (int i = 0; rem > 0; i++)
                {
                    sizes[i]++; rem--;
                    if (rem > 0 && m - 1 - i != i) { sizes[m - 1 - i]++; rem--; }
                }
                for (int i = 0, b = b0; i < m; b += sizes[i], i++) Add(b, b + sizes[i] - 1, k0, k1, b0, b1);
            }
            for (int k0 = 0; k0 + 1 < n; k0 += 2)
                for (int b = 0; b < bays;)
                {
                    if (!(Free(b, k0) && Free(b, k0 + 1))) { b++; continue; }
                    int b1 = b;
                    while (b1 + 1 < bays && Free(b1 + 1, k0) && Free(b1 + 1, k0 + 1)) b1++;
                    if ((b1 - b + 1) * bay >= (Hi(k0 + 1) - Lo(k0)) * .35f) AddSplit(b, b1, k0, k0 + 1);
                    b = b1 + 1;
                }
            for (int k = 0; k < n; k++)
                for (int b = 0; b < bays;)
                {
                    if (!Free(b, k)) { b++; continue; }
                    int b1 = b;
                    while (b1 + 1 < bays && Free(b1 + 1, k)) b1++;
                    AddSplit(b, b1, k, k);
                    b = b1 + 1;
                }
            // 立柱：转角柱贯通整段；中间立柱逐层判断，连续的几层合成一根（在大图案里、两侧都留抹灰或正对构件的那层不放）
            for (int i = 0; i <= bays; i++)
            {
                float px = PostX(i, bays, bay, w);
                if (i == 0 || i == bays)
                {
                    Member(parts, wall, "HTPost", px, (Lo(0) + Hi(n - 1)) / 2, Post * 2, Hi(n - 1) - Lo(0), Stud);
                    continue;
                }
                bool Keep(int k) => !(run[i - 1, k] >= 0 && run[i - 1, k] == run[i, k]);
                for (int k = 0; k < n;)
                {
                    if (!Keep(k)) { k++; continue; }
                    int k1 = k;
                    while (k1 + 1 < n && Keep(k1 + 1)) k1++;
                    float lo = k == 0 ? Lo(0) : ys[k] + FloorRail / 2, hi = k1 == n - 1 ? Hi(n - 1) : ys[k1 + 1] - FloorRail / 2;
                    Member(parts, wall, "HTPost", px, (lo + hi) / 2, Post, hi - lo, Stud);
                    k = k1 + 1;
                }
            }
            foreach (var (b0, b1, k0, k1, r0, r1) in figures)
            {
                // 图案按整组定、与位置左右对称：靠转角的组为长斜撑（八字），其余取组里最靠立面中线那一开间的图案（左右镜像的两组取到同一种）；
                // 斜撑朝外：组只有一段时外侧为离立面中线远的一边（靠转角的为转角一侧），切成几段时以整组中线镜像；正好在中线上的斜撑改为交叉
                float x0 = X0(b0), x1 = X0(b1 + 1), lo = Lo(k0), hi = Hi(k1), cx = (x0 + x1) / 2;
                float rx0 = X0(r0), rx1 = X0(r1 + 1), rc = (rx0 + rx1) / 2;
                bool left = r0 == 0, right = r1 == bays - 1, single = b0 == r0 && b1 == r1;
                int near = Mathf.Abs(rx0 + bay / 2) < Mathf.Abs(rx1 - bay / 2) ? r0 : r1;
                var figure = left != right ? Figure.Brace : layout.Figures[near];
                float pivot = single ? (left != right ? (left ? 1e3f : -1e3f) : 0) : rc;
                if (figure == Figure.Brace && Mathf.Abs(cx - pivot) < .01f) figure = Figure.Cross;
                float outer = cx < pivot ? x0 : x1, inner = outer == x0 ? x1 : x0;
                if (b0 == b1 && k0 == k1) { FigureIn(parts, wall, figure, outer, inner, lo, hi, x0, x1); continue; }
                switch (figure)
                {
                    case Figure.Brace: Brace(parts, wall, outer, lo, inner, hi, BraceD); break;
                    case Figure.Cross: Cross(parts, wall, x0, x1, lo, hi); break;
                    default:   // 人字：两根长斜撑从下面两角斜到顶边中点
                        Brace(parts, wall, x0, lo, cx, hi, BraceD);
                        Brace(parts, wall, x1, lo, cx, hi, Brace2D);
                        break;
                }
            }
            for (int k = 0; k < n; k++)
            {
                int floor = firstFloor + k;
                bool small = floor >= 5 || floor >= 2 && floor == spec.Floors - 1;
                float lo = Lo(k), hi = Hi(k), sill = lo + (small ? 1f : .75f), head = hi - (small ? .45f : .3f);
                for (int b = 0; b < bays; b++)
                {
                    float x0 = X0(b), x1 = x0 + bay, cx = (x0 + x1) / 2;
                    switch (TypeAt(b, k))
                    {
                        case Bay.Door:
                            Box(parts, "Door", new Vector3(bay - Post, hi - lo - .1f - Beam, .04f), new Vector3(cx, lo + (hi - lo - .1f - Beam) / 2, face - .02f));
                            Member(parts, wall, "HTBeam", cx, hi - .1f - Beam / 2, bay - Post, Beam, Rail);
                            break;
                        case Bay.Window:
                            Box(parts, "HTWindow", new Vector3(bay - Post, head - sill, .04f), new Vector3(cx, (sill + head) / 2, face - .02f));
                            Member(parts, wall, "HTBeam", cx, sill - Beam / 2, bay - Post, Beam, Rail);
                            Member(parts, wall, "HTBeam", cx, head + Beam / 2, bay - Post, Beam, Rail);
                            if (spec.ParapetCross) Cross(parts, wall, x0, x1, lo, sill - Beam);
                            if (spec.FlowerBoxes && ys[k] > 1) FlowerBox(parts, cx, bay - .1f, sill - Beam, face - Plate);
                            break;
                    }
                }
            }
        }

        // 木构图案：outer 为开间靠外的一侧（斜撑从外下角斜向内上角，构成两端的八字）
        private static void FigureIn(List<FacadePlanner.Part> parts, Wall wall, Figure figure, float outer, float inner, float lo, float hi, float u0, float u1)
        {
            switch (figure)
            {
                case Figure.Brace:
                    Brace(parts, wall, outer, lo, inner, hi, BraceD);
                    break;
                case Figure.Cross:
                    Cross(parts, wall, u0, u1, lo, hi);
                    break;
                default:   // 人字：从开间外侧上下两角斜向内侧中部，中间一道横档
                    float mid = (lo + hi) / 2;
                    Brace(parts, wall, outer, lo, inner, mid, BraceD);
                    Brace(parts, wall, inner, mid, outer, hi, BraceD);
                    Member(parts, wall, "HTBeam", (u0 + u1) / 2, mid, Mathf.Abs(u1 - u0) - Post, Beam * .8f, Rail);
                    break;
            }
        }

        // ---------- 侧墙木构 ----------
        // 侧墙（朝 ±x）按约 1.2 米的开间贴地梁、顶梁、立柱，前后两端开间斜撑（八字朝中间），楼上的正中开间开一扇窗
        private static void SideFrame(List<FacadePlanner.Part> parts, int side, float w, float face, float back, float y0, float y1, bool windows)
        {
            var wall = new Wall(side, w / 2);
            float len = back - face, zc = (face + back) / 2;
            int n = Mathf.Max(2, Mathf.RoundToInt(len / 2.4f));   // 侧墙木构少一些：约 2.4 米一根立柱，不开窗，中间开间留抹灰
            float bd = len / n, lo = y0 + Beam, hi = y1 - Beam;
            Member(parts, wall, "HTBeam", zc, y0 + Beam / 2, len, Beam, Plate);
            Member(parts, wall, "HTBeam", zc, y1 - Beam / 2, len, Beam, Plate);
            for (int i = 0; i <= n; i++)
            {
                float z = face + i * bd + (i == 0 ? Post : i == n ? -Post : 0);
                Member(parts, wall, "HTPost", z, (lo + hi) / 2, i == 0 || i == n ? Post * 2 : Post, hi - lo, Stud);
            }
            for (int i = 0; i < n; i++)
            {
                float z0 = face + i * bd, z1 = z0 + bd;
                if (i == 0) Brace(parts, wall, z0, lo, z1, hi, BraceD);
                else if (i == n - 1) Brace(parts, wall, z1, lo, z0, hi, BraceD);
            }
        }

        // 顺街坡顶的端头三角山墙：两道沿坡的封檐梁、系梁与中柱（中柱在系梁上下分两段，不与系梁交叠）
        private static void SideGableEnd(List<FacadePlanner.Part> parts, int side, float w, float baseY, float face, float back, float h)
        {
            var wall = new Wall(side, w / 2);
            float ridgeZ = (face + back) / 2;
            Brace(parts, wall, face - .1f, baseY, ridgeZ, baseY + h + .05f, Plate, Fascia * .7f);
            Brace(parts, wall, ridgeZ, baseY + h + .05f, back + .1f, baseY, Plate, Fascia * .7f);
            float collar = baseY + h * .45f, half = h - h * .45f - .2f;
            Member(parts, wall, "HTBeam", ridgeZ, collar, half * 2, Beam, Rail);
            Member(parts, wall, "HTPost", ridgeZ, (baseY + collar - Beam / 2) / 2, Post, collar - Beam / 2 - baseY, Stud);
            float postTop = baseY + h - .45f;
            if (postTop > collar + Beam) Member(parts, wall, "HTPost", ridgeZ, (collar + Beam / 2 + postTop) / 2, Post, postTop - collar - Beam / 2, Stud);
        }

        // ---------- 构件 ----------
        private static void Member(List<FacadePlanner.Part> parts, Wall wall, string key, float u, float y, float along, float height, float depth) =>
            Box(parts, key, wall.Size(along, height, depth), wall.At(u, y, depth));

        // 斜撑：在墙面内从 (ua, ya) 到 (ub, yb)；正面绕 z 转，侧面绕 x 转
        private static void Brace(List<FacadePlanner.Part> parts, Wall wall, float ua, float ya, float ub, float yb, float depth, float thick = Beam * .7f)
        {
            float du = ub - ua, dy = yb - ya, len = Mathf.Sqrt(du * du + dy * dy);
            var center = wall.At((ua + ub) / 2, (ya + yb) / 2, depth);
            parts.Add(wall.Side == 0
                ? new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(len, thick, depth), Center = center,
                    Euler = new Vector3(0, 0, Mathf.Atan2(dy, du) * Mathf.Rad2Deg), Key = "HTBeam",
                }
                : new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(depth, thick, len), Center = center,
                    Euler = new Vector3(Mathf.Atan2(-dy, du) * Mathf.Rad2Deg, 0, 0), Key = "HTBeam",
                });
        }

        private static void Cross(List<FacadePlanner.Part> parts, Wall wall, float u0, float u1, float y0, float y1)
        {
            Brace(parts, wall, u0, y0, u1, y1, BraceD);
            Brace(parts, wall, u0, y1, u1, y0, Brace2D);
        }

        // 花箱：顶面贴在窗台梁下沿，挑在木构之前
        private static void FlowerBox(List<FacadePlanner.Part> parts, float cx, float width, float top, float front)
        {
            const float h = .25f, depth = .22f;
            Box(parts, "HTFlowerBox", new Vector3(width, h, depth), new Vector3(cx, top - h / 2 - .02f, front - depth / 2 - .01f));
        }

        // ---------- 底层毛石 ----------
        private static void StoneGround(List<FacadePlanner.Part> parts, Spec spec, int bays, float bay, float face, float height)
        {
            float w = spec.Width, d = spec.Depth;
            Box(parts, "Rubble", new Vector3(w, height, d / 2 - face), new Vector3(0, height / 2, (face + d / 2) / 2));
            // 隅石：两角上下交错的长短石，正面与侧面错开（正面长时侧面短），正面一块盖住转角
            for (int k = 0; k < 5; k++)
            {
                float len = k % 2 == 0 ? .55f : .35f, side = k % 2 == 0 ? .35f : .55f, y = .3f + k * .55f;
                foreach (int s in new[] { -1, 1 })
                {
                    Box(parts, "Trim", new Vector3(len + .06f, .45f, .06f), new Vector3(s * (w / 2 - len / 2 + .03f), y, face - .03f));
                    Box(parts, "Trim", new Vector3(.06f, .45f, side), new Vector3(s * (w / 2 + .03f), y, face + side / 2));
                }
            }
            // 拱门与门阶两级、两侧石门框
            float doorW = Mathf.Min(1.3f, bay * 1.3f), doorX = 0;   // 门居中
            Box(parts, "DoorArch", new Vector3(doorW, 2.4f, .04f), new Vector3(doorX, 1.5f, face - .02f));
            Box(parts, "Trim", new Vector3(doorW + .3f, .18f, .5f), new Vector3(doorX, .09f, face - .25f));
            Box(parts, "Trim", new Vector3(doorW + .1f, .15f, .3f), new Vector3(doorX, .255f, face - .15f));
            foreach (int s in new[] { -1, 1 })
                Box(parts, "Trim", new Vector3(.16f, 2.2f, .1f), new Vector3(doorX + s * (doorW / 2 + .08f), 1.43f, face - .05f));
            // 窗：第 1 章带百叶的开窗，石过梁与石窗台；避开门与两端的隅石
            // 左半边从门旁往外排，右半边镜像
            float lastWindow = float.MinValue;
            for (int b = 0; b < bays; b++)
            {
                float cx = -w / 2 + (b + .5f) * bay;
                if (cx > -bay * 1.4f || b == 0 && bays > 3) continue;
                if (Mathf.Abs(cx) + .7f > w / 2 - .6f || cx - lastWindow < 1.6f) continue;   // 窗 1.28 米宽、开间约 1 米：隔开放，不互相叠住
                lastWindow = cx;
                foreach (float x in new[] { cx, -cx })
                {
                    Box(parts, "SpriteShutter", new Vector3(1.28f, 1.31f, .04f), new Vector3(x, 1.6f, face - .02f));
                    Box(parts, "Trim", new Vector3(1.4f, .22f, .14f), new Vector3(x, 2.385f, face - .07f));
                    Box(parts, "Trim", new Vector3(1.1f, .12f, .18f), new Vector3(x, .885f, face - .09f));
                }
            }
        }

        // ---------- 骑楼拱廊 ----------
        // 楼上正面之下一排石拱：约 2.4 米一跨，墩柱带石基与拱墩线脚，拱为两块内凹圆角（跨高不够时压成扁拱），拱心石，
        // 拱上一道石带与檐口顶到楼板；每跨廊下挂一盏灯。zf 为拱廊正面，zb 为退进的底层墙面
        private static void ArcadeFront(List<FacadePlanner.Part> parts, float w, float zf, float zb, float h)
        {
            const float pier = .5f, t = .45f, cornice = .16f, band = .5f;
            int n = Mathf.Max(1, Mathf.RoundToInt(w / 2.4f));
            float span = (w - pier * (n + 1)) / n, z = zf + t / 2;
            float rise = Mathf.Clamp(h - band - 2.4f, .3f, span / 2), spring = h - band - rise;
            for (int i = 0; i <= n; i++)
            {
                float px = -w / 2 + pier / 2 + i * (span + pier);
                Box(parts, "Ashlar", new Vector3(pier, spring - .3f, t), new Vector3(px, .3f + (spring - .3f) / 2, z));
                Box(parts, "Trim", new Vector3(pier + .1f, .3f, t + .1f), new Vector3(px, .15f, z - .05f));
                Box(parts, "Trim", new Vector3(pier + .08f, .14f, t + .06f), new Vector3(px, spring - .07f, z - .03f));
            }
            for (int i = 0; i < n; i++)
            {
                float cx = -w / 2 + pier + span / 2 + i * (span + pier);
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Fillet, Size = new Vector3(span / 2, rise, t), Center = new Vector3(cx - span / 4, spring + rise / 2, z),
                    Corner = TexelBlock.Corner.TopLeft, Key = "Ashlar",
                });
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Fillet, Size = new Vector3(span / 2, rise, t), Center = new Vector3(cx + span / 4, spring + rise / 2, z),
                    Corner = TexelBlock.Corner.TopRight, Key = "Ashlar",
                });
                Box(parts, "Trim", new Vector3(.3f, .42f, t + .04f), new Vector3(cx, spring + rise + .05f, z - .02f));   // 拱心石
                Box(parts, "Lamp", new Vector3(.45f, .6f, .04f), new Vector3(cx, h - .75f, (zf + t + zb) / 2));
            }
            Box(parts, "Ashlar", new Vector3(w, band - cornice, t), new Vector3(0, h - band + (band - cornice) / 2, z));
            Box(parts, "Trim", new Vector3(w + .1f, cornice, t + .08f), new Vector3(0, h - cornice / 2, z - .04f));
        }

        // ---------- 凸窗 ----------
        private static void Oriel(List<FacadePlanner.Part> parts, int start, int count, float bay, float w, float y0, float y1, float face, bool capped, bool flowers)
        {
            const float out_ = .45f;
            float x0 = -w / 2 + start * bay, x1 = x0 + count * bay, cx = (x0 + x1) / 2, ow = x1 - x0;
            float front = face - out_, b0 = y0 + .15f, sill = b0 + .95f;
            // 凸窗盒子：不封顶的一层顶面低于上一层的檐板，避免与它交叠
            float topY = capped ? y1 : y1 - .14f;
            Box(parts, "HTPlaster", new Vector3(ow, topY - b0, out_), new Vector3(cx, (b0 + topY) / 2, face - out_ / 2));
            var wall = new Wall(0, front);
            foreach (int s in new[] { -1, 1 })
                Box(parts, "HTWindow", new Vector3(ow / 2 - .25f, 1.3f, .04f), new Vector3(cx + s * ow / 4, sill + .65f, front - .02f));
            Member(parts, wall, "HTBeam", cx, b0 + Beam / 2, ow, Beam, Plate);
            Member(parts, wall, "HTBeam", cx, topY - Beam / 2, ow, Beam, Plate);
            Member(parts, wall, "HTBeam", cx, sill - Beam / 2, ow - Post * 2, Beam, Rail);
            foreach (float px in new[] { x0 + Post / 2, x1 - Post / 2, cx })
                Member(parts, wall, "HTPost", px, (b0 + Beam + topY - Beam) / 2, Post, topY - b0 - Beam * 2, Stud);
            Cross(parts, wall, x0 + Post, cx - Post / 2, b0 + Beam, sill - Beam);
            Cross(parts, wall, cx + Post / 2, x1 - Post, b0 + Beam, sill - Beam);
            if (flowers) FlowerBox(parts, cx, ow - .2f, sill - Beam, front - Plate);
            if (capped)   // 顶上一片单坡小屋面，靠墙一端埋进墙里
            {
                float len = out_ * Mathf.Sqrt(2) + .2f;
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(ow + .2f, RoofThick, len),
                    Center = new Vector3(cx, y1 + out_ / 2 + .1f, face - out_ / 2 - .02f), Euler = new Vector3(-45, 0, 0), Key = "HTRoofZ",
                });
            }
        }

        // ---------- 朝街山墙（主屋顶或顺街坡顶上的小山墙）----------
        // baseY 为山墙底（底梁上沿），face 为山墙正面
        private static void FrontGable(List<FacadePlanner.Part> parts, float cx, float width, float baseY, float face, float roofBack, float bodyZ, float bodyDepth, bool chimney, System.Random random)
        {
            int h = Mathf.RoundToInt(width / 2);
            parts.Add(new FacadePlanner.Part
            {
                Shape = TexelBlock.Shape.Prism, Size = new Vector3(bodyDepth, h, width), Center = new Vector3(cx, baseY + h / 2f, bodyZ),
                Euler = new Vector3(0, 90, 0), Key = "HTPlaster",
            });
            // 封檐板：两侧各一整条木板沿 45° 从檐口通到屋尖，外沿与坡屋面边缘齐，压在山墙木构之前
            float bargeDepth = Plate + .03f, bargeZ = face - bargeDepth / 2 - .005f, len = h * Mathf.Sqrt(2) - Fascia;   // 两端各收进半个板宽：屋尖处两条板不交叉戳出屋面
            foreach (int side in new[] { -1, 1 })
            {
                var mid = new Vector2(cx + side * h / 2f, baseY + h / 2f) + new Vector2(-side, -1).normalized * (Fascia / 2);
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(len, Fascia, bargeDepth), Center = new Vector3(mid.x, mid.y, bargeZ),
                    Euler = new Vector3(0, 0, side * -45), Key = "HTFascia",
                });
            }
            // 山墙木构：每 2.4 米一道横梁把山墙分层；每层立柱（中柱 + 每 1.2 米一根）顶到封檐板下沿或上一道横梁，
            // 斜撑与坡面平行、在封檐板内侧 0.45 米，够高的层在中柱两侧各开一扇窗
            var wall = new Wall(0, face);
            float inset = Fascia * Mathf.Sqrt(2), apex = baseY + h - inset;
            float HalfAt(float y) => apex - y;
            var bands = new List<float> { baseY };
            for (float y = baseY + 2.4f; HalfAt(y) > 1.2f; y += 2.4f) bands.Add(y);
            for (int k = 1; k < bands.Count; k++) Member(parts, wall, "HTBeam", cx, bands[k], HalfAt(bands[k] + Beam / 2) * 2, Beam, Plate);
            for (int k = 0; k < bands.Count; k++)
            {
                float y0 = bands[k] + (k == 0 ? 0 : Beam / 2), yTop = k + 1 < bands.Count ? bands[k + 1] - Beam / 2 : apex;
                int n = Mathf.FloorToInt(HalfAt(y0) / 1.2f);
                for (int i = -n; i <= n; i++)
                {
                    float x = cx + i * 1.2f, top = Mathf.Min(yTop, apex - Mathf.Abs(x - cx) - Post);
                    if (top - y0 > .3f) Member(parts, wall, "HTPost", x, (y0 + top) / 2, Post, top - y0, Stud);
                }
                foreach (int sgn in new[] { -1, 1 })
                {
                    float ua = cx + sgn * (HalfAt(y0) - .45f), rise = Mathf.Min(yTop - y0, HalfAt(y0) - .45f - .3f);
                    if (rise > .4f) Brace(parts, wall, ua, y0, ua - sgn * rise, y0 + rise, BraceD);
                }
                float wh = Mathf.Min(1.2f, yTop - y0 - .8f);
                if (wh > .5f && apex - 1.05f - Post > y0 + .5f + wh)
                    foreach (int sgn in new[] { -1, 1 })
                        Box(parts, "HTWindow", new Vector3(.85f, wh, .04f), new Vector3(cx + sgn * .6f, y0 + .5f + wh / 2, face - .02f));
            }

            // 两片坡屋面，前后与两侧挑出；屋脊加脊瓦
            float slope = h * Mathf.Sqrt(2) + .35f;
            float roofFront = face - .12f, roofDepth = roofBack - roofFront, roofZ = (roofFront + roofBack) / 2;
            foreach (int side in new[] { -1, 1 })
            {
                var along = new Vector2(-side, 1).normalized;
                var normal = new Vector2(side, 1).normalized;
                var mid = new Vector2(cx + side * h / 2f, baseY + h / 2f) - along * .175f + normal * (RoofThick / 2 + .02f);
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(slope, RoofThick, roofDepth), Center = new Vector3(mid.x, mid.y, roofZ),
                    Euler = new Vector3(0, 0, side * -45), Key = "HTRoofX",
                });
            }
            Box(parts, "HTRidge", new Vector3(.32f, .2f, roofDepth + .04f), new Vector3(cx, baseY + h + RoofThick * 1.414f + .02f, roofZ));
            if (chimney)
            {
                float x = cx + (random.NextDouble() < .5 ? -1 : 1) * (width / 2 - 1.1f);
                float roofAt = baseY + h - Mathf.Abs(x - cx);
                Chimney(parts, new Vector3(x, roofAt, bodyZ + bodyDepth / 4), roofAt - .6f);
            }
        }

        // 顺街坡顶：前后两片 45° 坡面，屋脊沿 x，加脊瓦
        private static void SideSlopes(List<FacadePlanner.Part> parts, float length, float baseY, float face, float back, float h)
        {
            float ridgeZ = (face + back) / 2, slope = h * Mathf.Sqrt(2) + .4f;
            foreach (int side in new[] { -1, 1 })   // -1 前坡、+1 后坡
            {
                var along = new Vector2(1, -side).normalized;      // (y, z) 沿坡向上
                var normal = new Vector2(1, side).normalized;      // (y, z) 坡面朝外
                var mid = new Vector2(baseY + h / 2, ridgeZ + side * h / 2) - along * .2f + normal * (RoofThick / 2 + .02f);
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(length, RoofThick, slope), Center = new Vector3(0, mid.x, mid.y),
                    Euler = new Vector3(side * 45, 0, 0), Key = "HTRoofZ",
                });
            }
            Box(parts, "HTRidge", new Vector3(length + .04f, .2f, .32f), new Vector3(0, baseY + h + RoofThick * 1.414f + .02f, ridgeZ));
        }

        // 老虎窗：骑在前坡上，抹灰小屋身、正面一扇窗、朝街小山墙与两片小坡面
        private static void Dormer(List<FacadePlanner.Part> parts, float x, float baseY, float face)
        {
            const float dw = 1.3f, dh = 1.1f, set = .7f;
            float front = face + set, bottom = baseY + set - .1f, depth = 1.4f;
            Box(parts, "HTPlaster", new Vector3(dw, dh, depth), new Vector3(x, bottom + dh / 2, front + depth / 2));
            var wall = new Wall(0, front);
            Box(parts, "HTWindow", new Vector3(dw - .4f, dh - .35f, .04f), new Vector3(x, bottom + (dh - .35f) / 2 + .15f, front - .02f));
            foreach (int s in new[] { -1, 1 })
                Member(parts, wall, "HTPost", x + s * (dw / 2 - Post / 2), bottom + (dh - Beam) / 2, Post, dh - Beam, Stud);
            float h = dw / 2 + .1f, top = bottom + dh;
            Member(parts, wall, "HTBeam", x, top - Beam / 2, dw + .2f, Beam, Plate);
            parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Prism, Size = new Vector3(depth, h, dw + .2f), Center = new Vector3(x, top + h / 2, front + depth / 2), Euler = new Vector3(0, 90, 0), Key = "HTPlaster" });
            float slope = h * Mathf.Sqrt(2) + .2f;
            foreach (int side in new[] { -1, 1 })
            {
                var along = new Vector2(-side, 1).normalized;
                var normal = new Vector2(side, 1).normalized;
                var mid = new Vector2(x + side * h / 2, top + h / 2) - along * .1f + normal * (RoofThick / 2 + .02f);
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(slope, RoofThick, depth + .15f), Center = new Vector3(mid.x, mid.y, front + depth / 2 - .08f),
                    Euler = new Vector3(0, 0, side * -45), Key = "HTRoofX",
                });
            }
        }

        private static void Chimney(List<FacadePlanner.Part> parts, Vector3 roofPoint, float bottom)
        {
            float topY = roofPoint.y + .9f;
            Box(parts, "Rubble", new Vector3(.8f, topY - bottom, .8f), new Vector3(roofPoint.x, (topY + bottom) / 2, roofPoint.z));
            Box(parts, "Trim", new Vector3(.95f, .15f, .95f), new Vector3(roofPoint.x, topY + .075f, roofPoint.z));
            Box(parts, "Pot", new Vector3(.3f, .45f, .3f), new Vector3(roofPoint.x - .15f, topY + .375f, roofPoint.z));
            Box(parts, "Pot", new Vector3(.3f, .38f, .3f), new Vector3(roofPoint.x + .2f, topY + .34f, roofPoint.z));
        }

        private static void Box(List<FacadePlanner.Part> parts, string key, Vector3 size, Vector3 center) =>
            parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = size, Center = center, Key = key });
    }
}
