using System.Collections.Generic;
using System.IO;
using System.Linq;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// House2 沙盒：同一排里对比第 1 章的灰黑石屋（FacadePlanner）与半木构房屋（HalfTimberPlanner）。
    /// 菜单 Tools/TeachersCat/Build House2 Sandbox：场景不存在时新建（地面、太阳、相机），每次只重建 [Houses]，可重复运行。
    /// 石屋与半木构房屋里的石作、门、坡屋面、烟囱帽用 House 沙盒的 M_House_* 材质；HT 开头的部件用 Art/Environment/Shared/Building/HalfTimber 的贴图，
    /// 材质写到本沙盒 Art/Materials，网格写到 Art/Models。暖色切片、红陶瓦与绿色占位（托架、花箱；窗沿用第 1 章的推拉窗与百叶窗）由 Art/Textures/gen_house2_textures.py 生成，占位美术交付后同名替换。
    /// </summary>
    public static class House2Builder
    {
        private const string Root = "Assets/_Project/Scenes/Sandbox/House2/";
        private const string ScenePath = Root + "House2.unity";
        private const string SandboxMaterialDir = Root + "Art/Materials/", SandboxMeshDir = Root + "Art/Models";
        // 生成到第 2 章时网格与材质写到章节目录，章节不引用沙盒
        private const string ChapterDir = "Assets/_Project/Art/Environment/Ch02_Rain/Houses/";
        private static string MaterialDir = SandboxMaterialDir, MeshDir = SandboxMeshDir;
        private const string ChapterRoot = "House2";
        private const float Ch02VeilRadius = 3f;
        private const string StartHouse = "起点的家", StartPorch = "起点门廊";
        private const string TextureDir = "Assets/_Project/Art/Environment/Shared/Building/HalfTimber/";
        private const string FloorMaterial = "Assets/_Project/Rendering/Materials/M_Graybox_Floor.mat";

        // 半木构材质键 → 贴图（相对 HalfTimber 文件夹）；切片用 Warm/ 下的暖色版，UV 由 RemapUV 按键改写（木构件只取贴图里木头的那几行或几列）
        private static readonly Dictionary<string, string> Textures = new()
        {
            ["HTPlaster"] = "Warm/T_HalfTimber_Plaster_01_Warm",
            ["HTBeam"] = "Warm/T_HalfTimber_Beam_02_Warm",
            ["HTPost"] = "Warm/T_HalfTimber_Post_04_Warm",
            ["HTFascia"] = "Warm/T_HalfTimber_Eave_01_Warm",
            ["HTGableApexL"] = "Warm/T_HalfTimber_GableSteep_01_Warm",
            ["HTGableApexR"] = "Warm/T_HalfTimber_GableSteep_02_Warm",
            ["HTGableEdge"] = "Warm/T_HalfTimber_GableSteep_04_Warm",
            ["HTGableEdgeM"] = "Warm/T_HalfTimber_GableSteep_04_Warm",
            ["HTRoofX"] = "T_HalfTimber_RoofTile",
            ["HTRoofZ"] = "T_HalfTimber_RoofTile",
            ["HTRidge"] = "T_HalfTimber_RoofTile",
            // 由第 1 章现有美术改出，美术交付后同名替换
            ["HTWindow"] = "T_HalfTimber_Window",
            ["HTBracket"] = "T_HalfTimber_Bracket",
            ["HTFlowerBox"] = "T_HalfTimber_FlowerBox",
            ["HTBanner1"] = "T_HalfTimber_Banner_01",
            ["HTBanner2"] = "T_HalfTimber_Banner_02",
        };

        // 每栋的抹灰颜色（灰奶油、灰白、灰赭、灰粉）与瓦色（旧陶红、深褐红、偏冷的陶红）：键后缀 #p<n> / #r<n>
        private static readonly Color[] PlasterTints = { new(.8f, .77f, .7f), new(.76f, .75f, .72f), new(.78f, .72f, .62f), new(.77f, .72f, .7f) };   // 旧抹灰：偏灰、压暗，与灰黑石屋统一
        private static readonly Color[] RoofTints = { new(.9f, .88f, .87f), new(.78f, .74f, .73f), new(.85f, .86f, .88f) };

        // 贴图中木头所在的像素范围（原点左下，32 × 32）：横梁取行，立柱取列，檐板取带托的上半段
        private static readonly Vector2Int BeamRows = new(11, 8), PostColumns = new(13, 6), FasciaRows = new(20, 8);

        [MenuItem("Tools/TeachersCat/Build House2 Sandbox")]
        public static void Build()
        {
            EnsureFolder(MaterialDir.TrimEnd('/'));
            EnsureFolder(MeshDir);
            var scene = File.Exists(ScenePath)
                ? EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single)
                : CreateScene();

            var houses = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "[Houses]")?.transform ?? new GameObject("[Houses]").transform;
            for (int i = houses.childCount - 1; i >= 0; i--) Object.DestroyImmediate(houses.GetChild(i).gameObject);
            foreach (var asset in AssetDatabase.FindAssets("t:Mesh", new[] { MeshDir })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(asset));

            // 一排：两栋石屋（联排小屋、寄宿屋）对照，五栋半木构（宽度与种子固定，规格由 RandomSpec 随机），正面对齐 z = 0，间隔 2 米
            float x = 0;
            Stone(houses, ref x, "Stone_Terrace", HouseType.Terrace, 8, 6, 7.8f);
            Stone(houses, ref x, "Stone_Lodging", HouseType.LodgingHouse, 6, 6, 10.4f);
            var row = new (int Width, int Seed)[] { (6, 3), (9, 5), (6, 8), (8, 13), (7, 21) };
            for (int i = 0; i < row.Length; i++)
                HalfTimber(houses, ref x, $"HalfTimber_{(char)('A' + i)}", HalfTimberPlanner.RandomSpec(row[i].Seed, row[i].Width, 7));
            float street = Ch02Street(houses, Ch02Blocks(), null);
            Frame(scene, Mathf.Max(x - 2, street));

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[House2Builder] 已生成对照 {houses.childCount - 1} 栋，第 2 章沿街 {houses.GetChild(houses.childCount - 1).childCount} 栋。");
        }

        private static UnityEngine.SceneManagement.Scene CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).First(l => l.type == LightType.Directional);
            sun.transform.rotation = Quaternion.Euler(45, -30, 0);
            sun.color = new Color(1f, .94f, .85f);
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Hard;
            var lighting = new GameObject("[Lighting]").transform;
            sun.transform.SetParent(lighting, true);

            var camera = Camera.main;
            camera.transform.SetPositionAndRotation(new Vector3(17, 6, -34), Quaternion.Euler(4, 0, 0));
            camera.fieldOfView = 32;

            var env = new GameObject("[Environment]").transform;
            var ground = new GameObject("Ground", typeof(MeshFilter), typeof(MeshRenderer));
            ground.transform.SetParent(env, false);
            ground.transform.position = new Vector3(17, -.25f, 4);
            var block = ground.AddComponent<TexelBlock>();
            block.Size = new Vector3(70, .5f, 30);
            block.Rebuild();
            ground.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(FloorMaterial);
            EditorSceneManager.SaveScene(scene, ScenePath);
            return scene;
        }

        /// <summary>
        /// 把第 2 章沿街房屋（与沙盒前排相同：半木构、石屋、K 的骑楼、教堂、F 大树，规格与种子一致）生成到 Ch02_Rain 的原位置：
        /// 放在 [Environment]/House2 下（Ch02 场景生成器重建 Town 时不受影响），每栋按地图 X0 与白模正面线对齐；
        /// 白模体量（Town/Street 下各栋的 Body、Roof 等）与已装饰的离地碰撞方块只关掉显示，碰撞不变；教堂正面与屋顶用勾选 See Through 的材质，猫进教堂时与原外壳一样半透明。
        /// 网格与材质写到 Art/Environment/Ch02_Rain/Houses/，可重复运行。
        /// </summary>
        [MenuItem("Tools/TeachersCat/Build House2 Into Ch02_Rain")]
        public static void BuildChapter()
        {
            var scene = EditorSceneManager.OpenScene(Ch02ScenePath, OpenSceneMode.Single);
            string stoneDir = HouseFacadeGenerator.StoneMaterialDir;
            MaterialDir = ChapterDir + "Materials/";
            MeshDir = ChapterDir + "Models";
            HouseFacadeGenerator.StoneMaterialDir = MaterialDir;
            try
            {
                EnsureFolder(MaterialDir.TrimEnd('/'));
                EnsureFolder(MeshDir);
                foreach (var asset in AssetDatabase.FindAssets("t:Mesh", new[] { MeshDir })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(asset));
                var env = scene.GetRootGameObjects().First(g => g.name == "[Environment]").transform;
                var old = env.Find(ChapterRoot);
                if (old) Object.DestroyImmediate(old.gameObject);
                var houses = new GameObject(ChapterRoot).transform;
                houses.SetParent(env, false);
                var info = new Dictionary<int, (float Facade, float X0, float Depth, Transform Body)>();
                var hide = new List<Renderer>();
                var loose = new List<TexelBlock>();
                var blocks = Ch02Blocks(scene, info, hide, loose);
                Ch02Street(houses, blocks, info);
                GapPlatforms(houses, loose, hide);
                StartPorchArt(houses, env, hide);
                TriangleRoofs(houses, scene, info, hide);
                foreach (var r in hide) r.enabled = false;
                int town = Ch02Town(env);
                // 本章房屋多：前景房屋的透视范围放大（猫周围 3 米的视线穿过的都半透明）
                foreach (var focus in Object.FindObjectsByType<SeeThroughFocus>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    var so = new SerializedObject(focus);
                    so.FindProperty("_veilRadius").floatValue = Ch02VeilRadius;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                Debug.Log($"[House2Builder] 已生成到 Ch02_Rain：{houses.childCount} 处沿街房屋、{town} 栋前后景房屋，关掉显示 {hide.Count} 个白模与碰撞方块。");
            }
            finally
            {
                MaterialDir = SandboxMaterialDir;
                MeshDir = SandboxMeshDir;
                HouseFacadeGenerator.StoneMaterialDir = stoneDir;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        // 小镇前后景房屋（Town/Front、Town/Back 下各栋）：按白模体量生成模型，挂在该栋下的 House2 节点，白模只关掉显示。
        // 维多利亚为半木构（层数按高度），石屋用 FacadePlanner（按高度选类型）；朝镜头一面为正面；前景（遮挡物）用 HD2D/GrayboxOccluder，后景石屋压暗一档
        private static int Ch02Town(Transform env)
        {
            var town = env.Find("Town");
            if (!town) return 0;
            int count = 0;
            var placed = new List<(Bounds Bounds, int Tier)>();
            foreach (string group in new[] { "Front", "Back" })
            {
                var parent = town.Find(group);
                if (!parent) continue;
                bool occluder = group == "Front";
                foreach (Transform house in parent)
                {
                    var body = house.Find("Body");
                    if (!body) continue;
                    var old = house.Find(ChapterRoot);
                    if (old) Object.DestroyImmediate(old.gameObject);
                    foreach (var r in house.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                    var size = body.GetComponent<TexelBlock>().Size;
                    int w = Mathf.Max(3, Mathf.RoundToInt(size.x));
                    float d = size.z, h = size.y;
                    var bounds = new Bounds(body.position, size + Vector3.one * .6f);
                    // 相邻（包围盒外扩 0.3 米相交）的房屋前后错开：取邻居没用过的最小档 0 / 3 / 6 / 9 厘米，伸出转角的梁、檐与邻栋不共面
                    int tier = 0;
                    while (placed.Any(e => e.Tier == tier && e.Bounds.Intersects(bounds))) tier++;
                    placed.Add((bounds, tier));
                    var origin = new Vector3(body.position.x, 0, body.position.z - tier * .03f);
                    int seed = house.GetSiblingIndex() * 31 + (occluder ? 7 : 3);
                    var root = new GameObject(ChapterRoot).transform;
                    root.SetParent(house, false);
                    root.position = origin;
                    string id = $"Town_{group}_{house.name}";
                    _occluder = occluder;
                    try
                    {
                        if (house.name.EndsWith("Victorian"))
                        {
                            var spec = HalfTimberPlanner.RandomSpec(seed, w, d);
                            spec.Floors = Mathf.Clamp(Mathf.RoundToInt((h - HalfTimberPlanner.GroundHeight) / HalfTimberPlanner.UpperHeight) + 1, 2, 6);
                            spec.Levels = HalfTimberPlanner.AlignLevels(spec.Floors, h, new List<Vector2>());
                            spec.Oriel &= spec.Floors >= 3;
                            EmitMixed(root, origin, HalfTimberPlanner.Plan(spec), id, spec);
                        }
                        else
                        {
                            var type = h >= 11 ? HouseType.Tenement
                                : h >= 7 ? (seed % 3 == 0 ? HouseType.ShopDwelling : seed % 3 == 1 ? HouseType.LodgingHouse : HouseType.Terrace)
                                : seed % 4 == 0 ? HouseType.Shack : HouseType.Terrace;
                            var input = new FacadePlanner.HouseInput { Name = id, Width = w, Depth = d, BodyHeight = h, Pitched = true, Front = true };
                            HouseFacadeGenerator.EmitParts(root, "Stone", origin, Separate(FacadePlanner.Plan(input, type)), MeshDir, id, occluder, occluder);
                        }
                    }
                    finally
                    {
                        _occluder = false;
                    }
                    count++;
                }
            }
            Overlaps.Clear();
            return count;
        }

        // ---------- 第 2 章沿街房屋 ----------
        // 猫贴着立面走的关卡建筑（Ch02Plane.Buildings，去掉门廊与教堂），宽度与落脚高度取自地图：石屋用 FacadePlanner，维多利亚换成半木构（层数按高度）；
        // 对照排前方 z = Ch02RowZ，正面对齐、间隔 Ch02Gap；立面前的碰撞方块从 Ch02_Rain 复制成白色灰盒，贴到本栋该高度的墙面上，伸出量与章节相同
        private const string Ch02ScenePath = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";
        private const string PlatformMaterial = "Assets/_Project/Rendering/Materials/M_Graybox_Platform.mat";
        private const float Ch02RowZ = -30, Ch02Depth = 8, Ch02Gap = 4;

        // chapter 不为空时生成到章节：每栋一个组，原点 x = 0、z = 白模正面线，x 取地图 X0；不放剖面副本与对照灰盒
        private static float Ch02Street(Transform houses, Dictionary<int, List<(Vector3 Local, Vector3 Size, float Protrude)>> blocks, Dictionary<int, (float Facade, float X0, float Depth, Transform Body)> chapter)
        {
            bool inChapter = chapter != null;
            var shared = inChapter ? null : new GameObject("Ch02_Street").transform;
            if (shared)
            {
                shared.SetParent(houses, false);
                shared.position = new Vector3(0, 0, Ch02RowZ);
            }
            var platform = AssetDatabase.LoadAssetAtPath<Material>(PlatformMaterial);
            var log = new List<string>();
            HalfTimberLedges.SetPlatformDepth(blocks.Values.SelectMany(l => l));
            log.Add($"平台进深 {HalfTimberLedges.PlatformDepth:0.00} 米（侧面伸出墙中位数的 2/3）");
            float x = 0;
            for (int k = 0; k < Ch02Plane.Buildings.Length; k++)
            {
                var b = Ch02Plane.Buildings[k];
                if (b.Porch) continue;
                int width = b.X1 + 1 - b.X0;
                string name = $"Ch02_{k:00}_{b.Style}";
                var row = shared;
                float depth = Ch02Depth;
                if (inChapter)
                {
                    if (!chapter.TryGetValue(k, out var at)) continue;
                    row = new GameObject($"{b.Name}_{b.Style}").transform;
                    row.SetParent(houses, false);
                    row.position = new Vector3(0, 0, at.Facade - (k % 2) * .04f);   // 相邻两处沿街房屋前后错开 4 厘米，转角的梁与檐口不共面
                    x = at.X0;
                    depth = at.Depth;   // 模型进深与白模相同，后面紧接后景房屋，不空出一排
                }
                float x0 = x;
                if (!blocks.TryGetValue(k, out var list)) list = new List<(Vector3, Vector3, float)>();
                // 本地坐标（房屋中心为原点）的碰撞方块
                var local = list.Select(e => (Center: new Vector3(e.Local.x - width / 2f, e.Local.y, 0), e.Size, e.Protrude)).ToList();
                System.Func<float, float> face = _ => 0;
                if (b.Style == Ch02Style.Church || b.Name.StartsWith("F "))
                {
                    // 教堂与 F（地图上的高竖条是一棵树）：正面线 z = 0 为原点
                    var inner = list.Select(e => (new Vector3(e.Local.x - width / 2f, e.Local.y, e.Local.z), e.Size)).ToList();
                    // 教堂另在右边放一个去掉正面的剖面副本，看室内
                    foreach (bool cutaway in b.Style == Ch02Style.Church && !inChapter ? new[] { true, false } : new[] { false })
                    {
                        var parts = b.Style == Ch02Style.Church
                            ? Ch02Landmarks.Church(width, b.Height, b.Ridge, b.Depth, inner, cutaway)
                            : Ch02Landmarks.Tree(width, b.Height, local, k);
                        string id = cutaway ? name + "_Cutaway" : name;
                        float at = cutaway ? x + width + 6 : x;
                        var landmark = new GameObject(id).transform;
                        landmark.SetParent(row, false);
                        var origin = row.position + new Vector3(at + width / 2f, 0, 0);
                        landmark.position = origin;
                        // 章节里的教堂是猫进入的外壳：正面（含贴在正面前的部件）与墙顶以上用 See Through 材质
                        System.Func<FacadePlanner.Part, bool> seeThrough = inChapter && b.Style == Ch02Style.Church ? p => p.Center.z < .6f || (p.Key == "AshlarSide" && p.Center.z + p.Size.z / 2 < 7) : null;   // 正面（含山墙）和路线前面那段侧墙透，屋顶、钟楼不透
                        EmitMixed(landmark, origin, parts, id, default, seeThrough);
                    }
                    x += width + 2;
                    log.Add($"{b.Name}：{(b.Style == Ch02Style.Church ? "石砌教堂（室内平台待做）" : "大树，竖墙包成树干、平台为树枝")}");
                }
                else if (b.Style == Ch02Style.Victorian || b.Name == StartHouse)   // 起点的家也做成本章的半木构
                {
                    // 12 米以上的宽立面拆成 2–3 栋并排的窄楼（各约 6–9 米，层数与层高相同，屋顶与开间各自随机），平台按中心 x 归到所在那栋
                    int pieces = width >= 12 ? Mathf.CeilToInt(width / 9f) : 1;
                    int floors = Mathf.Clamp(Mathf.RoundToInt((b.Height - HalfTimberPlanner.GroundHeight) / HalfTimberPlanner.UpperHeight) + 1, 2, 8);
                    var levels = HalfTimberPlanner.AlignLevels(floors, b.Height, HalfTimberLedges.Targets(local.Select(e => (e.Center, e.Size)), b.Height));
                    HalfTimberPlanner.Spec first = default;
                    HalfTimberLedges.TreePlanted = false;
                    var purposes = new List<(float X, float Top, HalfTimberLedges.Purpose Purpose)>();
                    for (int i = 0, p0 = 0; i < pieces; i++)
                    {
                        int pw = (width - p0) / (pieces - i);
                        if (pieces - i > 1 && pw % 2 == 1 && (width - p0 - pw - 1) / (pieces - i - 1) >= 6) pw++;   // 尽量给偶数宽，可做朝街山墙
                        var spec = HalfTimberPlanner.RandomSpec(k * 7 + 1 + i * 13, pw, depth);
                        spec.Floors = floors;
                        spec.Levels = levels;
                        spec.Oriel &= floors >= 3;
                        spec.Arcade = b.Name == "K";   // 窄高的 K 做成骑楼：底层退进、楼上之下石拱廊
                        float lo = p0, hi = p0 + pw, center = p0 + pw / 2f;
                        var mine = list.Where(e => e.Local.x >= lo && (e.Local.x < hi || i == pieces - 1))
                            .Select(e => (new Vector3(e.Local.x - center, e.Local.y, 0), e.Size, e.Protrude)).ToList();
                        // 拆开的相邻两栋：单数那栋整体前移 2 厘米，两端伸出的地梁、檐板与顺街坡屋面不与邻栋共面
                        var ledges = HalfTimberLedges.Plan(spec, mine, purposes, out var reserved);
                        spec.Reserved = reserved;
                        HalfTimber(row, ref x, pieces == 1 ? name : $"{name}_{i}", spec, ledges, i % 2 == 1 ? -.02f : 0);
                        if (i < pieces - 1) x -= 2;
                        if (i == 0) first = spec;
                        if (pieces > 1) row.GetChild(row.childCount - 1).name = $"{name}_{b.Name}_{i}";
                        p0 += pw;
                    }
                    var firstSpec = first;
                    face = y => HalfTimberPlanner.FrontAt(firstSpec, y) + firstSpec.Depth / 2;
                    log.Add($"{b.Name} 拆 {pieces} 栋 层 {string.Join("/", HalfTimberPlanner.Levels(first).Select(l => l.ToString("0.##")))}：{string.Join("，", purposes.OrderBy(p => p.Top).Select(p => $"{p.Top:0.#}{p.Purpose}"))}");
                }
                else
                {
                    var type = b.Height >= 13 ? HouseType.Tenement : b.Height >= 8 ? HouseType.LodgingHouse : HouseType.Terrace;
                    log.Add(Ch02Stone(row, ref x, name, type, width, b.Height, local, depth));
                }
                var root = row.GetChild(row.childCount - 1);
                if (!root.name.Contains(b.Name)) root.name = $"{name}_{b.Name}";
                x += Ch02Gap - 2;
                if (inChapter) continue;
                // 原碰撞的白色灰盒，停用，供对照
                var group = new GameObject("Platforms_Graybox").transform;
                group.SetParent(root, false);
                group.position = new Vector3(x0, 0, Ch02RowZ);
                for (int i = 0; i < list.Count; i++)
                {
                    var (at, size, protrude) = list[i];
                    float front = face(at.y + size.y / 2 - .01f) - protrude, back = face(at.y - size.y / 2) + .2f;
                    var go = new GameObject($"Block_{i:00}", typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(group, false);
                    go.transform.localPosition = new Vector3(at.x, at.y, (front + back) / 2);
                    var tb = go.AddComponent<TexelBlock>();
                    tb.Size = new Vector3(size.x, size.y, back - front);
                    tb.Rebuild();
                    go.GetComponent<MeshRenderer>().sharedMaterial = platform;
                }
                group.gameObject.SetActive(false);
            }
            Debug.Log("[House2Builder] 重叠：" + System.Environment.NewLine + string.Join(System.Environment.NewLine, Overlaps));
            Overlaps.Clear();
            Debug.Log("[House2Builder] 第 2 章平台构件：" + System.Environment.NewLine + string.Join(System.Environment.NewLine, log));
            return x - Ch02Gap;
        }

        // 石屋：同第 1 章不进入的沿街房屋——楼层对齐平台（PassableLevels），平台由 FacadeLedgePlanner 装成雨棚、阳台、窗台花架、招牌、挑台、壁柱等，立面让出构件占的墙面；
        // 实心体量用外壳方块（正面退进 0.3 米，不与立面共面），平顶
        private static string Ch02Stone(Transform row, ref float x, string name, HouseType type, int width, float height, List<(Vector3 Center, Vector3 Size, float Protrude)> local, float depth)
        {
            float d = depth, face = -d / 2, stack = height - .8f;
            float reach = local.Count > 0 ? local.Max(e => e.Protrude) : 1;
            var blocks = local.Select(e => new InteriorPlanner.Block
            {
                Shape = TexelBlock.Shape.Box, Center = new Vector3(e.Center.x, e.Center.y, face - e.Protrude + e.Size.z / 2), Size = e.Size, Visible = true,
            }).ToList();
            var input = new FacadePlanner.HouseInput
            {
                Name = name, Width = width, Depth = d, BodyHeight = height, Pitched = false, Front = true, Hollow = true, Stack = stack,
                Shell = new List<(Vector3, Vector3)> { (new Vector3(0, stack / 2, .15f), new Vector3(width, stack, d - .3f)) },
                Band = new Vector2(face - reach, face), Entrances = new List<Vector3>(),
            };
            var ledgeInput = new FacadeLedgePlanner.Input
            {
                Name = name, Type = type, Width = width, Face = face, LaneFront = face - reach, LaneBack = Mathf.Min(face, face - reach + 1.6f), Top = height, Blocks = blocks,
                NoBelt = true,
            };
            input.FloorTargets = FacadeLedgePlanner.Targets(ledgeInput);
            ledgeInput.Levels = FacadePlanner.PassableLevels(ref input, type);
            var ledges = FacadeLedgePlanner.Plan(ledgeInput);
            input.Reserved = ledges.Reserved;
            input.Windows = ledges.Windows;
            input.Canopied = ledges.Canopied;
            input.Courses = ledges.Courses;
            var parts = FacadeLedgePlanner.Resolve(FacadePlanner.PlanPassable(input, type, out _), ledges, out _, out _);
            var root = new GameObject(name).transform;
            root.SetParent(row, false);
            var origin = row.position + new Vector3(x + width / 2f, 0, d / 2);
            root.position = origin;
            parts = Separate(parts);
            OverlapLog(name, parts);
            HouseFacadeGenerator.EmitParts(root, "Generated", origin, parts, MeshDir, name);
            x += width + 2;
            return $"{name} {type} 层 {string.Join("/", ledgeInput.Levels.Select(l => l.ToString("0.##")))}：{string.Join("，", ledges.Purposes.OrderBy(p => p.Top).Select(p => $"{p.Top:0.#}{p.Purpose}"))}";
        }

        // 第 2 章每栋沿街房屋 x 范围内、离地的碰撞方块：x 相对 X0，y 不变，protrude 为方块前沿伸出该栋立面的距离
        private static Dictionary<int, List<(Vector3 Local, Vector3 Size, float Protrude)>> Ch02Blocks()
        {
            var scene = EditorSceneManager.OpenScene(Ch02ScenePath, OpenSceneMode.Additive);
            try { return Ch02Blocks(scene, null, null); }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        private const string TreeUpperSuffix = "_TreeUpper";

        // 棚架的碰撞（Ch02AlleyBuilder）和大树上半段不是立面构件，外观各有来处
        private static bool NotALedge(TexelBlock block) => block.name.StartsWith("Shed_") || block.name.EndsWith(TreeUpperSuffix);

        // info、hide 不为空时（生成到章节）另记下每栋的正面线与 X0，并收集要关掉显示的白模体量与离地碰撞方块
        private static Dictionary<int, List<(Vector3 Local, Vector3 Size, float Protrude)>> Ch02Blocks(UnityEngine.SceneManagement.Scene scene, Dictionary<int, (float Facade, float X0, float Depth, Transform Body)> info, List<Renderer> hide, List<TexelBlock> loose = null)
        {
            var claimed = loose != null ? new HashSet<TexelBlock>() : null;
            var result = new Dictionary<int, List<(Vector3, Vector3, float)>>();
            {
                var roots = scene.GetRootGameObjects();
                var collision = roots.First(g => g.name == "[Collision]").GetComponentsInChildren<TexelBlock>(true)
                    .Where(t => t.GetComponent<BoxCollider>() && !NotALedge(t)).ToList();
                var street = roots.First(g => g.name == "[Environment]").transform.Find("Town/Street");
                for (int k = 0; k < Ch02Plane.Buildings.Length; k++)
                {
                    var b = Ch02Plane.Buildings[k];
                    if (b.Porch) continue;
                    Transform body = null;
                    foreach (Transform child in street)
                        if (child.name.StartsWith(b.Name + "_") || child.name.StartsWith("Street_" + b.Name + "_")) body = child.Find("Body") ?? child.Find("Front");
                    if (!body) { Debug.LogWarning($"[House2Builder] Ch02_Rain 里找不到 {b.Name} 的 Body"); continue; }
                    float facade = body.position.z - body.GetComponent<TexelBlock>().Size.z / 2;
                    if (info != null)
                    {
                        info[k] = (facade, b.X0, body.GetComponent<TexelBlock>().Size.z, body);
                        hide.AddRange(body.parent.GetComponentsInChildren<Renderer>(true));
                    }
                    var list = new List<(Vector3, Vector3, float)>();
                    foreach (var t in collision)
                    {
                        var p = t.transform.position;
                        // F（大树）两侧空当里的平台算作它的树枝
                        bool tree = b.Name.StartsWith("F ");
                        if (p.x < b.X0 - (tree ? 4 : 0) || p.x > b.X1 + 1 + (tree ? 7 : 0) || p.y + t.Size.y / 2 <= .01f) continue;
                        claimed?.Add(t);
                        var size = t.Size;
                        // 大树的碰撞被 Ch02LookSetup.FitTreeCollision 按美术改过：这里还原成地图上 1 格宽的通高墙，种树的判断不变
                        if (t.transform.parent.Find(t.name + TreeUpperSuffix) is { } upper)
                        {
                            float bottom = p.y - size.y / 2, top = upper.position.y + upper.GetComponent<TexelBlock>().Size.y / 2;
                            size = new Vector3(1, top - bottom, size.z);
                            p.y = (bottom + top) / 2;
                        }
                        list.Add((new Vector3(p.x - b.X0, p.y, p.z - facade), size, Mathf.Max(.1f, facade - (p.z - size.z / 2))));
                        if (hide != null && t.TryGetComponent<Renderer>(out var r)) hide.Add(r);
                    }
                    result[k] = list;
                }
            }
            // 不属于任何一栋的离地薄平台（楼与楼之间、教堂两侧）：交给 GapPlatforms 装成木平台
            if (loose != null)
            {
                var all = scene.GetRootGameObjects().First(g => g.name == "[Collision]").GetComponentsInChildren<TexelBlock>(true).Where(t => t.GetComponent<BoxCollider>() && !NotALedge(t));
                loose.AddRange(all.Where(t => !claimed.Contains(t) && t.transform.position.y - t.Size.y / 2 > .05f && t.Size.y <= .5f && t.Size.x > .5f && !t.GetComponentsInParent<Transform>(true).Any(a => a.name.Contains("Moving"))));
            }
            return result;
        }

        // 楼间的木平台：与沿街房屋前的平台同一种（木板台面、前沿檐板、同样进深，从碰撞前沿往后），四角木柱落地，高的柱间每 3 米一道横档
        /// <summary>第 2 章的小巷等：HT 键走木构，其余走石屋；网格写到 Houses/Alleys（Build House2 不会清掉），材质与章节房屋共用。</summary>
        internal static void EmitIntoChapter(Transform root, Vector3 origin, List<FacadePlanner.Part> parts, string name)
        {
            string stoneDir = HouseFacadeGenerator.StoneMaterialDir;
            MaterialDir = ChapterDir + "Materials/";
            MeshDir = ChapterDir + "Alleys";
            HouseFacadeGenerator.StoneMaterialDir = MaterialDir;
            try
            {
                EnsureFolder(MaterialDir.TrimEnd('/'));
                EnsureFolder(MeshDir);
                HouseFacadeGenerator.EmitParts(root, "Stone", origin, parts.Where(p => !p.Key.StartsWith("HT")).ToList(), MeshDir, name);
                EmitTimber(root, origin, parts.Where(p => p.Key.StartsWith("HT")).ToList(), name);
            }
            finally
            {
                MaterialDir = SandboxMaterialDir;
                MeshDir = SandboxMeshDir;
                HouseFacadeGenerator.StoneMaterialDir = stoneDir;
            }
        }

        private static void GapPlatforms(Transform houses, List<TexelBlock> blocks, List<Renderer> hide)
        {
            if (blocks.Count == 0) return;
            var parts = new List<FacadePlanner.Part>();
            foreach (var t in blocks)
            {
                Vector3 p = t.transform.position, s = t.Size;
                float x0 = p.x - s.x / 2, x1 = p.x + s.x / 2, top = p.y + s.y / 2, front = p.z - s.z / 2, back = front + HalfTimberLedges.PlatformDepth;
                HalfTimberLedges.TimberPlatform(parts, x0, x1, top, back, front);
                float h = top - .42f;
                foreach (float px in new[] { x0 + .1f, x1 - .1f })
                foreach (float pz in new[] { front + .12f, back - .1f })
                    parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = new Vector3(.14f, h, .14f), Center = new Vector3(px, h / 2, pz), Key = "HTPost" });
                for (float y = 3; y < h - .5f; y += 3)
                    foreach (float pz in new[] { front + .12f, back - .1f })
                        parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = new Vector3(s.x - .2f, .14f, .1f), Center = new Vector3(p.x, y, pz + (pz < p.z ? -.1f : .1f)), Key = "HTBeam" });
                if (t.TryGetComponent<Renderer>(out var r)) hide.Add(r);
            }
            var root = new GameObject("Gaps").transform;
            root.SetParent(houses, false);
            EmitTimber(root, Vector3.zero, Separate(parts), "Ch02_Gaps");
        }

        // 起点门廊（从起点的家正面伸到街上的小体量）：与起点的家同一套半木构——毛石矮基、抹灰墙身、四角立柱、腰梁、正面一扇窗，顶上檐板与木板平顶
        private static void StartPorchArt(Transform houses, Transform env, List<Renderer> hide)
        {
            var street = env.Find("Town/Street");
            Transform porch = null;
            if (street)
                foreach (Transform child in street)
                    if (child.name.StartsWith(StartPorch + "_")) porch = child;
            var body = porch ? porch.Find("Body") : null;
            if (!body) { Debug.LogWarning("[House2Builder] Ch02_Rain 里找不到起点门廊"); return; }
            hide.AddRange(porch.GetComponentsInChildren<Renderer>(true));
            var size = body.GetComponent<TexelBlock>().Size;
            float w = size.x, h = size.y, d = size.z, wall0 = .45f, wall1 = h - .3f, mid = (wall0 + wall1) / 2;
            var parts = new List<FacadePlanner.Part>();
            void Add(string key, Vector3 sz, Vector3 c) => parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = sz, Center = c, Key = key });
            // 开局猫在屋里，所以是空心的：四面墙，东墙（朝路线前进方向）开门。门洞在世界 z -1.7–0.3，高 3 米
            const float t = .25f, doorTop = 3;
            float door0 = -1.7f - body.position.z, door1 = .3f - body.position.z, wallH = wall1 - wall0;
            foreach (float z in new[] { -d / 2 + t / 2, d / 2 - t / 2 })
            {
                Add("Rubble", new Vector3(w + .06f, wall0, t + .06f), new Vector3(0, wall0 / 2, z));
                Add("HTPlaster", new Vector3(w, wallH, t), new Vector3(0, mid, z));
            }
            Add("Rubble", new Vector3(t + .06f, wall0, d), new Vector3(-w / 2 + t / 2, wall0 / 2, 0));
            Add("HTPlaster", new Vector3(t, wallH, d), new Vector3(-w / 2 + t / 2, mid, 0));
            // 东墙：门洞前后两段，门洞上面一段
            foreach (var (z0, z1) in new[] { (-d / 2, door0), (door1, d / 2) })
            {
                if (z1 - z0 < .05f) continue;
                Add("Rubble", new Vector3(t + .06f, wall0, z1 - z0), new Vector3(w / 2 - t / 2, wall0 / 2, (z0 + z1) / 2));
                Add("HTPlaster", new Vector3(t, wallH, z1 - z0), new Vector3(w / 2 - t / 2, mid, (z0 + z1) / 2));
            }
            Add("HTPlaster", new Vector3(t, wall1 - doorTop, door1 - door0), new Vector3(w / 2 - t / 2, (doorTop + wall1) / 2, (door0 + door1) / 2));
            Add("HTFascia", new Vector3(w + .12f, .3f, d + .12f), new Vector3(0, h - .15f, 0));
            Add("HTBeam", new Vector3(w + .16f, .1f, d + .16f), new Vector3(0, h - .05f, 0));
            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
                if (sx < 0 || sz < 0 || door1 < d / 2 - .3f) Add("HTPost", new Vector3(.22f, wallH, .22f), new Vector3(sx * (w / 2 - .09f), mid, sz * (d / 2 - .09f)));
            Add("HTBeam", new Vector3(w - .3f, .2f, .08f), new Vector3(0, mid, -d / 2 - .04f));
            Add("HTBeam", new Vector3(.08f, .2f, d - .3f), new Vector3(-w / 2 - .04f, mid, 0));
            Add("HTBeam", new Vector3(.08f, .2f, door0 + d / 2 - .15f), new Vector3(w / 2 + .04f, mid, (door0 - d / 2 + .15f) / 2));
            Add("HTWindow", new Vector3(.9f, 1.1f, .05f), new Vector3(0, mid + (wall1 - mid) / 2, -d / 2 - .03f));
            // 门框、门楣、门阶、门边的灯（灯光由 Ch02FeedbackFixes 加）
            foreach (float z in new[] { door0 - .08f, door1 + .08f })
                Add("HTPost", new Vector3(.3f, doorTop + .1f, .16f), new Vector3(w / 2 - .02f, (doorTop + .1f) / 2, z));
            Add("HTBeam", new Vector3(.32f, .24f, door1 - door0 + .5f), new Vector3(w / 2 - .02f, doorTop + .12f, (door0 + door1) / 2));
            Add("Rubble", new Vector3(.7f, .1f, door1 - door0 + .3f), new Vector3(w / 2 + .35f, .05f, (door0 + door1) / 2));
            Add("WoodBlack", new Vector3(.28f, .05f, .05f), new Vector3(w / 2 + .12f, 2.75f, door0 - .55f));
            Add("Lamp", new Vector3(10 / 32f, 15 / 32f, .2f), new Vector3(w / 2 + .22f, 2.5f, door0 - .55f));
            var origin = new Vector3(body.position.x, 0, body.position.z);
            var root = new GameObject("StartPorch").transform;
            root.SetParent(houses, false);
            root.position = origin;
            EmitMixed(root, origin, parts, "Ch02_StartPorch", default);
        }

        // 地图的三角形实体（[Collision]/Triangles 的楔形）做成斜瓦片屋顶：沿斜边一块陶瓦坡面（顶面与碰撞斜边齐平，两头各挑出 0.15 米），
        // 前沿一道沿坡的封檐板，下面三角形墙身为抹灰；进深从碰撞前沿伸到所在那栋的正面墙，坡面像从立面挑出的单坡屋顶
        private static void TriangleRoofs(Transform houses, UnityEngine.SceneManagement.Scene scene, Dictionary<int, (float Facade, float X0, float Depth, Transform Body)> info, List<Renderer> hide)
        {
            var collision = scene.GetRootGameObjects().First(g => g.name == "[Collision]").transform.Find("Triangles");
            if (!collision) return;
            var parts = new List<FacadePlanner.Part>();
            const float t = .16f, over = .15f;
            foreach (var w in collision.GetComponentsInChildren<TexelBlock>(true))
            {
                if (w.BlockShape != TexelBlock.Shape.Wedge || w.name.StartsWith("Shed_")) continue;   // 棚架的屋面由 Ch02AlleyBuilder 做
                if (w.TryGetComponent<Renderer>(out var r)) r.enabled = false;
                bool top = w.SolidCorner is TexelBlock.Corner.TopLeft or TexelBlock.Corner.TopRight;
                bool risesRight = w.SolidCorner is TexelBlock.Corner.BottomRight or TexelBlock.Corner.TopLeft;
                Vector3 c = w.transform.position, size = w.Size;
                float front = c.z - size.z / 2, back = c.z + size.z / 2;
                foreach (var (k, at) in info)
                    if (c.x >= at.X0 && c.x <= Ch02Plane.Buildings[k].X1 + 1) back = Mathf.Max(back, at.Facade + .05f);
                float depth = back - front, zc = (front + back) / 2;
                // 墙身：同形的抹灰楔形，进深同坡面
                parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Wedge, Size = new Vector3(size.x, size.y, depth), Center = new Vector3(c.x, c.y, zc), Corner = w.SolidCorner, Key = "HTPlaster" });
                if (top) continue;   // 直角在上的倒三角没有朝上的坡
                float angle = Mathf.Atan2(size.y, size.x) * Mathf.Rad2Deg * (risesRight ? 1 : -1), len = Mathf.Sqrt(size.x * size.x + size.y * size.y) + over * 2;
                var dir = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                var normal = new Vector2(-dir.y, dir.x);   // 朝上
                var mid = new Vector2(c.x, c.y) - normal * (t / 2);
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(len, t, depth + over * 2), Center = new Vector3(mid.x, mid.y, zc - over), Euler = new Vector3(0, 0, angle), Key = "HTRoofX",
                });
                var edge = new Vector2(c.x, c.y) - normal * (t + .12f);
                parts.Add(new FacadePlanner.Part
                {
                    Shape = TexelBlock.Shape.Box, Size = new Vector3(len - over, .24f, .08f), Center = new Vector3(edge.x, edge.y, front - over * 2 - .04f), Euler = new Vector3(0, 0, angle), Key = "HTFascia",
                });
            }
            if (parts.Count == 0) return;
            var root = new GameObject("TriangleRoofs").transform;
            root.SetParent(houses, false);
            EmitMixed(root, Vector3.zero, parts, "Ch02_TriangleRoofs", default);
        }

        private static void Stone(Transform houses, ref float x, string name, HouseType type, float width, float depth, float height)
        {
            var input = new FacadePlanner.HouseInput { Name = name, Width = width, Depth = depth, BodyHeight = height, Pitched = true, Front = true };
            var root = new GameObject(name).transform;
            root.SetParent(houses, false);
            var origin = houses.position + new Vector3(x + width / 2, 0, depth / 2);
            root.position = origin;
            HouseFacadeGenerator.EmitParts(root, "Generated", origin, FacadePlanner.Plan(input, type), MeshDir, name);
            x += width + 2;
        }

        private static void HalfTimber(Transform houses, ref float x, string name, HalfTimberPlanner.Spec spec, List<FacadePlanner.Part> extra = null, float shiftZ = 0)
        {
            var root = new GameObject(name).transform;
            root.SetParent(houses, false);
            var origin = houses.position + new Vector3(x + spec.Width / 2f, 0, spec.Depth / 2 + shiftZ);
            root.position = origin;
            EmitMixed(root, origin, HalfTimberPlanner.Plan(spec).Concat(extra ?? new List<FacadePlanner.Part>()).ToList(), name, spec);
            x += spec.Width + 2;
        }

        // HT 开头的部件走本沙盒的半木构材质（按 spec 的抹灰色、瓦色分材质），其余用 House 沙盒的 M_House_* 材质
        // seeThrough 选中的部件键加 ~ST：用勾选 See Through 的材质（猫进屋时半透明）
        private static void EmitMixed(Transform root, Vector3 origin, List<FacadePlanner.Part> parts, string name, HalfTimberPlanner.Spec spec, System.Func<FacadePlanner.Part, bool> seeThrough = null)
        {
            parts = Separate(parts);
            OverlapLog(name, parts);
            parts = parts.Select(p => Tinted(p, spec)).Select(p => { if (seeThrough != null && seeThrough(p)) p.Key += SeeThroughSuffix; return p; }).ToList();
            HouseFacadeGenerator.EmitParts(root, "Stone", origin, parts.Where(p => !p.Key.StartsWith("HT")).ToList(), MeshDir, name + "_Stone", true, _occluder);   // 前景半木构的石作（烟囱、底层石墙、门）同样走遮挡物图层
            EmitTimber(root, origin, parts.Where(p => p.Key.StartsWith("HT")).ToList(), name);
        }

        // 重叠检查：两块不旋转的方块有朝向相同、位置重合（1 毫米内）且面积相交的面，就会闪烁（z-fighting），按键对写进日志
        internal static readonly List<string> Overlaps = new();

        // 防闪烁：两块不旋转的方块有同一朝向的面重合（1 毫米内）且面积相交时，把后一块整体外扩 4 毫米（每面 2 毫米），
        // 与几块都重合的按层累加，直到不再共面；只改尺寸不改中心，贴墙、贴碰撞顶面的差别在毫米级
        private static List<FacadePlanner.Part> Separate(List<FacadePlanner.Part> parts)
        {
            parts = parts.ToList();
            var index = Enumerable.Range(0, parts.Count).Where(i => parts[i].Shape == TexelBlock.Shape.Box && parts[i].Euler == Vector3.zero).ToList();
            var bump = new int[parts.Count];
            for (int pass = 0; pass < 4; pass++)
            {
                bool changed = false;
                for (int x = 0; x < index.Count; x++)
                    for (int y = x + 1; y < index.Count; y++)
                    {
                        int i = index[x], j = index[y];
                        Vector3 asz = parts[i].Size + Vector3.one * (bump[i] * .004f), bsz = parts[j].Size + Vector3.one * (bump[j] * .004f);
                        Vector3 amin = parts[i].Center - asz / 2, amax = parts[i].Center + asz / 2, bmin = parts[j].Center - bsz / 2, bmax = parts[j].Center + bsz / 2;
                        bool hit = false;
                        for (int a = 0; a < 3 && !hit; a++)
                        {
                            int u = (a + 1) % 3, v = (a + 2) % 3;
                            if (Mathf.Min(amax[u], bmax[u]) - Mathf.Max(amin[u], bmin[u]) <= .001f || Mathf.Min(amax[v], bmax[v]) - Mathf.Max(amin[v], bmin[v]) <= .001f) continue;
                            hit = Mathf.Abs(amin[a] - bmin[a]) < .001f || Mathf.Abs(amax[a] - bmax[a]) < .001f;
                        }
                        if (!hit) continue;
                        bump[j] = Mathf.Max(bump[j], bump[i]) + 1;
                        changed = true;
                    }
                if (!changed) break;
            }
            for (int i = 0; i < parts.Count; i++)
                if (bump[i] > 0)
                {
                    var part = parts[i];
                    part.Size += Vector3.one * (bump[i] * .004f);
                    parts[i] = part;
                }
            return parts;
        }

        private static void OverlapLog(string name, List<FacadePlanner.Part> parts)
        {
            var boxes = parts.Where(p => p.Shape == TexelBlock.Shape.Box && p.Euler == Vector3.zero).ToList();
            var pairs = new Dictionary<string, int>();
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    Vector3 amin = boxes[i].Center - boxes[i].Size / 2, amax = boxes[i].Center + boxes[i].Size / 2;
                    Vector3 bmin = boxes[j].Center - boxes[j].Size / 2, bmax = boxes[j].Center + boxes[j].Size / 2;
                    for (int a = 0; a < 3; a++)
                    {
                        int u = (a + 1) % 3, v = (a + 2) % 3;
                        float ou = Mathf.Min(amax[u], bmax[u]) - Mathf.Max(amin[u], bmin[u]), ov = Mathf.Min(amax[v], bmax[v]) - Mathf.Max(amin[v], bmin[v]);
                        if (ou <= .01f || ov <= .01f) continue;
                        // y 向上的面（a == 1 且 max）在 y 向下看不见的底面也算：都可能被看到
                        // 只看朝外、看得见的面：正面（-z）、顶面（+y）、远离房屋中线一侧的侧面；贴在墙面里的背面不算
                        bool same = a switch
                        {
                            2 => Mathf.Abs(amin.z - bmin.z) < .001f,
                            1 => Mathf.Abs(amax.y - bmax.y) < .001f,
                            _ => boxes[i].Center.x + boxes[j].Center.x > 0 ? Mathf.Abs(amax.x - bmax.x) < .001f : Mathf.Abs(amin.x - bmin.x) < .001f,
                        };
                        if (!same) continue;
                        string key = string.CompareOrdinal(boxes[i].Key, boxes[j].Key) < 0 ? $"{boxes[i].Key}/{boxes[j].Key}" : $"{boxes[j].Key}/{boxes[i].Key}";
                        key += "xyz"[a];
                        pairs[key] = pairs.TryGetValue(key, out int c) ? c + 1 : 1;
                    }
                }
            if (pairs.Count > 0) Overlaps.Add($"{name}: {string.Join("，", pairs.OrderByDescending(p => p.Value).Take(8).Select(p => $"{p.Key}×{p.Value}"))}");
        }

        // 抹灰与山墙切片按每栋的抹灰色、坡屋面按瓦色分材质
        private static FacadePlanner.Part Tinted(FacadePlanner.Part part, HalfTimberPlanner.Spec spec)
        {
            if (part.Key is "HTPlaster" || part.Key.StartsWith("HTGable")) part.Key += $"#p{spec.PlasterTint}";
            else if (part.Key.StartsWith("HTRoof") || part.Key == "HTRidge") part.Key += $"#r{spec.RoofTint}";
            return part;
        }

        // 相机与地面按整排的宽度摆放
        private static void Frame(UnityEngine.SceneManagement.Scene scene, float width)
        {
            float cx = width / 2;
            var camera = Camera.main;
            if (camera)
            {
                camera.transform.SetPositionAndRotation(new Vector3(cx, 7, -cx * 1.9f), Quaternion.Euler(4, 0, 0));
                camera.fieldOfView = 32;
            }
            var ground = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TexelBlock>(true)).FirstOrDefault(b => b.name == "Ground");
            if (ground)
            {
                ground.transform.position = new Vector3(cx, -.25f, -12);
                ground.Size = new Vector3(width + 30, .5f, 54);
                ground.Rebuild();
            }
        }

        // 半木构部件：按键合并为网格，挂本沙盒的材质
        private static void EmitTimber(Transform root, Vector3 origin, List<FacadePlanner.Part> parts, string name)
        {
            var generated = new GameObject("Timber").transform;
            generated.SetParent(root, false);
            generated.position = origin;
            string meshPath = $"{MeshDir}/{name}_Timber.asset";
            Object container = null;
            var temp = new GameObject("TexelBlockTemp", typeof(MeshFilter), typeof(MeshRenderer));
            var block = temp.AddComponent<TexelBlock>();
            try
            {
                foreach (var group in parts.GroupBy(p => p.Key))
                {
                    var combine = new List<CombineInstance>();
                    foreach (var p in group)
                    {
                        block.BlockShape = p.Shape;
                        block.Size = p.Size;
                        block.SolidCorner = p.Corner;
                        block.Rebuild();
                        var mesh = Object.Instantiate(block.BuiltMesh);
                        RemapUV(mesh, p.Size, group.Key);
                        combine.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(p.Center, Quaternion.Euler(p.Euler), Vector3.one) });
                    }
                    var merged = new Mesh { name = $"{name}_{group.Key}" };
                    merged.CombineMeshes(combine.ToArray(), true, true);
                    merged.RecalculateBounds();
                    foreach (var c in combine) Object.DestroyImmediate(c.mesh);
                    if (!container) { AssetDatabase.CreateAsset(merged, meshPath); container = merged; }
                    else AssetDatabase.AddObjectToAsset(merged, container);

                    var go = new GameObject(group.Key, typeof(MeshFilter), typeof(MeshRenderer));
                    go.transform.SetParent(generated, false);
                    go.GetComponent<MeshFilter>().sharedMesh = merged;
                    var renderer = go.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = MaterialFor(group.Key);
                    renderer.shadowCastingMode = ShadowCastingMode.On;
                }
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
        }

        // TexelBlock 的 UV 为米（1 米 = 1 张 32 像素贴图）。木构件只取贴图中木头的那几行（横梁、檐板）或几列（立柱），沿长度方向仍按米重复；
        // 山墙封檐板每块 1 米，UV 按顶点位置拉满整张（M 为左右镜像）；顶面与底面取木头中间一行或一列
        private static void RemapUV(Mesh mesh, Vector3 size, string key)
        {
            key = key.Split('#')[0].Replace(SeeThroughSuffix, "");
            if (key == "HTRoofX")   // 坡面沿本地 x：瓦行应沿坡向叠，交换 u、v
            {
                var swapped = mesh.uv;
                for (int i = 0; i < swapped.Length; i++) swapped[i] = new Vector2(swapped[i].y, swapped[i].x);
                mesh.uv = swapped;
                return;
            }
            if (key is "HTWindow" or "HTFlowerBox" || key.StartsWith("HTBanner"))   // 整件：窗与旗帜拉满整张，花箱竖向拉满、横向按米重复
            {
                var v3 = mesh.vertices;
                var n3 = mesh.normals;
                var fit = mesh.uv;
                for (int i = 0; i < fit.Length; i++)
                {
                    float across = Mathf.Abs(n3[i].x) > .5f ? v3[i].z / size.z : v3[i].x / size.x;
                    if (n3[i].x < -.5f || n3[i].z > .5f) across = -across;   // 从外面看：-x 侧面与背面的横向与坐标相反
                    float v = Mathf.Abs(n3[i].y) > .5f ? .5f : v3[i].y / size.y + .5f;
                    fit[i] = key == "HTFlowerBox" ? new Vector2(fit[i].x, v) : new Vector2(across + .5f, v);
                }
                mesh.uv = fit;
                return;
            }
            bool gable = key.StartsWith("HTGable");
            bool rows = key is "HTBeam" or "HTFascia", columns = key == "HTPost";
            if (!gable && !rows && !columns) return;
            var range = key == "HTFascia" ? FasciaRows : key == "HTPost" ? PostColumns : BeamRows;
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var uvs = mesh.uv;
            for (int i = 0; i < uvs.Length; i++)
            {
                Vector3 v = vertices[i], n = normals[i];
                bool flat = Mathf.Abs(n.y) > .5f;
                if (gable)
                {
                    float u = v.x / size.x + .5f;
                    uvs[i] = new Vector2(key.EndsWith("M") ? 1 - u : u, v.y / size.y + .5f);
                    continue;
                }
                if (rows)
                {
                    float t = flat ? .5f : v.y / size.y + .5f;
                    uvs[i] = new Vector2(uvs[i].x, (range.x + t * range.y) / 32f);
                }
                else
                {
                    float across = Mathf.Abs(n.x) > .5f ? v.z / size.z : v.x / size.x;
                    float t = flat ? .5f : across + .5f;
                    uvs[i] = new Vector2((range.x + t * range.y) / 32f, flat ? .5f : uvs[i].y);
                }
            }
            mesh.uv = uvs;
        }

        private const string SeeThroughSuffix = "~ST";
        private static bool _occluder;   // 生成前景房屋时：材质用 HD2D/GrayboxOccluder（遮挡物图层）

        private static Material MaterialFor(string fullKey)
        {
            bool seeThrough = fullKey.EndsWith(SeeThroughSuffix);
            if (seeThrough) fullKey = fullKey[..^SeeThroughSuffix.Length];
            string[] split = fullKey.Split('#');
            string key = split[0], tint = split.Length > 1 ? split[1] : "";
            Color color = tint.Length < 2 ? Color.white : tint[0] == 'p' ? PlasterTints[tint[1] - '0'] : RoofTints[tint[1] - '0'];
            if (key == "HTRidge") color *= new Color(.82f, .82f, .82f, 1);   // 脊瓦比坡面暗一档
            string path = $"{MaterialDir}M_House2_{key}{(tint.Length > 0 ? "_" + tint : "")}{(seeThrough ? "_SeeThrough" : "")}{(_occluder ? "_Occluder" : "")}.mat";
            var shader = Shader.Find(_occluder ? "HD2D/GrayboxOccluder" : "HD2D/EnvLit");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = !material;
            if (created) material = new Material(shader);
            else if (material.shader != shader) material.shader = shader;
            bool cutout = key.StartsWith("HTGable") || key.StartsWith("HTBanner");
            material.SetFloat("_AlphaClip", cutout ? 1 : 0);
            material.SetFloat("_Cutoff", .5f);
            material.SetFloat("_SeeThrough", seeThrough ? 1 : 0);
            material.SetFloat("_Wave", key.StartsWith("HTBanner") ? 1 : 0);
            if (cutout) material.EnableKeyword("_ALPHATEST_ON");
            else material.DisableKeyword("_ALPHATEST_ON");
            material.renderQueue = cutout ? (int)RenderQueue.AlphaTest : -1;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureDir + Textures[key] + ".png");
            if (!texture) Debug.LogWarning($"[House2Builder] 缺少贴图 {Textures[key]}");
            material.SetTexture("_BaseMap", texture);
            // UV 为米的键按贴图尺寸平铺（32 像素 = 1 米）；RemapUV 已改写成贴图坐标的键不再缩放
            bool remapped = key is "HTBeam" or "HTPost" or "HTFascia" or "HTWindow" or "HTFlowerBox" || key.StartsWith("HTGable") || key.StartsWith("HTBanner");
            material.SetTextureScale("_BaseMap", remapped || !texture ? Vector2.one
                : new Vector2(TexelBlock.TexelsPerMeter / (float)texture.width, TexelBlock.TexelsPerMeter / (float)texture.height));
            material.SetColor("_BaseColor", color);
            if (created) AssetDatabase.CreateAsset(material, path);
            else EditorUtility.SetDirty(material);
            return material;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
