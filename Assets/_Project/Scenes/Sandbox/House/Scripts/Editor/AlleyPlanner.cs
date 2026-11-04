using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 两栋可穿过房屋之间的空隙（纯 C#，世界坐标）。猫活动的那条带子里只能是碰撞或空着，装饰放在带子后面、高过平台或贴着平台后沿：
    /// 悬空的白模平台铺成木平台并加看得见的支撑（离侧墙 1.2 米内用托梁和三角托架插进墙；下面 4.5 米内有东西的立木柱落下去；
    /// 再高的、两边墙够高的从横跨空隙的木梁上吊下来；都不行的立通到地面的脚手架）；
    /// 背景白模：竖条（宽不过 1.2 米、落地、高 4 米以上，可由几段叠成）是一棵树——树干通到最高一段，顶上一团树冠，
    /// 树干挪到猫走的那条路正后方；离树干 4.5 米内的平台就是它的树枝（细树枝外观、顶面与碰撞齐平，离开树干的从树干斜伸出一根枝干托住，细枝与枝梢挂叶团）；其余落地的砌成毛石墩，悬空的做成木箱并立柱；
    /// 带子后面：空隙尽头一道矮院墙（有的带门），地面杂物、雨水管、墙上煤气灯，横跨空隙的晾衣绳与衣物（没有进深时挂在平台之上），院墙前的树。
    /// </summary>
    public static class AlleyPlanner
    {
        public struct Input
        {
            public string Name;
            public float X0, X1;                // 左邻居右侧墙外表面、右邻居左侧墙外表面
            public float BandFront, BandBack;   // 猫活动的带子（z）
            public float BackLeft, BackRight;   // 两栋侧墙的后端（z）
            public List<Bounds> Walls;          // 两栋的侧墙分段
            public List<InteriorPlanner.Block> Blocks;   // 空隙附近的碰撞；Visible 为要装饰的白模平台
            public List<Bounds> Backdrop;       // 空隙里没有碰撞的背景白模（[Environment]/Background）
            public System.Func<float, float> LaneBack;   // x 处猫走的那条路的后沿（z）：树干挪到它正后方
        }

        private static readonly (string Key, float W, float H)[] Clothes =
        {
            ("ClothShirt", .56f, .59f), ("ClothTrousers", .41f, .84f), ("ClothSheet", .88f, 1f),
            ("ClothApron", .44f, .56f), ("ClothSocks", .22f, .31f), ("ClothDress", .5f, .94f),
        };

        // 现有树精灵（32 px/m）：键、宽、高
        private static readonly (string Key, float W, float H)[] Trees =
        {
            ("Tree1", 82 / 32f, 128 / 32f), ("Tree2", 58 / 32f, 136 / 32f), ("Tree3", 70 / 32f, 132 / 32f),
            ("Tree4", 64 / 32f, 100 / 32f), ("Tree5", 64 / 32f, 64 / 32f),
        };

        public static List<FacadePlanner.Part> Plan(Input input) => new Builder(input).Build();

        private sealed class Builder
        {
            private readonly Input _in;
            private readonly System.Random _random;
            private readonly List<FacadePlanner.Part> _parts = new();
            private readonly List<Bounds> _collision = new();  // 碰撞（各向外扩 5 厘米，杂物与绳用）
            private readonly List<Bounds> _hard = new();       // 碰撞原尺寸：贴着碰撞的支撑用
            private readonly List<Bounds> _solid = new();      // 碰撞、墙与已摆的东西
            private readonly float _w, _cx, _yard;            // _yard：院墙正面的 z
            private readonly Bounds? _trunk;                  // 空隙里的树干（由竖条背景白模得出）
            private readonly List<Bounds> _trunkParts = new();

            // 叶团（32 px/m）：键、宽、高
            private static readonly (string Key, float W, float H)[] Leaves =
                { ("LeavesA", 96 / 32f, 64 / 32f), ("LeavesB", 56 / 32f, 38 / 32f), ("LeavesC", 32 / 32f, 22 / 32f) };

            public Builder(Input input)
            {
                _in = input;
                _random = new System.Random(FacadePlanner.StableHash(input.Name + "/alley"));
                _w = input.X1 - input.X0;
                _cx = (input.X0 + input.X1) / 2;
                _yard = Mathf.Max(Mathf.Min(input.BackLeft, input.BackRight), input.BandBack + 1.5f);
                foreach (var b in input.Blocks)
                {
                    _collision.Add(new Bounds(b.Center, b.Size + Vector3.one * .1f));
                    _hard.Add(new Bounds(b.Center, b.Size));
                }
                _solid.AddRange(_collision);
                _solid.AddRange(input.Walls);
                if (input.Backdrop != null) _solid.AddRange(input.Backdrop);

                // 竖条：x 范围相互重叠的窄背景块归为一组，有落地的一段且最高到 4 米以上的就是树干
                var narrow = (input.Backdrop ?? new List<Bounds>()).Where(b => b.size.x <= 1.2f).ToList();
                foreach (var seed in narrow.Where(b => b.min.y <= .1f))
                {
                    var group = narrow.Where(b => b.min.x < seed.max.x - .05f && b.max.x > seed.min.x + .05f).ToList();
                    float top = group.Max(b => b.max.y);
                    if (top < 4f || (_trunk.HasValue && _trunk.Value.max.y >= top)) continue;
                    float x0 = group.Min(b => b.min.x), x1 = group.Max(b => b.max.x), z0 = group.Min(b => b.min.z), z1 = group.Max(b => b.max.z);
                    _trunk = new Bounds(new Vector3((x0 + x1) / 2, top / 2, (z0 + z1) / 2), new Vector3(x1 - x0, top, z1 - z0));
                    _trunkParts.Clear();
                    _trunkParts.AddRange(group);
                }

                // 背景块没有碰撞，可以挪：树干挪到猫走的那条路（及与它相交的树枝）的正后方，树枝从树干左右横伸出去
                if (_trunk.HasValue && input.LaneBack != null)
                {
                    var t = _trunk.Value;
                    float back = input.LaneBack(t.center.x);
                    foreach (var b in input.Blocks)
                        if (b.Visible && b.Center.x - b.Size.x / 2 < t.max.x && b.Center.x + b.Size.x / 2 > t.min.x)
                            back = Mathf.Max(back, b.Center.z + b.Size.z / 2);
                    float depth = Mathf.Max(t.size.z, .6f);
                    _trunk = new Bounds(new Vector3(t.center.x, t.center.y, back + .05f + depth / 2), new Vector3(t.size.x, t.size.y, depth));
                    foreach (var part in _trunkParts) _solid.Remove(part);
                }
            }

            private bool Chance(double p) => _random.NextDouble() < p;
            private float Range(float a, float b) => a + (float)_random.NextDouble() * (b - a);

            public List<FacadePlanner.Part> Build()
            {
                if (_trunk.HasValue) Trunk(_trunk.Value);
                foreach (var b in _in.Blocks.Where(b => b.Visible && b.Shape == TexelBlock.Shape.Box).OrderBy(b => b.Center.y))
                {
                    if (_trunk.HasValue && Branch(b, _trunk.Value)) continue;
                    Dress(b);
                }
                if (_in.Backdrop != null)
                    foreach (var b in _in.Backdrop.Where(b => !_trunkParts.Contains(b)).OrderBy(b => b.min.y)) Backdrop(b);
                if (_w < .3f) return _parts;
                YardWall();
                Pipes();
                Lamp();
                Laundry();
                Clutter();
                Tree();
                return _parts;
            }

            // ---------- 白模平台 ----------

            private void Dress(InteriorPlanner.Block b)
            {
                Vector3 c = b.Center, s = b.Size;
                float bottom = c.y - s.y / 2, top = c.y + s.y / 2, xa = c.x - s.x / 2, xb = c.x + s.x / 2;
                float zf = c.z - s.z / 2, zb = c.z + s.z / 2;
                if (s.y > .4f)
                {
                    if (bottom <= .1f)
                    {
                        Box(s, c, "AshlarSide");
                        Box(new Vector3(s.x + .06f, .08f, s.z + .06f), new Vector3(c.x, top - .04f, c.z), "Trim");
                        return;
                    }
                    Box(s, c, "WoodDark");
                }
                else Box(s, c, "Timber");
                foreach (float edge in new[] { zf + .04f, zb - .04f })
                    Box(new Vector3(s.x, .12f, .08f), new Vector3(c.x, bottom - .06f, edge), "WoodDark");

                var zs = new[] { zf + .35f, zb - .35f };
                bool held = false;
                foreach (var (left, dist, wallX, dir) in new[] { (true, xa - _in.X0, _in.X0, 1f), (false, _in.X1 - xb, _in.X1, -1f) })
                {
                    if (dist > 1.2f || dist < -.05f || !zs.All(z => WallAt(left, bottom - .5f, z))) continue;
                    float joist = dist > .05f ? .12f : 0;
                    foreach (float z in zs)
                    {
                        if (joist > 0) Solid(new Vector3(dist, .12f, .1f), new Vector3(wallX + dir * dist / 2, bottom - .06f, z), "WoodDark");
                        for (float d = Mathf.Clamp(dist + .6f, .6f, 1.4f); d >= .4f; d -= .2f)
                        {
                            float h = d * .75f;
                            var center = new Vector3(wallX + dir * d / 2, bottom - joist - h / 2, z);
                            var size = new Vector3(d, h, .1f);
                            if (_hard.Any(o => o.Intersects(new Bounds(center, size - Vector3.one * .04f)))) continue;
                            Add(TexelBlock.Shape.Wedge, size, center, "WoodDark", left ? TexelBlock.Corner.TopLeft : TexelBlock.Corner.TopRight, Vector3.zero);
                            _solid.Add(new Bounds(center, size));
                            break;
                        }
                    }
                    held = true;
                }
                if (held) return;

                float postZ = zb - .12f;
                var xs = s.x < .8f ? new[] { c.x } : new[] { xa + .1f, xb - .1f };
                float drop = bottom - xs.Max(x => Below(x, postZ, bottom));
                if (drop > 4.5f && Hang(c, s)) return;
                Posts(xs, postZ, bottom);
            }

            // 从平台后沿两角立木柱，落到下面最近的碰撞或地面；两根柱之间较高时加斜撑，每 2.5 米一道横档
            private void Posts(float[] xs, float z, float bottom)
            {
                float lowest = bottom;
                int placed = 0;
                foreach (float x in xs)
                {
                    float below = Below(x, z, bottom), h = bottom - .12f - below;
                    if (h < .2f || !Solid(new Vector3(.12f, h, .12f), new Vector3(x, below + h / 2, z), "WoodDark")) continue;
                    lowest = Mathf.Min(lowest, below);
                    placed++;
                }
                if (xs.Length < 2 || placed < 2) return;   // 横档与斜撑只加在两根柱都立起来的时候
                float span = xs[1] - xs[0];
                for (float y = bottom - 2.5f; y > lowest + .6f; y -= 2.5f)
                    Rail(new Vector3(span, .1f, .06f), new Vector3((xs[0] + xs[1]) / 2, y, z - .08f), 0);
                float rise = Mathf.Min(bottom - lowest - .4f, span * 1.2f);
                if (rise > 1.2f)
                {
                    float len = Mathf.Sqrt(span * span + rise * rise), angle = Mathf.Atan2(rise, span) * Mathf.Rad2Deg;
                    Rail(new Vector3(len, .08f, .05f), new Vector3((xs[0] + xs[1]) / 2, bottom - .2f - rise / 2, z - .08f), Chance(.5) ? angle : -angle);
                }
            }

            // 两边墙在平台上方都够高：横跨空隙一根木梁，两根吊绳拉住平台（前后沿各一组，前沿没有墙就只吊后沿）
            private bool Hang(Vector3 c, Vector3 s)
            {
                float top = c.y + s.y / 2, y = top + 1.7f;
                bool any = false;
                foreach (float z in new[] { c.z + s.z / 2 - .15f, c.z - s.z / 2 + .15f })
                {
                    if (!WallAt(true, y, z) || !WallAt(false, y, z)) continue;
                    var beam = new Bounds(new Vector3(_cx, y, z), new Vector3(_w, .2f, .14f));
                    if (_hard.Any(o => o.Intersects(beam))) continue;
                    Box(beam.size, beam.center, "WoodDark");
                    _solid.Add(beam);
                    foreach (float x in new[] { c.x - s.x / 2 + .15f, c.x + s.x / 2 - .15f })
                        Box(new Vector3(.04f, y - top - .1f, .04f), new Vector3(x, (top + y - .1f) / 2, z), "Pipe");
                    any = true;
                }
                return any;
            }

            // x、z 处、bottom 以下最近的碰撞顶面；没有就是地面
            private float Below(float x, float z, float bottom) =>
                _hard.Concat(_in.Backdrop ?? new List<Bounds>())
                    .Where(o => o.max.y < bottom - .05f && o.min.x < x && o.max.x > x && o.min.z < z && o.max.z > z)
                    .Select(o => o.max.y).DefaultIfEmpty(0).Max();

            // 背景白模（没有碰撞，在带子后面）：落地的砌成毛石墩加石压顶，悬空的做成木箱，从背后立木柱落下去
            private void Backdrop(Bounds b)
            {
                if (b.min.y <= .1f)
                {
                    Box(b.size, b.center, "Rubble");
                    Box(new Vector3(b.size.x + .08f, .1f, b.size.z + .08f), new Vector3(b.center.x, b.max.y + .05f, b.center.z), "Trim");
                    return;
                }
                Box(b.size, b.center, "Timber");
                foreach (float edge in new[] { b.min.y + .06f, b.max.y - .06f })
                    Box(new Vector3(b.size.x + .04f, .12f, b.size.z + .04f), new Vector3(b.center.x, edge, b.center.z), "WoodDark");
                float z = b.max.z + .08f;
                foreach (float x in b.size.x < .8f ? new[] { b.center.x } : new[] { b.min.x + .1f, b.max.x - .1f })
                {
                    float below = Below(x, b.center.z, b.min.y), h = b.max.y - below;
                    if (h > .2f) Box(new Vector3(.12f, h, .12f), new Vector3(x, below + h / 2, z), "WoodDark");
                }
            }

            private bool WallAt(bool left, float y, float z)
            {
                var p = new Vector3(left ? _in.X0 - .1f : _in.X1 + .1f, y, z);
                return _in.Walls.Any(w => w.Contains(p));
            }

            private float WallTop(bool left, float z)
            {
                var hits = _in.Walls.Where(w => w.min.x - .15f < (left ? _in.X0 - .1f : _in.X1 + .1f) && w.max.x + .15f > (left ? _in.X0 - .1f : _in.X1 + .1f)
                                                && w.min.z < z && w.max.z > z && w.min.y < .1f).ToList();
                return hits.Count == 0 ? 0 : hits.Max(w => w.max.y);
            }

            // ---------- 空隙里的树 ----------

            // 树干：竖条整段包成树皮（几段之间的空当补齐），根部两侧外撇；顶上一团树冠，树干两侧零星几团叶，
            // 叶团都在树干背面之后（猫活动的带子后面），挡不住平台
            private void Trunk(Bounds t)
            {
                float d = t.size.z, cz = t.center.z, top = t.max.y;
                Box(new Vector3(t.size.x, top, d), new Vector3(t.center.x, top / 2, cz), "Bark");
                Add(TexelBlock.Shape.Wedge, new Vector3(.45f, .7f, d), new Vector3(t.min.x - .225f, .35f, cz), "Bark", TexelBlock.Corner.BottomRight, Vector3.zero);
                Add(TexelBlock.Shape.Wedge, new Vector3(.45f, .7f, d), new Vector3(t.max.x + .225f, .35f, cz), "Bark", TexelBlock.Corner.BottomLeft, Vector3.zero);
                _solid.Add(new Bounds(t.center, t.size + new Vector3(.9f, 0, 0)));

                float z = t.max.z + .08f;
                Leaf(0, t.center.x + Range(-.3f, .3f), top + .55f, z + .5f);
                Leaf(0, t.center.x + Range(-.4f, .4f), top + .2f, z);
                Leaf(1, t.center.x - 1.3f, top - .35f, z + .15f);
                Leaf(1, t.center.x + 1.4f, top - .15f, z + .25f);
                Leaf(2, t.center.x + Range(-.5f, .5f), top + 1.45f, z + .1f);
                for (float y = 3f; y < top - 2f; y += Range(2.2f, 3.4f))
                    Leaf(Chance(.5) ? 1 : 2, t.center.x + (Chance(.5) ? -1 : 1) * Range(.6f, 1.1f), y, z + Range(.05f, .3f));
            }

            // 树枝：离树干 4.5 米内的平台。看得见的是一根细树枝：顶面与碰撞齐平、前后 0.75 米深（猫只在中间那条路上），
            // 下面一道楔形收细（靠树干粗、枝梢细）；穿过树干的在树干处加一圈树瘤，离开树干的从树干下方斜伸出一根更细的枝干托住；
            // 枝的后侧斜出一两根细枝挂叶团，枝梢下挂一团叶，叶团都在路的后面或平台下面，不压住踩的那一面
            private bool Branch(InteriorPlanner.Block b, Bounds t)
            {
                Vector3 c = b.Center, s = b.Size;
                if (s.y > .4f) return false;
                float bottom = c.y - s.y / 2, top = c.y + s.y / 2, xa = c.x - s.x / 2, xb = c.x + s.x / 2;
                float gap = Mathf.Max(t.min.x - xb, xa - t.max.x, 0);
                if (gap > 4.5f || bottom > t.max.y + 1f) return false;

                float d = Mathf.Min(.75f, s.z), zc = c.z, back = c.z + s.z / 2;
                float dir = c.x >= t.center.x ? 1 : -1;
                bool through = gap <= .05f;
                if (!through)
                {
                    float face = dir > 0 ? t.max.x : t.min.x, end = dir > 0 ? xa + Mathf.Min(.6f, s.x / 2) : xb - Mathf.Min(.6f, s.x / 2);
                    float dx = Mathf.Abs(end - face), rise = Mathf.Clamp(dx * .7f, .5f, 2.2f);
                    // 枝干在树干的进深里斜伸出来，到平台下方再折向前接住树枝
                    float zt = t.center.z, yEnd = top - .3f;
                    float len = Mathf.Sqrt(dx * dx + rise * rise), angle = dir * Mathf.Atan2(rise, dx) * Mathf.Rad2Deg;
                    var center = new Vector3((face + end) / 2, yEnd - .1f - rise / 2, zt);
                    var probe = new Bounds(center, new Vector3(dx * .7f, rise * .7f, .25f));
                    var knee = new Bounds(new Vector3(end, yEnd - .1f, (zc + zt) / 2), new Vector3(.22f, .2f, zt - zc + .15f));
                    if (_hard.Any(o => o.Intersects(probe) || o.Intersects(new Bounds(knee.center, knee.size - Vector3.one * .04f)))) return false;   // 会碰到别的碰撞：照普通平台处理
                    Add(TexelBlock.Shape.Box, new Vector3(len + .15f, .22f, .3f), center, "Bark", TexelBlock.Corner.BottomRight, new Vector3(0, 0, angle));
                    Box(knee.size, knee.center, "Bark");
                    _solid.Add(new Bounds(center, new Vector3(dx, rise + .2f, .3f)));
                    _solid.Add(knee);
                }

                // 树枝：上半是平的（踩的那一面），下半一道楔形收细
                Box(new Vector3(s.x, .2f, d), new Vector3(c.x, top - .1f, zc), "Bark");
                var thick = through ? new[] { (xa, t.center.x), (t.center.x, xb) } : new[] { dir > 0 ? (xa, xb) : (xb, xa) };
                foreach (var (from, to) in thick.Select(p => through ? (p.Item1 < t.center.x ? (p.Item2, p.Item1) : (p.Item1, p.Item2)) : p))
                {
                    float w = Mathf.Abs(to - from);
                    if (w < .1f) continue;
                    // 粗的一端（from）在上方贴着平的那半：粗端在左用 TopLeft，在右用 TopRight
                    Add(TexelBlock.Shape.Wedge, new Vector3(w, .2f, d * .85f), new Vector3((from + to) / 2, top - .3f, zc), "Bark",
                        from < to ? TexelBlock.Corner.TopLeft : TexelBlock.Corner.TopRight, Vector3.zero);
                }
                if (through)
                {
                    var collar = new Bounds(new Vector3(t.center.x, top - .25f, t.center.z), new Vector3(t.size.x + .2f, .3f, t.size.z + .2f));
                    if (!_hard.Any(o => o.Intersects(new Bounds(collar.center, collar.size - Vector3.one * .04f)))) Box(collar.size, collar.center, "Bark");
                }
                _solid.Add(new Bounds(new Vector3(c.x, top - .2f, zc), new Vector3(s.x, .4f, d)));

                // 细枝：从树枝后侧斜向后上方伸出，梢头一团叶（在路的后面）
                for (int i = s.x > 2.5f ? 2 : 1; i > 0; i--)
                {
                    float x = Range(xa + .3f, xb - .3f);
                    if (Mathf.Abs(x - t.center.x) < t.size.x / 2 + .3f) continue;
                    float theta = Range(35, 55), len = Range(.6f, .95f);
                    var up = new Vector3(0, Mathf.Cos(theta * Mathf.Deg2Rad), Mathf.Sin(theta * Mathf.Deg2Rad));
                    var root = new Vector3(x, top - .1f, zc + d / 2 - .05f);
                    Add(TexelBlock.Shape.Box, new Vector3(.07f, len, .07f), root + up * len / 2, "Bark", TexelBlock.Corner.BottomRight, new Vector3(theta, 0, 0));
                    var tipPoint = root + up * len;
                    Leaf(Chance(.5) ? 1 : 2, x, tipPoint.y + .1f, Mathf.Max(tipPoint.z, back + .1f));
                }

                float tip = dir > 0 ? xb : xa;
                int kind = Chance(.6) ? 1 : 2;
                var (_, lw, lh) = Leaves[kind];
                Leaf(kind, tip - dir * lw * .3f, top - .3f - lh / 2, zc + .25f);
                return true;
            }

            private void Leaf(int kind, float x, float y, float z)
            {
                var (key, w, h) = Leaves[kind];
                x = Mathf.Clamp(x, _in.X0 + Mathf.Min(w / 2, _w / 2) - .3f, _in.X1 - Mathf.Min(w / 2, _w / 2) + .3f);
                Box(new Vector3(w, h, .02f), new Vector3(x, y, z), key);
            }

            // ---------- 带子后面 ----------

            // 空隙尽头的矮院墙（毛石、石压顶），宽的有一扇木门
            private void YardWall()
            {
                float h = 2.6f, z = _yard + .175f;
                Box(new Vector3(_w, h, .35f), new Vector3(_cx, h / 2, z), "Rubble");
                Box(new Vector3(_w, .1f, .45f), new Vector3(_cx, h + .05f, z), "Trim");
                _solid.Add(new Bounds(new Vector3(_cx, h / 2, z), new Vector3(_w, h, .35f)));
                if (_w >= 3.5f && Chance(.6))
                {
                    float x = Range(_in.X0 + 1f, _in.X1 - 1f);
                    Box(new Vector3(1.1f, 2.05f, .06f), new Vector3(x, 1.025f, _yard - .03f), "Timber");
                    Box(new Vector3(1.3f, .14f, .1f), new Vector3(x, 2.12f, _yard - .05f), "WoodDark");
                }
            }

            // 两侧墙上的雨水管：在带子后面、侧墙还在的地方，从地面通到墙顶
            private void Pipes()
            {
                foreach (var (left, back) in new[] { (true, _in.BackLeft), (false, _in.BackRight) })
                {
                    float za = _in.BandBack + .3f, zb = Mathf.Min(back, _yard) - .25f;
                    if (zb < za || !Chance(.65)) continue;
                    float z = Range(za, zb), top = WallTop(left, z);
                    if (top < 2f) continue;
                    float x = left ? _in.X0 + .07f : _in.X1 - .07f;
                    Box(new Vector3(.1f, top, .1f), new Vector3(x, top / 2, z), "Pipe");
                    _solid.Add(new Bounds(new Vector3(x, top / 2, z), new Vector3(.14f, top, .14f)));
                }
            }

            // 一侧墙上一盏煤气灯，挑出在带子后沿
            private void Lamp()
            {
                if (_w < 2f || !Chance(.55)) return;
                bool left = Chance(.5);
                float y = Range(2.8f, 3.6f), z = _in.BandBack + .35f;
                if (!WallAt(left, y, z)) return;
                float dir = left ? 1 : -1, x = left ? _in.X0 : _in.X1;
                var bounds = new Bounds(new Vector3(x + dir * .25f, y, z), new Vector3(.5f, .6f, .3f));
                if (_solid.Any(o => o.Intersects(bounds))) return;
                Box(new Vector3(.4f, .04f, .04f), new Vector3(x + dir * .2f, y + .22f, z), "Pipe");
                Box(new Vector3(.2f, .3f, .2f), new Vector3(x + dir * .38f, y, z), "Lamp");
                _solid.Add(bounds);
            }

            // 横跨空隙的晾衣绳：两端挂在两侧墙上（墙在才挂），绳下挂一排衣物。带子后面有进深时挂在后面；
            // 没有进深的挂在带子后半段、空隙里最高的碰撞之上 2.2 米以上（猫够不着）
            private void Laundry()
            {
                if (_w < 2.5f) return;
                float za = _in.BandBack + .4f, zb = Mathf.Min(Mathf.Min(_in.BackLeft, _in.BackRight), _yard) - .3f;
                float floor = 3f;
                if (zb < za)
                {
                    za = _in.BandBack - 1.2f;
                    zb = _in.BandBack - .2f;
                    floor = _hard.Where(o => o.center.x > _in.X0 && o.center.x < _in.X1)
                        .Select(o => o.max.y).DefaultIfEmpty(0).Max() + 2.2f;
                }
                float ceiling = Mathf.Min(WallTop(true, (za + zb) / 2), WallTop(false, (za + zb) / 2)) - .8f;
                for (int n = _random.Next(1, 4), tries = 0; n > 0 && tries < 16; tries++)
                {
                    if (ceiling < floor + .2f) return;
                    float y = Range(floor, ceiling), z = Range(za, zb);
                    var bounds = new Bounds(new Vector3(_cx, y - .5f, z), new Vector3(_w - .1f, 1.1f, .2f));
                    if (!WallAt(true, y, z) || !WallAt(false, y, z) || _solid.Any(o => o.Intersects(bounds))) continue;
                    Box(new Vector3(_w, .02f, .02f), new Vector3(_cx, y, z), "Pipe");
                    foreach (var (x, dir) in new[] { (_in.X0, 1f), (_in.X1, -1f) })
                        Box(new Vector3(.12f, .05f, .05f), new Vector3(x + dir * .06f, y, z), "Pipe");
                    for (float x = _in.X0 + Range(.2f, .5f); ;)
                    {
                        var (key, w, h) = Clothes[_random.Next(Clothes.Length)];
                        if (x + w > _in.X1 - .2f) break;
                        if (Chance(.85)) Box(new Vector3(w, h, .02f), new Vector3(x + w / 2, y - .015f - h / 2, z), key);
                        x += w + Range(.08f, .45f);
                    }
                    _solid.Add(bounds);
                    n--;
                }
            }

            // 地面杂物：木桶、板条箱、灰箱、靠墙的木板，沿院墙与侧墙放
            private void Clutter()
            {
                float za = _in.BandBack + .25f;
                if (_yard - za < .5f || _w < 1.2f) return;
                for (int n = _random.Next(2, 5), tries = 0; n > 0 && tries < 16; tries++)
                {
                    int kind = _random.Next(4);
                    var size = kind switch
                    {
                        0 => new Vector3(.55f, .85f, .55f),
                        1 => new Vector3(.78f, .78f, .78f),
                        2 => new Vector3(.6f, .72f, .55f),
                        _ => new Vector3(.3f, 1.9f, .25f),
                    };
                    if (size.x > _w - .3f || size.z > _yard - za) continue;
                    float x = Range(_in.X0 + .1f + size.x / 2, _in.X1 - .1f - size.x / 2);
                    float z = Chance(.6) ? _yard - .05f - size.z / 2 : Range(za + size.z / 2, _yard - .05f - size.z / 2);
                    var bounds = new Bounds(new Vector3(x, size.y / 2, z), size);
                    if (_solid.Any(o => o.Intersects(bounds))) continue;
                    switch (kind)
                    {
                        case 0:
                            Box(size, bounds.center, "WoodDark");
                            break;
                        case 1:
                            Box(size, bounds.center, "Timber");
                            if (Chance(.5)) Box(size * .9f, bounds.center + new Vector3(Range(-.05f, .05f), size.y * .95f, 0), "Timber");
                            break;
                        case 2:
                            Box(size, bounds.center, "WoodBlack");
                            Box(new Vector3(size.x + .06f, .05f, size.z + .06f), new Vector3(x, size.y + .025f, z), "Pipe");
                            break;
                        default:
                            Add(TexelBlock.Shape.Box, new Vector3(.3f, 1.9f, .04f), new Vector3(x, .93f, _yard - .2f), "Timber", TexelBlock.Corner.BottomRight,
                                new Vector3(-6, 0, Range(-8, 8)));
                            break;
                    }
                    _solid.Add(new Bounds(bounds.center, bounds.size + new Vector3(0, size.y, 0)));
                    n--;
                }
            }

            // 院墙前一棵树（宽度放得下才种），宽空隙在院墙后再种一棵，只露出树冠
            private void Tree()
            {
                float za = _in.BandBack + .5f;
                if (_yard - za < .5f) return;
                var fits = Trees.Where(t => t.W <= _w - .3f).ToList();
                if (fits.Count == 0) return;
                var (key, w, h) = fits[_random.Next(fits.Count)];
                float x = Range(_in.X0 + w / 2 + .1f, _in.X1 - w / 2 - .1f);
                if (!_trunk.HasValue) Box(new Vector3(w, h, .02f), new Vector3(x, h / 2, _yard - .3f), key);   // 已有大树的空隙院墙前不再种
                if (_w >= 4f && Chance(.6))
                {
                    var tall = Trees.Where(t => t.H >= 3.8f && t.W <= _w - .3f).ToList();
                    if (tall.Count == 0) return;
                    var (k2, w2, h2) = tall[_random.Next(tall.Count)];
                    float x2 = Range(_in.X0 + w2 / 2 + .1f, _in.X1 - w2 / 2 - .1f);
                    Box(new Vector3(w2, h2, .02f), new Vector3(x2, h2 / 2, _yard + 1.2f), k2);
                }
            }

            // ---------- 部件 ----------

            private bool Solid(Vector3 size, Vector3 center, string key)
            {
                if (_hard.Any(o => o.Intersects(new Bounds(center, size - Vector3.one * .04f)))) return false;
                Box(size, center, key);
                _solid.Add(new Bounds(center, size));
                return true;
            }

            private void Rail(Vector3 size, Vector3 center, float angle)
            {
                var probe = new Bounds(center, new Vector3(size.x * .9f, Mathf.Abs(Mathf.Sin(angle * Mathf.Deg2Rad)) * size.x * .9f + .05f, .05f));
                if (_hard.Any(o => o.Intersects(probe))) return;
                Add(TexelBlock.Shape.Box, size, center, "WoodDark", TexelBlock.Corner.BottomRight, new Vector3(0, 0, angle));
            }

            private void Box(Vector3 size, Vector3 center, string key)
            {
                float bottom = center.y - size.y / 2;
                if (bottom < 0)
                {
                    size.y += bottom;
                    center.y -= bottom / 2;
                }
                Add(TexelBlock.Shape.Box, size, center, key, TexelBlock.Corner.BottomRight, Vector3.zero);
            }

            private void Add(TexelBlock.Shape shape, Vector3 size, Vector3 center, string key, TexelBlock.Corner corner, Vector3 euler)
            {
                if (size.x <= .001f || size.y <= .001f || size.z <= .001f) return;
                _parts.Add(new FacadePlanner.Part { Shape = shape, Size = size, Center = center, Key = key, Corner = corner, Euler = euler });
            }
        }
    }
}
