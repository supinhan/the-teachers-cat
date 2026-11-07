using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第 2 章沿街一排里不是普通房屋的两处（纯 C#，本地坐标：x 居中、y 自地面、z = 0 为街面立面线、前为 -z）：
    /// F（地图上 2 格宽的高竖条）是一棵大树——竖墙包成树干，平台是树枝，枝梢与树冠挂叶团；
    /// 教堂为石砌：朝街山墙、尖拱大门（尖拱门楣、十字浮雕、门阶）、两扇尖拱高窗、山墙玫瑰窗（八角石圈与放射窗棂）、三级扶壁与小尖塔、陶瓦坡屋面、山尖石十字、挂钟的钟楼与塔尖铁十字。
    /// </summary>
    public static class Ch02Landmarks
    {
        private static readonly (string Key, float W, float H)[] Leaves =
            { ("LeavesA", 96 / 32f, 64 / 32f), ("LeavesB", 56 / 32f, 38 / 32f), ("LeavesC", 32 / 32f, 22 / 32f) };

        public static List<FacadePlanner.Part> Tree(float width, float height, List<(Vector3 Center, Vector3 Size, float Protrude)> blocks, int seed)
        {
            var parts = new List<FacadePlanner.Part>();
            var random = new System.Random(seed);
            // 主干与伸出墙边的挡路大树一致：占地约 2 × 2 米（宽取地图竖条宽，进深 2 米），后面贴着立面线，分三段收分，根部四角外撇
            const float trunkD = 2f, back = 0f;
            float trunkW = Mathf.Max(width, 1.6f), trunkTop = height - 2.5f;
            float y = 0;
            for (int k = 0; k < 3; k++)
            {
                float h = trunkTop / 3, w = trunkW * (1 - k * .15f), d = trunkD * (1 - k * .15f);
                Box(parts, "Bark", new Vector3(w, h, d), new Vector3(0, y + h / 2, back - d / 2));
                y += h;
            }
            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
                Box(parts, "Bark", new Vector3(.45f, .55f, .45f), new Vector3(sx * (trunkW / 2 + .12f), .275f, back - trunkD / 2 + sz * (trunkD / 2 - .3f)));
            foreach (var (c, s, protrude) in blocks)
            {
                float top = c.y + s.y / 2, front = -protrude;
                if (s.y > .4f)   // 竖墙：包成树干的一段，前面盖到猫站的地方
                {
                    Box(parts, "Bark", new Vector3(Mathf.Min(s.x, trunkW), s.y, back - front), new Vector3(c.x, c.y, (front + back) / 2));
                    continue;
                }
                // 树枝：顶面与碰撞齐平，从靠树干的一端到枝梢分三段收细（厚 0.5 → 0.26 米、深 0.9 → 0.6 米）；离树干有空当的补一段同高的枝根
                float x0 = c.x - s.x / 2, x1 = c.x + s.x / 2;
                // 穿过树干的平台分成左右两根树枝
                var spans = x0 < -trunkW / 2 && x1 > trunkW / 2 ? new[] { (x0, -trunkW / 2), (trunkW / 2, x1) } : new[] { (x0, x1) };
                foreach (var (s0, s1) in spans)
                {
                    bool left = s0 + s1 < 0;
                    float root = left ? s1 : s0, tip = left ? s0 : s1, edge = (left ? -1 : 1) * trunkW / 2;
                    if (Mathf.Abs(root) > Mathf.Abs(edge) + .1f) root = edge;
                    float len = Mathf.Abs(tip - root), dir = Mathf.Sign(tip - root);
                    for (int k = 0; k < 3; k++)
                    {
                        float t = .5f - k * .12f, d = .9f - k * .15f, a = root + dir * len * k / 3, b = root + dir * len * (k + 1) / 3;
                        Box(parts, "Bark", new Vector3(Mathf.Abs(b - a) + .02f, t, d), new Vector3((a + b) / 2, top - t / 2, front + d / 2));
                    }
                    Leaf(parts, random.NextDouble() < .6 ? 1 : 2, tip, top - .45f, front + .45f);
                    Leaf(parts, 1, (root + tip) / 2, top + .35f, front + 1f);
                }
            }
            // 两侧斜伸的枝干（在主干后面），枝头挂叶团：从树干一半高处往上，左右交替
            for (float by = trunkTop * .45f, k = 0; by < trunkTop; by += 2.2f, k++)
            {
                int side = k % 2 == 0 ? -1 : 1;
                float len = 2.4f - by / trunkTop;
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(len, .35f, .35f), Center = new Vector3(side * (trunkW / 2 + len / 2 - .3f), by + len * .35f, back - .3f),
                    Euler = new Vector3(0, 0, side * 35), Key = "Bark",
                });
                Leaf(parts, 0, side * (trunkW / 2 + len - .2f), by + len * .7f, back - .15f + k * .01f);
                Leaf(parts, 1, side * (trunkW / 2 + len * .5f), by + len * .7f + .9f, back - .1f + k * .01f);
            }
            // 树冠：顶上一大团，三圈叶团，前后两层裹住主干顶
            for (int ring = 0; ring < 3; ring++)
                for (int i = 0; i < 6 - ring; i++)
                {
                    float a = (i + .5f * ring) / (5f - ring) * Mathf.PI, r = 3f - ring * .9f;
                    float z = (i + ring) % 2 == 0 ? back + .1f + ring * .05f : back - trunkD - .1f - ring * .05f;
                    Leaf(parts, ring == 2 ? 1 : 0, Mathf.Cos(a) * r, trunkTop + .5f + Mathf.Sin(a) * r * .8f, z + i * .01f);
                }
            Leaf(parts, 0, 0, height + .6f, back - trunkD / 2);
            return parts;
        }

        private static void Leaf(List<FacadePlanner.Part> parts, int kind, float x, float y, float z)
        {
            var (key, w, h) = Leaves[kind];
            Box(parts, key, new Vector3(w, h, .02f), new Vector3(x, y, z));
        }

        /// <summary>
        /// 教堂：空心石砌外壳（前后墙与山墙、两侧墙在猫的路线前后各 2.5 米处开通高的口，与第 2 章外壳一致）加室内。
        /// blocks 为教堂里的碰撞方块（本地中心，z 相对正面）；cutaway 为 true 时去掉正面（墙、山墙与正面装饰），用来看室内。
        /// </summary>
        private const float RouteGap = 2.6f;

        public static List<FacadePlanner.Part> Church(float width, float wall, float ridge, float depth, List<(Vector3 Center, Vector3 Size)> blocks, bool cutaway)
        {
            var parts = new List<FacadePlanner.Part>();
            float w = width, d = depth, face = 0, cz = d / 2, rise = ridge - wall;
            const float t = .3f;
            var thin = blocks.Where(b => b.Size.y <= .4f).Select(b => b.Center.z).OrderBy(z => z).ToList();
            float lane = thin.Count > 0 ? thin[thin.Count / 2] : d * .35f;
            foreach (float z in new[] { t / 2, d - t / 2 })
            {
                Box(parts, "Ashlar", new Vector3(w, wall, t), new Vector3(0, wall / 2, z));
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Prism, Size = new Vector3(t, rise, w), Center = new Vector3(0, wall + rise / 2, z), Euler = new Vector3(0, 90, 0), Key = "Ashlar",
                });
            }
            // 侧墙只在路线那条留口（宽 RouteGap）；口里的墙由碰撞块砌（ChurchInterior），宽度和口一样，不留缝
            float gapLo = Mathf.Max(t, lane - RouteGap / 2), gapHi = Mathf.Min(d - t, lane + RouteGap / 2);
            foreach (int side in new[] { -1, 1 })
            {
                // 侧墙一格厚，与路线上的碰撞（x 201–202、219–220）同厚
                const float sideThick = 1;
                float x = side * (w / 2 - sideThick / 2);
                if (gapLo > t + .1f) Box(parts, "AshlarSide", new Vector3(sideThick, wall, gapLo - t), new Vector3(x, wall / 2, (t + gapLo) / 2));
                if (gapHi < d - t - .1f) Box(parts, "AshlarSide", new Vector3(sideThick, wall, d - t - gapHi), new Vector3(x, wall / 2, (gapHi + d - t) / 2));
            }
            ChurchInterior(parts, w, wall, d, t, lane, blocks);
            // 勒脚、檐线与山墙压顶
            Box(parts, "Trim", new Vector3(w + .2f, .6f, .12f), new Vector3(0, .3f, face - .06f));
            Box(parts, "Trim", new Vector3(w + .2f, .25f, .14f), new Vector3(0, wall - .125f, face - .07f));
            float slope = Mathf.Atan2(rise, w / 2) * Mathf.Rad2Deg, edge = Mathf.Sqrt(rise * rise + w * w / 4);
            foreach (int side in new[] { -1, 1 })
            {
                var mid = new Vector2(side * w / 4, wall + rise / 2) + new Vector2(-side * Mathf.Sin(slope * Mathf.Deg2Rad), -Mathf.Cos(slope * Mathf.Deg2Rad)) * .18f;
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(edge, .36f, .2f), Center = new Vector3(mid.x, mid.y, face - .1f), Euler = new Vector3(0, 0, -side * slope), Key = "Trim",
                });
                // 坡屋面：两片，屋脊沿 z，前后挑出
                var along = new Vector2(-side * Mathf.Cos(slope * Mathf.Deg2Rad), Mathf.Sin(slope * Mathf.Deg2Rad));
                var normal = new Vector2(side * Mathf.Sin(slope * Mathf.Deg2Rad), Mathf.Cos(slope * Mathf.Deg2Rad));
                var roofMid = new Vector2(side * w / 4, wall + rise / 2) + normal * .1f - along * .2f;
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(edge + .5f, .15f, d + .3f), Center = new Vector3(roofMid.x, roofMid.y, cz + .1f), Euler = new Vector3(0, 0, -side * slope), Key = "HTRoofX",
                });
            }
            Box(parts, "HTRidge", new Vector3(.32f, .2f, d + .34f), new Vector3(0, ridge + .2f, cz + .1f));
            // 扶壁：两角与门两侧，三级上下叠放、逐级变窄变薄，每级顶上一道斜压顶（石楔），顶端一座小尖塔
            foreach (float bx in new[] { -w / 2 + .4f, -2.1f, 2.1f, w / 2 - .4f })
            {
                float y = 0;
                for (int k = 0; k < 3; k++)
                {
                    float h = wall * (.36f - k * .08f), bw = .8f - k * .08f, out_ = .9f - k * .25f;
                    Box(parts, "AshlarSide", new Vector3(bw, h, out_), new Vector3(bx, y + h / 2, face - out_ / 2));
                    parts.Add(new FacadePlanner.Part
                    {
                        Shape = TexelBlock.Shape.Wedge, Size = new Vector3(out_ + .06f, .3f, bw + .06f), Center = new Vector3(bx, y + h + .15f, face - out_ / 2 - .03f),
                        Euler = new Vector3(0, 90, 0), Corner = TexelBlock.Corner.BottomLeft, Key = "Trim",   // 转 90° 后本地 +x 朝街：靠墙高、朝街低
                    });
                    y += h + .3f;
                }
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Prism, Size = new Vector3(.5f, 1.2f, .5f), Center = new Vector3(bx, y + .6f, face - .4f), Key = "Trim",
                });
            }
            // 尖拱大门（拱顶门贴图）、门框、尖拱门楣（两块石楔拼成尖顶）与门楣上的十字浮雕、门阶
            Box(parts, "DoorArch", new Vector3(2.4f, 4.2f, .04f), new Vector3(0, .6f + 2.1f, face - .02f));
            foreach (int s in new[] { -1, 1 }) Box(parts, "Trim", new Vector3(.3f, 4.5f, .16f), new Vector3(s * 1.35f, .6f + 2.25f, face - .08f));
            PointedHood(parts, 0, 3f, 4.95f, 1.4f, face);
            Cross(parts, new Vector3(0, 7.6f, face - .12f), 1.2f, .16f);
            for (int k = 0; k < 3; k++) Box(parts, "Trim", new Vector3(3.6f - k * .3f, .2f, .9f - k * .25f), new Vector3(0, .1f + k * .2f, face - (.9f - k * .25f) / 2));
            // 两扇尖拱高窗（铅条窗、石窗台、尖拱窗楣）
            foreach (int s in new[] { -1, 1 })
            {
                float x = s * w * .3f;
                Box(parts, "HTWindow", new Vector3(1.3f, 4.2f, .04f), new Vector3(x, 7.6f, face - .02f));
                PointedHood(parts, x, 1.6f, 9.7f, .9f, face);
                Box(parts, "Trim", new Vector3(1.5f, .18f, .2f), new Vector3(x, 5.4f, face - .1f));
            }
            // 山墙玫瑰窗：铅条玻璃，八角石圈与四道放射窗棂
            float roseY = wall + rise * .32f, ring = 1.15f;
            Box(parts, "HTWindow", new Vector3(1.7f, 1.7f, .04f), new Vector3(0, roseY, face - .02f));
            float side8 = 2 * ring * Mathf.Tan(22.5f * Mathf.Deg2Rad) + .12f;
            for (int k = 0; k < 8; k++)
            {
                float a = k * 45f * Mathf.Deg2Rad;
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(side8, .22f, .16f), Center = new Vector3(Mathf.Sin(a) * ring, roseY + Mathf.Cos(a) * ring, face - .08f - k % 2 * .004f),
                    Euler = new Vector3(0, 0, -k * 45f), Key = "Trim",
                });
            }
            for (int k = 0; k < 4; k++)
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(ring * 2, .07f, .06f), Center = new Vector3(0, roseY, face - .05f - k * .004f),
                    Euler = new Vector3(0, 0, k * 45f), Key = "Trim",
                });
            // 山尖石十字
            Cross(parts, new Vector3(0, ridge + 1.05f, face - .1f), 1.6f, .2f);
            // 钟楼：石砌小塔身、钟洞里挂一口钟、尖顶，塔尖铁十字
            // 钟楼退到屋脊上靠后 3.5 米、塔身加高到 3.6 米，从正面看钟洞高出山尖十字；尖顶为两片十字相交的三棱柱（四面坡）
            float by = ridge - .6f, bz = 3.5f, th = 3.6f;
            Box(parts, "Ashlar", new Vector3(1.6f, th, 1.6f), new Vector3(0, by + th / 2, bz));
            Box(parts, "Close", new Vector3(.7f, 1.1f, .04f), new Vector3(0, by + th - .9f, bz - .82f));
            Box(parts, "Pipe", new Vector3(.42f, .45f, .3f), new Vector3(0, by + th - .98f, bz - .6f));
            Box(parts, "Trim", new Vector3(1.8f, .2f, 1.8f), new Vector3(0, by + th + .1f, bz));
            foreach (float yaw in new[] { 0f, 90f })
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Prism, Size = new Vector3(1.7f - yaw / 900f, 2.4f, 1.7f), Center = new Vector3(0, by + th + .2f + 1.2f, bz), Euler = new Vector3(0, yaw, 0), Key = "HTRoofZ",
                });
            Cross(parts, new Vector3(0, by + th + 2.6f + .7f, bz), 1.4f, .1f, "Pipe");
            // 剖面：去掉正面墙、正面山墙与正面装饰（坡屋面与屋脊保留）
            if (cutaway) parts.RemoveAll(p => p.Center.z < .35f && !p.Key.StartsWith("HTRoof") && p.Key != "HTRidge");
            return parts;
        }

        // 室内：碰撞装成石台、木楼廊与木屏板；猫的路线后面是长椅、后墙的尖拱窗与祭坛十字架，屋架下挂吊灯。装饰不与碰撞相交
        private static void ChurchInterior(List<FacadePlanner.Part> parts, float w, float wall, float d, float t, float lane, List<(Vector3 Center, Vector3 Size)> blocks)
        {
            var solids = blocks.Select(b => new Bounds(b.Center, b.Size + Vector3.one * .04f)).ToList();
            bool Free(Vector3 c, Vector3 s) => !solids.Exists(b => b.Intersects(new Bounds(c, s)));
            float FloorAt(float x) => blocks.Where(b => b.Size.y > .4f && b.Center.y - b.Size.y / 2 < .05f && Mathf.Abs(x - b.Center.x) <= b.Size.x / 2)
                .Select(b => b.Center.y + b.Size.y / 2).DefaultIfEmpty(0).Max();
            float inner = d - t;
            Box(parts, "Trim", new Vector3(w - 2 * t, .04f, d - 2 * t), new Vector3(0, .02f, d / 2));   // 石板地面
            foreach (var (c, s) in blocks)
            {
                float top = c.y + s.y / 2, bottom = c.y - s.y / 2;
                float dz = Mathf.Min(s.z, RouteGap), z0 = c.z - dz / 2;
                if (s.x <= .5f && s.y > .8f)   // 竖平台：木屏板，顶上压条
                {
                    Box(parts, "WoodDark", new Vector3(s.x, s.y - .1f, dz), new Vector3(c.x, c.y - .05f, c.z));
                    Box(parts, "HTBeam", new Vector3(s.x + .06f, .1f, dz + .06f), new Vector3(c.x, top - .05f, c.z));
                }
                else if (s.y > .4f && bottom >= wall - 1f) continue;   // 屋顶高度的台阶状碰撞：就是坡屋面，由屋面表现
                else if (s.y > .4f)   // 实心块：石台（落地的是土丘的台阶），顶上一道石压条
                {
                    Box(parts, bottom < .05f ? "Rubble" : "AshlarSide", new Vector3(s.x, s.y - .12f, dz), new Vector3(c.x, bottom + (s.y - .12f) / 2, c.z));
                    Box(parts, "Trim", new Vector3(s.x + .04f, .12f, dz + .04f), new Vector3(c.x, top - .06f, c.z));
                }
                else   // 横平台：木楼廊——楼板、前沿檐板，后沿两根木柱落到下面的平台或地面
                {
                    Box(parts, "HTBeam", new Vector3(s.x, .12f, dz), new Vector3(c.x, top - .06f, c.z));
                    Box(parts, "HTFascia", new Vector3(s.x + .02f, .3f, .06f), new Vector3(c.x, top - .27f, z0 - .03f));
                    foreach (float px in new[] { c.x - s.x / 2 + .1f, c.x + s.x / 2 - .1f })
                    {
                        float support = blocks.Where(b => Mathf.Abs(px - b.Center.x) <= b.Size.x / 2 && b.Center.y + b.Size.y / 2 < bottom - .1f)
                            .Select(b => b.Center.y + b.Size.y / 2).DefaultIfEmpty(0).Max();
                        float h = bottom - support;
                        if (h > .3f) Box(parts, "HTPost", new Vector3(.16f, h, .16f), new Vector3(px, support + h / 2, z0 + dz - .1f));
                    }
                }
            }
            // 后墙：四扇尖拱高窗，正中十字架，下面祭坛与两支蜡烛
            foreach (float x in new[] { -w * .38f, -w * .2f, w * .2f, w * .38f })
            {
                Box(parts, "HTWindow", new Vector3(1.2f, 4.6f, .04f), new Vector3(x, 8.3f, inner - .02f));
                PointedHood(parts, x, 1.5f, 10.6f, .85f, inner);
            }
            float altarY = FloorAt(0);
            var altar = new Vector3(0, altarY + .5f, inner - .8f);
            if (Free(altar, new Vector3(2.6f, 1f, 1f)))
            {
                Box(parts, "Trim", new Vector3(2.6f, 1f, 1f), altar);
                foreach (int s in new[] { -1, 1 }) Box(parts, "Pot", new Vector3(.12f, .4f, .12f), new Vector3(s * .9f, altarY + 1.2f, inner - .8f));
            }
            Cross(parts, new Vector3(0, altarY + 4.2f, inner - .12f), 2.6f, .22f, "WoodDark");
            // 长椅：路线后面到祭坛前，中间留走道
            for (float z = lane + 1.9f; z < inner - 2.2f; z += 1.2f)
                foreach (int s in new[] { -1, 1 })
                {
                    float x0 = s < 0 ? -w / 2 + t + .6f : 1f, x1 = s < 0 ? -1f : w / 2 - t - .6f, cx = (x0 + x1) / 2, y = FloorAt(cx);
                    var seat = new Vector3(cx, y + .23f, z);
                    if (!Free(seat + Vector3.up * .3f, new Vector3(x1 - x0, 1.05f, .6f))) continue;
                    Box(parts, "WoodDark", new Vector3(x1 - x0, .45f, .45f), seat);
                    Box(parts, "WoodDark", new Vector3(x1 - x0, .55f, .08f), new Vector3(cx, y + .72f, z + .26f));
                }
            // 屋架：横跨的系梁（避开路线前后 1.5 米），两盏吊灯
            for (float z = 1.5f; z < d - 1f; z += 3f)
            {
                var beam = new Vector3(0, wall - .2f, z);
                if (Mathf.Abs(z - lane) > 1.5f && Free(beam, new Vector3(w - 2 * t, .3f, .3f))) Box(parts, "HTBeam", new Vector3(w - 2 * t, .3f, .3f), beam);
            }
            foreach (int s in new[] { -1, 1 })
            {
                var lamp = new Vector3(s * w / 4, wall - 2.6f, (lane + 2.5f + inner) / 2);
                if (Free(lamp, new Vector3(.5f, .7f, .1f))) Box(parts, "Lamp", new Vector3(.45f, .6f, .04f), lamp);
            }
        }

        // 十字：竖杆与横杆的正面错开 1 厘米，交叉处不共面
        private static void Cross(List<FacadePlanner.Part> parts, Vector3 at, float height, float thick, string key = "Trim")
        {
            Box(parts, key, new Vector3(thick, height, thick), at);
            Box(parts, key, new Vector3(height * .6f, thick, thick - .02f), new Vector3(at.x, at.y + height * .18f, at.z + .01f));
        }

        // 尖拱窗楣：两块石楔拼成尖顶，底边在 y、宽 width、高 rise
        private static void PointedHood(List<FacadePlanner.Part> parts, float x, float width, float y, float rise, float face)
        {
            foreach (int s in new[] { -1, 1 })
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Wedge, Size = new Vector3(width / 2, rise, .16f), Center = new Vector3(x + s * width / 4, y + rise / 2, face - .08f - (s > 0 ? .004f : 0)),
                    Corner = s < 0 ? TexelBlock.Corner.BottomRight : TexelBlock.Corner.BottomLeft, Key = "Trim",
                });
        }

        private static void Box(List<FacadePlanner.Part> parts, string key, Vector3 size, Vector3 center) =>
            parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = size, Center = center, Key = key });
    }
}
