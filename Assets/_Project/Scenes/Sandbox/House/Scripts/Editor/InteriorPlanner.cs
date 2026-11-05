using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 可穿过房屋的室内规划（纯 C#，不访问场景），坐标与 FacadePlanner 的本地坐标相同（x 居中，y 自地面，前为 -z）。
    /// 室内分两部分：猫活动的碰撞带是通高的"楼梯井"，不铺楼板，平台与墙块就是它的结构，每一块都有看得见的支撑
    /// （托架、托梁插进隔墙或侧墙；落地的墙块砌成石墙垛）；碰撞带后沿砌一道隔墙，楼层只体现在这道墙上（楼板线、门洞、窗洞），
    /// 透过洞口看到后面各层的房间（楼板、墙纸、靠后墙的家具）。后面没有进深的房屋，后墙就是隔墙，门窗画在墙上。碰撞一律不动。
    /// 横向平台当成一段楼层走廊（Corridor）：楼板梁、墙上的楼板线与踢脚、门框、带门框的房门、壁灯、衣钩与猫身后的杂物堆。
    /// </summary>
    public static class InteriorPlanner
    {
        public struct Block
        {
            public TexelBlock.Shape Shape;
            public Vector3 Center, Size;
            public bool Visible;      // 灰盒可见（埋在外墙里的不装饰）
        }

        public struct Input
        {
            public string Name;
            public HouseType Type;
            public float X0, X1;            // 侧墙内表面
            public float Front, Back;       // 前墙、后墙内表面
            public float Top;               // 室内顶
            public float PathZ;             // 游戏平面
            public Vector2 Band;            // 碰撞带 z 范围
            public List<float> Levels;      // 各层地面（含 0），最后一项为墙顶
            public List<Block> Blocks;
            public List<(Vector3 Center, Vector3 Size)> SideWalls;
            public Vector2? TalkWindow;     // 对话用的窗：在内墙上离这个位置（x、y）最近的空处开一扇亮着的窗
            public List<Vector3> TalkWindows;   // 输出：开出来的窗的中心
        }

        private const float PlatformThickness = .4f, PartitionThickness = .2f, MinRoomDepth = 1.2f;

        public static List<FacadePlanner.Part> Plan(Input input) => new Builder(input).Build();

        /// <summary>同上，另返回室内灯光的位置（本地坐标）：走廊上的壁灯处，没有壁灯的走廊在平台上方靠墙处，照亮跳跃平台。</summary>
        public static List<FacadePlanner.Part> Plan(Input input, List<Vector3> lights)
        {
            var builder = new Builder(input);
            var parts = builder.Build();
            lights.AddRange(builder.Lights);
            return parts;
        }

        private sealed class Builder
        {
            private readonly Input _in;
            private readonly System.Random _random;
            private readonly List<FacadePlanner.Part> _parts = new();
            private readonly List<Bounds> _solid = new();     // 碰撞与已摆的东西：后放的不得与之相交
            private readonly System.Random _extra;            // 走廊装饰用的另一路随机数
            private readonly List<Rect> _reserved = new();    // 墙面上走廊的门（x、y）：隔墙门窗洞与楼板线避开
            private readonly List<Rect> _openings = new();    // 向内开、看得到房间的门：隔墙在这里打通
            public readonly List<Vector3> Lights = new();     // 室内灯光（本地坐标）
            private readonly List<Rect> _partitionHoles = new();   // 隔墙上的门窗洞：对话窗不能开在洞上
            private readonly float _w, _cx, _wall;            // _wall：楼梯井的后墙面（隔墙正面，或没有房间时的后墙）
            private readonly bool _bare, _rooms;
            private readonly string _shaft;

            public Builder(Input input)
            {
                _in = input;
                _random = new System.Random(FacadePlanner.StableHash(input.Name + "/interior"));
                _extra = new System.Random(FacadePlanner.StableHash(input.Name + "/corridor"));
                _w = input.X1 - input.X0;
                _cx = (input.X0 + input.X1) / 2;
                _bare = input.Type == HouseType.Warehouse;
                _wall = Mathf.Min(input.Band.y, input.Back);
                _rooms = input.Back - (_wall + PartitionThickness) >= MinRoomDepth;
                if (!_rooms) _wall = input.Back;
                _shaft = _bare ? "AshlarSide" : Pick("IntPlaster", "IntPlaster", "IntPaperA", "IntPaperB", "IntPaperC");
                foreach (var b in input.Blocks) _solid.Add(new Bounds(b.Center, b.Size + Vector3.one * .1f));
            }

            private bool Chance(double p) => _random.NextDouble() < p;
            private float Range(float a, float b) => a + (float)_random.NextDouble() * (b - a);
            private T Pick<T>(params T[] items) => items[_random.Next(items.Length)];
            private bool Shop => _in.Type is HouseType.ShopDwelling or HouseType.PublicHouse or HouseType.Undertaker;
            private IEnumerable<(int Index, float Y0, float Y1)> Storeys()
            {
                var l = _in.Levels;
                for (int s = 0; s + 1 < l.Count; s++)
                {
                    float y0 = l[s], y1 = Mathf.Min(l[s + 1], _in.Top);
                    if (y1 - y0 >= 1.2f) yield return (s, y0, y1);
                }
            }

            public List<FacadePlanner.Part> Build()
            {
                Box(new Vector3(_w, .02f, _in.Back - _in.Front), new Vector3(_cx, .01f, (_in.Front + _in.Back) / 2), _bare ? "Patch" : "IntFloor");
                DressBlocks();
                ShaftWalls();
                if (_rooms) Rooms();
                else BackWallStoreys();
                TalkWindow();
                ShaftGround();
                ShaftLamps();
                CeilingBeams();
                return _parts;
            }

            // ---------- 楼梯井 ----------

            // 对话用的窗：内墙上离目标最近、不压平台、门和洞口的地方，透光的窗加窗台和窗楣
            private void TalkWindow()
            {
                if (_in.TalkWindow is not { } target || _in.TalkWindows == null) return;
                const float w = 1f, h = 1.2f;
                Vector2? best = null;
                float bestDistance = float.MaxValue;
                for (float x = _in.X0 + w / 2 + .3f; x <= _in.X1 - w / 2 - .3f; x += .25f)
                for (float y = Mathf.Max(.9f, target.y - 3); y <= Mathf.Min(_in.Top - 1f, target.y + 3); y += .25f)
                {
                    var rect = new Rect(x - w / 2 - .15f, y - h / 2 - .15f, w + .3f, h + .3f);
                    if (_reserved.Concat(_openings).Concat(_partitionHoles).Any(r => r.Overlaps(rect))) continue;
                    if (_solid.Any(o => o.Intersects(new Bounds(new Vector3(x, y, _wall - .12f), new Vector3(rect.width, rect.height, .2f))))) continue;
                    float distance = Vector2.Distance(new Vector2(x, y), target);
                    if (distance >= bestDistance) continue;
                    bestDistance = distance;
                    best = new Vector2(x, y);
                }
                if (best is not { } at) return;
                Box(new Vector3(w, h, .04f), new Vector3(at.x, at.y, _wall - .09f), "WindowGlow");
                Box(new Vector3(w + .2f, .08f, .14f), new Vector3(at.x, at.y - h / 2 - .04f, _wall - .07f), "WoodDark");
                Box(new Vector3(w + .2f, .1f, .14f), new Vector3(at.x, at.y + h / 2 + .05f, _wall - .07f), "WoodDark");
                _reserved.Add(new Rect(at.x - w / 2 - .1f, at.y - h / 2 - .1f, w + .2f, h + .2f));
                _solid.Add(new Bounds(new Vector3(at.x, at.y, _wall - .08f), new Vector3(w + .2f, h + .2f, .16f)));
                _in.TalkWindows.Add(new Vector3(at.x, at.y, _wall - .15f));
            }

            // 侧墙在楼梯井段与隔墙正面通高一种墙面，不按楼层换色；地面一圈踢脚
            private void ShaftWalls()
            {
                SidePanels(0, _in.Top, _in.Front, _wall, _shaft);
                if (!_rooms) Box(new Vector3(_w, _in.Top, .02f), new Vector3(_cx, _in.Top / 2, _in.Back - .01f), _shaft);
                if (!_bare) Box(new Vector3(_w, .15f, .04f), new Vector3(_cx, .075f, _wall - .02f), "WoodDark");
            }

            private void SidePanels(float y0, float y1, float z0, float z1, string key)
            {
                foreach (var (center, size) in _in.SideWalls)
                {
                    float a = Mathf.Max(y0, center.y - size.y / 2), b = Mathf.Min(y1, center.y + size.y / 2);
                    float za = Mathf.Max(z0, center.z - size.z / 2), zb = Mathf.Min(z1, center.z + size.z / 2);
                    if (b - a < .05f || zb - za < .05f) continue;
                    float side = Mathf.Sign(center.x - _cx), x = center.x - side * (size.x / 2 + .01f);
                    Box(new Vector3(.02f, b - a, zb - za), new Vector3(x, (a + b) / 2, (za + zb) / 2), key);
                }
            }

            // 碰撞块的外装：平台与悬空的墙块都要有支撑；落地的墙块砌成石墙垛；仓库里是货箱
            private void DressBlocks()
            {
                foreach (var b in _in.Blocks.Where(b => b.Visible && b.Shape == TexelBlock.Shape.Box))
                {
                    var c = b.Center;
                    var s = b.Size;
                    float bottom = c.y - s.y / 2, top = c.y + s.y / 2;
                    if (s.x <= PlatformThickness && s.y > PlatformThickness)
                    {
                        Box(s, c, "WoodDark");   // 竖平台：木柱
                        continue;
                    }
                    if (s.y <= PlatformThickness)
                    {
                        Corridor(b);
                        Support(b);
                    }
                    else if (_bare)
                    {
                        Box(s, c, "Timber");
                        if (bottom > .1f) Support(b);
                    }
                    else if (bottom <= .1f)
                    {
                        Box(s, c, "AshlarSide");                                                        // 石墙垛
                        Box(new Vector3(s.x + .06f, .08f, s.z + .06f), new Vector3(c.x, top - .04f, c.z), "Trim");
                    }
                    else
                    {
                        Box(s - new Vector3(.04f, .05f, .04f), c - new Vector3(0, .025f, 0), "WoodDark");   // 悬空的墙块：木搁楼
                        Box(new Vector3(s.x, .05f, s.z), new Vector3(c.x, top - .025f, c.z), "IntFloor");
                        Support(b);
                    }
                }
            }

            // 支撑：后沿托梁接到隔墙（有空隙时），两只三角托架插进墙；靠近侧墙的再加一根横梁接到侧墙
            private void Support(Block b)
            {
                Vector3 c = b.Center, s = b.Size;
                float bottom = c.y - s.y / 2, x0 = c.x - s.x / 2, x1 = c.x + s.x / 2, z1 = c.z + s.z / 2;
                var xs = s.x < .7f ? new[] { c.x } : new[] { x0 + .12f, x1 - .12f };
                float gap = _wall - z1;
                foreach (float x in xs)
                {
                    if (gap > .05f) Beam(new Vector3(.1f, .12f, gap), new Vector3(x, bottom - .06f, z1 + gap / 2));
                    for (float d = Mathf.Clamp(s.z * .35f, .6f, 1.4f); d >= .4f; d -= .3f)
                    {
                        float h = d * .75f;
                        var center = new Vector3(x, bottom - h / 2, _wall - d / 2);
                        var size = new Vector3(.08f, h, d);
                        if (_solid.Any(o => o.Intersects(new Bounds(center, size - Vector3.one * .02f)))) continue;
                        // 楔形的截面在 XY 里，绕 Y 转 90° 后直角朝后上方：竖边贴墙、横边托住平台
                        Add(TexelBlock.Shape.Wedge, new Vector3(d, h, .08f), center, "WoodDark", TexelBlock.Corner.TopLeft, new Vector3(0, 90, 0));
                        _solid.Add(new Bounds(center, size));
                        break;
                    }
                }
                // 离下面的东西（地面、墙块、平台）不超过 3 米：后沿两角再立木柱落下去
                foreach (float x in new[] { x0 + .08f, x1 - .08f })
                {
                    float z = Mathf.Min(z1, _wall) - .1f;
                    float below = _in.Blocks.Where(o => o.Center.y + o.Size.y / 2 < bottom - .05f
                            && Mathf.Abs(o.Center.x - x) < o.Size.x / 2 && Mathf.Abs(o.Center.z - z) < o.Size.z / 2)
                        .Select(o => o.Center.y + o.Size.y / 2).DefaultIfEmpty(0).Max();
                    float drop = bottom - .12f - below;
                    if (drop > .3f && drop <= 3f) Beam(new Vector3(.1f, drop, .1f), new Vector3(x, below + drop / 2, z));
                }
                foreach (var (edge, wallX) in new[] { (x0, _in.X0), (x1, _in.X1) })
                {
                    float span = Mathf.Abs(edge - wallX);
                    if (span < .05f || span > 1.2f) continue;
                    foreach (float z in new[] { z1 - .3f, c.z - s.z / 2 + .3f })
                        Beam(new Vector3(span, .12f, .1f), new Vector3((edge + wallX) / 2, bottom - .06f, z));
                }
            }

            // ---------- 走廊 ----------

            /// <summary>
            /// 平台当成一段楼层走廊（随机数另用一路，不打乱原来的家具与门窗）：楼面，前沿一根深色楼板梁，后沿在墙上接一段楼板线与踢脚板；
            /// 后沿到墙的缝补一块楼板；两端靠后立门框（柱与过梁，都在猫身后）；够长、头顶够高的在墙上开一扇房门（关着、向外开或向内开，见 Door），门边一盏壁灯，
            /// 宿舍与廉租楼加门牌；头顶矮的开一扇矮柜门；墙上挂衣钩或画；平台后部的窄带（猫身后）放杂物堆，不加碰撞。
            /// 门与门框登记在 _reserved，隔墙的门窗洞与楼板线避开。
            /// </summary>
            private void Corridor(Block b)
            {
                Vector3 c = b.Center, s = b.Size;
                float top = c.y + s.y / 2, bottom = c.y - s.y / 2, xa = c.x - s.x / 2, xb = c.x + s.x / 2, zf = c.z - s.z / 2;
                Box(s, c, _bare ? "Timber" : "IntFloor");
                Box(new Vector3(s.x + .04f, s.y + .1f, .06f), new Vector3(c.x, c.y - .05f, zf - .03f), "WoodDark");           // 前沿楼板梁
                Box(new Vector3(s.x, .12f, .08f), new Vector3(c.x, bottom - .06f, c.z + s.z / 2 - .04f), "WoodDark");         // 后沿托梁
                Box(new Vector3(s.x + .3f, s.y + .06f, .04f), new Vector3(c.x, c.y - .03f, _wall - .02f), "WoodDark");       // 墙上的楼板线
                if (!_bare) Box(new Vector3(s.x, .1f, .03f), new Vector3(c.x, top + .05f, _wall - .015f), "WoodDark");          // 踢脚板
                float gap = _wall - (c.z + s.z / 2);
                if (gap > .02f) Box(new Vector3(s.x, .08f, gap), new Vector3(c.x, top - .04f, _wall - gap / 2), _bare ? "Timber" : "IntFloor");   // 平台后沿到墙的缝补一块楼板（只是外观）

                float head = HeadroomOver(b);
                if (s.x < 1.2f || head < 1.3f) return;

                // 门框：两端靠墙的柱子与过梁
                float fh = Mathf.Min(head - .05f, 2.5f);
                int posts = 0;
                foreach (float x in new[] { xa + .07f, xb - .07f })
                    if (Free(new Vector3(.14f, fh, .14f), new Vector3(x, top + fh / 2, _wall - .09f), "WoodDark")) posts++;
                if (posts == 2 && fh >= 1.8f) Free(new Vector3(s.x, .16f, .16f), new Vector3(c.x, top + fh - .08f, _wall - .1f), "WoodDark");

                float doorMin = float.NaN, doorMax = float.NaN;
                if (!_bare)
                {
                    bool full = s.x >= 1.6f && head >= 2.3f;
                    float dw = full ? .8f : .7f, dh = full ? 1.95f : Mathf.Min(.95f, head - .3f);
                    // 约三成的走廊不开门（只放杂物）；开门的门靠一端，另一端留给杂物堆
                    if ((full || dh >= .7f) && _extra.NextDouble() < .7)
                    {
                        bool atLeft = _extra.NextDouble() < .5;
                        float inner = atLeft ? 1 : -1;   // 朝平台中间的一侧
                        float dx = atLeft ? xa + .2f + dw / 2 : xb - .2f - dw / 2;   // 外侧门框贴着两端的门框柱
                        double roll = _extra.NextDouble();
                        var state = !full || roll < .45 ? DoorState.Closed : roll < .75 ? DoorState.Out : DoorState.In;
                        // 向外开的门扇贴在门洞朝平台中间一侧的墙上，平台放不下就关着
                        float leafEnd = dx + inner * (dw / 2 + .15f + dw * .95f);
                        if (state == DoorState.Out && (leafEnd > xb - .05f || leafEnd < xa + .05f)) state = DoorState.Closed;
                        float depth = state == DoorState.Closed ? ClosedReveal : DoorRecess;
                        // 底边高出平台碰撞的外扩；两侧门框可以贴着两端的门框柱，查的时候不算框板
                        var bounds = new Bounds(new Vector3(dx, top + .08f + dh / 2, _wall - depth / 2 - .05f), new Vector3(dw + .1f, dh, depth + .1f));
                        if (!_solid.Any(o => o.Intersects(bounds)))
                        {
                            const string key = "Door";   // T_Ch01_Door_Plank 是纯色占位，只用 Door_Flat
                            Door(dx, top, dw, dh, state, inner, key);
                            _solid.Add(bounds);
                            float x0 = dx - dw / 2 - .15f, x1 = dx + dw / 2 + .15f;
                            if (state == DoorState.Out) { x0 = Mathf.Min(x0, leafEnd); x1 = Mathf.Max(x1, leafEnd); }
                            _reserved.Add(new Rect(x0, top, x1 - x0, dh + .3f));
                            doorMin = x0 + .03f;
                            doorMax = x1 - .03f;
                            if (full && head >= 2.6f && _extra.NextDouble() < .55)
                            {
                                float lx = dx + (_extra.NextDouble() < .5 ? -1 : 1) * (dw / 2 + .35f);
                                var lamp = new Bounds(new Vector3(lx, top + 2.15f, _wall - .2f), new Vector3(.3f, .5f, .4f));
                                if (lx > xa + .2f && lx < xb - .2f && !_solid.Any(o => o.Intersects(lamp)))
                                {
                                    Box(new Vector3(.04f, .04f, .3f), new Vector3(lx, top + 2.3f, _wall - .15f), "Pipe");
                                    Box(new Vector3(.2f, .3f, .2f), new Vector3(lx, top + 2.1f, _wall - .32f), "Lamp");
                                    Lights.Add(new Vector3(lx, top + 1.95f, _wall - .45f));
                                    _solid.Add(lamp);
                                }
                            }
                        }
                    }

                    // 墙上：衣钩挂一件衣服，或一幅画
                    if (head >= 2f && _extra.NextDouble() < .45)
                    {
                        float hx = Extra(xa + .4f, xb - .4f);
                        if (float.IsNaN(doorMin) || hx < doorMin - .3f || hx > doorMax + .3f)
                        {
                            if (_extra.NextDouble() < .6)
                            {
                                Box(new Vector3(.45f, .05f, .06f), new Vector3(hx, top + 1.55f, _wall - .03f), "WoodDark");
                                Box(new Vector3(.32f, .5f, .02f), new Vector3(hx, top + 1.28f, _wall - .07f), "Laundry");
                            }
                            else Box(new Vector3(.3f, .35f, .02f), new Vector3(hx, top + 1.5f, _wall - .015f), "IntPicture");
                        }
                    }
                }
                Clutter(b, head, doorMin, doorMax);
                // 没有壁灯的走廊：平台上方靠墙处一盏看不见的灯，把跳跃平台照亮
                if (!Lights.Any(l => Mathf.Abs(l.x - c.x) < s.x / 2 + .5f && Mathf.Abs(l.y - top - 1.95f) < 1f))
                    Lights.Add(new Vector3(c.x, top + Mathf.Min(head - .3f, 1.9f), _wall - .5f));
            }

            // 平台上方的净空：到上面最近的碰撞底面或室内顶
            private float HeadroomOver(Block b)
            {
                Vector3 c = b.Center, s = b.Size;
                float top = c.y + s.y / 2;
                return _in.Blocks.Where(o => o.Center.y - o.Size.y / 2 > top + .05f
                                             && Mathf.Abs(o.Center.x - c.x) < (o.Size.x + s.x) / 2 - .05f
                                             && Mathf.Abs(o.Center.z - c.z) < (o.Size.z + s.z) / 2 - .05f)
                    .Select(o => o.Center.y - o.Size.y / 2).Append(_in.Top).Min() - top;
            }

            private enum DoorState { Closed, Out, In }

            // 门道：关着的门嵌在 0.12 米深的门框里，开着的门框从墙面挑出 0.4 米（都在猫身后），里面是暗色或后面的房间
            private const float ClosedReveal = .12f, DoorRecess = .4f;

            /// <summary>
            /// 走廊的门（x 为门洞中心，y 为平台顶面）：0.14 米粗的门框与门楣、挑出的门楣板、石门槛。
            /// 关着：门板嵌在门框里；向外开：门洞里暗色，门扇开到贴墙，在门洞朝平台中间（inner）一侧露出门的背面（贴图镜像）；
            /// 向内开：有房间且房间楼板与平台差不过 0.4 米的，隔墙打通、门洞里一段楼板（高差处一级台阶）接到房间，门扇朝房间里开 65°，
            /// 否则门洞里暗色，门扇在门道里朝里开 30°。宿舍与廉租楼的门上一块门牌。
            /// </summary>
            private void Door(float x, float y, float w, float h, DoorState state, float inner, string key)
            {
                float z = _wall, depth = state == DoorState.Closed ? ClosedReveal : DoorRecess;
                foreach (float s in new[] { -1f, 1f })
                    Box(new Vector3(.14f, h + .14f, depth), new Vector3(x + s * (w / 2 + .07f), y + (h + .14f) / 2, z - depth / 2), "WoodDark");
                Box(new Vector3(w + .28f, .14f, depth), new Vector3(x, y + h + .07f, z - depth / 2), "WoodDark");
                Box(new Vector3(w + .5f, .08f, depth + .12f), new Vector3(x, y + h + .18f, z - (depth + .12f) / 2), "WoodDark");   // 门楣板
                Box(new Vector3(w + .32f, .05f, depth + .1f), new Vector3(x, y + .025f, z - (depth + .1f) / 2), "Trim");           // 门槛
                float leaf = w * .95f;
                switch (state)
                {
                    case DoorState.Closed:
                        Box(new Vector3(w, h, .04f), new Vector3(x, y + h / 2, z - .03f), key);
                        break;
                    case DoorState.Out:
                        Box(new Vector3(w, h, .02f), new Vector3(x, y + h / 2, z - .012f), "Close");
                        Box(new Vector3(leaf, h, .04f), new Vector3(x + inner * (w / 2 + .15f + leaf / 2), y + h / 2, z - .03f), key + "Back");
                        break;
                    default:
                        float room = RoomFloorNear(y, h);
                        bool view = !float.IsNaN(room);
                        if (view)
                        {
                            _openings.Add(new Rect(x - w / 2, y, w, h));
                            Box(new Vector3(w, .04f, PartitionThickness + .02f), new Vector3(x, y - .02f, z + PartitionThickness / 2), "IntFloor");
                            float rise = Mathf.Abs(y - room);
                            if (rise > .05f)
                            {
                                var step = new Bounds(new Vector3(x, Mathf.Min(y, room) + rise / 2, z + PartitionThickness + .15f), new Vector3(w, rise, .3f));
                                Box(step.size, step.center, "WoodDark");
                                _solid.Add(step);
                            }
                        }
                        else Box(new Vector3(w, h, .02f), new Vector3(x, y + h / 2, z - .012f), "Close");
                        // 门轴在门洞远离平台中间的一边，门扇朝里（+z）斜开
                        float angle = view ? 65 : 30, rad = angle * Mathf.Deg2Rad;
                        var hinge = new Vector3(x - inner * w / 2, y + h / 2, view ? z + .02f : z - depth + .03f);
                        var dir = new Vector3(inner * Mathf.Cos(rad), 0, Mathf.Sin(rad));
                        Add(TexelBlock.Shape.Box, new Vector3(leaf, h, .04f), hinge + dir * leaf / 2, key, TexelBlock.Corner.BottomRight,
                            new Vector3(0, Mathf.Atan2(-dir.z, dir.x) * Mathf.Rad2Deg, 0));
                        if (view) _solid.Add(new Bounds(new Vector3(x, y + h / 2, z + PartitionThickness + .4f), new Vector3(w + .2f, h, .8f)));
                        break;
                }
                if (h > 1.5f && _in.Type is HouseType.LodgingHouse or HouseType.Tenement)   // 门牌：关着的钉在门板上，开着的钉在门楣上
                    Box(new Vector3(.2f, .1f, .02f), state == DoorState.Closed ? new Vector3(x, y + h - .3f, z - .055f) : new Vector3(x, y + h + .07f, z - depth - .01f), "Trim");
            }

            // 有房间时，与平台顶面相差不过 0.4 米、放得下这扇门的房间楼板高度；没有返回 NaN
            private float RoomFloorNear(float y, float h)
            {
                if (!_rooms) return float.NaN;
                foreach (var (_, y0, y1) in Storeys())
                    if (Mathf.Abs(y0 - y) <= .4f && y1 >= y + h + .1f) return y0;
                return float.NaN;
            }

            // 杂物堆：平台后部（猫身后）一条窄带，避开两端、门前与门框柱；每 1.8 米最多一堆，一堆一到三件
            private void Clutter(Block b, float head, float doorMin, float doorMax)
            {
                Vector3 c = b.Center, s = b.Size;
                float top = c.y + s.y / 2, xa = c.x - s.x / 2, xb = c.x + s.x / 2;
                float depth = Mathf.Min(.3f, _wall - (c.z + .3f));
                if (depth < .12f || head < 1f) return;
                float limit = Mathf.Min(.8f, head - .4f);
                string[] kinds = _in.Type switch
                {
                    HouseType.Warehouse => new[] { "Crate", "Crate", "Barrel", "Planks" },
                    HouseType.Undertaker => new[] { "Coffin", "Planks", "Crate" },
                    HouseType.PublicHouse => new[] { "Barrel", "Crate", "Jars" },
                    HouseType.ShopDwelling => new[] { "Crate", "Barrel", "Jars", "Bundle" },
                    _ => new[] { "Crate", "Bucket", "Bundle", "Jars", "Planks" },
                };
                // 门占掉的一端不算：杂物放在门外剩下的那段
                float from = xa + .2f, to = xb - .2f;
                if (!float.IsNaN(doorMin))
                {
                    if (doorMin - from > to - doorMax) to = doorMin;
                    else from = doorMax;
                }
                if (to - from < .3f) return;
                int piles = Mathf.Max(1, Mathf.FloorToInt((to - from) / 1.6f));
                for (int p = 0; p < piles; p++)
                {
                    if (_extra.NextDouble() > .8) continue;
                    float x = Extra(from + (to - from) * p / piles, from + (to - from) * (p + .5f) / piles);
                    for (int n = 1 + _extra.Next(3); n > 0 && x < to - .25f; n--)
                    {
                        string kind = kinds[_extra.Next(kinds.Length)];
                        float w = ClutterItem(kind, x, top, depth, limit, head, doorMin, doorMax, to);
                        x += (w > 0 ? w : .3f) + .05f;
                    }
                }
            }

            // 一件杂物，左端在 x；放下了返回宽度，放不下返回 0
            private float ClutterItem(string kind, float x, float y, float depth, float limit, float head, float doorMin, float doorMax, float end)
            {
                float zc = _wall - .02f - depth / 2;
                (float w, float h) = kind switch
                {
                    "Crate" => (.5f, .5f), "Barrel" => (.42f, .62f), "Bucket" => (.5f, 1.2f), "Bundle" => (.55f, .45f),
                    "Jars" => (.4f, .3f), "Planks" => (.4f, 1.35f), _ => (.6f, 1.7f),
                };
                bool leaning = kind is "Bucket" or "Planks" or "Coffin";
                if ((leaning ? h + .2f > head : h > limit) || x + w > end || (!float.IsNaN(doorMin) && x + w > doorMin && x < doorMax)) return 0;
                var bounds = new Bounds(new Vector3(x + w / 2, y + h / 2 + .04f, zc), new Vector3(w, h - .08f, depth));   // 底边高出平台碰撞的外扩
                if (_solid.Any(o => o.Intersects(bounds))) return 0;
                float cx = x + w / 2;
                switch (kind)
                {
                    case "Crate":
                        Box(new Vector3(.5f, .5f, depth), new Vector3(cx, y + .25f, zc), "Crate");
                        if (limit >= .85f && _extra.NextDouble() < .4) Box(new Vector3(.36f, .36f, depth * .9f), new Vector3(cx + Extra(-.06f, .06f), y + .68f, zc), "Crate");
                        break;
                    case "Barrel":
                        Box(new Vector3(.42f, .62f, depth), new Vector3(cx, y + .31f, zc), "WoodDark");
                        foreach (float by in new[] { .12f, .5f }) Box(new Vector3(.44f, .04f, depth + .02f), new Vector3(cx, y + by, zc), "Pipe");
                        break;
                    case "Bucket":
                        Box(new Vector3(.26f, .3f, Mathf.Min(depth, .26f)), new Vector3(x + .13f, y + .15f, zc), "Pipe");
                        Add(TexelBlock.Shape.Box, new Vector3(.05f, 1.2f, .05f), new Vector3(x + .4f, y + .6f, _wall - .05f), "Timber", TexelBlock.Corner.BottomRight, new Vector3(0, 0, -10));
                        break;
                    case "Bundle":
                        Box(new Vector3(.55f, .3f, depth), new Vector3(cx, y + .15f, zc), "IntBlanket");
                        Box(new Vector3(.35f, .15f, depth * .8f), new Vector3(cx + .05f, y + .37f, zc), "Laundry");
                        break;
                    case "Jars":
                        for (int i = 0; i < 3; i++)
                            Box(new Vector3(.1f, .2f + i % 2 * .1f, .1f), new Vector3(x + .07f + i * .13f, y + .1f + i % 2 * .05f, zc), "Pot");
                        break;
                    case "Planks":
                        for (int i = 0; i < 2; i++)
                            Add(TexelBlock.Shape.Box, new Vector3(.18f, 1.3f, .04f), new Vector3(x + .12f + i * .16f, y + .65f, _wall - .06f - i * .05f), "Timber",
                                TexelBlock.Corner.BottomRight, new Vector3(0, 0, -6 - i * 4));
                        break;
                    default:   // 殡葬店：靠墙的棺材板
                        Add(TexelBlock.Shape.Box, new Vector3(.5f, 1.65f, .06f), new Vector3(cx, y + .83f, _wall - .06f), "WoodBlack", TexelBlock.Corner.BottomRight, new Vector3(0, 0, -5));
                        break;
                }
                _solid.Add(bounds);
                return w;
            }

            private float Extra(float a, float b) => a + (float)_extra.NextDouble() * Mathf.Max(0, b - a);

            // 与碰撞、已摆的东西都不相交才放
            private bool Free(Vector3 size, Vector3 center, string key)
            {
                if (_solid.Any(o => o.Intersects(new Bounds(center, size - Vector3.one * .12f)))) return false;
                Box(size, center, key);
                _solid.Add(new Bounds(center, size));
                return true;
            }

            // 一道横贯墙面的木线（楼板线、踢脚）：在 _reserved 的门处断开
            private void Line(float y, float h, float z, float depth)
            {
                float x = _in.X0;
                foreach (var r in _reserved.Where(r => r.yMin < y + h / 2 && r.yMax > y - h / 2).OrderBy(r => r.xMin))
                {
                    if (r.xMin > x + .01f) Box(new Vector3(r.xMin - x, h, depth), new Vector3((x + r.xMin) / 2, y, z), "WoodDark");
                    x = Mathf.Max(x, r.xMax);
                }
                if (x < _in.X1 - .01f) Box(new Vector3(_in.X1 - x, h, depth), new Vector3((x + _in.X1) / 2, y, z), "WoodDark");
            }

            private void Beam(Vector3 size, Vector3 center)
            {
                if (_solid.Any(o => o.Intersects(new Bounds(center, size - Vector3.one * .02f)))) return;
                Box(size, center, "WoodDark");
                _solid.Add(new Bounds(center, size));
            }

            // 楼梯井底层：店面、酒馆、殡葬店、仓库的柜台与货物，住宅放几件杂物；只放在猫的后面
            private void ShaftGround()
            {
                var items = _bare || Shop ? Catalogue(0) : new List<Item> { I("Chest", 1f, .5f, .9f), I("Barrels", 1.3f, .7f, .9f), I("Crates", 1f, .9f, .9f) };
                Furnish(items, 0, _in.Levels.Count > 1 ? _in.Levels[1] : _in.Top, new List<Vector2>(), _in.PathZ + .45f, _wall);
            }

            // 隔墙上每层一盏壁灯
            private void ShaftLamps()
            {
                if (_bare) return;
                foreach (var (_, y0, y1) in Storeys())
                {
                    if (y1 - y0 < 2.6f || !Chance(.6)) continue;
                    float x = Range(_in.X0 + .6f, _in.X1 - .6f), y = y0 + 1.9f;
                    var bounds = new Bounds(new Vector3(x, y, _wall - .2f), new Vector3(.3f, .5f, .45f));
                    if (_solid.Any(o => o.Intersects(bounds))) continue;
                    Box(new Vector3(.04f, .04f, .3f), new Vector3(x, y + .2f, _wall - .15f), "Pipe");
                    Box(new Vector3(.2f, .3f, .2f), new Vector3(x, y, _wall - .32f), "Lamp");
                    Lights.Add(new Vector3(x, y - .1f, _wall - .45f));
                    _solid.Add(bounds);
                }
            }

            // 屋顶板下的木梁，前后通长
            private void CeilingBeams()
            {
                int count = Mathf.Max(2, Mathf.RoundToInt(_w / 2.2f));
                for (int i = 0; i < count; i++)
                {
                    float x = _in.X0 + _w * (i + .5f) / count;
                    Beam(new Vector3(.18f, .24f, _in.Back - _in.Front), new Vector3(x, _in.Top - .12f, (_in.Front + _in.Back) / 2));
                }
            }

            // ---------- 隔墙与房间 ----------

            private void Rooms()
            {
                float z0 = _wall + PartitionThickness;
                bool first = true;
                float fireplaceX = _bare ? float.NaN : _in.X0 + .9f + (float)_random.NextDouble() * Mathf.Max(0, _w - 1.8f);
                foreach (var (s, y0, y1) in Storeys())
                {
                    string paper = _bare ? "AshlarSide" : s == 0 && Shop ? "IntPlaster" : Pick("IntPaperA", "IntPaperB", "IntPaperC", "IntPlaster");
                    PartitionStorey(s, y0, y1);
                    if (s > 0) Box(new Vector3(_w, .22f, _in.Back - z0), new Vector3(_cx, y0 - .11f, (z0 + _in.Back) / 2), _bare ? "Timber" : "IntFloor");
                    if (s > 0) _solid.Add(new Bounds(new Vector3(_cx, y0 - .13f, (z0 + _in.Back) / 2), new Vector3(_w, .2f, _in.Back - z0)));
                    SidePanels(y0, y1, z0, _in.Back, paper);
                    Box(new Vector3(_w, y1 - y0, .02f), new Vector3(_cx, (y0 + y1) / 2, _in.Back - .01f), paper);
                    var windows = BackWindows(y0, y1, _in.Back);
                    if (!float.IsNaN(fireplaceX) && !(s == 0 && (Shop || _bare))) Fireplace(fireplaceX, y0, y1, windows);
                    Furnish(Catalogue(s), y0 + (first ? .02f : 0), y1, windows, z0 + .1f, _in.Back);
                    if (!_bare) Decorate(y0, y1, paper, z0 + .1f, _in.Back);
                    first = false;
                }
            }

            // 隔墙一层：一扇门洞（少数装上门）、0–2 个窗洞，墙垛按洞口切开；楼板高度一道深色楼板线
            private void PartitionStorey(int storey, float y0, float y1)
            {
                float h = y1 - y0, z = _wall + PartitionThickness / 2;
                var holes = new List<Rect>();
                if (h >= 2.4f)
                {
                    float dw = .95f, dh = Mathf.Min(2.15f, h - .35f);
                    float dx = Range(_in.X0 + .4f + dw / 2, _in.X1 - .4f - dw / 2);
                    var door = new Rect(dx - dw / 2, y0, dw, dh);
                    bool closed = Chance(.35);
                    // 楼梯井里没有楼板：只有底层开门洞，楼上的门都由走廊（平台）开；与走廊的门重叠也不开
                    if (storey == 0 && !Reserved(door))
                    {
                        holes.Add(door);
                        if (closed) Box(new Vector3(dw, dh, .04f), new Vector3(dx, y0 + dh / 2, z + .06f), "Door");
                    }
                    int windows = Mathf.Clamp(Mathf.RoundToInt(_w / 3.5f), 0, 2);
                    for (int i = 0; i < windows; i++)
                    {
                        float ww = .9f, wh = Mathf.Min(1.1f, h - 1.5f), wx = Range(_in.X0 + .4f + ww / 2, _in.X1 - .4f - ww / 2);
                        var rect = new Rect(wx - ww / 2, y0 + .95f, ww, wh);
                        if (wh < .5f || holes.Any(r => r.Overlaps(new Rect(rect.x - .4f, rect.y - 1f, rect.width + .8f, rect.height + 2f))) || Reserved(rect)) continue;
                        holes.Add(rect);
                        Box(new Vector3(ww + .1f, .06f, PartitionThickness + .06f), new Vector3(wx, rect.yMin - .03f, z), "WoodDark");
                    }
                    foreach (var r in holes)
                        Box(new Vector3(r.width + .2f, .12f, PartitionThickness + .04f), new Vector3(r.center.x, r.yMax + .06f, z), "WoodDark");
                }
                // 走廊向内开的门在隔墙上打通（只取落在这一层的那段）
                foreach (var o in _openings)
                {
                    float a = Mathf.Max(o.yMin, y0), b = Mathf.Min(o.yMax, y1);
                    if (b - a > .01f) holes.Add(new Rect(o.xMin, a, o.width, b - a));
                }

                _partitionHoles.AddRange(holes);
                float x = _in.X0;
                foreach (var hole in holes.OrderBy(r => r.xMin))
                {
                    if (hole.xMin > x + .01f) PartitionPiece(x, hole.xMin, y0, y1);
                    if (hole.yMax < y1 - .01f) PartitionPiece(hole.xMin, hole.xMax, hole.yMax, y1);
                    if (hole.yMin > y0 + .01f) PartitionPiece(hole.xMin, hole.xMax, y0, hole.yMin);
                    x = Mathf.Max(x, hole.xMax);
                }
                if (x < _in.X1 - .01f) PartitionPiece(x, _in.X1, y0, y1);
                if (storey > 0) Line(y0 - .08f, .22f, _wall - .025f, .05f);
            }

            private bool Reserved(Rect rect) => _reserved.Any(r => r.Overlaps(rect));

            private void PartitionPiece(float x0, float x1, float y0, float y1)
            {
                var center = new Vector3((x0 + x1) / 2, (y0 + y1) / 2, _wall + PartitionThickness / 2);
                var size = new Vector3(x1 - x0, y1 - y0, PartitionThickness);
                Box(size, center, _shaft);
                _solid.Add(new Bounds(center, size));
            }

            // 没有房间时：后墙就是楼梯井的墙，每层画一道楼板线和窗，底层一扇关着的门
            private void BackWallStoreys()
            {
                foreach (var (s, y0, y1) in Storeys())
                {
                    if (s > 0) Line(y0 - .08f, .22f, _in.Back - .025f, .05f);
                    BackWindows(y0, y1, _in.Back);
                    if (_bare || y1 - y0 < 2.4f) continue;
                    float dw = .9f, dh = Mathf.Min(2.1f, y1 - y0 - .35f), dx = Range(_in.X0 + .4f + dw / 2, _in.X1 - .4f - dw / 2);
                    if (s > 0) continue;   // 楼上的门由走廊（平台）开在墙上，楼梯井里没有楼板，不再画悬空的门
                    var bounds = new Bounds(new Vector3(dx, y0 + dh / 2, _in.Back - .04f), new Vector3(dw, dh, .06f));
                    if (_solid.Any(o => o.Intersects(bounds))) continue;
                    Box(new Vector3(dw, dh, .04f), bounds.center, "Door");
                    Box(new Vector3(dw + .2f, .12f, .08f), new Vector3(dx, y0 + dh + .06f, _in.Back - .04f), "WoodDark");
                }
            }

            // 后墙的窗：每 3.5 米左右一扇，返回所占的 x 区间（高家具避开）
            private List<Vector2> BackWindows(float y0, float y1, float wall)
            {
                var list = new List<Vector2>();
                if (y1 - y0 < 2.4f) return list;
                int count = Mathf.Max(1, Mathf.RoundToInt(_w / 3.5f));
                for (int i = 0; i < count; i++)
                {
                    if (!Chance(_bare ? .5 : .8)) continue;
                    float w = .8f, h = Mathf.Min(1.4f, y1 - y0 - 1.3f), x = _in.X0 + _w * (i + .5f) / count + Range(-.4f, .4f);
                    x = Mathf.Clamp(x, _in.X0 + w / 2 + .3f, _in.X1 - w / 2 - .3f);
                    var bounds = new Bounds(new Vector3(x, y0 + .95f + h / 2, wall - .05f), new Vector3(w, h, .08f));
                    if (_solid.Any(o => o.Intersects(bounds))) continue;
                    Box(new Vector3(w, h, .03f), new Vector3(x, bounds.center.y, wall - .035f), "Window");
                    Box(new Vector3(w + .16f, .06f, .14f), new Vector3(x, y0 + .92f, wall - .07f), "WoodDark");
                    if (!_bare && Chance(.6))
                        foreach (float s in new[] { -1f, 1f })
                            Box(new Vector3(.22f, h + .3f, .03f), new Vector3(x + s * (w / 2 + .06f), bounds.center.y + .1f, wall - .06f), "IntBlanket");
                    list.Add(new Vector2(x - w / 2 - .35f, x + w / 2 + .35f));
                }
                return list;
            }

            // ---------- 家具 ----------

            private struct Item
            {
                public string Kind;
                public float Width, Depth, Height;
                public bool Tall;    // 会挡住后墙的窗
            }

            private static Item I(string kind, float w, float d, float h, bool tall = false) =>
                new() { Kind = kind, Width = w, Depth = d, Height = h, Tall = tall };

            private List<Item> Catalogue(int storey)
            {
                if (_in.Type == HouseType.Warehouse)
                    return new() { I("Crates", 1.6f, .9f, 1.7f), I("Crates", 1f, .9f, .9f), I("Barrels", 1.3f, .7f, .9f), I("Crates", 2.4f, .9f, 2.5f, true) };
                if (storey == 0)
                    switch (_in.Type)
                    {
                        case HouseType.Undertaker:
                            return new() { I("Coffin", 2.1f, .7f, 1.05f), I("CoffinStanding", 1.6f, .35f, 1.95f, true), I("Coffin", 2.1f, .7f, 1.05f), I("Shelf", 1.3f, .3f, 2.1f) };
                        case HouseType.PublicHouse:
                            return new() { I("Bar", 2.6f, .7f, 1.1f), I("Barrels", 1.3f, .7f, .9f), I("Table", 2.3f, .9f, 1f), I("Shelf", 1.3f, .3f, 2.1f) };
                        case HouseType.ShopDwelling:
                            return new() { I("Bar", 2.2f, .7f, 1.05f), I("Shelf", 1.3f, .3f, 2.1f), I("Crates", 1f, .9f, .9f), I("Shelf", 1.3f, .3f, 2.1f) };
                    }
                return new() { I("Bed", 2f, .95f, 1f), I("Table", 2.3f, .9f, 1f), I("Wardrobe", 1.05f, .58f, 1.95f, true), I("Chest", 1f, .5f, .9f), I("Bed", 2f, .95f, 1f), I("Shelf", 1.3f, .3f, 2.1f) };
            }

            // 沿墙（wall）从左到右摆在 zMin 之后：每件试几个位置，不与碰撞和已摆的东西相交才放；高家具避开窗
            private void Furnish(List<Item> catalogue, float floorY, float ceiling, List<Vector2> windows, float zMin, float wall)
            {
                var items = catalogue.OrderBy(_ => _random.Next()).ToList();
                float x = _in.X0 + .25f + Range(0, .6f);
                foreach (var item in items)
                {
                    if (item.Height > ceiling - floorY - .3f || item.Depth > wall - zMin) continue;
                    for (int tries = 0; tries < 6 && x + item.Width <= _in.X1 - .2f; tries++, x += .5f)
                    {
                        var bounds = new Bounds(new Vector3(x + item.Width / 2, floorY + item.Height / 2, wall - .05f - item.Depth / 2),
                            new Vector3(item.Width, item.Height, item.Depth));
                        if (_solid.Any(s => s.Intersects(bounds))) continue;
                        if (item.Tall && windows.Any(r => r.x < x + item.Width && r.y > x)) continue;
                        Place(item, bounds, floorY);
                        _solid.Add(bounds);
                        x += item.Width + Range(.2f, .9f);
                        break;
                    }
                }
            }

            private void Place(Item item, Bounds b, float y)
            {
                Vector3 c = b.center, s = b.size;
                float back = c.z + s.z / 2;
                switch (item.Kind)
                {
                    case "Bed":
                        Box(new Vector3(1.9f, .32f, .9f), new Vector3(c.x, y + .16f, c.z), "WoodDark");
                        Box(new Vector3(1.75f, .16f, .86f), new Vector3(c.x + .05f, y + .4f, c.z), "IntBlanket");
                        Box(new Vector3(.38f, .12f, .6f), new Vector3(c.x - .7f, y + .52f, c.z), "Laundry");
                        Box(new Vector3(.07f, .95f, .9f), new Vector3(c.x - .96f, y + .475f, c.z), "WoodDark");
                        break;
                    case "Table":
                        Table(c.x, c.z, y);
                        Chair(c.x - .85f, c.z, y, 1);
                        Chair(c.x + .85f, c.z, y, -1);
                        break;
                    case "Wardrobe":
                        Box(new Vector3(1f, 1.9f, .55f), new Vector3(c.x, y + .95f, c.z), "IntWardrobe");
                        break;
                    case "Chest":
                        Box(new Vector3(.95f, .85f, .45f), new Vector3(c.x, y + .425f, c.z), "WoodDark");
                        Box(new Vector3(1f, .04f, .5f), new Vector3(c.x, y + .87f, c.z), "IntFloor");
                        if (Chance(.6)) Box(new Vector3(.25f, .3f, .02f), new Vector3(c.x + Range(-.3f, .3f), y + 1.45f, back - .02f), "IntPicture");
                        break;
                    case "Shelf":
                        Box(new Vector3(1.25f, 1f, .25f), new Vector3(c.x, y + 1.35f, back - .125f), "IntShelf");
                        if (Chance(.5)) Box(new Vector3(1.25f, .8f, .28f), new Vector3(c.x, y + .4f, back - .14f), "WoodDark");
                        break;
                    case "Bar":
                        Box(new Vector3(s.x, 1f, .6f), new Vector3(c.x, y + .5f, c.z), "WoodDark");
                        Box(new Vector3(s.x + .06f, .05f, .68f), new Vector3(c.x, y + 1.025f, c.z), "IntFloor");
                        break;
                    case "Barrels":
                        for (int i = 0; i < 2; i++)
                            Box(new Vector3(.55f, .85f, .55f), new Vector3(c.x - .32f + i * .64f, y + .425f, c.z), "WoodDark");
                        break;
                    case "Crates":
                        for (float cy = 0; cy + .78f <= s.y + .01f; cy += .8f)
                            for (float cx = 0; cx + .78f <= s.x + .01f; cx += .8f)
                                if (cy == 0 || Chance(.75))
                                    Box(new Vector3(.78f, .78f, .78f), new Vector3(c.x - s.x / 2 + cx + .39f, y + cy + .39f, c.z), "Crate");
                        break;
                    case "Coffin":
                        foreach (float s2 in new[] { -.7f, .7f })
                            Box(new Vector3(.08f, .6f, .5f), new Vector3(c.x + s2, y + .3f, c.z), "WoodDark");
                        Box(new Vector3(1.9f, .42f, .55f), new Vector3(c.x, y + .81f, c.z), "WoodBlack");
                        break;
                    case "CoffinStanding":
                        for (int i = 0; i < 2; i++)
                            Box(new Vector3(.6f, 1.9f, .28f), new Vector3(c.x - .4f + i * .8f, y + .95f, c.z), "WoodBlack");
                        break;
                }
            }

            private void Table(float x, float z, float y)
            {
                Box(new Vector3(1.1f, .05f, .65f), new Vector3(x, y + .745f, z), "WoodDark");
                foreach (float dx in new[] { -.48f, .48f })
                    foreach (float dz in new[] { -.26f, .26f })
                        Box(new Vector3(.06f, .72f, .06f), new Vector3(x + dx, y + .36f, z + dz), "WoodDark");
            }

            private void Chair(float x, float z, float y, float facing)
            {
                Box(new Vector3(.42f, .05f, .42f), new Vector3(x, y + .455f, z), "WoodDark");
                foreach (float dx in new[] { -.18f, .18f })
                    foreach (float dz in new[] { -.18f, .18f })
                        Box(new Vector3(.04f, .45f, .04f), new Vector3(x + dx, y + .225f, z + dz), "WoodDark");
                Box(new Vector3(.04f, .5f, .42f), new Vector3(x - facing * .19f, y + .73f, z), "WoodDark");
            }

            // 壁炉：烟囱墙垛贴后墙通到上层，炉口贴整件贴图，上面一条木壁炉架
            private void Fireplace(float x, float y0, float y1, List<Vector2> windows)
            {
                var breast = new Bounds(new Vector3(x, (y0 + y1) / 2, _in.Back - .2f), new Vector3(1.4f, y1 - y0, .4f));
                var probe = new Bounds(breast.center, breast.size - new Vector3(0, .5f, 0));   // 墙垛本来就穿过上下楼板
                if (_solid.Any(s => s.Intersects(probe)) || windows.Any(r => r.x < x + .7f && r.y > x - .7f)) return;
                Box(breast.size, breast.center, "IntPlaster");
                Box(new Vector3(1f, 1f, .04f), new Vector3(x, y0 + .52f, _in.Back - .42f), "IntFireplace");
                Box(new Vector3(1.35f, .07f, .26f), new Vector3(x, y0 + 1.07f, _in.Back - .5f), "WoodDark");
                _solid.Add(new Bounds(breast.center - new Vector3(0, 0, .1f), breast.size + new Vector3(0, 0, .2f)));
            }

            // 房间里：墙纸剥落处、吊灯与晾衣绳
            private void Decorate(float y0, float y1, string paper, float zMin, float wall)
            {
                if (paper != "IntPlaster")
                    for (int i = _random.Next(0, 3); i > 0; i--)
                    {
                        float pw = Range(.3f, .9f), ph = Range(.25f, .7f);
                        float x = Range(_in.X0 + pw / 2, _in.X1 - pw / 2), y = Range(y0 + 1.1f + ph / 2, Mathf.Max(y0 + 1.2f + ph / 2, y1 - .3f - ph / 2));
                        Box(new Vector3(pw, ph, .022f), new Vector3(x, y, wall - .022f), "IntPlaster");
                    }

                float lz = (zMin + wall) / 2;
                if (y1 - y0 > 2.6f && wall - zMin > .6f && Chance(.6))
                {
                    float lx = Range(_in.X0 + 1f, _in.X1 - 1f), ly = y1 - .75f;
                    var lamp = new Bounds(new Vector3(lx, ly + .2f, lz), new Vector3(.3f, .9f, .3f));
                    if (!_solid.Any(s => s.Intersects(lamp)))
                    {
                        Box(new Vector3(.03f, .55f, .03f), new Vector3(lx, y1 - .28f, lz), "Pipe");
                        Box(new Vector3(.22f, .32f, .22f), new Vector3(lx, ly + .01f, lz), "Lamp");
                        _solid.Add(lamp);
                    }
                }

                if (_in.Type is HouseType.Tenement or HouseType.LodgingHouse && y1 - y0 > 2.7f && Chance(.45))
                {
                    float len = Mathf.Min(2.6f, _w - 1f), x = Range(_in.X0 + .5f + len / 2, _in.X1 - .5f - len / 2), z = wall - .45f;
                    var line = new Bounds(new Vector3(x, y0 + 1.85f, z), new Vector3(len, .65f, .1f));
                    if (!_solid.Any(s => s.Intersects(line)))
                    {
                        Box(new Vector3(len, .02f, .02f), new Vector3(x, y0 + 2.15f, z), "Pipe");
                        for (float lx = x - len / 2 + .3f; lx < x + len / 2 - .3f; lx += Range(.5f, .8f))
                            if (Chance(.75)) Box(new Vector3(.4f, .55f, .02f), new Vector3(lx, y0 + 1.86f, z), "Laundry");
                        _solid.Add(line);
                    }
                }
            }

            // 地面以下的部分切掉（有的碰撞块埋进地下，剖面副本那里没有地面挡住）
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
