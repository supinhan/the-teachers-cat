using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 半木构房屋立面前方的碰撞装成立面构件（纯 C#，房屋本地坐标：x 居中、y 自地面、前为 -z）。平台按与楼层的关系选构件：
    /// 竖墙与实心块（防火墙、墙腔、墙垛）与房屋同一套木构：抹灰墙身、两角立柱、楼层线横梁与斜撑，落地的带矮石基，悬空的下面一排托架，贴墙的竖条为雨水管；
    /// 薄平台：离地低于 StallTop 的是木摊棚（立柱落地），底层以内的是木雨棚（陶瓦单坡），楼层地面 ±0.35 米内的是木外廊（只在两端立短栏杆），
    /// 窗台附近的是花箱架，2 米以内的短平台是吊货横梁，墙顶附近的是加厚的檐口，其余（窗顶上方）为窗上小坡檐。
    /// 看得见的进深为平台伸出该高度墙面的部分；构件不伸进下方的平台。
    /// </summary>
    public static class HalfTimberLedges
    {
        public enum Purpose { Firewall, Breast, Pier, Downpipe, Stall, Canopy, Gallery, FlowerShelf, Hoist, Eave, Pent }

        private const float Thin = .4f, StallTop = 2.4f, LevelReach = .35f, ShortWidth = 2f;

        /// <summary>希望楼层地面落上去的平台顶面（x 高度、y 权重 = 平台宽）。</summary>
        public static List<Vector2> Targets(IEnumerable<(Vector3 Center, Vector3 Size)> blocks, float eave) =>
            blocks.Where(b => b.Size.y <= Thin && b.Size.x > Thin)
                .Select(b => new Vector2(b.Center.y + b.Size.y / 2, b.Size.x))
                .Where(t => t.x >= 2.8f && t.x < eave - 1f).ToList();

        /// <summary>blocks 为碰撞方块（本地中心、尺寸）与伸出墙面的距离。</summary>
        /// <summary>同一处沿街房屋（拆开的几栋一起算）已种过大树；调用方在每处房屋开始前清掉。按关卡规划一处只要最左边那棵。</summary>
        public static bool TreePlanted;

        public static List<FacadePlanner.Part> Plan(HalfTimberPlanner.Spec spec, List<(Vector3 Center, Vector3 Size, float Protrude)> blocks, List<(float X, float Top, Purpose Purpose)> log, out List<Rect> reserved)
        {
            var parts = new List<FacadePlanner.Part>();
            reserved = new List<Rect>();
            blocks = Arrange(spec, blocks).OrderBy(b => b.Center.x).ToList();   // 从左到右：一栋只种最左边那棵树
            var lv = HalfTimberPlanner.Levels(spec);
            float eave = lv[spec.Floors];
            foreach (var (c, s, protrude) in blocks)
            {
                float x0 = c.x - s.x / 2, x1 = c.x + s.x / 2, bottom = c.y - s.y / 2, top = c.y + s.y / 2, cx = c.x;
                float face = HalfTimberPlanner.FrontAt(spec, top - .01f), front = face - protrude;
                Purpose purpose;
                if (s.x <= .5f && s.y > .8f) purpose = Purpose.Downpipe;
                else if (s.y > Thin)
                {
                    bool edge = bottom < .05f || x0 <= -spec.Width / 2f + .3f || x1 >= spec.Width / 2f - .3f;
                    purpose = s.x <= 2.2f && s.y >= 2 ? (edge ? Purpose.Firewall : Purpose.Breast) : Purpose.Pier;
                }
                else
                {
                    int f = HalfTimberPlanner.FloorAt(spec, top);
                    float below = lv[f], above = f + 1 <= spec.Floors ? lv[f + 1] : eave, nearest = Mathf.Abs(top - below) < Mathf.Abs(top - above) ? below : above;
                    if (top < StallTop) purpose = Purpose.Stall;
                    else if (top >= eave - .6f) purpose = Purpose.Eave;
                    else if (f == 0 && Mathf.Abs(top - above) > LevelReach) purpose = Purpose.Canopy;
                    else if (Mathf.Abs(top - nearest) <= LevelReach) purpose = s.x <= ShortWidth ? Purpose.Hoist : Purpose.Gallery;
                    else if (top - below <= 1.45f) purpose = Purpose.FlowerShelf;
                    else purpose = s.x <= ShortWidth ? Purpose.Hoist : Purpose.Pent;
                }
                log?.Add((cx, top, purpose));
                // 外观进深按用途收一收（碰撞伸出多少不必照搬，猫的路线之后贴合外观）
                float reach = purpose is Purpose.Stall or Purpose.Canopy or Purpose.Pent or Purpose.Gallery or Purpose.FlowerShelf or Purpose.Hoist
                    ? PlatformDepth : float.MaxValue;
                front = face - Mathf.Min(protrude, reach);
                // 构件和它下面的托架占的墙面：立面这里只留抹灰（雨水管太细，不让）
                // 往下多留到托架下沿（托架高约 1.2 米），左右各多 0.2 米：托架所在的整块墙面都不贴木构
                if (purpose != Purpose.Downpipe) reserved.Add(Rect.MinMaxRect(x0 - .2f, bottom - .4f, x1 + .2f, top + .2f));
                switch (purpose)
                {
                    case Purpose.Downpipe:
                        Box(parts, "Pipe", new Vector3(.14f, s.y, .14f), new Vector3(cx, c.y, face - .12f));
                        for (float y = bottom + .6f; y < top; y += 1.5f)
                            Box(parts, "Pipe", new Vector3(.22f, .06f, .12f), new Vector3(cx, y, face - .06f));
                        break;
                    case Purpose.Firewall:
                    case Purpose.Breast:
                    case Purpose.Pier:
                    {
                        // 与房屋同一套木构：抹灰墙身伸进最靠后的那段墙面（挑出越高越靠前），前面贴木构——两角立柱、每道楼层线与上下沿一道横梁，
                        // 梁间按宽窄放斜撑或交叉撑；落地的下面一段矮石基，悬空的下面一排托架，顶上一道檐板
                        float back = HalfTimberPlanner.FrontAt(spec, bottom + .01f) + .1f, depth = back - front, zc = (front + back) / 2;
                        bool grounded = bottom < .05f;
                        // 不在房屋两端的伸出墙可换成巨大旗帜或大树（按 |x| 与高度取，左右镜像的两块取到同一种）
                        bool atEdge = x0 <= -spec.Width / 2f + .3f || x1 >= spec.Width / 2f - .3f;
                        int pick = Mathf.Abs(Mathf.RoundToInt(Mathf.Abs(cx) * 7 + top * 13) + spec.Seed) % 3;
                        // 落地的高墙多半是大树，悬空的窄墙多半是旗帜，其余保留木构墙
                        if (grounded && s.y >= 4 && !TreePlanted && (atEdge ? pick == 0 : pick != 2))
                        {
                            TreePlanted = true;
                            BigTree(parts, cx, top, face);
                            break;
                        }
                        if (!atEdge && !grounded && purpose != Purpose.Pier && pick != 2) { Banner(parts, cx, s.x, bottom, top, face, (Mathf.RoundToInt(top) + spec.Seed) % 2); break; }
                        float body0 = grounded ? .45f : bottom;
                        // 墙身比碰撞宽 4 厘米：在房屋两端时侧面不与房屋侧墙共面
                        float mw = s.x + .04f;
                        if (grounded) Box(parts, "Rubble", new Vector3(mw + .06f, .5f, depth + .06f), new Vector3(cx, .25f, zc - .03f));   // 比房屋的石基高 5 厘米，顶面不共面
                        Box(parts, "HTPlaster", new Vector3(mw, top - body0, depth), new Vector3(cx, (body0 + top) / 2, zc));
                        float fz = front - .04f;
                        var rails = new List<float> { body0 + HalfTimberPlanner.Beam / 2, top - HalfTimberPlanner.Fascia / 2 };
                        foreach (float l in lv) if (l > body0 + .6f && l < top - .6f) rails.Add(l);
                        rails.Sort();
                        foreach (float y in rails.Take(rails.Count - 1)) Box(parts, "HTBeam", new Vector3(mw - .04f, HalfTimberPlanner.Beam, .08f), new Vector3(cx, y, fz));
                        // 檐板顶面高出墙身 2 厘米，立柱顶到檐板下沿：顶面不共面
                        Box(parts, "HTFascia", new Vector3(mw + .1f, HalfTimberPlanner.Fascia, depth + .1f), new Vector3(cx, top - HalfTimberPlanner.Fascia / 2 + .02f, zc - .05f));
                        // 檐板的颜色压得很暗，顶面照不亮：能踩的顶面另铺一层和木平台同样的木板
                        Box(parts, "HTBeam", new Vector3(mw + .1f, .04f, depth + .1f), new Vector3(cx, top + .04f, zc - .05f));
                        float postTop = top - HalfTimberPlanner.Fascia + .02f;
                        foreach (int side in new[] { -1, 1 })
                            Box(parts, "HTPost", new Vector3(HalfTimberPlanner.Post * 1.5f, postTop - body0, .075f), new Vector3(cx + side * (mw / 2 + .005f - HalfTimberPlanner.Post * .75f), (body0 + postTop) / 2, fz + .0025f));
                        for (int k = 0; k + 1 < rails.Count; k++)
                        {
                            float ya = rails[k] + HalfTimberPlanner.Beam / 2, yb = rails[k + 1] - HalfTimberPlanner.Beam / 2;
                            if (yb - ya < .4f) continue;
                            float ua = x0 + HalfTimberPlanner.Post * 1.5f, ub = x1 - HalfTimberPlanner.Post * 1.5f;
                            FrontBrace(parts, (k % 2 == 0) == (cx < 0) ? ua : ub, ya, (k % 2 == 0) == (cx < 0) ? ub : ua, yb, fz + .005f);
                            if (s.x > 1.2f) FrontBrace(parts, (k % 2 == 0) == (cx < 0) ? ub : ua, ya, (k % 2 == 0) == (cx < 0) ? ua : ub, yb, fz + .01f);
                        }
                        // 侧面只封边：前角立柱、伸进房屋墙面处每段一根立柱，横梁与正面同高（楼层线与房屋侧墙的楼层梁对齐），不放斜撑与窗
                        float postW = HalfTimberPlanner.Post * 1.5f;
                        foreach (int sd in new[] { -1, 1 })
                        {
                            float plane = cx + sd * mw / 2;
                            Vector3 SideAt(float z, float y, float d) => new Vector3(plane + sd * d / 2, y, z);
                            Box(parts, "HTPost", new Vector3(.075f, postTop - body0, postW), SideAt(front + postW / 2, (body0 + postTop) / 2, .075f));
                            foreach (float y in rails.Take(rails.Count - 1))
                            {
                                float zEnd = HalfTimberPlanner.FrontAt(spec, y + .01f) - .02f;
                                if (zEnd - front > postW + .1f)
                                    Box(parts, "HTBeam", new Vector3(.065f, HalfTimberPlanner.Beam, zEnd - front - postW), SideAt((front + postW + zEnd) / 2, y, .065f));
                            }
                            for (int k = 0; k + 1 < rails.Count; k++)
                            {
                                float ya = rails[k] + HalfTimberPlanner.Beam / 2, yb = k + 2 == rails.Count ? postTop : rails[k + 1] - HalfTimberPlanner.Beam / 2;
                                float z1 = HalfTimberPlanner.FrontAt(spec, (ya + yb) / 2) - .02f;
                                if (yb - ya < .3f || z1 - front < postW * 2 + .1f) continue;
                                Box(parts, "HTPost", new Vector3(.07f, yb - ya, postW), SideAt(z1 - postW / 2, (ya + yb) / 2, .07f));
                            }
                        }
                        break;
                    }
                    // 可跳跃的平台按高度分几种样子，进深一律 PlatformDepth（侧面伸出墙的 2/3）
                    case Purpose.Stall:
                        Deck(parts, x0, x1, top, face, front);
                        foreach (float px in new[] { x0 + .12f, x1 - .12f })
                            Box(parts, "HTPost", new Vector3(.14f, top - .12f, .14f), new Vector3(px, (top - .12f) / 2, front + .12f));
                        break;
                    case Purpose.Canopy:
                    case Purpose.Pent:
                        Slope(parts, x0, x1, top, face, front);
                        if (purpose == Purpose.Canopy && top < 3.4f)
                            foreach (float px in new[] { x0 + .12f, x1 - .12f })
                                Box(parts, "HTPost", new Vector3(.14f, top - .2f, .14f), new Vector3(px, (top - .2f) / 2, front + .12f));
                        break;
                    case Purpose.Gallery:
                        TimberPlatform(parts, x0, x1, top, face, front);
                        break;
                    case Purpose.FlowerShelf:
                        Deck(parts, x0, x1, top, face, front, .1f);
                        Box(parts, "HTFlowerBox", new Vector3(s.x - .1f, .25f, .22f), new Vector3(cx, top - .1f - .13f, front + .12f));
                        break;
                    case Purpose.Hoist:
                        // 吊货横梁：一根粗梁从墙里挑出，梁上铺板供落脚
                        Deck(parts, x0, x1, top, face, front, .1f);
                        Box(parts, "HTBeam", new Vector3(.25f, .25f, face - front + .3f), new Vector3(cx, top - .1f - .125f, (front + face + .3f) / 2));
                        break;
                    case Purpose.Eave:
                        Box(parts, "HTFascia", new Vector3(s.x + .02f, s.y + .08f, face - front), new Vector3(cx, c.y - .04f, (front + face) / 2));
                        break;
                }
            }
            return parts;
        }

        /// <summary>可跳跃平台的进深（从墙面到前沿，米）：所有平台一样深，见 SetPlatformDepth。</summary>
        public static float PlatformDepth = 1.1f;

        /// <summary>按侧面伸出墙定平台进深：取所有竖墙（高于薄平台、宽过雨水管）伸出立面距离的中位数的 2/3，所有平台一样深。</summary>
        public static void SetPlatformDepth(IEnumerable<(Vector3 Center, Vector3 Size, float Protrude)> blocks)
        {
            var walls = blocks.Where(b => b.Size.y > Thin && b.Size.x > .5f).Select(b => b.Protrude).OrderBy(p => p).ToList();
            PlatformDepth = walls.Count > 0 ? walls[walls.Count / 2] * 2 / 3f : 1.1f;
        }

        /// <summary>可跳跃的木平台：木板台面顶面与碰撞齐平，前沿一道 0.3 米檐板（楼间平台也用它）。</summary>
        public static void TimberPlatform(List<FacadePlanner.Part> parts, float x0, float x1, float top, float back, float front)
        {
            Deck(parts, x0, x1, top, back, front);
            Box(parts, "HTFascia", new Vector3(x1 - x0, .3f, .08f), new Vector3((x0 + x1) / 2, top - .12f - .15f, front + .04f));
        }

        // 木板平台：顶面与碰撞齐平，从墙面伸到前沿
        private static void Deck(List<FacadePlanner.Part> parts, float x0, float x1, float top, float face, float front, float thick = .12f) =>
            Box(parts, "HTBeam", new Vector3(x1 - x0, thick, face - front), new Vector3((x0 + x1) / 2, top - thick / 2, (front + face) / 2));

        // 单坡小屋面：墙边高、前沿低；平均高度与碰撞顶面齐平，猫看上去踩在瓦上
        private static void Slope(List<FacadePlanner.Part> parts, float x0, float x1, float top, float face, float front)
        {
            float depth = face - front, len = depth / Mathf.Cos(20 * Mathf.Deg2Rad) + .1f;
            parts.Add(new FacadePlanner.Part
            {
                Shape = TexelBlock.Shape.Box, Size = new Vector3(x1 - x0 + .1f, .12f, len), Center = new Vector3((x0 + x1) / 2, top - .06f, (front + face) / 2),
                Euler = new Vector3(-20, 0, 0), Key = "HTRoofZ",
            });
            Box(parts, "HTFascia", new Vector3(x1 - x0 + .1f, .2f, .06f), new Vector3((x0 + x1) / 2, top - depth * .18f - .2f, front + .03f));
        }

        /// <summary>
        /// 平台照关卡规划（地图）摆：位置、宽度、高度与碰撞一致，不吸附开间线、不补镜像。
        /// </summary>
        private static List<(Vector3 Center, Vector3 Size, float Protrude)> Arrange(HalfTimberPlanner.Spec spec, List<(Vector3 Center, Vector3 Size, float Protrude)> blocks) => blocks.ToList();

        // 立在平台正面的斜撑（绕 z 转），z 为构件中心
        private const float BannerYaw = 50;

        // 巨大旗帜：竖着挂，旗面从墙边斜着伸向街上（绕竖轴转 50°，与墙面的夹角），左边那头靠墙。一根横杆架在顶上，一根挑臂接到墙。
        // 碰撞不变；旗面转过之后屏幕上的宽度要盖住碰撞
        private static void Banner(List<FacadePlanner.Part> parts, float cx, float blockWidth, float bottom, float top, float face, int kind)
        {
            float rad = BannerYaw * Mathf.Deg2Rad, rod = top - .1f, h = rod - .06f - bottom;
            float width = Mathf.Max(1.2f, Mathf.Min(blockWidth / Mathf.Cos(rad), h * .75f));
            float z = face - .12f - width * Mathf.Sin(rad) / 2;
            var yaw = new Vector3(0, BannerYaw, 0);
            parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Key = kind == 0 ? "HTBanner1" : "HTBanner2", Size = new Vector3(width, h, .02f), Center = new Vector3(cx, rod - .06f - h / 2, z), Euler = yaw });
            parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Key = "HTBeam", Size = new Vector3(width + .1f, .12f, .12f), Center = new Vector3(cx, rod, z), Euler = yaw });
            Box(parts, "HTBeam", new Vector3(.12f, .12f, .2f), new Vector3(cx - width * Mathf.Cos(rad) / 2, rod, face - .1f));
        }

        public const float TreeTrunk = 2f;

        // 挡路的大树：树干占地 2 × 2 米（宽 × 进深，贴着房屋墙面），通高到墙顶下，分两段收分，根部四角外撇；
        // 顶上两根粗斜枝，树冠由大小叶团前、中、后三层拼成，前层在树干之前
        private static void BigTree(List<FacadePlanner.Part> parts, float cx, float top, float face)
        {
            float t = TreeTrunk, z = face - t / 2 - .02f, mid = top * .5f, crown = top - .5f;
            Box(parts, "Bark", new Vector3(t, mid, t), new Vector3(cx, mid / 2, z));
            Box(parts, "Bark", new Vector3(t * .8f, crown - mid, t * .8f), new Vector3(cx, (mid + crown) / 2, z));
            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
                Box(parts, "Bark", new Vector3(.4f, .5f, .4f), new Vector3(cx + sx * (t / 2 + .1f), .25f, z + sz * (t / 2 - .3f)));
            foreach (int sd in new[] { -1, 1 })
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(2f, .45f, .6f), Center = new Vector3(cx + sd * 1.2f, crown - .2f, z - .2f),
                    Euler = new Vector3(0, 0, sd * 30), Key = "Bark",
                });
            // 树冠约 6 × 4 米
            foreach (var (dx, dy, dz) in new[] { (-1.5f, -.3f, .3f), (1.5f, -.3f, .32f), (0f, 1f, .34f), (-1.6f, 0f, 1.2f), (1.6f, .1f, 1.22f), (-.8f, .4f, 2.2f), (.8f, .6f, 2.22f) })
                Box(parts, "LeavesA", new Vector3(3f, 2f, .02f), new Vector3(cx + dx, top + dy, face - dz));
            foreach (int sd in new[] { -1, 1 })
            {
                Box(parts, "LeavesB", new Vector3(56 / 32f, 38 / 32f, .02f), new Vector3(cx + sd * 2.6f, top - 1.1f, face - 2.26f - sd * .02f));
                Box(parts, "LeavesC", new Vector3(1f, 22 / 32f, .02f), new Vector3(cx + sd * 1.1f, top + 2f, face - 2.3f - sd * .02f));
            }
        }

        private static void FrontBrace(List<FacadePlanner.Part> parts, float ua, float ya, float ub, float yb, float z)
        {
            float du = ub - ua, dy = yb - ya;
            parts.Add(new FacadePlanner.Part
            {
                Shape = TexelBlock.Shape.Box, Size = new Vector3(Mathf.Sqrt(du * du + dy * dy), HalfTimberPlanner.Beam * .7f, .065f),
                Center = new Vector3((ua + ub) / 2, (ya + yb) / 2, z), Euler = new Vector3(0, 0, Mathf.Atan2(dy, du) * Mathf.Rad2Deg), Key = "HTBeam",
            });
        }

        private static void Box(List<FacadePlanner.Part> parts, string key, Vector3 size, Vector3 center) =>
            parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = size, Center = center, Key = key });
    }
}
