using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    public enum Ch02Zone : byte
    {
        Town,
        Mound,      // 教堂土丘
        TownEdge,   // 土丘以东的镇外草地
    }

    public struct Ch02House
    {
        public string Name;
        public RectInt Rect;
        public Vector2Int Door;   // 门外的那一格
        public Facing Facing;
        public float Height;      // 墙高（米）；0 为随机。大于 0 的是关卡建筑
        public float Ridge;       // 屋脊高（米）；0 表示按风格决定（关卡建筑 0 为平顶）
        public Ch02Style Style;
        public int BackRow;       // 后景第几排（1 最靠近路线）；0 不属于后景
    }

    /// <summary>
    /// 第 2 章小镇布局。沿用 Ground 沙盒 TownLayout 的道路与排房规则，差异：
    /// 没有墓地和大道；石屋与维多利亚建筑交错（同一排 85% 换风格）；维多利亚临街更窄；
    /// 关卡建筑排成一排，猫走在它们南侧的主街上，贴着外立面（只有教堂把路线包在里面）；主街在教堂前绕到土丘南边；东端是教堂土丘与镇外草地，小镇自西向东由密转疏。
    /// 路线：每栋建筑一个 z（基准 ±2 格，立面跟着前后错落，路线始终在立面前 1.5 米），建筑之间线性过渡；贴在一起的建筑共用一个 z。
    /// 同一组参数与种子总是得到同样的结果。
    /// </summary>
    public sealed class Ch02TownLayout
    {
        public const int RoadMain = 7, RoadStreet = 6, RoadLane = 4;
        public const int HouseMin = 6, HouseMax = 24;
        private const int BlockMin = 8, BlockMax = 35, BlockSparseMax = 45, BlockLongMax = 80;
        private const int PlaneDrift = 2;
        private const int VictorianMax = 14;
        private const int FacadeGap = 2;      // 立面基准线在路线基准 z 以北的格数（路线距立面 1.5 米）
        private const int MoundDetour = 12;   // 主街在土丘前向南绕开的距离，要让出整座教堂
        private const float AboveTopLedge = 3; // 房子墙高比地图最高的落脚点高出的米数：最高的平台是檐口，不是屋顶
        private static readonly int[] Alleys = { 1, 3 };

        public readonly int Width, Depth;
        public readonly int Offset;           // 世界 x = 关卡列 + Offset
        public readonly TownCell[] Cells;
        public readonly byte[] RoadWidth;
        public readonly byte[] AlleyWidth;
        public readonly bool[] RoadAlongZ;
        public readonly Ch02Zone[] Zone;
        public readonly float[] PathZ;        // 路线在每个世界列的 z（米）；不在路线上为 NaN
        public readonly List<Ch02House> Houses = new();
        public readonly List<(Vector2Int cell, Facing facing)> ExtraDoors = new();
        public int LaneZ { get; private set; }
        public float BaseZ { get; private set; }    // 路线的基准 z（米）；章节场景里对应 z = 0
        public int BackRows { get; private set; }   // 后景排数（5 或 6）；网格太浅时为 0

        private readonly System.Random _random;
        private readonly List<RectInt> _blocks = new();
        private readonly List<(RectInt block, int row, int rowCount)> _bandBlocks = new();
        private readonly List<(RectInt rect, Facing preferred, Ch02Building? source)> _pending = new();
        private Ch02Style _lastStyle = Ch02Style.Stone;

        public TownCell this[int x, int z] => Cells[z * Width + x];

        private Ch02TownLayout(int width, int depth, int offset, int seed)
        {
            Width = width;
            Depth = depth;
            Offset = offset;
            Cells = new TownCell[width * depth];
            RoadWidth = new byte[width * depth];
            AlleyWidth = new byte[width * depth];
            RoadAlongZ = new bool[width * depth];
            Zone = new Ch02Zone[width * depth];
            PathZ = new float[width];
            Array.Fill(PathZ, float.NaN);
            _random = new System.Random(seed);
        }

        /// <param name="offset">关卡第 0 列的世界 x；西侧留给普通街区</param>
        /// <param name="planeZ">路线的基准 z（格）</param>
        public static Ch02TownLayout Generate(int width, int depth, int seed, int offset = 40, int planeZ = 56)
        {
            var town = new Ch02TownLayout(width, depth, offset, seed);
            town.BuildPlane(planeZ);
            foreach (var block in town._blocks) town.FillBlock(block);
            foreach (var (block, row, rowCount) in town._bandBlocks) town.FillBlock(block, row, rowCount);
            foreach (var (rect, preferred, source) in town._pending) town.Houses.Add(town.MakeHouse(rect, preferred, source));
            return town;
        }

        public float RouteZ(int column) => PathZ[Mathf.Clamp(column + Offset, 0, Width - 1)];

        // ---------- 0. 关卡建筑一排，猫走在南侧主街上贴着立面；主街到土丘前向南绕开 ----------
        private void BuildPlane(int planeZ)
        {
            int front = Mathf.Clamp(planeZ + FacadeGap, RoadMain + MoundDetour + BlockMin, Depth - 30);   // 立面基准线
            planeZ = front - FacadeGap;
            BaseZ = planeZ + .5f;
            int streetSouth = front - RoadMain;
            int turn = Offset + Ch02Plane.MoundX0 - 6;
            MarkRoad(new RectInt(0, streetSouth, turn + RoadMain, RoadMain), RoadMain, false);
            MarkRoad(new RectInt(turn, streetSouth - MoundDetour, RoadMain, MoundDetour + RoadMain), RoadMain, true);
            MarkRoad(new RectInt(turn, streetSouth - MoundDetour, Width - turn, RoadMain), RoadMain, false);

            var spans = new List<(int x0, int x1, float z)>();
            int rowTop = front + 19;   // 土丘要占到这里
            foreach (var b in Ch02Plane.Buildings)
            {
                int x0 = Offset + b.X0, x1 = Offset + b.X1 + 1;
                if (x0 < 0 || x1 > Width) continue;
                if (b.Porch)
                {
                    // 门廊从起点房子的立面伸到街上，路线从它东侧开始
                    int facade = Mathf.RoundToInt(spans[^1].z + 1.5f);
                    var porch = new RectInt(x0, facade - b.Depth, x1 - x0, b.Depth);
                    SetCells(porch, TownCell.House);
                    _pending.Add((porch, Facing.East, b));
                    continue;
                }
                // 贴在一起的建筑共用一个 z，路线在墙上不会突然转向；间隔窄的两栋 z 不能差太多
                int drift = _random.Next(-PlaneDrift, PlaneDrift + 1);
                float z = spans.Count > 0 && spans[^1].x1 == x0 ? spans[^1].z : planeZ + drift + .5f;
                if (spans.Count > 0)
                {
                    float limit = (x0 - spans[^1].x1) * .75f;
                    z = Mathf.Clamp(z, spans[^1].z - limit, spans[^1].z + limit);
                }
                int hd = b.Depth > 0 ? b.Depth : _random.Next(10, 17);
                bool church = b.Style == Ch02Style.Church;
                // 普通建筑的立面在路线以北 1.5 米；教堂把路线包在里面
                int z0 = church ? Mathf.RoundToInt(z) - hd / 2 : Mathf.RoundToInt(z + 1.5f);
                // 立面退后的地方是人行道
                if (!church && z0 > front) MarkRoad(new RectInt(x0, front, x1 - x0, z0 - front), RoadStreet, false);
                var rect = new RectInt(x0, z0, x1 - x0, hd);
                SetCells(rect, TownCell.House);
                _pending.Add((rect, Facing.South, b));
                rowTop = Mathf.Max(rowTop, rect.yMax);
                spans.Add((x0, x1, z));
            }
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
            foreach (var (rect, _, source) in _pending)
                if (source is not { Porch: true }) SetAlley(new RectInt(rect.x, rect.yMax, rect.width, rowTop - rect.yMax), 3);

            // 起点房子以西照常排房
            int west = Offset + Ch02Plane.Buildings[0].X0 - 3;
            if (west >= HouseMin) _blocks.Add(new RectInt(0, front, west, depth));
            SetAlley(new RectInt(0, rowTop, Width, 3), 3);

            BuildBackRows(rowTop + 3);
            Split(0, 0, turn, streetSouth, 1);
            Split(turn, 0, Width - turn, streetSouth - MoundDetour, 1);

            BuildRoute(spans, planeZ);
            BuildChurchGrounds(streetSouth - MoundDetour + RoadMain, rowTop);
        }

        // 后景：东西向街道把路线以北切成横带，每带两排背对背（排数为奇数时最北一带只排一排），共 5–6 排
        private void BuildBackRows(int z0)
        {
            const int singleDepth = 13;
            MarkRoad(new RectInt(0, z0, Width, RoadStreet), RoadStreet, false);
            z0 += RoadStreet;
            int rows = _random.Next(5, 7);
            int doubles = rows / 2, bands = (rows + 1) / 2;
            bool odd = rows % 2 == 1;
            int bandDepth = (Depth - z0 - (bands - 1) * RoadStreet - (odd ? singleDepth : 0)) / doubles;
            if (bandDepth < 2 * HouseMin + 1)
            {
                // 网格太浅放不下，退回普通街区
                Split(0, z0, Width, Depth - z0, 1);
                return;
            }
            BackRows = rows;
            int z = z0, row = 1;
            for (int b = 0; b < bands; b++)
            {
                bool single = odd && b == bands - 1;
                bool last = b == bands - 1;
                int d = last ? Depth - z : bandDepth;
                FillBand(z, d, row, single ? 1 : 2);
                row += single ? 1 : 2;
                z += d;
                if (last) break;
                MarkRoad(new RectInt(0, z, Width, RoadStreet), RoadStreet, false);
                z += RoadStreet;
            }
        }

        // 一条横带：巷子切成 40–80 格宽的街区，宽度总大于进深，房排因此都沿东西向
        private void FillBand(int z, int depth, int row, int rowCount)
        {
            int minWidth = Mathf.Max(40, depth + 1);
            int x = 0;
            while (x < Width)
            {
                int w = _random.Next(minWidth, Mathf.Max(minWidth, 80) + 1);
                int lane = _random.NextDouble() < .85 ? RoadLane : RoadStreet;
                if (Width - x - w < minWidth + lane) w = Width - x;
                _bandBlocks.Add((new RectInt(x, z, w, depth), row, rowCount));
                x += w;
                if (x >= Width) break;
                MarkRoad(new RectInt(x, z, lane, depth), lane, true);
                x += lane;
            }
        }

        // 路线：两端延伸到路线起止列
        private void BuildRoute(List<(int x0, int x1, float z)> spans, int planeZ)
        {
            // 从起点门廊的门外开始，门和路线对齐
            int start = Offset + Ch02Plane.Buildings[0].X1 + 1, end = Mathf.Min(Width - 1, Offset + Ch02Plane.RouteEnd);
            float last = spans.Count > 0 ? spans[^1].z : planeZ + .5f;
            for (int x = start; x <= end; x++)
            {
                // 同一栋的立面前 z 不变，白模才能整块前后移动；建筑之间的间隙线性过渡
                int next = spans.FindIndex(s => s.x1 > x);
                if (next < 0) PathZ[x] = last;
                else if (x >= spans[next].x0 || next == 0) PathZ[x] = spans[next].z;
                else PathZ[x] = Mathf.Lerp(spans[next - 1].z, spans[next].z, (x + .5f - spans[next - 1].x1) / (spans[next].x0 - spans[next - 1].x1));
            }
        }
        // 教堂：土丘（椭圆，南边被主街切平）+ 镇外草地 + 老师走来的小路
        private void BuildChurchGrounds(int front, int rowTop)
        {
            int cx = Offset + (Ch02Plane.MoundX0 + Ch02Plane.MoundX1) / 2;
            float rx = (Ch02Plane.MoundX1 - Ch02Plane.MoundX0) * .5f + .5f, rz = 12;
            float cz = RouteZ(Ch02Plane.MoundX0 + 18);
            for (int z = front; z < rowTop; z++)
            for (int x = Offset + Ch02Plane.MoundX0; x <= Offset + Ch02Plane.MoundX1 && x < Width; x++)
            {
                float dx = (x + .5f - cx) / rx, dz = (z + .5f - cz) / rz;
                if (dx * dx + dz * dz > 1) continue;
                int i = z * Width + x;
                Zone[i] = Ch02Zone.Mound;
                if (Cells[i] == TownCell.Road) Cells[i] = TownCell.Soft;
                AlleyWidth[i] = 0;
            }
            int east = Offset + Ch02Plane.Buildings[^1].X1 + 1;
            for (int z = front; z < rowTop; z++)
            for (int x = east; x < Width; x++)
                if (Zone[z * Width + x] == Ch02Zone.Town) Zone[z * Width + x] = Ch02Zone.TownEdge;

            int laneX = Offset + Ch02Plane.LaneStart;
            LaneZ = Mathf.FloorToInt(RouteZ(Ch02Plane.RouteEnd));
            if (laneX < Width) MarkRoad(new RectInt(laneX, LaneZ - RoadLane / 2, Width - laneX, RoadLane), RoadLane, false);
        }

        private void SetCells(RectInt r, TownCell cell)
        {
            for (int z = r.yMin; z < r.yMax; z++)
            for (int x = r.xMin; x < r.xMax; x++)
                Cells[z * Width + x] = cell;
        }

        // 小镇密度：西半部为 1（密），向东到镇边降到 0（疏）
        private float Density(float x) => Mathf.Clamp01((Width - x) / (Width * .45f));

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
            if (w < BlockMin || d < BlockMin) return;
            int blockMax = Mathf.RoundToInt(Mathf.Lerp(BlockSparseMax, BlockMax, Density(x + w / 2f)));
            if (Mathf.Max(w, d) <= BlockLongMax && Mathf.Min(w, d) <= blockMax)
            {
                _blocks.Add(new RectInt(x, z, w, d));
                return;
            }
            bool alongX = w >= d;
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

        // ---------- 2. 街区：两条长边各一排房，背对背 ----------
        // row / rowCount：后景横带的排号与排数；0 为普通街区
        private void FillBlock(RectInt b, int row = 0, int rowCount = 0)
        {
            bool alongX = b.width >= b.height;
            int length = alongX ? b.width : b.height, across = alongX ? b.height : b.width;
            var rows = new List<(int offset, int depth, int facing)>();
            float density = Density(b.center.x);
            if (rowCount == 1)
            {
                rows.Add((0, Mathf.Min(across, HouseMax), -1));
            }
            else if (across < 2 * HouseMin + 1)
            {
                rows.Add((0, Mathf.Min(across, HouseMax), _random.NextDouble() < .5 ? -1 : 1));
            }
            else
            {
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
                // 后景横带两排都要有，不随密度减排
                bool single = rowCount == 0 && _random.NextDouble() < .5 * (1 - density);
                bool keepFirst = _random.NextDouble() < .5;
                if (single && keepFirst) b1 = Mathf.Min(across - 1, b1 + 3);
                if (single && !keepFirst) b2 = Mathf.Min(across - 1, b2 + 3);
                if (!single || keepFirst) rows.Add((0, b1, -1));
                if (!single || !keepFirst) rows.Add((across - b2, b2, 1));
                int back = across - b1 - b2;
                SetAlley(alongX ? new RectInt(b.x, b.y + b1, b.width, back) : new RectInt(b.x + b1, b.y, back, b.height), back);
            }
            foreach (var (offset, depth, facing) in rows)
                FillRow(b, alongX, length, offset, depth, facing, row == 0 ? 0 : offset == 0 ? row : row + 1);
        }

        private void FillRow(RectInt b, bool alongX, int length, int offset, int depth, int facing, int backRow)
        {
            int pos = 0;
            while (length - pos >= HouseMin)
            {
                // 同一排 85% 换风格，形成交错；维多利亚临街窄
                var style = _random.NextDouble() < .85 ? Other(_lastStyle) : _lastStyle;
                int hw = Mathf.Min(Size(style == Ch02Style.Victorian ? VictorianMax : HouseMax), length - pos);
                float density = Density(alongX ? b.x + pos + hw / 2f : b.x + offset + depth / 2f);
                bool loose = _random.NextDouble() < 1 - density;
                int gap = loose ? _random.Next(1, 6) : _random.NextDouble() < .6 ? Alleys[0] : Alleys[1];
                // 空地：后景少留一些，东端也要看得出成排
                if (_random.NextDouble() < (backRow > 0 ? .2 : .45) * (1 - density) * (1 - density))
                {
                    int lot = Mathf.Min(hw + gap, length - pos);
                    SetAlley(alongX ? new RectInt(b.x + pos, b.y + offset, lot, depth) : new RectInt(b.x + offset, b.y + pos, depth, lot), lot);
                    pos += lot;
                    continue;
                }
                int rest = length - pos - hw - gap;
                if (rest < HouseMin)
                {
                    hw = Mathf.Min(style == Ch02Style.Victorian ? VictorianMax : HouseMax, length - pos);
                    gap = length - pos - hw;
                }
                int hd = loose ? Size(depth) : Mathf.Min(depth, HouseMax);
                int setback = _random.Next(0, (loose ? depth - hd : 0) + 1);
                int across = facing < 0 ? offset + setback : offset + depth - setback - hd;
                var rect = alongX
                    ? new RectInt(b.x + pos, b.y + across, hw, hd)
                    : new RectInt(b.x + across, b.y + pos, hd, hw);
                SetCells(rect, TownCell.House);
                var preferred = alongX ? (facing < 0 ? Facing.South : Facing.North) : (facing < 0 ? Facing.West : Facing.East);
                _lastStyle = style;
                _pending.Add((rect, preferred, new Ch02Building { Style = style, BackRow = backRow }));
                if (setback > 0)
                {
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

        private static Ch02Style Other(Ch02Style s) => s == Ch02Style.Stone ? Ch02Style.Victorian : Ch02Style.Stone;

        private void SetAlley(RectInt r, int width)
        {
            for (int z = Mathf.Max(0, r.yMin); z < Mathf.Min(Depth, r.yMax); z++)
            for (int x = Mathf.Max(0, r.xMin); x < Mathf.Min(Width, r.xMax); x++)
                AlleyWidth[z * Width + x] = (byte)Mathf.Min(255, width);
        }

        // ---------- 3. 门 ----------
        private Ch02House MakeHouse(RectInt rect, Facing preferred, Ch02Building? source)
        {
            var b = source ?? default;
            var house = PlaceDoor(rect, preferred);
            house.Name = b.Name;
            // 最高的落脚点是檐口，房子还要再高一点；门廊和教堂按表里的高度
            house.Height = b.Height <= 0 ? 0 : b.Porch || b.Style == Ch02Style.Church ? b.Height : b.Height + AboveTopLedge;
            house.Ridge = b.Ridge;
            house.Style = b.Style;
            house.BackRow = b.BackRow;
            // 关卡建筑的门开在朝街的立面上，猫看得见
            if (b.Height > 0 && !b.Porch && b.Style != Ch02Style.Church)
            {
                house.Door = new Vector2Int(rect.x + rect.width / 2, rect.y - 1);
                house.Facing = Facing.South;
            }
            // 起点门廊的门和教堂东门在路线上，朝东；教堂西门在路线上但打不开
            if (b.Porch || b.Style == Ch02Style.Church)
            {
                int z = Mathf.FloorToInt(PathZ[Mathf.Clamp(rect.xMax, 0, Width - 1)]);
                house.Door = new Vector2Int(rect.xMax, z);
                house.Facing = Facing.East;
                if (b.Style == Ch02Style.Church) ExtraDoors.Add((new Vector2Int(rect.xMin - 1, z), Facing.West));
            }
            return house;
        }

        private Ch02House PlaceDoor(RectInt h, Facing preferred)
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
            return new Ch02House { Rect = h, Door = door, Facing = bestSide };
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
