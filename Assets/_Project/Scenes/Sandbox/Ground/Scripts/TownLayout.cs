using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    public enum TownCell : byte
    {
        Soft = 0,    // 荒草泥土
        Road = 1,    // 砖路
        House = 2,
    }

    public enum Facing : byte
    {
        South,   // −Z
        North,   // +Z
        West,    // −X
        East,    // +X
    }

    public enum GroundZone : byte
    {
        Town,
        Cemetery,   // 墓地（暂以草坪代替）
        Avenue,     // 泥土大道
    }

    public struct TownHouse
    {
        public RectInt Rect;      // 格坐标，x 向右、y 对应世界 +Z
        public Vector2Int Door;   // 门外的那一格
        public Facing Facing;
        public float Height;      // 指定墙高（米）；0 为随机
    }

    /// <summary>
    /// 小镇布局：自西向东依次为墓地、南北向泥土大道、小镇。小镇先用道路递归切出街区，再沿街区两条长边各排一排房（背对背），房门朝最宽的路。
    /// 间隔：道路 4 / 6 / 7 格为砖路；房与房之间、两排房背后 1 / 3 格为荒草泥土。小镇由大道一侧向东从疏到密：街区更大、空地与后院更多。
    /// 房子占地每边 6–24 格（多为 7–17 格），与第 1 章建筑的上下限一致。
    /// 给出章节建筑时，先沿游戏平面排出这些建筑（平面从中穿过，南侧临一条东西向主街），其余部分再按上述规则生成。
    /// 格 (x, z) 覆盖世界 [x, x+1) × [z, z+1)；同一组参数与种子总是得到同样的结果。
    /// </summary>
    public sealed class TownLayout
    {
        public const int RoadMain = 7, RoadStreet = 6, RoadLane = 4;
        public const int HouseMin = 6, HouseMax = 24;
        private const int BlockMin = 8, BlockMax = 35, BlockSparseMax = 45, BlockLongMax = 80;
        private const int PlaneDrift = 2;    // 游戏平面南北浮动 ±2 格（共 5 格）
        private static readonly int[] Alleys = { 1, 3 };
        public const int CemeteryWidth = 80, AvenueWidth = 10;

        public readonly int Width, Depth;
        public readonly TownCell[] Cells;
        public readonly byte[] RoadWidth;    // 砖路所属道路宽度
        public readonly byte[] AlleyWidth;   // 荒草泥土缝宽度（1 / 3；更宽为后院）
        public readonly bool[] RoadAlongZ;   // 砖路走向：true 为南北向（沿 Z），false 为东西向；路口归较宽的路
        public readonly GroundZone[] Zone;
        public readonly int TownX;           // 小镇西边界（格）
        public readonly float[] PathZ;       // 游戏平面在每列的 z（米）；不在路径上为 NaN
        public readonly List<TownHouse> Houses = new();

        private readonly System.Random _random;
        private readonly List<RectInt> _blocks = new();
        private readonly List<(RectInt rect, Facing preferred, float height)> _pending = new();

        public TownCell this[int x, int z] => Cells[z * Width + x];

        private TownLayout(int width, int depth, int seed)
        {
            Width = width;
            Depth = depth;
            Cells = new TownCell[width * depth];
            RoadWidth = new byte[width * depth];
            AlleyWidth = new byte[width * depth];
            RoadAlongZ = new bool[width * depth];
            Zone = new GroundZone[width * depth];
            PathZ = new float[width];
            Array.Fill(PathZ, float.NaN);
            // 宽度不够放下墓地、大道和一片小镇时只生成小镇
            TownX = width >= CemeteryWidth + AvenueWidth + 3 * BlockMin ? CemeteryWidth + AvenueWidth : 0;
            _random = new System.Random(seed);
        }

        /// <param name="plane">沿游戏平面排布的章节建筑（关卡列）；为空时不生成游戏平面</param>
        /// <param name="planeZ">游戏平面的基准 z（格）</param>
        public static TownLayout Generate(int width, int depth, int seed, PlaneBuilding[] plane = null, int planeZ = 50)
        {
            var town = new TownLayout(Mathf.Max(BlockMin, width), Mathf.Max(BlockMin, depth), seed);
            if (town.TownX > 0)
            {
                town.SetZone(new RectInt(0, 0, CemeteryWidth, town.Depth), GroundZone.Cemetery);
                var avenue = new RectInt(CemeteryWidth, 0, AvenueWidth, town.Depth);
                town.SetZone(avenue, GroundZone.Avenue);
                town.SetAlley(avenue, AvenueWidth);   // 房门可朝大道
            }
            if (plane is { Length: > 0 } && town.TownX > 0) town.BuildPlane(plane, planeZ);
            else town.Split(town.TownX, 0, town.Width - town.TownX, town.Depth, 0);
            foreach (var block in town._blocks) town.FillBlock(block);
            foreach (var (rect, preferred, height) in town._pending)
            {
                var house = town.PlaceDoor(rect, preferred);
                house.Height = height;
                town.Houses.Add(house);
            }
            return town;
        }

        // ---------- 0. 游戏平面：章节建筑排成一排，平面从中穿过；南侧主街，北侧后巷 ----------
        private void BuildPlane(PlaneBuilding[] plane, int planeZ)
        {
            // 第一栋建筑落在小镇西边界上，之前的关卡列与墓地依次落在大道与墓地里
            int offset = TownX - plane[0].X0;
            int front = Mathf.Clamp(planeZ - 6, RoadMain + BlockMin, Depth - 30);   // 主街北沿 = 建筑南墙
            planeZ = front + 6;
            MarkRoad(new RectInt(TownX, front - RoadMain, Width - TownX, RoadMain), RoadMain, false);

            var spans = new List<(int x0, int x1, float z)>();
            int rowTop = front;
            foreach (var b in plane)
            {
                int x0 = offset + b.X0, x1 = offset + b.X1 + 1;
                if (x1 > Width) break;
                int hd = _random.Next(10, 17);
                // 游戏平面在主街上时，进入的房屋正面凸出街线
                int protrude = ChapterPlane.StreetFront && b.Entered ? ChapterPlane.EnteredProtrude : 0;
                var rect = new RectInt(x0, front - protrude, x1 - x0, hd + protrude);
                SetCells(rect, TownCell.House);
                _pending.Add((rect, Facing.South, b.Height));
                rowTop = Mathf.Max(rowTop, rect.yMax);
                float z = Mathf.Clamp(planeZ + _random.Next(-PlaneDrift, PlaneDrift + 1), front + 2, rect.yMax - 3) + .5f;
                if (ChapterPlane.StreetFront) z = front - ChapterPlane.StreetInset;
                spans.Add((x0, x1, z));
                for (int x = x0; x < x1; x++) PathZ[x] = z;
            }

            // 建筑之间：4 格以上铺砖巷（4 / 6 / 7 格宽，居中），其余为荒草泥土缝；浅的建筑背后为后院
            int depth = rowTop - front;
            for (int k = 0; k + 1 < spans.Count; k++)
            {
                int gx = spans[k].x1, g = spans[k + 1].x0 - gx;
                if (g <= 0) continue;
                SetAlley(new RectInt(gx, front, g, depth), g);
                if (g < RoadLane) continue;
                int lane = g >= RoadMain ? RoadMain : g >= RoadStreet ? RoadStreet : RoadLane;
                MarkRoad(new RectInt(gx + (g - lane) / 2, front, lane, depth), lane, true);
            }
            foreach (var (rect, _, _) in _pending)
                SetAlley(new RectInt(rect.x, rect.yMax, rect.width, rowTop - rect.yMax), 3);
            int last = spans.Count > 0 ? spans[^1].x1 + 1 : TownX;
            if (Width - last >= HouseMin) _blocks.Add(new RectInt(last, front, Width - last, depth));   // 关卡以东照常排房
            SetAlley(new RectInt(TownX, rowTop, Width - TownX, 3), 3);

            Split(TownX, rowTop + 3, Width - TownX, Depth - rowTop - 3, 1);
            Split(TownX, 0, Width - TownX, front - RoadMain, 1);

            // 路径：自墓地起点到关卡终点；建筑之间按两侧建筑的 z 线性过渡
            int start = Mathf.Max(0, offset - ChapterPlane.Ch01Cemetery), end = Mathf.Min(Width, offset + ChapterPlane.Ch01Length);
            for (int x = start; x < end; x++)
            {
                if (ChapterPlane.StreetFront)
                {
                    // 墓地段在建筑行的原基准上，起点前 22 格到 2 格之间斜接到主街
                    float street = front - ChapterPlane.StreetInset, cemetery = planeZ + 1.5f;
                    PathZ[x] = Mathf.Lerp(cemetery, street, Mathf.InverseLerp(offset + 2, offset + 22, x + .5f));
                    continue;
                }
                if (!float.IsNaN(PathZ[x])) continue;
                int k = spans.FindIndex(span => span.x0 > x);
                PathZ[x] = k < 0 ? (spans.Count > 0 ? spans[^1].z : planeZ + .5f)
                         : k == 0 ? spans[0].z
                         : Mathf.Lerp(spans[k - 1].z, spans[k].z, (x + .5f - spans[k - 1].x1) / (spans[k].x0 - spans[k - 1].x1));
            }
        }

        private void SetCells(RectInt r, TownCell cell)
        {
            for (int z = r.yMin; z < r.yMax; z++)
            for (int x = r.xMin; x < r.xMax; x++)
                Cells[z * Width + x] = cell;
        }

        private void SetZone(RectInt r, GroundZone zone)
        {
            for (int z = r.yMin; z < r.yMax; z++)
            for (int x = r.xMin; x < r.xMax; x++)
                Zone[z * Width + x] = zone;
        }

        // 小镇密度：大道一侧为 0（疏），东端为 1（密）
        private float Density(float x) => Mathf.Clamp01((x - TownX) / Mathf.Max(1, Width - TownX));

        // ---------- 1. 道路：递归切分，先主街后小巷 ----------
        private int RoadFor(int level)
        {
            double r = _random.NextDouble();
            if (level == 0) return RoadMain;
            if (level == 1) return r < .8 ? RoadStreet : RoadMain;
            return r < .85 ? RoadLane : RoadStreet;
        }

        private void Split(int x, int z, int w, int d, int level)
        {
            // 疏处街区短边可到 45 格，多出的部分成为后院
            int blockMax = Mathf.RoundToInt(Mathf.Lerp(BlockSparseMax, BlockMax, Density(x + w / 2f)));
            if (Mathf.Max(w, d) <= BlockLongMax && Mathf.Min(w, d) <= blockMax)
            {
                _blocks.Add(new RectInt(x, z, w, d));
                return;
            }
            bool alongX = w >= d;          // 沿长边方向切
            int size = alongX ? w : d;
            int g = RoadFor(level);
            int lo = BlockMin, hi = size - g - BlockMin;
            if (hi < lo)
            {
                _blocks.Add(new RectInt(x, z, w, d));
                return;
            }
            int cut = Mathf.Clamp(Mathf.RoundToInt(Normal(size / 2f - g / 2f, size * .12f) - .5f), lo, hi);
            if (alongX)
            {
                MarkRoad(new RectInt(x + cut, z, g, d), g, true);
                Split(x, z, cut, d, level + 1);
                Split(x + cut + g, z, w - cut - g, d, level + 1);
            }
            else
            {
                MarkRoad(new RectInt(x, z + cut, w, g), g, false);
                Split(x, z, w, cut, level + 1);
                Split(x, z + cut + g, w, d - cut - g, level + 1);
            }
        }

        private void MarkRoad(RectInt r, int g, bool alongZ)
        {
            for (int z = r.yMin; z < r.yMax; z++)
            for (int x = r.xMin; x < r.xMax; x++)
            {
                int i = z * Width + x;
                Cells[i] = TownCell.Road;
                if (g <= RoadWidth[i]) continue;
                RoadWidth[i] = (byte)g;
                RoadAlongZ[i] = alongZ;
            }
        }

        // ---------- 2. 街区：两条长边各一排房，背对背，中间 1 / 3 格后巷 ----------
        private void FillBlock(RectInt b)
        {
            bool alongX = b.width >= b.height;     // 房排方向
            int length = alongX ? b.width : b.height, across = alongX ? b.height : b.width;
            var rows = new List<(int offset, int depth, int facing)>();
            float density = Density(b.center.x);
            if (across < 2 * HouseMin + 1)
            {
                rows.Add((0, Mathf.Min(across, HouseMax), _random.NextDouble() < .5 ? -1 : 1));
            }
            else
            {
                // r1 + 后巷 + r2 = 短边；后巷优先取 1 或 3，放不下时多出的做后院
                float best = float.MaxValue;
                int b1 = HouseMin, b2 = HouseMin;
                for (int r1 = HouseMin; r1 <= HouseMax; r1++)
                for (int r2 = HouseMin; r2 <= HouseMax; r2++)
                {
                    int gap = across - r1 - r2;
                    if (gap < 1) continue;
                    float score = (Array.IndexOf(Alleys, gap) >= 0 ? 0 : 10 + gap) + (float)_random.NextDouble();
                    if (score < best) (best, b1, b2) = (score, r1, r2);
                }
                // 疏处常只排一侧，另一侧留作空地
                bool single = _random.NextDouble() < .5 * (1 - density);
                bool keepFirst = _random.NextDouble() < .5;
                // 只排一侧时这一排占去更深的地块，房子可以退得更靠后
                if (single && keepFirst) b1 = Mathf.Min(across - 1, b1 + 3);
                if (single && !keepFirst) b2 = Mathf.Min(across - 1, b2 + 3);
                if (!single || keepFirst) rows.Add((0, b1, -1));
                if (!single || !keepFirst) rows.Add((across - b2, b2, 1));
                int back = across - b1 - b2;
                SetAlley(alongX ? new RectInt(b.x, b.y + b1, b.width, back) : new RectInt(b.x + b1, b.y, back, b.height), back);
            }
            foreach (var (offset, depth, facing) in rows) FillRow(b, alongX, length, offset, depth, facing);
        }

        private void FillRow(RectInt b, bool alongX, int length, int offset, int depth, int facing)
        {
            int pos = 0;
            while (length - pos >= HouseMin)
            {
                int hw = Mathf.Min(Size(HouseMax), length - pos);
                float density = Density(alongX ? b.x + pos + hw / 2f : b.x + offset + depth / 2f);
                bool loose = _random.NextDouble() < 1 - density;   // 疏处的房子不对齐
                // 密处 60% 为 1 格、其余 3 格；疏处房距在 1–5 格间随意
                int gap = loose ? _random.Next(1, 6) : _random.NextDouble() < .6 ? Alleys[0] : Alleys[1];
                if (_random.NextDouble() < .45 * (1 - density) * (1 - density))
                {
                    // 空地：不建房，按房宽留出荒草泥土
                    int lot = Mathf.Min(hw + gap, length - pos);
                    SetAlley(alongX ? new RectInt(b.x + pos, b.y + offset, lot, depth) : new RectInt(b.x + offset, b.y + pos, depth, lot), lot);
                    pos += lot;
                    continue;
                }
                int rest = length - pos - hw - gap;
                if (rest < HouseMin)
                {
                    // 后面放不下下一栋：并入本栋（不超过 6），余下留作空地
                    hw = Mathf.Min(HouseMax, length - pos);
                    gap = length - pos - hw;
                }
                // 疏处每栋房进深各异，并从街边随意后退
                int hd = loose ? Size(depth) : Mathf.Min(depth, HouseMax);
                int setback = _random.Next(0, (loose ? depth - hd : 0) + 1);
                int across = facing < 0 ? offset + setback : offset + depth - setback - hd;
                var rect = alongX
                    ? new RectInt(b.x + pos, b.y + across, hw, hd)
                    : new RectInt(b.x + across, b.y + pos, hd, hw);
                SetCells(rect, TownCell.House);
                var preferred = alongX ? (facing < 0 ? Facing.South : Facing.North) : (facing < 0 ? Facing.West : Facing.East);
                _pending.Add((rect, preferred, 0));
                if (setback > 0)
                {
                    // 前院：标成较宽的空地，门仍朝街
                    int front = facing < 0 ? offset : offset + depth - setback;
                    SetAlley(alongX ? new RectInt(rect.x, b.y + front, hw, setback) : new RectInt(b.x + front, rect.y, setback, hw), HouseMax);
                }
                if (gap > 0)
                    SetAlley(alongX
                        ? new RectInt(rect.xMax, b.y + offset, gap, depth)
                        : new RectInt(b.x + offset, rect.yMax, depth, gap), gap);
                pos += hw + gap;
            }
        }

        private void SetAlley(RectInt r, int width)
        {
            for (int z = Mathf.Max(0, r.yMin); z < Mathf.Min(Depth, r.yMax); z++)
            for (int x = Mathf.Max(0, r.xMin); x < Mathf.Min(Width, r.xMax); x++)
                AlleyWidth[z * Width + x] = (byte)Mathf.Min(255, width);
        }

        // ---------- 3. 门：朝最宽的路；四面都没有路时朝最宽的荒草缝 ----------
        private TownHouse PlaceDoor(RectInt h, Facing preferred)
        {
            float bestScore = float.MinValue;
            Facing bestSide = preferred;
            List<Vector2Int> bestCells = null;
            foreach (Facing side in Enum.GetValues(typeof(Facing)))
            {
                var cells = SideCells(h, side);
                if (cells.Count == 0) continue;
                int roads = 0, maxRoad = 0, maxAlley = 0;
                bool soft = false;
                foreach (var c in cells)
                {
                    int i = c.y * Width + c.x;
                    if (Cells[i] == TownCell.Road) { roads++; maxRoad = Mathf.Max(maxRoad, RoadWidth[i]); }
                    else if (Cells[i] == TownCell.Soft) { soft = true; maxAlley = Mathf.Max(maxAlley, AlleyWidth[i]); }
                }
                float score;
                if (roads * 2 >= cells.Count) score = 100 + maxRoad;
                else if (soft) score = 10 + maxAlley;
                else continue;
                if (side == preferred) score += .5f;
                if (score > bestScore) (bestScore, bestSide, bestCells) = (score, side, cells);
            }
            bestCells ??= SideCells(h, preferred);
            int mid = bestCells.Count / 2;
            int k = bestCells.Count == 0 ? 0 : _random.Next(Mathf.Max(0, mid - 1), Mathf.Min(bestCells.Count, mid + 1));
            var door = bestCells.Count == 0 ? h.position : bestCells[k];
            return new TownHouse { Rect = h, Door = door, Facing = bestSide };
        }

        private List<Vector2Int> SideCells(RectInt h, Facing side)
        {
            var list = new List<Vector2Int>();
            void Add(int x, int z)
            {
                if (x >= 0 && z >= 0 && x < Width && z < Depth) list.Add(new Vector2Int(x, z));
            }
            switch (side)
            {
                case Facing.South: for (int x = h.xMin; x < h.xMax; x++) Add(x, h.yMin - 1); break;
                case Facing.North: for (int x = h.xMin; x < h.xMax; x++) Add(x, h.yMax); break;
                case Facing.West: for (int z = h.yMin; z < h.yMax; z++) Add(h.xMin - 1, z); break;
                default: for (int z = h.yMin; z < h.yMax; z++) Add(h.xMax, z); break;
            }
            return list;
        }

        // 房子边长：6 至 max（不超过 24），偏向小的一端，多数落在 7–17 格
        private int Size(int max)
        {
            int hi = Mathf.Min(max, HouseMax);
            return hi <= HouseMin ? hi : HouseMin + (int)Math.Round((hi - HouseMin) * Math.Pow(_random.NextDouble(), 1.8));
        }

        private float Normal(float mean, float sd)
        {
            double u1 = 1 - _random.NextDouble(), u2 = _random.NextDouble();
            return mean + sd * (float)(Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
        }
    }
}
