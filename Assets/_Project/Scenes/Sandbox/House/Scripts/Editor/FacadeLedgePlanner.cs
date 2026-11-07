using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 不进入的沿街房屋：立面前方的碰撞（猫走的那条路紧贴立面）装成真实的立面构件（纯 C#，房屋本地坐标，与 FacadePlanner 相同：x 居中、y 自地面、前为 -z）。
    /// 每块平台先回答“住在这里的人为什么要有它”，再决定外观，见 Docs/chapter1/第1章房屋与路线规划.md 第 3 节：
    /// 街边摊棚、店铺雨棚、住户披檐、楼层腰线、窗台花槽、晾衣挑台、窗上小棚、招牌挑架、吊货台、杂物架、水箱台、鸽笼、屋檐。
    /// 平台不和门绑定：立面的门只开在一楼。楼上的平台尽量和一扇窗发生关系（人从窗里够得到，或它给窗挡雨），这扇窗由平台向立面要（Windows）。
    /// 支撑和垂边不伸进下方的平台，道具不顶到上方的平台。
    /// 看得见的进深约 1 米（盖住猫站的位置，碰撞前面多出的部分不画）。只让出构件本身占的墙面，平台上方的窗照常开。
    /// 每块能站的平台都有一盏提示光（Cues）：灯在平台上方、照亮顶面，光要有看得见的来由：亮着的窗、店铺橱窗或墙上的小壁灯。
    /// Resolve 负责消除穿插：立面构件和其它平台的构件穿进平台或墙的实体时，长条的切开，贴图件整件去掉。
    /// </summary>
    public static class FacadeLedgePlanner
    {
        public enum Purpose
        {
            Stall,       // 街边摊棚：小贩搭的，从地面立柱
            ShopCanopy,  // 店铺雨棚：给橱窗和门口遮雨
            LeanTo,      // 住户披檐：一楼门窗上方的遮雨木棚
            Belt,        // 楼层腰线：沿楼层的挑出石带，导开墙面的雨水
            WindowBox,   // 窗台花槽：一扇窗下面的石窗台和花槽
            SignShelf,   // 招牌挑架：店铺二层挑出的招牌
            Drying,      // 晾衣挑台：窗下的木挑台，人从窗里伸手晾衣
            WindowHood,  // 窗上小棚：窗上方给窗挡雨的小木棚
            Storage,     // 杂物架：够不着窗的挑台，堆放杂物
            Hoist,       // 吊货台：仓库吊运货物
            Cistern,     // 水箱台：雨水管接到的小水箱
            PigeonLoft,  // 鸽笼：高处养鸽子的木笼
            Eave,        // 屋檐：墙顶下方挑出的檐口
        }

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
            public System.Func<float, float> RoofAt;   // 可踩坡屋顶在本地 x 处的高度（没有坡屋顶为 null）：屋面上的竖平台只画到屋面
            public bool NoBelt;                  // 不做楼层腰线（第 2 章：薄石带从镜头看不出是能站的平台，策划 11-07 说没做贴图），改按挑台、花槽等选
        }

        /// <summary>一块平台或墙占的实体。First、Last 为它自己的部件在 Parts 里的范围；Solid 为厚块（别的平台的部件也要让开）。</summary>
        public struct Volume
        {
            public Bounds Box;
            public int First, Last;
            public bool Solid;
        }

        /// <summary>向下的聚光灯：灯的位置、灯到平台的高度、锥角（度）。</summary>
        public struct Cone
        {
            public Vector3 Position;
            public float Height, Angle;
            public float Brightness;   // 照到的面有多亮；0 用平台提示光的默认值

            /// <summary>锥形罩住宽 width 的平台，边缘多出一点。</summary>
            public static float AngleFor(float width, float height) =>
                Mathf.Clamp(2 * Mathf.Atan((width / 2 + .25f) / height) * Mathf.Rad2Deg, 25, 130);
        }

        public struct Result
        {
            public List<FacadePlanner.Part> Parts;
            public List<Rect> Reserved;
            public List<Rect> Windows;           // 花槽要求立面开的窗（本地 x、y）
            public List<float> Courses;          // 腰线的高度：立面在这里加一道石带
            public bool Canopied;                // 一楼有平台做的雨棚或摊棚：店面不再加自己的雨棚
            public List<(float X, float Top, Purpose Purpose)> Purposes;   // 每块薄平台的用途，写进日志供核对
            public List<Volume> Volumes;         // 平台和墙占的实体，见 Resolve
            public List<Cone> Cues;              // 平台的提示光（本地坐标）：向下的聚光灯，照顶面
            public List<Vector3> SideCues;       // 平台侧面的提示光：在前沿外、略低于顶面，照亮朝街的那一面
            public List<Cone> UnderCues;         // 低处突出物的下方：向下照地面
        }

        private const float Thin = .4f, LevelReach = .35f;
        private const float UnderReach = 4.5f, UnderBrightness = 4f;   // 底面不高于这个高度的突出物，下方补一盏灯照地面
        private const float BlockingDepth = 3f;   // 落地的墙从立面往街上伸这么深，横过整条人行道：看得出猫为什么绕不过去，只能跳上去
        private const float StallTop = 2.4f;      // 低于它的平台人站不到下面的门窗，只能是街边摊棚
        private const float ShopTop = 4.6f;       // 店面高度
        private const float BeltWidth = 3f;       // 这么宽、又落在楼层线上的平台才像腰线
        private const float EaveReach = 1.2f;     // 离墙顶这么近的是屋檐
        private const float DryingWidth = 1.6f;   // 窄于它晾不了衣服，只能放小东西
        private const int MaxDrying = 2;          // 一栋楼晾衣的不超过这么多，否则满墙都是衣服
        private static readonly (string Key, float W, float H)[] Clothes =
        {
            ("ClothShirt", .56f, .59f), ("ClothTrousers", .41f, .84f), ("ClothApron", .44f, .56f), ("ClothDress", .5f, .94f), ("ClothSocks", .22f, .31f),
        };

        private static bool IsShop(HouseType type) => type is HouseType.ShopDwelling or HouseType.PublicHouse or HouseType.Undertaker;

        /// <summary>希望楼层地面落上去的平台顶面（x 高度、y 权重 = 平台宽）：店面高度以内的做雨棚，不算。</summary>
        public static List<Vector2> Targets(Input input)
        {
            float shopTop = IsShop(input.Type) ? ShopTop : 0;
            return input.Blocks.Where(b => b.Shape == TexelBlock.Shape.Box && b.Size.y <= Thin && b.Size.x > Thin)
                .Select(b => new Vector2(b.Center.y + b.Size.y / 2, b.Size.x))
                .Where(t => t.x >= 2.8f && t.x > shopTop && t.x < input.Top - 1.5f).ToList();
        }

        // 整张贴图的部件切开会变形：碰到就整件去掉
        private static bool Whole(string key) => key.StartsWith("Sprite") || key.StartsWith("Cloth") || key.StartsWith("Leaves") ||
            key is "Sign" or "SignHang" or "Lamp" or "Laundry" or "Crate" or "Window" or "WindowGlow" or "Door" or "DoorArch" or "Awning" or "Close";

        /// <summary>合并立面和平台的部件并消除穿插，返回结果；clipped、removed 为切开和去掉的件数。</summary>
        public static List<FacadePlanner.Part> Resolve(List<FacadePlanner.Part> facade, Result ledges, out int clipped, out int removed)
        {
            int cut = 0, gone = 0;
            var result = new List<FacadePlanner.Part>();
            void Add(FacadePlanner.Part part, IEnumerable<Volume> volumes)
            {
                // 屋架和坡屋面在所有平台之上，斜板的外接盒又很大：不参与切除，否则整片屋面会被删掉
                if (part.Shape == TexelBlock.Shape.Prism || part.Key == "Roof") { result.Add(part); return; }
                var pieces = new List<FacadePlanner.Part> { part };
                foreach (var volume in volumes)
                {
                    var next = new List<FacadePlanner.Part>();
                    foreach (var piece in pieces)
                    {
                        if (!Penetrates(piece, volume.Box)) { next.Add(piece); continue; }
                        if (piece.Shape != TexelBlock.Shape.Box || piece.Euler != Vector3.zero || Whole(piece.Key)) { gone++; continue; }
                        cut++;
                        next.AddRange(Subtract(piece, volume.Box));
                    }
                    pieces = next;
                }
                result.AddRange(pieces);
            }
            foreach (var part in facade) Add(part, ledges.Volumes);
            for (int i = 0; i < ledges.Parts.Count; i++)
            {
                int index = i;
                Add(ledges.Parts[i], ledges.Volumes.Where(v => v.Solid && (index < v.First || index >= v.Last)));
            }
            clipped = cut;
            removed = gone;
            return result;
        }

        private const float Touch = .005f;   // 贴着不算穿插

        private static bool Penetrates(FacadePlanner.Part p, Bounds v)
        {
            Vector3 h = p.Size / 2;
            if (p.Euler != Vector3.zero)   // 斜撑按旋转后的外接盒算
            {
                var r = Quaternion.Euler(p.Euler);
                Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
                h = Abs(r * Vector3.right) * h.x + Abs(r * Vector3.up) * h.y + Abs(r * Vector3.forward) * h.z;
            }
            return p.Center.x + h.x > v.min.x + Touch && p.Center.x - h.x < v.max.x - Touch &&
                   p.Center.y + h.y > v.min.y + Touch && p.Center.y - h.y < v.max.y - Touch &&
                   p.Center.z + h.z > v.min.z + Touch && p.Center.z - h.z < v.max.z - Touch;
        }

        // 从方块里挖掉实体占的 x、y 范围：左右两段，再加中间的上下两段
        private static IEnumerable<FacadePlanner.Part> Subtract(FacadePlanner.Part p, Bounds v)
        {
            const float minSize = .03f;
            float x0 = p.Center.x - p.Size.x / 2, x1 = p.Center.x + p.Size.x / 2, y0 = p.Center.y - p.Size.y / 2, y1 = p.Center.y + p.Size.y / 2;
            float mx0 = Mathf.Max(x0, v.min.x), mx1 = Mathf.Min(x1, v.max.x);
            FacadePlanner.Part Piece(float a0, float a1, float b0, float b1)
            {
                var q = p;
                q.Size = new Vector3(a1 - a0, b1 - b0, p.Size.z);
                q.Center = new Vector3((a0 + a1) / 2, (b0 + b1) / 2, p.Center.z);
                return q;
            }
            if (mx0 - x0 >= minSize) yield return Piece(x0, mx0, y0, y1);
            if (x1 - mx1 >= minSize) yield return Piece(mx1, x1, y0, y1);
            if (y1 - v.max.y >= minSize) yield return Piece(mx0, mx1, v.max.y, y1);
            if (v.min.y - y0 >= minSize) yield return Piece(mx0, mx1, y0, v.min.y);
        }

        public static Result Plan(Input input)
        {
            var parts = new List<FacadePlanner.Part>();
            var reserved = new List<Rect>();
            var windows = new List<Rect>();
            var courses = new List<float>();
            var purposes = new List<(float, float, Purpose)>();
            var random = new System.Random(FacadePlanner.StableHash(input.Name + "/facade-ledges"));
            bool shop = IsShop(input.Type);
            bool canopied = false, signUsed = false;
            int drying = 0;
            var cues = new List<Cone>();
            var sideCues = new List<Vector3>();
            var underCues = new List<Cone>();
            var volumes = new List<Volume>();
            void Claim(int first, Vector3 min, Vector3 max, bool solid)
            {
                var box = new Bounds();
                box.SetMinMax(min, max);
                volumes.Add(new Volume { Box = box, First = first, Last = parts.Count, Solid = solid });
            }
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

            bool Overlaps(InteriorPlanner.Block a, InteriorPlanner.Block o) =>
                Mathf.Abs(o.Center.x - a.Center.x) < (o.Size.x + a.Size.x) / 2 - .05f;

            // 平台上方、下方到最近的另一块碰撞（或墙顶、地面）的距离：构件不能伸进去
            float Headroom(InteriorPlanner.Block b)
            {
                float top = b.Center.y + b.Size.y / 2;
                return input.Blocks.Where(o => o.Center.y - o.Size.y / 2 > top + .05f && Overlaps(b, o))
                    .Select(o => o.Center.y - o.Size.y / 2).Append(input.Top).Min() - top;
            }

            float ClearBelow(InteriorPlanner.Block b)
            {
                float bottom = b.Center.y - b.Size.y / 2;
                return bottom - input.Blocks.Where(o => o.Center.y + o.Size.y / 2 < bottom - .05f && Overlaps(b, o))
                    .Select(o => o.Center.y + o.Size.y / 2).Append(0f).Max();
            }

            foreach (var b in input.Blocks.Where(b => b.Shape == TexelBlock.Shape.Box).OrderBy(b => b.Center.y))
            {
                Vector3 c = b.Center, s = b.Size;
                float x0 = c.x - s.x / 2, x1 = c.x + s.x / 2, bottom = c.y - s.y / 2, top = c.y + s.y / 2;
                int firstPart = parts.Count;

                if (s.x <= Thin && s.y > Thin)
                {
                    // 竖平台：木柱贴墙，每 1.2 米一道铁箍；站在坡屋顶上的只画到屋面，不穿过屋顶露在屋檐下面（碰撞不变）
                    float postBottom = input.RoofAt != null ? Mathf.Max(bottom, Mathf.Min(input.RoofAt(c.x) - .05f, top - .1f)) : bottom;
                    Box(new Vector3(s.x, top - postBottom, s.z), new Vector3(c.x, (top + postBottom) / 2, c.z), "WoodDark");
                    for (float y = postBottom + .4f; y < top - .2f; y += 1.2f)
                        Box(new Vector3(s.x + .06f, .06f, face - (c.z - s.z / 2) + .02f), new Vector3(c.x, y, (face + c.z - s.z / 2) / 2), "Pipe");
                    reserved.Add(new Rect(x0 - .2f, bottom, s.x + .4f, s.y));
                    continue;
                }

                if (s.y <= Thin)
                {
                    var purpose = Choose(b, top);
                    purposes.Add((c.x, top, purpose));
                    float head = Headroom(b), clear = ClearBelow(b);
                    switch (purpose)
                    {
                        case Purpose.Stall: Stall(c, s, x0, x1, top, clear); canopied = true; break;
                        case Purpose.ShopCanopy: Canopy(c, s, x0, x1, top, clear, true); canopied = true; break;
                        case Purpose.LeanTo: Canopy(c, s, x0, x1, top, clear, false); break;
                        case Purpose.Belt: Belt(c, s, x0, x1, top, clear); break;
                        case Purpose.WindowBox: WindowBox(c, s, x0, x1, top, clear, head); break;
                        case Purpose.SignShelf: SignShelf(c, s, x0, x1, top, clear); signUsed = true; break;
                        case Purpose.Drying: Gallery(c, s, x0, x1, top, clear); Laundry(x0, x1, top, head); drying++; break;
                        case Purpose.WindowHood: Hood(c, s, x0, x1, top); break;
                        case Purpose.Storage: Gallery(c, s, x0, x1, top, clear); Storage(x0, x1, top, head); break;
                        case Purpose.Hoist: Gallery(c, s, x0, x1, top, clear); Hoist(c, x0, top, head); break;
                        case Purpose.Cistern: Gallery(c, s, x0, x1, top, clear); Cistern(c, top, head); break;
                        case Purpose.PigeonLoft: Gallery(c, s, x0, x1, top, clear); PigeonLoft(c, top, head); break;
                        default: Eave(c, s, x0, x1, top); break;
                    }
                    Light(b, purpose, top, head);
                    Claim(firstPart, new Vector3(x0, top - .2f, front), new Vector3(x1, top, face - .001f), false);
                    continue;
                }

                // 厚块：前后从立面到看得见的前沿
                if (bottom <= .1f)
                {
                    // 挡路的墙：横过人行道的一段石墙，方石墙身，毛石勒脚，端头两角隅石，顶上石压顶（碰撞的宽和高不变，只加深外观）
                    float wallDepth = Mathf.Max(depth, BlockingDepth), wallFront = face - wallDepth, wallZ = face - wallDepth / 2;
                    Box(new Vector3(s.x, top, wallDepth), new Vector3(c.x, top / 2, wallZ), "AshlarSide");
                    Box(new Vector3(s.x + .08f, Mathf.Min(.6f, top), wallDepth + .08f), new Vector3(c.x, Mathf.Min(.6f, top) / 2, wallZ - .04f), "Rubble");
                    Quoins(x0, x1, .6f, top - .14f, wallFront);
                    Box(new Vector3(s.x + .16f, .16f, wallDepth + .16f), new Vector3(c.x, top - .07f, wallZ - .08f), "Trim");   // 压顶比墙顶高 1 厘米，两个顶面不共面
                    // 高的墙每 3 米一道线脚，够宽的端头开小窗，读作凸出来的楼体（楼梯间）
                    for (float y = 3f; y < top - 1f; y += 3f)
                        Box(new Vector3(s.x + .06f, .1f, wallDepth + .06f), new Vector3(c.x, y, wallZ - .03f), "Trim");
                    if (s.x >= 1.4f)
                        for (float y = 3.6f; y + 1.3f < top - .4f; y += 3f)
                        {
                            float ww = Mathf.Min(.8f, s.x - .6f);
                            Box(new Vector3(ww, 1.1f, .04f), new Vector3(c.x, y + .55f, wallFront - .02f), "Window");
                            Box(new Vector3(ww + .2f, .1f, .12f), new Vector3(c.x, y - .05f, wallFront - .05f), "Trim");
                        }
                    reserved.Add(new Rect(x0 - .1f, 0, s.x + .2f, top + .1f));
                    Light(b, Purpose.Storage, top, Headroom(b));
                    Claim(firstPart, new Vector3(x0 - .08f, 0, wallFront - .08f), new Vector3(x1 + .08f, top + .01f, face - .001f), true);
                    continue;
                }

                Box(new Vector3(s.x, s.y, depth), new Vector3(c.x, c.y, zc), "AshlarSide");
                Box(new Vector3(s.x + .12f, .14f, depth + .1f), new Vector3(c.x, top - .06f, zc - .05f), "Trim");
                Box(new Vector3(s.x + .06f, .12f, depth + .06f), new Vector3(c.x, bottom + .05f, zc - .03f), "Trim");
                if (s.y > 2.5f)
                {
                    // 石烟囱腔：高的厚块，正面两角隅石
                    Quoins(x0, x1, bottom + .2f, top - .2f, front);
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
                Light(b, Purpose.Storage, top, Headroom(b));
                Claim(firstPart, new Vector3(x0 - .06f, bottom - .01f, front - .05f), new Vector3(x1 + .06f, top + .01f, face - .001f), true);
            }
            return new Result { Parts = parts, Reserved = reserved, Windows = windows, Courses = courses, Canopied = canopied, Purposes = purposes, Volumes = volumes, Cues = cues, SideCues = sideCues, UnderCues = underCues };

            // ---------- 提示光：灯在平台上方照亮顶面，光的来由看用途 ----------
            void Light(InteriorPlanner.Block b, Purpose purpose, float top, float head)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt(b.Size.x / 2f));   // 每盏罩 2 米：锥形的半径不超过灯到墙的距离，尽量少照到墙
                float height = Mathf.Clamp(head - .1f, .8f, 2.2f);   // 灯离平台越高，墙上的锥形越明显；头顶不够就低一点
                float spread = b.Size.x / n;
                for (int i = 0; i < n; i++)
                {
                    float cueX = b.Center.x - b.Size.x / 2 + b.Size.x * (i + .5f) / n;
                    cues.Add(new Cone { Position = new Vector3(cueX, top + height, front - .4f), Height = height, Angle = Cone.AngleFor(spread, height) });
                    sideCues.Add(new Vector3(cueX, top - .35f, front - 1.1f));
                }
                // 低处的突出物：底下是暗的，补灯把下方的地面照亮；下面还有别的平台就不补
                float under = b.Center.y - b.Size.y / 2;
                if (under > .1f && under <= UnderReach && ClearBelow(b) >= under - .01f)
                {
                    int m = Mathf.Max(1, Mathf.CeilToInt(b.Size.x / 2.5f));
                    for (int i = 0; i < m; i++)
                    {
                        float x = b.Center.x - b.Size.x / 2 + b.Size.x * (i + .5f) / m;
                        underCues.Add(new Cone { Position = new Vector3(x, under - .02f, front - .3f), Height = under, Brightness = UnderBrightness, Angle = Cone.AngleFor(b.Size.x / m + .5f, under) });   // 灯靠路的前沿，少照墙
                    }
                }
                switch (purpose)
                {
                    // 亮着的窗或橱窗就是来由；屋檐在高处，由天光解释
                    case Purpose.WindowBox: case Purpose.Drying: case Purpose.WindowHood: case Purpose.ShopCanopy: case Purpose.Eave:
                        return;
                    case Purpose.Belt:
                        if (TryWindowAbove(b, top, out var window)) { windows.Add(window); return; }
                        break;
                }
                WallLamp(b, top, head);
            }

            // 墙上的小壁灯：铁臂挑出一只灯笼，放在平台靠一端的上方（在猫身后）
            void WallLamp(InteriorPlanner.Block b, float top, float head)
            {
                if (head < 1.1f) return;
                float x = b.Center.x + (b.Size.x >= 1.4f ? b.Size.x / 2 - .3f : 0), y = top + Mathf.Min(head - .35f, 1.3f);
                Box(new Vector3(.04f, .04f, .3f), new Vector3(x, y + .18f, face - .15f), "Pipe");
                Box(new Vector3(.2f, .3f, .2f), new Vector3(x, y, face - .3f), "Lamp");
                reserved.Add(new Rect(x - .2f, y - .2f, .4f, .55f));
            }

            // ---------- 这块平台为什么在这里 ----------
            Purpose Choose(InteriorPlanner.Block b, float top)
            {
                float width = b.Size.x;
                if (top < StallTop) return Purpose.Stall;
                if (top >= input.Top - EaveReach) return Purpose.Eave;
                if (top <= Mathf.Min(groundTop + LevelReach, ShopTop)) return shop ? Purpose.ShopCanopy : Purpose.LeanTo;

                bool onLevel = false;
                for (int k = 1; k < levels.Count - 1; k++) onLevel |= Mathf.Abs(levels[k] - top) <= LevelReach;
                if (!input.NoBelt && onLevel && (width >= BeltWidth || width >= input.Width * .5f)) return Purpose.Belt;
                int storey = Mathf.Clamp(levels.FindLastIndex(l => l <= top + LevelReach), 0, levels.Count - 2);
                if (shop && storey == 1 && !signUsed) return Purpose.SignShelf;
                if (input.Type == HouseType.Warehouse) return Purpose.Hoist;
                if (TryWindowAbove(b, top, out var above))
                {
                    windows.Add(above);
                    return width >= DryingWidth && drying < MaxDrying ? Purpose.Drying : Purpose.WindowBox;
                }
                if (width <= BeltWidth && TryWindowBelow(b, top, out var below))
                {
                    windows.Add(below);
                    return Purpose.WindowHood;
                }
                if (width >= DryingWidth) return Purpose.Storage;
                // 窄的小平台：高处养鸽子，低处是接雨水的水箱
                return top > input.Top * .6f ? Purpose.PigeonLoft : Purpose.Cistern;
            }

            // 这个范围里没有别的碰撞，也没有已经要开的窗
            bool Free(Rect rect, InteriorPlanner.Block self)
            {
                if (rect.xMin < -input.Width / 2 + .2f || rect.xMax > input.Width / 2 - .2f) return false;
                if (windows.Any(r => r.Overlaps(rect))) return false;
                foreach (var o in input.Blocks)
                {
                    if (o.Center == self.Center && o.Size == self.Size) continue;
                    if (new Rect(o.Center.x - o.Size.x / 2 - .2f, o.Center.y - o.Size.y / 2 - .3f, o.Size.x + .4f, o.Size.y + .6f).Overlaps(rect)) return false;
                }
                return true;
            }

            // 平台在一层的窗台高度：上面开一扇窗，平台就是窗外的台子
            bool TryWindowAbove(InteriorPlanner.Block b, float top, out Rect window)
            {
                window = default;
                int storey = Mathf.Clamp(levels.FindLastIndex(l => l <= top), 0, levels.Count - 2);
                if (storey < 1) return false;
                float above = top - levels[storey], w = Mathf.Min(1.1f, b.Size.x - .3f);
                float h = Mathf.Min(1.5f, levels[storey + 1] - top - .5f);
                if (above < .45f || above > 1.5f || w < .7f || h < .9f || Headroom(b) < h + .25f) return false;
                window = new Rect(b.Center.x - w / 2, top + .08f, w, h);
                return Free(window, b);
            }

            // 平台在一层的上半部：下面开一扇窗，平台是窗上方挡雨的小棚
            bool TryWindowBelow(InteriorPlanner.Block b, float top, out Rect window)
            {
                window = default;
                int storey = Mathf.Clamp(levels.FindLastIndex(l => l <= top), 0, levels.Count - 2);
                if (storey < 1) return false;
                float floor = levels[storey], w = Mathf.Min(1.1f, b.Size.x - .3f), yTop = top - .4f, h = Mathf.Min(1.5f, yTop - floor - .5f);
                if (w < .7f || h < .9f) return false;
                window = new Rect(b.Center.x - w / 2, yTop - h, w, h);
                return Free(window, b);
            }

            // 前面两角的隅石：长短相间
            void Quoins(float x0, float x1, float y0, float y1, float zFront)
            {
                int i = 0;
                for (float y = y0; y + .36f <= y1; y += .4f, i++)
                {
                    float qw = i % 2 == 0 ? .3f : .18f;
                    Box(new Vector3(qw, .36f, .05f), new Vector3(x0 + qw / 2, y + .18f, zFront - .025f), "Trim");
                    Box(new Vector3(qw, .36f, .05f), new Vector3(x1 - qw / 2, y + .18f, zFront - .025f), "Trim");
                }
            }

            // 条纹垂边：下方放得下才挂
            void Stripes(Vector3 c, Vector3 s, float top, float clear)
            {
                bool second = random.NextDouble() < .5;
                float sw = second ? 1.25f : 1.16f, sh = second ? .84f : .78f;
                if (clear < sh + .25f) return;
                int n = Mathf.Max(1, Mathf.FloorToInt(s.x / sw));
                for (int i = 0; i < n; i++)
                    Box(new Vector3(sw, sh, .02f), new Vector3(c.x - sw * n / 2 + sw * (i + .5f), top - .2f - sh / 2 + .06f, front - .07f), second ? "SpriteStripe2" : "SpriteStripe1");
            }

            // 街边摊棚：小贩搭的木棚，两根木柱立在地上（在猫前面），棚下靠墙堆货箱
            void Stall(Vector3 c, Vector3 s, float x0, float x1, float top, float clear)
            {
                Box(new Vector3(s.x, .12f, depth), new Vector3(c.x, top - .06f, zc), "Timber");
                Box(new Vector3(s.x + .04f, .2f, .06f), new Vector3(c.x, top - .12f, front - .03f), "WoodDark");
                Stripes(c, s, top, clear);
                foreach (float x in new[] { x0 + .1f, x1 - .1f })
                    Box(new Vector3(.12f, top - .12f, .12f), new Vector3(x, (top - .12f) / 2, front - .06f), "WoodDark");
                Box(new Vector3(s.x, .1f, .1f), new Vector3(c.x, top - .2f, face - .05f), "WoodDark");
                if (s.x >= 1.4f && top >= 1.1f)
                    Box(new Vector3(.8f, .6f, .3f), new Vector3(x0 + .6f, .3f, face - .17f), "Crate");
                reserved.Add(new Rect(x0 - .1f, top - .4f, s.x + .2f, .6f));
            }

            // 雨棚与披檐：顶面与碰撞齐平，两根铁斜撑接到墙上；店铺前沿一排条纹垂边，住户只有封檐板
            void Canopy(Vector3 c, Vector3 s, float x0, float x1, float top, float clear, bool stripes)
            {
                Box(new Vector3(s.x, .12f, depth), new Vector3(c.x, top - .06f, zc), "Timber");
                Box(new Vector3(s.x + .04f, .2f, .06f), new Vector3(c.x, top - .12f, front - .03f), "WoodDark");
                if (stripes) Stripes(c, s, top, clear);
                float drop = Mathf.Min(1.1f, Mathf.Min(top - .3f, clear - .15f));
                if (drop > .2f)
                    foreach (float x in new[] { x0 + .15f, x1 - .15f }) Brace(x, top - .12f, drop, depth, .05f, "Pipe");
                reserved.Add(new Rect(x0 - .1f, top - Mathf.Max(drop, .2f) - .1f, s.x + .2f, Mathf.Max(drop, .2f) + .3f));
            }

            // 楼层腰线：沿楼层线挑出的石带，导开墙面的雨水；立面在这里加一道横贯的线脚。不开门、不加栏杆
            void Belt(Vector3 c, Vector3 s, float x0, float x1, float top, float clear)
            {
                Box(new Vector3(s.x, .18f, depth), new Vector3(c.x, top - .09f, zc), "AshlarSide");
                Box(new Vector3(s.x + .06f, .1f, .1f), new Vector3(c.x, top - .13f, front + .02f), "Trim");
                if (clear > .7f)
                {
                    int n = Mathf.Max(2, Mathf.RoundToInt((s.x - .3f) / .8f) + 1);
                    for (int i = 0; i < n; i++) Corbels(x0 + .15f + (s.x - .3f) * i / (n - 1), top - .18f, .28f, 3);
                }
                courses.Add(top);
                reserved.Add(new Rect(x0 - .15f, top - Mathf.Min(.7f, clear), s.x + .3f, Mathf.Min(.7f, clear)));
            }

            // 窗台花槽：立面在它上面开一扇窗，石板就是这扇窗的窗台，靠墙一排木花槽
            void WindowBox(Vector3 c, Vector3 s, float x0, float x1, float top, float clear, float head)
            {
                Box(new Vector3(s.x, .14f, depth), new Vector3(c.x, top - .07f, zc), "AshlarSide");
                Box(new Vector3(s.x + .06f, .08f, .08f), new Vector3(c.x, top - .11f, front + .02f), "Trim");
                if (clear > .5f)
                    foreach (float x in new[] { x0 + .2f, x1 - .2f }) Corbels(x, top - .14f, .24f, 2);
                for (float px = x0 + .4f; px <= x1 - .4f; px += 1.1f)
                {
                    Box(new Vector3(.5f, .18f, .2f), new Vector3(px, top + .09f, face - .12f), "WoodDark");
                    if (head > .9f && random.NextDouble() < .7) Box(new Vector3(32 / 32f, 22 / 32f, .02f), new Vector3(px, top + .18f + 11 / 32f, face - .14f), "LeavesC");
                }
                reserved.Add(new Rect(x0 - .1f, top - Mathf.Min(.55f, clear), s.x + .2f, Mathf.Min(.45f, clear)));
            }

            // 木挑台：木板面，前沿一道封边梁，每 0.6 米一根插进墙的搁栅，两端斜撑落在墙上的木垫梁上
            void Gallery(Vector3 c, Vector3 s, float x0, float x1, float top, float clear)
            {
                Box(new Vector3(s.x, .1f, depth), new Vector3(c.x, top - .05f, zc), "Timber");
                Box(new Vector3(s.x + .04f, .16f, .1f), new Vector3(c.x, top - .18f, front + .05f), "WoodDark");
                for (float x = x0 + .1f; x <= x1 - .1f + 1e-3f; x += Mathf.Max(.4f, (s.x - .2f) / Mathf.Max(1, Mathf.RoundToInt((s.x - .2f) / .6f))))
                    Box(new Vector3(.08f, .12f, depth - .1f), new Vector3(x, top - .16f, face - (depth - .1f) / 2), "WoodDark");
                float drop = Mathf.Min(.9f, Mathf.Min(top - .4f, clear - .35f));
                if (drop > .2f)
                {
                    Box(new Vector3(s.x - .1f, .14f, .08f), new Vector3(c.x, top - .2f - drop, face - .04f), "WoodDark");
                    foreach (float x in new[] { x0 + .2f, x1 - .2f }) Brace(x, top - .2f, drop, depth - .12f, .08f, "WoodDark");
                }
                float used = Mathf.Max(drop, .1f) + .35f;
                reserved.Add(new Rect(x0 - .1f, top - used, s.x + .2f, used));
            }

            // 晾衣：挑台两端立两根细杆，横杆贴着墙，衣物挂在猫身后（杆子站在挑台上，人从窗里够得到）
            void Laundry(float x0, float x1, float top, float head)
            {
                if (head < 1.6f) return;
                float y = top + 1.4f, z = face - .22f;
                foreach (float x in new[] { x0 + .08f, x1 - .08f })
                    Box(new Vector3(.04f, 1.4f, .04f), new Vector3(x, top + .7f, z), "Pipe");
                Box(new Vector3(x1 - x0 - .12f, .04f, .04f), new Vector3((x0 + x1) / 2, y, z), "Pipe");
                float cursor = x0 + .2f;
                while (true)
                {
                    var cloth = Clothes[random.Next(Clothes.Length)];
                    if (cursor + cloth.W > x1 - .15f) break;
                    Box(new Vector3(cloth.W, cloth.H, .02f), new Vector3(cursor + cloth.W / 2, y - .02f - cloth.H / 2, z - .02f), cloth.Key);
                    cursor += cloth.W + .08f;
                }
            }

            // 窗上小棚：比挑台轻的木棚，两只斜撑，只挡下面这扇窗
            void Hood(Vector3 c, Vector3 s, float x0, float x1, float top)
            {
                Box(new Vector3(s.x, .1f, depth), new Vector3(c.x, top - .05f, zc), "Timber");
                Box(new Vector3(s.x + .04f, .14f, .06f), new Vector3(c.x, top - .12f, front - .03f), "WoodDark");
                foreach (float x in new[] { x0 + .1f, x1 - .1f }) Brace(x, top - .12f, .3f, depth, .05f, "Pipe");
                reserved.Add(new Rect(x0 - .1f, top - .38f, s.x + .2f, .48f));
            }

            // 杂物架：够不着窗的挑台，靠墙堆点住户放不进屋的东西
            void Storage(float x0, float x1, float top, float head)
            {
                if (head < .8f) return;
                Box(new Vector3(.8f, .6f, .3f), new Vector3(x0 + .55f, top + .3f, face - .17f), "Crate");
                if (x1 - x0 >= 2.2f) Box(new Vector3(.6f, .45f, .28f), new Vector3(x1 - .45f, top + .225f, face - .16f), "Timber");
            }

            // 吊货：仓库挑台上堆货箱，头顶伸出一根吊臂和绳
            void Hoist(Vector3 c, float x0, float top, float head)
            {
                if (head >= .7f) Box(new Vector3(.8f, .6f, .3f), new Vector3(x0 + .55f, top + .3f, face - .17f), "Crate");
                if (head < 2.3f) return;
                Box(new Vector3(.14f, .14f, depth + .3f), new Vector3(c.x, top + 2.1f, face - (depth + .3f) / 2), "WoodDark");
                Box(new Vector3(.03f, 1.3f, .03f), new Vector3(c.x, top + 1.45f, front - .2f), "Pipe");
            }

            // 水箱：贴墙一只木箱，一根水管从上面接下来
            void Cistern(Vector3 c, float top, float head)
            {
                if (head < .8f) return;
                Box(new Vector3(.62f, .55f, .28f), new Vector3(c.x, top + .275f, face - .16f), "Timber");
                Box(new Vector3(.66f, .05f, .32f), new Vector3(c.x, top + .57f, face - .16f), "Pipe");
                Box(new Vector3(.07f, head - .6f, .07f), new Vector3(c.x + .18f, top + .57f + (head - .6f) / 2, face - .08f), "Pipe");
            }

            // 鸽笼：贴墙的木箱，正面一个深色小洞
            void PigeonLoft(Vector3 c, float top, float head)
            {
                if (head < .8f) return;
                Box(new Vector3(.8f, .55f, .3f), new Vector3(c.x, top + .275f, face - .17f), "WoodDark");
                Box(new Vector3(.9f, .05f, .36f), new Vector3(c.x, top + .57f, face - .17f), "Timber");
                foreach (float x in new[] { c.x - .2f, c.x + .2f })
                    Box(new Vector3(.18f, .2f, .02f), new Vector3(x, top + .25f, face - .33f), "WoodBlack");
            }

            // 屋檐：墙顶下方挑出的石檐口，下面一排小石托
            void Eave(Vector3 c, Vector3 s, float x0, float x1, float top)
            {
                Box(new Vector3(s.x, .2f, depth), new Vector3(c.x, top - .1f, zc), "Trim");
                for (float x = x0 + .2f; x <= x1 - .2f + 1e-3f; x += .6f) Corbels(x, top - .2f, .2f, 2);
                reserved.Add(new Rect(x0 - .1f, top - .55f, s.x + .2f, .55f));
            }

            // 招牌挑架：前沿一块 0.6 米高的招牌板，顶上木盖板，两端铁挑杆与斜拉杆接到墙上
            void SignShelf(Vector3 c, Vector3 s, float x0, float x1, float top, float clear)
            {
                Box(new Vector3(s.x, .08f, depth), new Vector3(c.x, top - .04f, zc), "Timber");
                Box(new Vector3(s.x + .06f, .1f, .12f), new Vector3(c.x, top - .05f, front + .06f), "WoodDark");
                if (clear > .8f) Box(new Vector3(s.x, .6f, .08f), new Vector3(c.x, top - .38f, front + .04f), "Sign");
                foreach (float x in new[] { x0 + .12f, x1 - .12f })
                {
                    Box(new Vector3(.05f, .05f, depth), new Vector3(x, top - .1f, zc), "Pipe");
                    if (clear > .9f) Brace(x, top - .1f, .7f, depth - .05f, .04f, "Pipe");
                }
                reserved.Add(new Rect(x0 - .1f, top - Mathf.Min(.9f, clear), s.x + .2f, Mathf.Min(.9f, clear)));
            }
        }
    }
}
