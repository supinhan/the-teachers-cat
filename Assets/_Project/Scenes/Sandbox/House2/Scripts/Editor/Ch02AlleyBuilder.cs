using System.Collections.Generic;
using System.Linq;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第 2 章沿街房屋之间的小巷（教堂那段不做）：尽头一道院墙挡住后面，墙前摆普通居民区的小物件。
    /// 第 1 章是墓园旁的贫民区（毛石、杂物、晾衣绳）；这里是整齐的城市住家：方石墙、院门、花坛、花盆、接雨的木桶、长椅、铁街灯、墙头的绿植。
    /// 只有外观和街灯，不加碰撞，都在猫走的路后面。可重复运行，跑完要重烘局部光源（Bake Local Lights 两次）。
    /// </summary>
    public static class Ch02AlleyBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";
        private const string RootName = "Alleys", LampsName = "AlleyLamps";
        private const float WallHeight = 2.6f, WallThickness = .35f, IntoSide = .3f;
        private static readonly Color LampColor = new(1f, .72f, .42f);
        private const float LampIntensity = 1.2f, LampRange = 3.5f, LampHeight = 3.4f;
        private const string MaterialDir = "Assets/_Project/Art/Environment/Ch02_Rain/Houses/Materials/";

        // 空隙的 x 范围（Ch02Plane.Buildings 相邻两处之间；F 是一棵树，前后两段连成一道墙）。Wall：院墙正面的 z，两边立面和空隙里碰撞的后沿再往后 1.5 米
        private static readonly (float X0, float X1, float Wall)[] Gaps =
        {
            (4, 9, 5.05f), (19, 26, 5.13f), (37, 39, 2.96f), (60, 64, 2f), (76, 88, 5f), (104, 106, 4f), (127, 132, 2.96f), (155, 160, 3.96f),
        };

        [MenuItem("Tools/TeachersCat/Build Ch02 Alleys")]
        public static void Build()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var env = scene.GetRootGameObjects().First(g => g.name == "[Environment]").transform;
            var lighting = scene.GetRootGameObjects().First(g => g.name == "[Lighting]").transform;
            var old = env.Find(RootName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var oldLamps = lighting.Find(LampsName);
            if (oldLamps) Object.DestroyImmediate(oldLamps.gameObject);
            var root = new GameObject(RootName).transform;
            root.SetParent(env, false);
            var lamps = new GameObject(LampsName).transform;
            lamps.SetParent(lighting, false);

            foreach (var (x0, x1, wall) in Gaps)
            {
                string name = $"Alley_{x0:0}_{x1:0}";
                var parts = new List<FacadePlanner.Part>();
                var lights = new List<Vector3>();
                Plan(parts, lights, x0, x1, wall);
                var alley = new GameObject(name).transform;
                alley.SetParent(root, false);
                var origin = new Vector3((x0 + x1) / 2, 0, wall);
                alley.position = origin;
                House2Builder.EmitIntoChapter(alley, origin, parts, name);
                foreach (var p in lights) AddLamp(lamps, name + "_Lamp", p);
            }
            ShedCollision(scene.GetRootGameObjects().First(g => g.name == "[Collision]").transform);
            HollowCells(scene.GetRootGameObjects().First(g => g.name == "[Collision]").transform);
            PlatformFixes(scene.GetRootGameObjects().First(g => g.name == "[Collision]").transform);
            WoodenWedges(env);
            var shedLights = new List<Vector3>();
            EmitSupport(root, "Shed_G", Shed(shedLights));
            foreach (var p in shedLights) AddLamp(lamps, "Shed_G_Lamp", p);
            EmitSupport(root, "Support_K", WallStruts(173, 178, 17, -.1f, 2.4f, 15.2f));
            BannerBlocksSetup(scene.GetRootGameObjects().First(g => g.name == "[Collision]").transform, lamps);
            ChurchRoofCollision(scene.GetRootGameObjects().First(g => g.name == "[Collision]").transform);
            StartDoor(root, scene.GetRootGameObjects().First(g => g.name == "[Collision]").transform);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Ch02AlleyBuilder] 小巷 {Gaps.Length} 处，街灯 {lamps.childCount} 盏；要重烘局部光源");
        }

        private static void AddLamp(Transform lamps, string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(lamps, false);
            go.transform.position = position;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = LampColor;
            light.intensity = LampIntensity;
            light.range = LampRange;
            light.shadows = LightShadows.None;
        }

        // parts 的坐标相对院墙正面中点（x 向右、z 向后）
        private static void Plan(List<FacadePlanner.Part> parts, List<Vector3> lights, float x0, float x1, float wall)
        {
            float width = x1 - x0, half = width / 2, cx = (x0 + x1) / 2;
            var random = new System.Random(Mathf.RoundToInt(x0) * 31 + 7);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

            // 院墙：方石、基座、石压顶，每 2.5 米一根带帽的石墩
            float length = width + IntoSide * 2;
            Box(parts, "Ashlar", new Vector3(length, WallHeight, WallThickness), new Vector3(0, WallHeight / 2, WallThickness / 2));
            Box(parts, "Trim", new Vector3(length, .3f, WallThickness + .08f), new Vector3(0, .15f, WallThickness / 2));
            Box(parts, "Trim", new Vector3(length, .1f, WallThickness + .12f), new Vector3(0, WallHeight + .05f, WallThickness / 2));
            // 院门的位置：左边让开长椅，右边让开街灯；石墩不挡门
            bool hasBench = width >= 4.5f, hasDoor = width >= 3.5f;
            float door = hasDoor ? Mathf.Round(Range(hasBench ? -half + 2.9f : -half + 1.2f, half - 2f) * 4) / 4 : 0;
            int piers = Mathf.FloorToInt(width / 2.5f);
            for (int i = 1; i < piers; i++)
            {
                float x = -half + width * i / piers;
                if (hasDoor && Mathf.Abs(x - door) < 1.2f) continue;
                Box(parts, "Trim", new Vector3(.4f, WallHeight + .2f, WallThickness + .16f), new Vector3(x, (WallHeight + .2f) / 2, WallThickness / 2));
                Box(parts, "Trim", new Vector3(.52f, .12f, WallThickness + .28f), new Vector3(x, WallHeight + .26f, WallThickness / 2));
            }

            // 墙头露出后院的绿植
            for (int n = Mathf.Max(1, Mathf.RoundToInt(width / 2)), i = 0; i < n; i++)
            {
                float x = -half + width * (i + .5f) / n + Range(-.3f, .3f);
                bool big = width >= 4 && i % 2 == 0;
                var size = big ? new Vector3(3f, 2f, .02f) : new Vector3(56 / 32f, 38 / 32f, .02f);
                Box(parts, big ? "LeavesA" : "LeavesB", size, new Vector3(Mathf.Clamp(x, -half + size.x / 3, half - size.x / 3), WallHeight + size.y * .28f, WallThickness + .3f + i * .02f));
            }

            const float z = -.05f;
            float taken = hasBench ? -half + 2.2f : -half + .2f;
            float limit = half - 1.1f;   // 右边留给街灯
            // 院门：木门、石门框和门楣，门两边各一只花盆
            if (hasDoor)
            {
                float x = door;
                Box(parts, "Door", new Vector3(1.1f, 2.1f, .05f), new Vector3(x, 1.05f, -.02f));
                foreach (int side in new[] { -1, 1 })
                {
                    Box(parts, "Trim", new Vector3(.16f, 2.2f, .1f), new Vector3(x + side * .63f, 1.1f, -.04f));
                    Pot(parts, x + side * .95f, -.3f);
                }
                Box(parts, "Trim", new Vector3(1.5f, .18f, .14f), new Vector3(x, 2.25f, -.06f));
                Box(parts, "Trim", new Vector3(1.3f, .1f, .35f), new Vector3(x, .05f, -.18f));
                taken = x + 1.3f;
            }

            // 靠墙的长条花坛（够宽才放）
            if (limit - taken >= 1.4f)
            {
                float bed = Mathf.Min(limit - taken - .2f, 2f), x = taken + bed / 2 + .1f;
                Box(parts, "Trim", new Vector3(bed, .36f, .42f), new Vector3(x, .18f, z - .21f));
                Box(parts, "HTFlowerBox", new Vector3(bed, .34f, .02f), new Vector3(x, .5f, z - .3f));
                taken = x + bed / 2 + .1f;
            }

            // 接雨的木桶靠墙，两道铁箍，墙上一根落水管（第 2 章在下雨）
            if (limit - taken >= .8f)
            {
                float x = taken + .4f;
                Box(parts, "WoodDark", new Vector3(.56f, .85f, .56f), new Vector3(x, .425f, z - .33f));
                foreach (float y in new[] { .2f, .65f })
                    Box(parts, "Pipe", new Vector3(.6f, .05f, .6f), new Vector3(x, y, z - .33f));
                Box(parts, "Pipe", new Vector3(.08f, WallHeight - .85f, .08f), new Vector3(x, (WallHeight + .85f) / 2, z - .1f));
            }

            // 宽的空隙：长椅
            if (hasBench)
            {
                float x = -half + 1.3f;
                const float bench = -.75f;
                Box(parts, "WoodDark", new Vector3(1.6f, .08f, .4f), new Vector3(x, .46f, bench));
                Box(parts, "WoodDark", new Vector3(1.6f, .36f, .06f), new Vector3(x, .78f, bench + .2f));
                foreach (int side in new[] { -1, 1 })
                    Box(parts, "WoodBlack", new Vector3(.08f, .46f, .36f), new Vector3(x + side * .7f, .23f, bench));
            }

            // 铁街灯：立在巷子右边，石座、细灯杆、灯笼（T_Ch01_Lamp 10 × 15 像素，放大 1.4 倍）
            if (width >= 2)
            {
                float x = half - .5f;
                const float lamp = -.6f;
                Box(parts, "Trim", new Vector3(.34f, .3f, .34f), new Vector3(x, .15f, lamp));
                Box(parts, "WoodBlack", new Vector3(.1f, LampHeight, .1f), new Vector3(x, LampHeight / 2, lamp));
                Box(parts, "WoodBlack", new Vector3(.42f, .05f, .05f), new Vector3(x, LampHeight - .3f, lamp));
                Box(parts, "Lamp", new Vector3(10 / 32f * 1.4f, 15 / 32f * 1.4f, .3f), new Vector3(x, LampHeight + .28f, lamp));
                lights.Add(new Vector3(cx + x, LampHeight + .25f, wall + lamp - .25f));
            }
        }

        // 地图的三角形实体（House2/TriangleRoofs）从立面挑出，下面什么都没有，像凭空出现。
        // 这些是世界坐标；不放进 TriangleRoofs：Ch02LookSetup.TrimTriangleRoofs 会改那里的顶点
        private static void EmitSupport(Transform parent, string name, List<FacadePlanner.Part> parts)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            House2Builder.EmitIntoChapter(root, Vector3.zero, parts, name);
        }

        // G 处的人字木棚架（替换地图的单坡三角形和三块挡路方块）。坐标为世界坐标。
        // 屋脊 (91, 11)，左坡到 (84, 6.5)，右坡到 (97, 8) 接 Platform_96_17；坡度 33° 和 27°，猫能走（slopeLimit 45）。
        // 中间平台 x 87–95、y 4，左边不挡路，右边挡路 x 95–96.85、y 1–7（平台那个高度木板的左右沿）；Platform_97_21 不动
        private const float RidgeX = 91, RidgeY = 11, LeftX = 84, LeftY = 6.5f, RightX = 97, RightY = 8, DeckY = 4, DeckX0 = 87, DeckX1 = 95, ScreenRight = 96.85f;
        private const float RoofFront = -1, RoofBack = 2.5f, FrontBent = -.85f, BackBent = 2.2f, TieY = 6.95f;
        private static readonly (float TopX, float FootX)[] Legs = { (85, 83), (87, 85), (93.9f, 96), (95.8f, 97.8f) };

        private static float RoofY(float x) => x <= RidgeX
            ? Mathf.Lerp(LeftY, RidgeY, Mathf.InverseLerp(LeftX, RidgeX, x))
            : Mathf.Lerp(RidgeY, RightY, Mathf.InverseLerp(RidgeX, RightX, x));

        private static float LegX((float TopX, float FootX) leg, float y) => Mathf.Lerp(leg.FootX, leg.TopX, y / (RoofY(leg.TopX) - .2f));

        private static List<FacadePlanner.Part> Shed(List<Vector3> lights)
        {
            var parts = new List<FacadePlanner.Part>();
            const float over = .4f, thick = .25f;
            // 屋面：顶面与碰撞的坡面齐平，两头挑出；前沿封檐；屋脊盖板
            // 屋脊那头不挑出，两片屋面在屋脊上对接；右边低的那头正好接 Platform_96_17 的左端，也不挑出
            Slope(parts, "Timber", LeftX, LeftY, RidgeX, RidgeY, over, 0, thick, (RoofFront + RoofBack) / 2, RoofBack - RoofFront);
            Slope(parts, "Timber", RidgeX, RidgeY, RightX, RightY, 0, 0, thick, (RoofFront + RoofBack) / 2, RoofBack - RoofFront);
            Slope(parts, "WoodDark", LeftX, LeftY - thick, RidgeX, RidgeY - thick, over, 0, .2f, RoofFront - .03f, .06f);
            Slope(parts, "WoodDark", RidgeX, RidgeY - thick, RightX, RightY - thick, 0, 0, .2f, RoofFront - .03f, .06f);
            Box(parts, "WoodDark", new Vector3(.5f, .12f, RoofBack - RoofFront + .1f), new Vector3(RidgeX, RidgeY + .02f, (RoofFront + RoofBack) / 2));

            // 前后两榀屋架：斜木腿落在石础上，系梁、中柱、两根斜撑
            foreach (float z in new[] { FrontBent, BackBent })
            {
                foreach (var leg in Legs)
                {
                    Bar(parts, leg.FootX, 0, leg.TopX, RoofY(leg.TopX) - .2f, z, .22f);
                    if (z == FrontBent) Box(parts, "Trim", new Vector3(.5f, .18f, .5f), new Vector3(leg.FootX, .09f, z));
                }
                float x0 = LegX(Legs[1], TieY), x1 = LegX(Legs[2], TieY);
                Box(parts, "WoodDark", new Vector3(x1 - x0 + .5f, .22f, .16f), new Vector3((x0 + x1) / 2, TieY, z));
                Box(parts, "WoodDark", new Vector3(.2f, RidgeY - .25f - TieY, .16f), new Vector3(RidgeX, (TieY + RidgeY - .25f) / 2, z));
                Bar(parts, RidgeX, TieY + .1f, 88.8f, RoofY(88.8f) - .3f, z, .14f);
                Bar(parts, RidgeX, TieY + .1f, 93.2f, RoofY(93.2f) - .3f, z, .14f);
            }
            // 平台：木板面、前沿封板、花箱
            float deckX = (DeckX0 + DeckX1) / 2, deckW = DeckX1 - DeckX0 + .2f;
            Box(parts, "Timber", new Vector3(deckW, .2f, 2.6f), new Vector3(deckX, DeckY - .1f, 1.42f));
            Box(parts, "WoodDark", new Vector3(deckW + .04f, .2f, .06f), new Vector3(deckX, DeckY - .22f, .1f));
            Box(parts, "HTFlowerBox", new Vector3(deckW - .8f, .3f, .02f), new Vector3(deckX, DeckY - .46f, .06f));
            // 右边挡路：两根斜腿之间的横向木板，正面和两个侧面都有。左边不挡路
            Boards(parts, Legs[2], Legs[3], 1, 7);
            // 系梁上吊一盏灯
            const float lampX = 88.9f;
            Box(parts, "WoodBlack", new Vector3(.04f, .5f, .04f), new Vector3(lampX, TieY - .35f, FrontBent));
            Box(parts, "Lamp", new Vector3(10 / 32f, 15 / 32f, .24f), new Vector3(lampX, TieY - .8f, FrontBent));
            lights.Add(new Vector3(lampX, TieY - .85f, FrontBent - .2f));
            // 右边也吊一盏，照挡路的木板
            const float rightLampX = 93.2f;
            Box(parts, "WoodBlack", new Vector3(.04f, .5f, .04f), new Vector3(rightLampX, TieY - .35f, FrontBent));
            Box(parts, "Lamp", new Vector3(10 / 32f, 15 / 32f, .24f), new Vector3(rightLampX, TieY - .8f, FrontBent));
            lights.Add(new Vector3(rightLampX + .4f, TieY - .85f, FrontBent - .4f));
            // 挡路碰撞（Shed_ScreenRight，x 95–96.85）的顶面 y 7 能站：铺一层木板，看得出猫踩的是什么，两头压住斜着的木板
            Box(parts, "Timber", new Vector3(ScreenRight - DeckX1 + .5f, .14f, BackBent - FrontBent + .3f), new Vector3((DeckX1 + ScreenRight) / 2, 7 - .07f, (FrontBent + BackBent) / 2));
            Box(parts, "WoodDark", new Vector3(ScreenRight - DeckX1 + .5f, .2f, .08f), new Vector3((DeckX1 + ScreenRight) / 2, 7 - .17f, FrontBent - .19f));
            // 屋面的碰撞是实心楔形，猫在平台上跳会顶到它的底：用同样形状的木板封起来，看得出顶头的是什么。比碰撞低一点，不和屋面共面
            const float boardFront = RoofFront + .08f, boardBack = RoofBack - .08f, sink = .06f;
            parts.Add(new FacadePlanner.Part
            {
                Shape = TexelBlock.Shape.Wedge, Size = new Vector3(RidgeX - LeftX, RidgeY - LeftY - sink, boardBack - boardFront), Center = new Vector3((LeftX + RidgeX) / 2, (LeftY + RidgeY - sink) / 2, (boardFront + boardBack) / 2),
                Corner = TexelBlock.Corner.BottomRight, Key = "Timber",
            });
            parts.Add(new FacadePlanner.Part
            {
                Shape = TexelBlock.Shape.Wedge, Size = new Vector3(RightX - RidgeX, RidgeY - RightY - sink, boardBack - boardFront), Center = new Vector3((RidgeX + RightX) / 2, (RightY + RidgeY - sink) / 2, (boardFront + boardBack) / 2),
                Corner = TexelBlock.Corner.BottomLeft, Key = "Timber",
            });
            return parts;
        }

        private static void Boards(List<FacadePlanner.Part> parts, (float TopX, float FootX) a, (float TopX, float FootX) b, float y0, float y1)
        {
            const float step = .32f;
            for (float y = y0 + step / 2; y < y1; y += step)
            {
                float x0 = LegX(a, y), x1 = LegX(b, y);
                Box(parts, "Timber", new Vector3(x1 - x0, step - .03f, .06f), new Vector3((x0 + x1) / 2, y, FrontBent));
                // 两个侧面：沿斜腿一路从前榀钉到后榀
                foreach (float x in new[] { x0, x1 })
                    Box(parts, "Timber", new Vector3(.06f, step - .03f, BackBent - FrontBent), new Vector3(x, y, (FrontBent + BackBent) / 2));
            }
        }

        // 斜面：a、b 是顶面上的两点，两头分别向外挑出 overA、overB，厚度往下长
        private static void Slope(List<FacadePlanner.Part> parts, string key, float xa, float ya, float xb, float yb, float overA, float overB, float thick, float z, float depth)
        {
            float dx = xb - xa, dy = yb - ya, length = Mathf.Sqrt(dx * dx + dy * dy);
            float nx = -dy / length, ny = dx / length;
            parts.Add(new FacadePlanner.Part
            {
                Shape = TexelBlock.Shape.Box, Size = new Vector3(length + overA + overB, thick, depth),
                Center = new Vector3((xa + xb) / 2 + dx / length * (overB - overA) / 2 - nx * thick / 2, (ya + yb) / 2 + dy / length * (overB - overA) / 2 - ny * thick / 2, z),
                Euler = new Vector3(0, 0, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg), Key = key,
            });
        }

        private static void Bar(List<FacadePlanner.Part> parts, float xa, float ya, float xb, float yb, float z, float width)
        {
            float dx = xb - xa, dy = yb - ya;
            parts.Add(new FacadePlanner.Part
            {
                Shape = TexelBlock.Shape.Box, Size = new Vector3(Mathf.Sqrt(dx * dx + dy * dy), width, .16f), Center = new Vector3((xa + xb) / 2, (ya + yb) / 2, z),
                Euler = new Vector3(0, 0, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg), Key = "WoodDark",
            });
        }

        // 碰撞按棚架来：去掉地图的单坡三角形、Terrain_88_17、Terrain_88_21、Terrain_95_18、Platform_90_21，换成两坡屋面、平台和两块挡路。
        // 模板优先取上次生成的。Build Ch02 Scene 重建碰撞后再跑本工具
        private static void ShedCollision(Transform collision)
        {
            var all = collision.GetComponentsInChildren<TexelBlock>(true);
            TexelBlock Get(params string[] names) => names.Select(n => all.FirstOrDefault(b => b.name == n)).First(b => b);
            var wedge = Get("Shed_RoofLeft", "Triangle_88_15");
            var deck = Get("Shed_Deck", "Platform_90_21");
            var wall = Get("Shed_ScreenRight", "Terrain_95_18");

            TexelBlock Make(TexelBlock template, string name, Vector3 min, Vector3 max, TexelBlock.Corner? corner = null)
            {
                var block = Object.Instantiate(template.gameObject, template.transform.parent).GetComponent<TexelBlock>();
                block.name = name + "~new";
                var size = max - min;
                block.Size = size;
                block.transform.position = (min + max) / 2;
                if (corner.HasValue) block.SolidCorner = corner.Value;
                if (block.TryGetComponent(out BoxCollider box)) box.size = size;
                block.Rebuild();
                if (block.TryGetComponent<Renderer>(out var renderer)) renderer.enabled = false;
                return block;
            }

            float wallFront = wall.transform.position.z - wall.Size.z / 2, wallBack = wall.transform.position.z + wall.Size.z / 2;
            float deckFront = deck.transform.position.z - deck.Size.z / 2, deckBack = deck.transform.position.z + deck.Size.z / 2;
            float wedgeFront = wedge.transform.position.z - wedge.Size.z / 2, wedgeBack = wedge.transform.position.z + wedge.Size.z / 2;
            float deckThick = deck.Size.y;
            var created = new[]
            {
                Make(wedge, "Shed_RoofLeft", new Vector3(LeftX, LeftY, wedgeFront), new Vector3(RidgeX, RidgeY, wedgeBack), TexelBlock.Corner.BottomRight),
                Make(wedge, "Shed_RoofRight", new Vector3(RidgeX, RightY, wedgeFront), new Vector3(RightX, RidgeY, wedgeBack), TexelBlock.Corner.BottomLeft),
                Make(deck, "Shed_Deck", new Vector3(DeckX0, DeckY - deckThick, deckFront), new Vector3(DeckX1, DeckY, deckBack)),
                Make(wall, "Shed_ScreenRight", new Vector3(DeckX1, 1, wallFront), new Vector3(ScreenRight, 7, wallBack)),
            };
            foreach (var old in all)
                if (old.name is "Triangle_88_15" or "Terrain_88_17" or "Terrain_88_21" or "Terrain_95_18" or "Platform_90_21" or "Terrain_95_17_Fill" || old.name.StartsWith("Shed_"))
                    Object.DestroyImmediate(old.gameObject);
            foreach (var block in created) block.name = block.name.Replace("~new", "");
            // Platform_96_17 原来从 x 96 起，被右坡的屋面盖住一段，重叠：让它从屋面低的那头（x 97）开始
            var landing = all.First(b => b && b.name == "Platform_96_17");
            ResizeX(landing, RightX, landing.transform.position.x + landing.Size.x / 2);
            // 教堂最上面的平台（地图 x 205–216）只留中间四格：原来两头顶到拱顶的台阶，上去就出不来
            ResizeX(all.First(b => b && b.name == "Platform_205_6"), 208.5f, 212.5f);
        }

        // 开局小屋东墙的门（x 4、z -1.7–0.3）：开着时门扇朝外贴着后门框，关上后在门洞里。Ch02FeedbackFixes 在 Timeline 里切换两个。
        // 地图上挡门的竖平台去掉：猫开局在屋里，门的碰撞由 Door_Start 带着落下来
        private static void StartDoor(Transform root, Transform collision)
        {
            var old = collision.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "PlatformVR_3_22");
            if (old) Object.DestroyImmediate(old.gameObject);
            EmitSupport(root, "StartDoor_Open", new List<FacadePlanner.Part>
            {
                new() { Shape = TexelBlock.Shape.Box, Key = "Door", Size = new Vector3(2, 2.9f, .06f), Center = new Vector3(5, 1.45f, .35f) },
            });
            EmitSupport(root, "StartDoor_Closed", new List<FacadePlanner.Part>
            {
                new() { Shape = TexelBlock.Shape.Box, Key = "Door", Size = new Vector3(2, 2.9f, .06f), Center = new Vector3(4.03f, 1.45f, -.7f), Euler = new Vector3(0, -90, 0) },
            });
        }

        // 教堂屋顶的碰撞贴着坡屋面：地图的台阶换成两块转过的盒子（底下是空的，不占屋里的空间）。
        // 顶面就是美术屋面的上表面：墙顶 (201, 17)、屋脊 (210.5, 23) 这条线沿法线抬 0.175 米，屋檐挑出墙 0.38 米
        // 策划 11-07：J 顶上第 164 列（y 16–20）那四格应该是空心的，地图导出成了实心，生成出一根石壁柱挡路。
        // 去掉碰撞，Build House2 Into Ch02_Rain 重新生成后壁柱也没了。Build Ch02 Scene 重建碰撞后再跑本工具
        private static readonly string[] HollowBlocks = { "Terrain_164_5" };

        // 策划 11-07 反馈（新版地图，项目里的 map2.0 还没更新）：J 右边第 172 列的壁柱下面 3 格（y 0–3）是楼房外墙，不实心，猫从底下走过；
        // K 右边第 178 列中间 4 格（y 3–7）是楼房外墙，上下两头是石头。按竖向区间把碰撞块切开（中间切开时上半截另起一块 _Upper），可重复运行
        private static readonly (string Block, float Y0, float Y1)[] CutCells =
        {
            ("Terrain_172_19", 0, 3),   // 地面以下那截兼做 x 172–173 的地板，保留
            ("Terrain_178_14", 3, 7),
        };
        private const string CutUpperSuffix = "_Upper";

        private static void HollowCells(Transform collision)
        {
            foreach (var block in collision.GetComponentsInChildren<TexelBlock>(true).Where(b => HollowBlocks.Contains(b.name)).ToList())
                Object.DestroyImmediate(block.gameObject);
            foreach (var (name, y0, y1) in CutCells)
            {
                var block = collision.GetComponentsInChildren<TexelBlock>(true).FirstOrDefault(b => b.name == name);
                if (!block) continue;
                var p = block.transform.position;
                var size = block.Size;
                float bottom = p.y - size.y / 2, top = p.y + size.y / 2;
                if (y1 <= bottom || y0 >= top) continue;   // 已经切过
                if (top > y1 && bottom < y0)
                {
                    var upper = Object.Instantiate(block.gameObject, block.transform.parent);
                    upper.name = name + CutUpperSuffix;
                    Resize(upper.GetComponent<TexelBlock>(), y1, top);
                    Resize(block, bottom, y0);
                }
                else if (top > y1) Resize(block, y1, top);
                else if (bottom < y0) Resize(block, bottom, y0);
                else Object.DestroyImmediate(block.gameObject);
            }
        }

        // 策划 11-07 新版地图（J、K 一带）：B67 顶上（地图第 5 行）x 171–172 加一块檐台；
        // 第 13 行 x 173–175 的檐台去掉，K 下面那排石块往左多一格到 x 175（音符站在上面）。可重复运行
        private static void PlatformFixes(Transform collision)
        {
            var blocks = collision.GetComponentsInChildren<TexelBlock>(true).ToList();
            foreach (var old in blocks.Where(b => b.name is "Platform_173_13" or "Platform_171_5"))
                Object.DestroyImmediate(old.gameObject);
            var ledge = blocks.FirstOrDefault(b => b && b.name == "Terrain_176_13");
            if (ledge) ResizeX(ledge, 175, 179);
            var template = blocks.FirstOrDefault(b => b && b.name == "Platform_162_5");
            if (!template) { Debug.LogWarning("[Ch02AlleyBuilder] 没找到 Platform_162_5，B67 顶上的檐台没加"); return; }
            var top = Object.Instantiate(template.gameObject, template.transform.parent).GetComponent<TexelBlock>();
            top.name = "Platform_171_5";
            ResizeX(top, 171, 173);
            EditorUtility.SetDirty(top);
        }

        private static void Resize(TexelBlock block, float bottom, float top)
        {
            var p = block.transform.position;
            block.transform.position = new Vector3(p.x, (bottom + top) / 2, p.z);
            block.Size = new Vector3(block.Size.x, top - bottom, block.Size.z);
            if (block.TryGetComponent(out BoxCollider box)) { box.center = Vector3.zero; box.size = block.Size; }
            block.Rebuild();
            EditorUtility.SetDirty(block);
            EditorUtility.SetDirty(block.transform);
        }

        private static void ChurchRoofCollision(Transform collision)
        {
            var steps = new[] { "Terrain_202_7", "Terrain_203_6", "Terrain_204_5", "Terrain_205_4", "Terrain_207_3", "Terrain_209_2", "Terrain_212_3", "Terrain_214_4", "Terrain_216_5", "Terrain_217_6", "Terrain_218_7", "Church_RoofLeft", "Church_RoofRight" };
            var all = collision.GetComponentsInChildren<Transform>(true);
            var template = all.First(t => t.name == "Terrain_198_22");
            foreach (var old in all.Where(t => steps.Contains(t.name))) Object.DestroyImmediate(old.gameObject);

            const float WallX = 201, MidX = 210.5f, WallTop = 17, Ridge = 23, Eave = .38f, Lift = .175f, Thick = 1, Z0 = 0, Z1 = 4;
            float slope = (Ridge - WallTop) / (MidX - WallX), angle = Mathf.Atan(slope) * Mathf.Rad2Deg;
            float ridgeTop = Ridge + Lift / Mathf.Cos(angle * Mathf.Deg2Rad), run = MidX - WallX + Eave;
            float length = run / Mathf.Cos(angle * Mathf.Deg2Rad);
            foreach (int side in new[] { -1, 1 })
            {
                var go = new GameObject(side < 0 ? "Church_RoofLeft" : "Church_RoofRight") { layer = template.gameObject.layer };
                go.transform.SetParent(template.parent, false);
                var normal = new Vector3(-side * Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad), 0);
                var surface = new Vector3(MidX + side * run / 2, ridgeTop - run / 2 * slope, (Z0 + Z1) / 2);
                go.transform.SetPositionAndRotation(surface - normal * (Thick / 2), Quaternion.Euler(0, 0, -side * angle));
                go.AddComponent<BoxCollider>().size = new Vector3(length, Thick, Z1 - Z0);
            }
        }

        // 这三块挡路的方块由 HalfTimberLedges.Banner 装饰成旗帜，红旗前面一盏灯（离远一点，免得照出光斑），蓝旗不点灯
        public static readonly string[] BannerBlocks = { "Terrain_135_11", "Terrain_142_17", "Terrain_146_8" };

        /// <summary>策划 11-07：蓝色旗帜（HTBanner2）后面的墙不要打光。旗面是 Build House2 生成的，按 x、y 对上碰撞块。</summary>
        public static bool IsBlueBanner(BoxCollider block)
        {
            var c = block.bounds;
            return block.gameObject.scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(true))
                .Where(r => r.name.StartsWith("HTBanner2")).Select(r => r.bounds)
                .Any(b => Mathf.Abs(b.center.x - c.center.x) < c.extents.x + 1.5f && b.max.y > c.min.y && b.min.y < c.max.y);
        }

        private static void BannerBlocksSetup(Transform collision, Transform lamps)
        {
            foreach (var old in collision.GetComponentsInChildren<BoxCollider>(true).Where(b => b.name.StartsWith("Banner_")).ToList())
                Object.DestroyImmediate(old.gameObject);
            foreach (var block in collision.GetComponentsInChildren<TexelBlock>(true).Where(b => BannerBlocks.Contains(b.name)))
            {
                block.GetComponent<BoxCollider>().enabled = true;
                var c = block.transform.position;
                if (IsBlueBanner(block.GetComponent<BoxCollider>())) continue;
                AddLamp(lamps, "Banner_" + block.name, new Vector3(c.x, c.y, c.z - block.Size.z / 2 - 1.2f));
            }
        }

        private static void ResizeX(TexelBlock block, float x0, float x1)
        {
            var size = block.Size;
            size.x = x1 - x0;
            block.Size = size;
            block.transform.position = new Vector3((x0 + x1) / 2, block.transform.position.y, block.transform.position.z);
            if (block.TryGetComponent(out BoxCollider box)) box.size = size;
            block.Rebuild();
        }

        // K 的斜面改成木质：TriangleRoofs 的墙身和坡面换材质；Build House2 后再跑本工具
        private static void WoodenWedges(Transform env)
        {
            var roofs = env.Find("House2/TriangleRoofs");
            if (!roofs) return;
            foreach (var renderer in roofs.GetComponentsInChildren<MeshRenderer>(true))
            {
                string material = renderer.name.StartsWith("HTPlaster") ? "M_House_WoodDark_Front" : renderer.name.StartsWith("HTRoof") ? "M_House_Timber_Front" : null;
                if (material == null) continue;
                renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialDir}{material}.mat");
                EditorUtility.SetDirty(renderer);
            }
        }

        // K：在高处、下面就是 K 的立面，柱子落地会有十几米长：改从立面伸出斜撑托住屋面，前沿一道梁，两端靠墙一根短柱
        private static List<FacadePlanner.Part> WallStruts(float x0, float x1, float bottom, float front, float wall, float foot)
        {
            const float strut = .2f, beam = .24f;
            var parts = new List<FacadePlanner.Part>();
            Box(parts, "HTBeam", new Vector3(x1 - x0, beam, .26f), new Vector3((x0 + x1) / 2, bottom - beam / 2, front));
            float top = bottom - beam, dy = top - foot, dz = front - wall, length = Mathf.Sqrt(dy * dy + dz * dz);
            foreach (float t in new[] { .1f, .5f, .9f })
            {
                float x = Mathf.Lerp(x0, x1, t);
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(strut, length, strut), Center = new Vector3(x, (top + foot) / 2, (front + wall) / 2),
                    Euler = new Vector3(Mathf.Atan2(dz, dy) * Mathf.Rad2Deg, 0, 0), Key = "HTBeam",
                });
                Box(parts, "HTBeam", new Vector3(strut, beam - .04f, wall - front), new Vector3(x, bottom - beam / 2 - .02f, (front + wall) / 2));
            }
            return parts;
        }

        // 一只陶盆，上面一小丛绿植
        private static void Pot(List<FacadePlanner.Part> parts, float x, float z)
        {
            Box(parts, "Patch", new Vector3(.32f, .3f, .32f), new Vector3(x, .15f, z));
            Box(parts, "LeavesC", new Vector3(.75f, 22 / 32f * .75f, .02f), new Vector3(x, .5f, z - .05f));
        }

        private static void Box(List<FacadePlanner.Part> parts, string key, Vector3 size, Vector3 center) =>
            parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = size, Center = center, Key = key });
    }
}
