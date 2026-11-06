using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 可穿过房屋侧墙洞口的提示（纯 C#，世界坐标）：洞口由侧墙分段（Side{L|R}Front / Mid_* / Back）之间的空当得出。
    /// 离地的洞口在墙外、墙内各加一块小平台：上表面与洞口下沿（猫本来站的墙顶）齐平，伸出 0.45 米，前后只占猫走的那条路（Lane），并返回同尺寸的碰撞块；
    /// 墙外是石压顶加两只阶梯石托，墙内是木板加三角托架。所有洞口在墙外加两条竖向隅石，上沿低于墙顶的再加石过梁。
    /// 下沿不是可站的碰撞面、已有平台挨着、或会碰到别的碰撞与墙体时不放平台。
    /// </summary>
    public static class OpeningPlanner
    {
        public struct Piece
        {
            public string Name;
            public Vector3 Center, Size;
        }

        public struct Side
        {
            public string House;
            public bool Right;
            public bool Bare;               // 仓库：墙内用粗木板
            public List<Piece> Pieces;      // 该侧的 Side* 分段
            public HashSet<string> Excluded; // 不放的小平台（名字）
            public Vector2 Lane;             // 墙处猫走的那条路（z 范围）：平台与碰撞只占这一段
        }

        public struct Ledge
        {
            public string Name;
            public Vector3 Center, Size;
        }

        public const float Reach = .45f, CollisionThickness = .3125f;

        /// <summary>
        /// collision：全部玩法碰撞；obstacles：所有房屋外壳（墙外的平台不得碰到邻居的墙）。
        /// 返回装饰部件、碰撞块与洞口列表（下沿、上沿、是否放了平台）。
        /// </summary>
        public static (List<FacadePlanner.Part> Parts, List<Ledge> Ledges, List<(float Y0, float Y1, bool Ledged)> Openings)
            Plan(Side side, List<Bounds> collision, List<Bounds> obstacles)
        {
            var parts = new List<FacadePlanner.Part>();
            var ledges = new List<Ledge>();
            var openings = new List<(float, float, bool)>();
            string prefix = side.Right ? "SideR" : "SideL";
            var front = side.Pieces.FirstOrDefault(p => p.Name == prefix + "Front");
            var back = side.Pieces.FirstOrDefault(p => p.Name == prefix + "Back");
            if (front.Name == null || back.Name == null) return (parts, ledges, openings);

            float sign = side.Right ? 1 : -1;
            float outer = front.Center.x + sign * front.Size.x / 2, inner = front.Center.x - sign * front.Size.x / 2;
            float z0 = front.Center.z + front.Size.z / 2, z1 = back.Center.z - back.Size.z / 2;
            float top = front.Center.y + front.Size.y / 2;
            if (z1 - z0 < .5f) return (parts, ledges, openings);

            var gaps = new List<(float, float)>();
            float y = 0;
            foreach (var m in side.Pieces.Where(p => p.Name.StartsWith(prefix + "Mid")).OrderBy(p => p.Center.y - p.Size.y / 2))
            {
                float a = m.Center.y - m.Size.y / 2, b = m.Center.y + m.Size.y / 2;
                if (a - y > .1f) gaps.Add((y, a));
                y = Mathf.Max(y, b);
            }
            if (top - y > .1f) gaps.Add((y, top));

            float zw = z1 - z0, zc = (z0 + z1) / 2;
            float xMin = Mathf.Min(inner, outer), xMax = Mathf.Max(inner, outer);
            foreach (var (y0, y1) in gaps)
            {
                if (y1 - y0 < .8f) continue;

                // 墙外：两条竖向隅石，上沿低于墙顶时加石过梁
                foreach (float z in new[] { z0 - .14f, z1 + .14f })
                    Add(parts, TexelBlock.Shape.Box, new Vector3(.06f, y1 - y0, .28f), new Vector3(outer + sign * .03f, (y0 + y1) / 2, z), "Trim");
                if (y1 < top - .2f)
                    Add(parts, TexelBlock.Shape.Box, new Vector3(.12f, .26f, zw + .6f), new Vector3(outer + sign * .06f, y1 + .13f, zc), "Trim");

                bool ledged = false;
                if (y0 >= .5f)
                {
                    // 下沿须是可站的碰撞面（墙里的碰撞块顶面）
                    var sill = collision.Where(c => Mathf.Abs(c.max.y - y0) < .06f && c.min.x < xMax - .05f && c.max.x > xMin + .05f
                                                    && c.min.z < zc && c.max.z > zc).ToList();
                    if (sill.Count > 0)
                    {
                        float cz0 = Mathf.Max(sill.Min(c => c.min.z), side.Lane.x), cz1 = Mathf.Min(sill.Max(c => c.max.z), side.Lane.y);
                        if (cz1 - cz0 < .6f) { openings.Add((y0, y1, false)); continue; }
                        foreach (bool outside in new[] { true, false })
                        {
                            float face = outside ? outer : inner, dir = outside ? sign : -sign;
                            string ledgeName = $"Ledge_{side.House}_{(side.Right ? "R" : "L")}{y0:0.#}_{(outside ? "Out" : "In")}";
                            if (side.Excluded != null && side.Excluded.Contains(ledgeName)) continue;
                            var center = new Vector3(face + dir * Reach / 2, y0 - CollisionThickness / 2, (cz0 + cz1) / 2);
                            var size = new Vector3(Reach, CollisionThickness, cz1 - cz0);
                            var probe = new Bounds(center, size - new Vector3(.04f, .02f, .02f));
                            if (collision.Any(c => c.Intersects(probe)) || obstacles.Any(o => o.Intersects(probe))) continue;
                            // 已有同高的平台挨着（0.5 米内）就不重复
                            var near = new Bounds(new Vector3(center.x, y0, center.z), new Vector3(Reach + 1f, .2f, size.z));
                            if (collision.Any(c => Mathf.Abs(c.max.y - y0) < .1f && c.Intersects(near) && !(c.max.x > xMin + .05f && c.min.x < xMax - .05f)))
                                continue;

                            ledges.Add(new Ledge
                            {
                                Name = ledgeName,
                                Center = center, Size = size,
                            });
                            ledged = true;
                            float la = Mathf.Max(z0, cz0), lb = Mathf.Min(z1, cz1);
                            if (outside) OutsideLedge(parts, face, dir, y0, la, lb);
                            else InsideLedge(parts, face, dir, y0, la, lb, side.Bare);
                        }
                    }
                }
                openings.Add((y0, y1, ledged));
            }
            return (parts, ledges, openings);
        }

        // 墙外：石压顶（比碰撞薄，上表面齐平），两端各一只两级的阶梯石托
        private static void OutsideLedge(List<FacadePlanner.Part> parts, float face, float dir, float y0, float z0, float z1)
        {
            float w = z1 - z0 - .1f, zc = (z0 + z1) / 2;
            Add(parts, TexelBlock.Shape.Box, new Vector3(Reach + .04f, .16f, w), new Vector3(face + dir * (Reach / 2 - .02f), y0 - .08f, zc), "Trim");
            foreach (float z in new[] { z0 + .25f, z1 - .25f })
            {
                Add(parts, TexelBlock.Shape.Box, new Vector3(.32f, .18f, .26f), new Vector3(face + dir * .16f, y0 - .25f, z), "Trim");
                Add(parts, TexelBlock.Shape.Box, new Vector3(.18f, .16f, .22f), new Vector3(face + dir * .09f, y0 - .42f, z), "Trim");
            }
        }

        // 墙内：木板，下面两只三角托架（竖边贴墙、横边托住木板）
        private static void InsideLedge(List<FacadePlanner.Part> parts, float face, float dir, float y0, float z0, float z1, bool bare)
        {
            float w = z1 - z0 - .1f, zc = (z0 + z1) / 2;
            Add(parts, TexelBlock.Shape.Box, new Vector3(Reach, .08f, w), new Vector3(face + dir * Reach / 2, y0 - .04f, zc), bare ? "Timber" : "WoodDark");
            var corner = dir > 0 ? TexelBlock.Corner.TopLeft : TexelBlock.Corner.TopRight;
            foreach (float z in new[] { z0 + .2f, z1 - .2f })
                Add(parts, TexelBlock.Shape.Wedge, new Vector3(.4f, .3f, .07f), new Vector3(face + dir * .2f, y0 - .08f - .15f, z), "WoodDark", corner);
        }

        private static void Add(List<FacadePlanner.Part> parts, TexelBlock.Shape shape, Vector3 size, Vector3 center, string key,
            TexelBlock.Corner corner = TexelBlock.Corner.BottomRight) =>
            parts.Add(new FacadePlanner.Part { Shape = shape, Size = size, Center = center, Key = key, Corner = corner, Euler = Vector3.zero });
    }
}
