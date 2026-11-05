using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 不进入的沿街房屋：立面前方的碰撞（猫走的那条路紧贴立面）装成真实的立面构件（纯 C#，房屋本地坐标，与 FacadePlanner 相同：x 居中、y 自地面、前为 -z）。
    /// 先由 Targets 给出平台顶面，FacadePlanner.PassableLevels 据此选层高，让楼层地面尽量落在平台上；再按平台与楼层的关系选构件：
    /// 店面高度以内做木雨棚（店铺带条纹垂边；低于 2.4 米的从地面立两根木柱，像街边摊棚），楼层地面 ±0.35 米内做石阳台（只有它开阳台门，门在这一层里），
    /// 窗台附近做石窗台花架，其余高度做木挑台（搁栅插进墙、斜撑），店铺二层做顶上能站的挑出招牌；
    /// 落地的厚块做带隅石的石壁柱，悬空的厚块做挑出的石凸窗（够高够宽的正面开小窗）、高的做石烟囱腔，都由逐级收进的石托托住；竖平台做木柱加铁箍。
    /// 看得见的进深约 1 米（盖住猫站的位置，碰撞前面多出的部分不画）。只让出构件本身与阳台门占的墙面，平台上方的窗照常开。
    /// </summary>
    public static class FacadeLedgePlanner
    {
        public struct Input
        {
            public string Name;
            public HouseType Type;
            public float Width;                  // 房屋宽（立面）
            public float Face;                   // 立面正面（本地 z）
            public float LaneFront, LaneBack;    // 猫走的那条路（本地 z）
            public float Top;                    // 墙顶
            public List<InteriorPlanner.Block> Blocks;
            public List<float> Levels;           // 各层地面高度（含 0）与立面墙顶，见 FacadePlanner.PassableLevels
        }

        public struct Result
        {
            public List<FacadePlanner.Part> Parts;
            public List<Rect> Reserved, Doors;
            public List<float> Courses;          // 阳台的楼板高度：立面在这里加一道石带
        }

        private const float Thin = .4f, LevelReach = .35f;

        private static bool IsShop(HouseType type) => type is HouseType.ShopDwelling or HouseType.PublicHouse or HouseType.Undertaker;

        /// <summary>希望楼层地面落上去的平台顶面（x 高度、y 权重 = 平台宽）：店面高度以内的做雨棚，不算。</summary>
        public static List<Vector2> Targets(Input input)
        {
            float shopTop = IsShop(input.Type) ? 4.6f : 0;
            return input.Blocks.Where(b => b.Shape == TexelBlock.Shape.Box && b.Size.y <= Thin && b.Size.x > Thin)
                .Select(b => new Vector2(b.Center.y + b.Size.y / 2, b.Size.x))
                .Where(t => t.x >= 2.8f && t.x > shopTop && t.x < input.Top - 1.5f).ToList();
        }

        public static Result Plan(Input input)
        {
            var parts = new List<FacadePlanner.Part>();
            var reserved = new List<Rect>();
            var doors = new List<Rect>();
            var courses = new List<float>();
            var random = new System.Random(FacadePlanner.StableHash(input.Name + "/facade-ledges"));
            bool shop = IsShop(input.Type);
            float face = input.Face;
            // 看得见的进深：从立面到猫站的位置再往前 0.34 米（猫半径 0.28），不超过碰撞前沿
            float laneMid = (input.LaneFront + input.LaneBack) / 2;
            float depth = Mathf.Clamp(face - laneMid + .34f, .6f, face - input.LaneFront + .08f);
            float front = face - depth, zc = face - depth / 2;
            var levels = input.Levels ?? new List<float> { 0, input.Top };
            float groundTop = levels.Count > 2 ? levels[1] : input.Top;

            void Box(Vector3 size, Vector3 center, string key, Vector3? euler = null)
            {
                if (size.x <= .001f || size.y <= .001f || size.z <= .001f) return;
                float bottom = center.y - size.y / 2;
                if (bottom < 0 && euler == null) { size.y += bottom; center.y -= bottom / 2; }
                parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = size, Center = center, Key = key, Corner = TexelBlock.Corner.BottomRight, Euler = euler ?? Vector3.zero });
            }

            // 从立面斜伸到前沿下方的撑（+z 端靠墙、在下）
            void Brace(float x, float yTop, float drop, float reach, float thick, string key)
            {
                float len = Mathf.Sqrt(drop * drop + reach * reach), angle = Mathf.Atan2(drop, reach) * Mathf.Rad2Deg;
                Box(new Vector3(thick, thick, len), new Vector3(x, yTop - drop / 2, face - reach / 2), key, new Vector3(angle, 0, 0));
            }

            // 逐级收进的石托：宽 w、自 y 往下，最外一级伸到前沿
            void Corbels(float x, float y, float w, int tiers)
            {
                for (int k = 0; k < tiers; k++)
                {
                    float d = depth * (.85f - .27f * k), h = .16f;
                    if (d < .15f) break;
                    Box(new Vector3(w - .04f * k, h, d), new Vector3(x, y - h * (k + .5f), face - d / 2), "Trim");
                }
            }

            float Headroom(InteriorPlanner.Block b)
            {
                float top = b.Center.y + b.Size.y / 2;
                return input.Blocks.Where(o => o.Center.y - o.Size.y / 2 > top + .05f && Mathf.Abs(o.Center.x - b.Center.x) < (o.Size.x + b.Size.x) / 2 - .05f)
                    .Select(o => o.Center.y - o.Size.y / 2).Append(input.Top).Min() - top;
            }

            foreach (var b in input.Blocks.Where(b => b.Shape == TexelBlock.Shape.Box).OrderBy(b => b.Center.y))
            {
                Vector3 c = b.Center, s = b.Size;
                float x0 = c.x - s.x / 2, x1 = c.x + s.x / 2, bottom = c.y - s.y / 2, top = c.y + s.y / 2;

                if (s.x <= Thin && s.y > Thin)
                {
                    // 竖平台：木柱贴墙，每 1.2 米一道铁箍
                    Box(new Vector3(s.x, s.y, s.z), new Vector3(c.x, c.y, c.z), "WoodDark");
                    for (float y = bottom + .4f; y < top - .2f; y += 1.2f)
                        Box(new Vector3(s.x + .06f, .06f, face - (c.z - s.z / 2) + .02f), new Vector3(c.x, y, (face + c.z - s.z / 2) / 2), "Pipe");
                    reserved.Add(new Rect(x0 - .2f, bottom, s.x + .4f, s.y));
                    continue;
                }

                if (s.y <= Thin)
                {
                    // 最近的楼层（不含地面与墙顶）
                    int level = -1;
                    for (int k = 1; k < levels.Count - 1; k++)
                        if (Mathf.Abs(levels[k] - top) <= LevelReach && (level < 0 || Mathf.Abs(levels[k] - top) < Mathf.Abs(levels[level] - top))) level = k;
                    int storey = levels.FindLastIndex(l => l <= top + LevelReach);   // 平台所在的那一层
                    storey = Mathf.Clamp(storey, 0, levels.Count - 2);
                    float storeyBase = levels[storey];

                    if (top >= 1.6f && top <= Mathf.Min(groundTop + LevelReach, 4.6f) && (level < 0 || shop))
                        Canopy(c, s, x0, x1, top);
                    else if (level > 0)
                        Balcony(c, s, x0, x1, top, levels[level], levels[level + 1] - levels[level], Headroom(b));
                    else if (Mathf.Abs(top - (storeyBase + .8f)) <= .3f && storey > 0)
                        Sill(c, s, x0, x1, top);
                    else if (shop && storey == 1)
                        SignShelf(c, s, x0, x1, top);
                    else
                        Gallery(c, s, x0, x1, top);
                    continue;
                }

                // 厚块：前后从立面到看得见的前沿
                if (bottom <= .1f)
                {
                    // 石壁柱：方石墙身，底部毛石勒脚，前面两角隅石，顶上石压顶
                    Box(new Vector3(s.x, top, depth), new Vector3(c.x, top / 2, zc), "AshlarSide");
                    Box(new Vector3(s.x + .06f, Mathf.Min(.6f, top), depth + .06f), new Vector3(c.x, Mathf.Min(.6f, top) / 2, zc - .03f), "Rubble");
                    Quoins(x0, x1, .6f, top - .14f);
                    Box(new Vector3(s.x + .12f, .14f, depth + .1f), new Vector3(c.x, top - .07f, zc - .05f), "Trim");
                    reserved.Add(new Rect(x0 - .1f, 0, s.x + .2f, top + .1f));
                    continue;
                }

                Box(new Vector3(s.x, s.y, depth), new Vector3(c.x, c.y, zc), "AshlarSide");
                Box(new Vector3(s.x + .12f, .14f, depth + .1f), new Vector3(c.x, top - .07f, zc - .05f), "Trim");
                Box(new Vector3(s.x + .06f, .12f, depth + .06f), new Vector3(c.x, bottom + .06f, zc - .03f), "Trim");
                if (s.y > 2.5f)
                {
                    // 石烟囱腔：高的厚块，正面两角隅石
                    Quoins(x0, x1, bottom + .2f, top - .2f);
                }
                else if (s.y >= 1.2f && s.x >= 1f)
                {
                    // 挑出的石凸窗：正面一扇小窗（窗台与平过梁）
                    float ww = Mathf.Min(.9f, s.x - .5f), wh = Mathf.Min(1.1f, s.y - .6f), wy = bottom + .25f + (s.y - .4f - wh) / 2;
                    Box(new Vector3(ww, wh, .04f), new Vector3(c.x, wy + wh / 2, front - .02f), "Window");
                    Box(new Vector3(ww + .2f, .1f, .14f), new Vector3(c.x, wy - .05f, front - .05f), "Trim");
                    Box(new Vector3(ww + .2f, .16f, .08f), new Vector3(c.x, wy + wh + .08f, front - .04f), "Trim");
                }
                for (float x = x0 + .3f; x <= x1 - .3f + 1e-3f; x += Mathf.Max(.6f, (s.x - .6f) / Mathf.Max(1, Mathf.RoundToInt((s.x - .6f) / .8f))))
                {
                    Corbels(x, bottom, .3f, 3);
                    if (s.x - .6f < .1f) break;
                }
                reserved.Add(new Rect(x0 - .1f, bottom - .6f, s.x + .2f, s.y + .7f));
            }
            return new Result { Parts = parts, Reserved = reserved, Doors = doors, Courses = courses };

            // 前面两角的隅石：长短相间
            void Quoins(float x0, float x1, float y0, float y1)
            {
                int i = 0;
                for (float y = y0; y + .36f <= y1; y += .4f, i++)
                {
                    float qw = i % 2 == 0 ? .3f : .18f;
                    Box(new Vector3(qw, .36f, .05f), new Vector3(x0 + qw / 2, y + .18f, front - .025f), "Trim");
                    Box(new Vector3(qw, .36f, .05f), new Vector3(x1 - qw / 2, y + .18f, front - .025f), "Trim");
                }
            }

            // 木雨棚：顶面与碰撞齐平；店铺前沿一排条纹垂边，住宅只有一道深色封檐板；
            // 高于 2.4 米的两根铁斜撑从墙上接到前沿，更低的像街边摊棚从地面立两根木柱
            void Canopy(Vector3 c, Vector3 s, float x0, float x1, float top)
            {
                Box(new Vector3(s.x, .12f, depth), new Vector3(c.x, top - .06f, zc), "Timber");
                Box(new Vector3(s.x + .04f, .2f, .06f), new Vector3(c.x, top - .1f, front - .03f), "WoodDark");
                if (shop)
                {
                    bool second = random.NextDouble() < .5;
                    float sw = second ? 1.25f : 1.16f, sh = second ? .84f : .78f;
                    int n = Mathf.Max(1, Mathf.FloorToInt(s.x / sw));
                    for (int i = 0; i < n; i++)
                        Box(new Vector3(sw, sh, .02f), new Vector3(c.x - sw * n / 2 + sw * (i + .5f), top - .2f - sh / 2 + .06f, front - .07f), second ? "SpriteStripe2" : "SpriteStripe1");
                }
                if (top >= 2.4f)
                {
                    float drop = Mathf.Min(1.1f, top - .3f);
                    foreach (float x in new[] { x0 + .15f, x1 - .15f }) Brace(x, top - .12f, drop, depth, .05f, "Pipe");
                    reserved.Add(new Rect(x0 - .1f, top - drop - .1f, s.x + .2f, drop + .3f));
                }
                else
                {
                    foreach (float x in new[] { x0 + .1f, x1 - .1f })
                        Box(new Vector3(.12f, top - .12f, .12f), new Vector3(x, (top - .12f) / 2, front - .06f), "WoodDark");   // 柱子在猫前面
                    Box(new Vector3(s.x, .1f, .1f), new Vector3(c.x, top - .2f, face - .05f), "WoodDark");
                    reserved.Add(new Rect(x0 - .1f, top - .4f, s.x + .2f, .6f));
                }
            }

            // 石阳台：楼板高度的深色石板，前沿一道线脚、一道低挡边，两端铁侧栏，下面每 0.8 米一只三级石托；
            // 立面在石板下沿加一道石带；够宽、头顶够高时在这一层开阳台门（门高不超过层高减 0.4 米），门边可放木花槽
            void Balcony(Vector3 c, Vector3 s, float x0, float x1, float top, float floor, float storeyHeight, float head)
            {
                Box(new Vector3(s.x, .18f, depth), new Vector3(c.x, top - .09f, zc), "AshlarSide");
                Box(new Vector3(s.x + .06f, .1f, .1f), new Vector3(c.x, top - .13f, front + .02f), "Trim");
                Box(new Vector3(s.x, .1f, .08f), new Vector3(c.x, top + .05f, front + .04f), "Trim");
                foreach (float x in new[] { x0 + .03f, x1 - .03f })
                {
                    Box(new Vector3(.04f, .85f, .04f), new Vector3(x, top + .425f, front + .06f), "Pipe");
                    Box(new Vector3(.04f, .04f, depth - .06f), new Vector3(x, top + .85f, zc + .03f), "Pipe");
                    Box(new Vector3(.03f, .85f, .03f), new Vector3(x, top + .425f, zc), "Pipe");
                }
                int n = Mathf.Max(2, Mathf.RoundToInt((s.x - .3f) / .8f) + 1);
                for (int i = 0; i < n; i++) Corbels(x0 + .15f + (s.x - .3f) * i / (n - 1), top - .18f, .28f, 3);
                courses.Add(top);
                reserved.Add(new Rect(x0 - .15f, top - .7f, s.x + .3f, .7f));

                float dw = Mathf.Min(1.1f, s.x - .6f), dh = Mathf.Min(2.2f, storeyHeight - .4f - (top - floor));
                if (dw < .8f || dh < 1.9f || head < dh + .2f) return;
                float dx = c.x + (float)(random.NextDouble() - .5) * Mathf.Max(0, s.x - dw - .8f);
                doors.Add(new Rect(dx - dw / 2, top, dw, dh));
                reserved.Add(new Rect(dx - dw / 2 - .25f, top, dw + .5f, dh + .25f));
                if (random.NextDouble() < .5)
                    foreach (float sx in new[] { -1f, 1f })
                    {
                        float px = dx + sx * (dw / 2 + .25f);
                        if (px < x0 + .25f || px > x1 - .25f) continue;
                        Box(new Vector3(.4f, .2f, .22f), new Vector3(px, top + .1f, face - .14f), "WoodDark");
                        Box(new Vector3(32 / 32f, 22 / 32f, .02f), new Vector3(px, top + .2f + 11 / 32f, face - .16f), "LeavesC");
                    }
            }

            // 石窗台花架：在窗台高度的一条深色石板，前沿线脚，两只石托；靠墙一排木花槽（窗照常开在上面）
            void Sill(Vector3 c, Vector3 s, float x0, float x1, float top)
            {
                Box(new Vector3(s.x, .14f, depth), new Vector3(c.x, top - .07f, zc), "AshlarSide");
                Box(new Vector3(s.x + .06f, .08f, .08f), new Vector3(c.x, top - .11f, front + .02f), "Trim");
                foreach (float x in new[] { x0 + .2f, x1 - .2f }) Corbels(x, top - .14f, .24f, 2);
                for (float px = x0 + .4f; px <= x1 - .4f; px += 1.1f)
                {
                    Box(new Vector3(.5f, .18f, .2f), new Vector3(px, top + .09f, face - .12f), "WoodDark");
                    if (random.NextDouble() < .7) Box(new Vector3(32 / 32f, 22 / 32f, .02f), new Vector3(px, top + .18f + 11 / 32f, face - .14f), "LeavesC");
                }
                reserved.Add(new Rect(x0 - .1f, top - .55f, s.x + .2f, .4f));
            }

            // 木挑台：木板面，前沿一道封边梁，每 0.6 米一根插进墙的搁栅，两端斜撑落在墙上的木垫梁上
            void Gallery(Vector3 c, Vector3 s, float x0, float x1, float top)
            {
                Box(new Vector3(s.x, .1f, depth), new Vector3(c.x, top - .05f, zc), "Timber");
                Box(new Vector3(s.x + .04f, .16f, .1f), new Vector3(c.x, top - .18f, front + .05f), "WoodDark");
                for (float x = x0 + .1f; x <= x1 - .1f + 1e-3f; x += Mathf.Max(.4f, (s.x - .2f) / Mathf.Max(1, Mathf.RoundToInt((s.x - .2f) / .6f))))
                    Box(new Vector3(.08f, .12f, depth - .1f), new Vector3(x, top - .16f, face - (depth - .1f) / 2), "WoodDark");
                float drop = Mathf.Min(.9f, top - .4f);
                Box(new Vector3(s.x - .1f, .14f, .08f), new Vector3(c.x, top - .2f - drop, face - .04f), "WoodDark");
                foreach (float x in new[] { x0 + .2f, x1 - .2f }) Brace(x, top - .2f, drop, depth - .12f, .08f, "WoodDark");
                reserved.Add(new Rect(x0 - .1f, top - drop - .35f, s.x + .2f, drop + .35f));
            }

            // 挑出的招牌：前沿一块 0.6 米高的招牌板，顶上木盖板，两端铁挑杆与斜拉杆接到墙上
            void SignShelf(Vector3 c, Vector3 s, float x0, float x1, float top)
            {
                Box(new Vector3(s.x, .08f, depth), new Vector3(c.x, top - .04f, zc), "Timber");
                Box(new Vector3(s.x, .6f, .08f), new Vector3(c.x, top - .38f, front + .04f), "Sign");
                Box(new Vector3(s.x + .06f, .1f, .12f), new Vector3(c.x, top - .05f, front + .06f), "WoodDark");
                foreach (float x in new[] { x0 + .12f, x1 - .12f })
                {
                    Box(new Vector3(.05f, .05f, depth), new Vector3(x, top - .1f, zc), "Pipe");
                    Brace(x, top - .1f, .7f, depth - .05f, .04f, "Pipe");
                }
                reserved.Add(new Rect(x0 - .1f, top - .9f, s.x + .2f, .9f));
            }
        }
    }
}
