using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 把 Ch02TownLayout 画成一张平面规划图（纯色、无光照），用来审布局和路线。第 0 行为 −Z（南）边。
    /// 石屋灰、维多利亚红褐带浅色檐边和门廊，教堂米色带十字屋脊；路线红色，节点方块内为序号。
    /// </summary>
    public static class Ch02TownPlan
    {
        private static readonly Color32 Soft = new(92, 98, 78, 255), Mound = new(112, 128, 84, 255), Edge = new(104, 116, 84, 255);
        private static readonly Color32 Road = new(150, 142, 128, 255), Lane = new(132, 124, 110, 255);
        private static readonly Color32 StoneWall = new(84, 84, 88, 255), StoneRoof = new(112, 112, 116, 255);
        private static readonly Color32 VicWall = new(116, 58, 46, 255), VicRoof = new(150, 78, 58, 255), VicTrim = new(226, 214, 176, 255);
        private static readonly Color32 ChurchRoof = new(206, 196, 168, 255), ChurchWall = new(150, 142, 120, 255);
        private static readonly Color32 Route = new(232, 44, 32, 255), Teacher = new(40, 190, 220, 255), Door = new(246, 208, 74, 255);
        private static readonly Color32 NodeStart = new(70, 210, 110, 255), NodeTrigger = new(246, 176, 60, 255), NodeGuess = new(180, 210, 230, 255), NodeEnd = new(250, 250, 250, 255), Ink = new(16, 18, 22, 255);

        // 3×5 数字
        private static readonly string[] Digits = { "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001", "111100111001111", "111100111101111", "111001010010010", "111101111101111", "111101111001111" };

        public static Color32[] Render(Ch02TownLayout town, int scale, out int width, out int height)
        {
            int w = width = town.Width * scale, h = height = town.Depth * scale;
            var image = new Color32[w * h];
            for (int z = 0; z < town.Depth; z++)
            for (int x = 0; x < town.Width; x++)
            {
                int i = z * town.Width + x;
                Color32 c = town.Cells[i] == TownCell.Road ? (town.RoadWidth[i] >= Ch02TownLayout.RoadStreet ? Road : Lane)
                          : town.Zone[i] == Ch02Zone.Mound ? Mound : town.Zone[i] == Ch02Zone.TownEdge ? Edge : Soft;
                Fill(image, w, h, x * scale, z * scale, scale, scale, c);
            }
            foreach (var house in town.Houses) DrawHouse(image, w, h, house, scale, town);
            foreach (var (cell, facing) in town.ExtraDoors) DrawDoor(image, w, h, cell, facing, scale, new Color32(120, 96, 80, 255));

            // 路线：逐列画线段，每 20 列一个箭头
            for (int x = 0; x + 1 < town.Width; x++)
            {
                float z0 = town.PathZ[x];
                if (float.IsNaN(z0)) continue;
                float z1 = float.IsNaN(town.PathZ[x + 1]) ? z0 : town.PathZ[x + 1];
                for (int s = 0; s < scale; s++)
                {
                    float z = Mathf.Lerp(z0, z1, (s + .5f) / scale);
                    Fill(image, w, h, x * scale + s, Mathf.RoundToInt(z * scale) - 1, 1, Mathf.Max(2, scale / 2 + 1), Route);
                }
                int column = x - town.Offset;
                if ((column - Ch02Plane.RouteStart) % 20 == 10)
                    for (int a = 1; a <= 2 * scale; a++)
                    {
                        int ax = x * scale - a, spread = a / 2 + 1, cz = Mathf.RoundToInt(z0 * scale);
                        Fill(image, w, h, ax, cz - spread, 1, 1, Route);
                        Fill(image, w, h, ax, cz + spread, 1, 1, Route);
                    }
            }
            // 老师走来的路：第 236 列以东，虚线
            int tz = Mathf.RoundToInt(town.RouteZ(Ch02Plane.RouteEnd) * scale) - 1;
            for (int x = town.Offset + Ch02Plane.RouteEnd + 1; x < town.Width; x++)
                if (x % 3 != 2) Fill(image, w, h, x * scale, tz, scale, Mathf.Max(2, scale / 2 + 1), Teacher);

            for (int n = 0; n < Ch02Plane.Nodes.Length; n++)
            {
                var node = Ch02Plane.Nodes[n];
                int cx = (node.Column + town.Offset) * scale + scale / 2, cz = Mathf.RoundToInt(town.RouteZ(node.Column) * scale);
                Color32 color = node.Kind switch { Ch02NodeKind.Start => NodeStart, Ch02NodeKind.Trigger => NodeTrigger, Ch02NodeKind.Inferred => NodeGuess, _ => NodeEnd };
                int half = 3 * scale;
                Fill(image, w, h, cx - half - 1, cz - half - 1, 2 * half + 2, 2 * half + 2, Ink);
                Fill(image, w, h, cx - half, cz - half, 2 * half, 2 * half, color);
                DrawDigit(image, w, h, n + 1, cx - 3 * scale / 2, cz + 5 * scale / 2 - 1, scale, Ink);
            }
            return image;
        }

        private static void DrawHouse(Color32[] image, int w, int h, Ch02House house, int s, Ch02TownLayout town)
        {
            var r = house.Rect;
            int x = r.x * s, z = r.y * s, rw = r.width * s, rh = r.height * s;
            switch (house.Style)
            {
                case Ch02Style.Church:
                    Fill(image, w, h, x, z, rw, rh, ChurchWall);
                    Fill(image, w, h, x + s, z + s, rw - 2 * s, rh - 2 * s, ChurchRoof);
                    Fill(image, w, h, x + rw / 2 - s, z, 2 * s, rh, ChurchWall);               // 屋脊南北向
                    Fill(image, w, h, x, z + rh / 2 - s / 2, rw, s, ChurchWall);
                    break;
                case Ch02Style.Victorian:
                    Fill(image, w, h, x, z, rw, rh, VicWall);
                    Fill(image, w, h, x + s / 2, z + s / 2, rw - s, rh - s, VicTrim);           // 浅色檐边
                    Fill(image, w, h, x + s, z + s, rw - 2 * s, rh - 2 * s, VicRoof);
                    if (r.width >= r.height) Fill(image, w, h, x + s, z + rh / 2 - s / 2, rw - 2 * s, s, VicWall);
                    else Fill(image, w, h, x + rw / 2 - s / 2, z + s, s, rh - 2 * s, VicWall);
                    DrawPorch(image, w, h, house, s, town);
                    break;
                default:
                    Fill(image, w, h, x, z, rw, rh, StoneWall);
                    Fill(image, w, h, x + s, z + s, rw - 2 * s, rh - 2 * s, StoneRoof);
                    break;
            }
            DrawDoor(image, w, h, house.Door, house.Facing, s, Door);
        }

        // 门廊：临路时朝外凸出 1 米、宽 3 米
        private static void DrawPorch(Color32[] image, int w, int h, Ch02House house, int s, Ch02TownLayout town)
        {
            var d = house.Door;
            if (d.x < 0 || d.y < 0 || d.x >= town.Width || d.y >= town.Depth || town[d.x, d.y] != TownCell.Road) return;
            switch (house.Facing)
            {
                case Facing.South: Fill(image, w, h, (d.x - 1) * s, d.y * s, 3 * s, s, VicTrim); break;
                case Facing.North: Fill(image, w, h, (d.x - 1) * s, d.y * s, 3 * s, s, VicTrim); break;
                case Facing.West: Fill(image, w, h, d.x * s, (d.y - 1) * s, s, 3 * s, VicTrim); break;
                default: Fill(image, w, h, d.x * s, (d.y - 1) * s, s, 3 * s, VicTrim); break;
            }
        }

        private static void DrawDoor(Color32[] image, int w, int h, Vector2Int cell, Facing facing, int s, Color32 color)
        {
            int t = Mathf.Max(1, s / 2);
            switch (facing)
            {
                case Facing.South: Fill(image, w, h, cell.x * s, (cell.y + 1) * s - t, s, t, color); break;
                case Facing.North: Fill(image, w, h, cell.x * s, cell.y * s, s, t, color); break;
                case Facing.West: Fill(image, w, h, (cell.x + 1) * s - t, cell.y * s, t, s, color); break;
                default: Fill(image, w, h, cell.x * s, cell.y * s, t, s, color); break;
            }
        }

        private static void DrawDigit(Color32[] image, int w, int h, int digit, int x, int top, int s, Color32 color)
        {
            string g = Digits[digit % 10];
            for (int row = 0; row < 5; row++)
            for (int col = 0; col < 3; col++)
                if (g[row * 3 + col] == '1') Fill(image, w, h, x + col * s, top - row * s - s + 1, s, s, color);
        }

        private static void Fill(Color32[] image, int w, int h, int x, int z, int fw, int fh, Color32 c)
        {
            for (int j = Mathf.Max(0, z); j < Mathf.Min(h, z + fh); j++)
            for (int i = Mathf.Max(0, x); i < Mathf.Min(w, x + fw); i++)
                image[j * w + i] = c;
        }
    }
}
