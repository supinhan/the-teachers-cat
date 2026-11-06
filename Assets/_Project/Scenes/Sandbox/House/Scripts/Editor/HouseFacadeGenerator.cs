using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第 1 章小镇房屋（无内饰）的程序化生成：读取排列区每栋灰盒 Body 的尺寸，由 FacadePlanner 分配类型并规划立面，
    /// 按材质合并为网格（原点在房屋中心，遮挡层按原点 x、z 区分房屋），网格存入 Art/Models/Generated/&lt;房屋&gt;.asset，写入每栋 Art/Generated。
    /// 前后景房屋都用 EnvLit（后景压暗），材质为灰黑石材。可重复运行：先删除上次生成的物体与网格资源。
    /// 沿街 11 栋可穿过的房屋（[Environment]/Town）另按灰盒外壳生成空心外观（FacadePlanner.PlanPassable）与室内（InteriorPlanner），
    /// 侧墙离地洞口两侧加小平台（碰撞在 [Collision]/Ledges），相邻两栋之间的空隙装饰在 [Environment]/Alleys，其余碰撞不动；
    /// [Environment]/Cutaway 在每栋正前方放一个去掉正面墙的副本，供 Scene 视图看室内。
    /// 章节模式（GenerateChapter）把同一套房屋、室内、洞口平台与楼间物体直接生成到 Ch01_Funeral 的原位置：网格与材质写到
    /// Art/Environment/Ch01_Funeral/Houses（章节场景不引用沙盒资源），游戏平面前方的房子用 HD2D/GrayboxOccluder（遮挡物图层），
    /// 可穿过房屋立面正面的部件用勾选 See Through 的 EnvLit（*_ST），不生成剖面副本。
    /// </summary>
    public static class HouseFacadeGenerator
    {
        private const string ScenePath = "Assets/_Project/Scenes/Sandbox/House/House.unity";
        private const string FuneralDir = "Assets/_Project/Art/Environment/Ch01_Funeral/";
        private const string TextureDir = FuneralDir + "Building/";
        private const string GrayboxPlatform = "Assets/_Project/Rendering/Materials/M_Graybox_Platform.mat";
        private const string ChapterScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string SandboxMaterialDir = "Assets/_Project/Scenes/Sandbox/House/Art/Materials/";
        private const string SandboxMeshDir = "Assets/_Project/Scenes/Sandbox/House/Art/Models/Generated";
        private const string ChapterMaterialDir = FuneralDir + "Houses/Materials/";
        private const string ChapterMeshDir = FuneralDir + "Houses/Models";
        private const string SeeThroughSuffix = "~ST";   // 部件键的后缀：可穿过房屋立面正面，用勾选 See Through 的材质

        // 当前输出位置与模式（章节模式只在 GenerateChapter 期间打开）
        private static string MaterialDir = SandboxMaterialDir, MeshDir = SandboxMeshDir;

        /// <summary>EmitParts 用的 M_House_* 材质目录，供其他生成器生成到章节时临时改到章节目录。</summary>
        internal static string StoneMaterialDir { get => MaterialDir; set => MaterialDir = value; }
        private static bool _chapter;
        private const string GeneratedName = "Generated";

        // 材质键 → 贴图（32 px/m）与颜色。面材按米平铺；石材、木作与小件为按现有贴图风格程序化绘制的灰黑版本，美术交付后按同名替换
        private static readonly Dictionary<string, (string Texture, Color Tint)> Surfaces = new()
        {
            ["DoorArch"] = ("T_Ch01_Door_Arch", Color.white),
            ["Ashlar"] = ("T_Ch01_Ashlar_A", Color.white),
            ["AshlarB"] = ("T_Ch01_Ashlar_B", Color.white),
            ["AshlarSide"] = ("T_Ch01_Stone_Side", Color.white),
            ["Rubble"] = ("T_Ch01_Stone_Rubble", Color.white),
            ["Patch"] = ("T_Ch01_Stone_Patch", Color.white),
            ["Trim"] = ("T_Ch01_Stone_Trim", Color.white),
            ["Timber"] = ("T_Ch01_Timber", Color.white),
            ["SignHang"] = ("T_Ch01_Sign_Hanging", Color.white),
            ["Roof"] = ("T_Ch01_Roof_Slate", Color.white),
            ["Window"] = ("T_Ch01_Window_Sash_01", Color.white),
            ["WindowGlow"] = ("T_Ch01_Window_Glow", Color.white),
            ["ShopGlassGlow"] = ("T_Ch01_ShopWindow", new Color(.6f, .43f, .25f)),
            ["Boarded"] = ("T_Ch01_Window_Boarded", Color.white),
            ["ShopGlass"] = ("T_Ch01_ShopWindow", Color.white),
            ["Door"] = ("T_Ch01_Door_Flat", Color.white),
            // 开到贴墙的门扇露出背面：贴图左右镜像、略暗
            ["DoorBack"] = ("T_Ch01_Door_Flat", new Color(.82f, .82f, .82f)),
            ["WoodDark"] = ("T_Ch01_Wood_Dark", Color.white),
            ["WoodBlack"] = ("T_Ch01_Wood_Dark", new Color(.4f, .4f, .4f)),
            ["Sign"] = ("T_Ch01_Sign", Color.white),
            ["Lamp"] = ("T_Ch01_Lamp", Color.white),
            ["Laundry"] = ("T_Ch01_Laundry", Color.white),
            ["Close"] = ("T_Ch01_Close_Dark", Color.white),
            ["Poster"] = ("T_Ch01_Poster", Color.white),
            ["Awning"] = ("T_Ch01_Awning", Color.white),
            ["Pot"] = ("T_Ch01_ChimneyPot", Color.white),
            ["Pipe"] = ("T_Ch01_Downpipe", Color.white),
            ["IntPaperA"] = ("T_Ch01_Int_Wallpaper_A", Color.white),
            ["IntPaperB"] = ("T_Ch01_Int_Wallpaper_B", Color.white),
            ["IntPaperC"] = ("T_Ch01_Int_Wallpaper_C", Color.white),
            ["IntPlaster"] = ("T_Ch01_Int_Plaster", Color.white),
            ["IntFloor"] = ("T_Ch01_Int_Floor", Color.white),
            ["IntBlanket"] = ("T_Ch01_Int_Blanket", Color.white),
            ["IntFireplace"] = ("T_Ch01_Int_Fireplace", Color.white),
            ["IntShelf"] = ("T_Ch01_Int_Shelf", Color.white),
            ["IntWardrobe"] = ("T_Ch01_Int_Wardrobe", Color.white),
            ["IntPicture"] = ("T_Ch01_Int_Picture", Color.white),
            ["Bark"] = ("T_Ch01_Bark", Color.white),
            // 裁切材质（HD2D/EnvLit 勾选 Alpha Clip，前景房子为 GrayboxOccluder 勾选 Alpha Clip）：晾晒衣物、叶团与树，带斜杠的贴图名相对 Ch01_Funeral
            ["ClothShirt"] = ("T_Ch01_Cloth_Shirt", Color.white),
            ["ClothTrousers"] = ("T_Ch01_Cloth_Trousers", Color.white),
            ["ClothSheet"] = ("T_Ch01_Cloth_Sheet", Color.white),
            ["ClothApron"] = ("T_Ch01_Cloth_Apron", Color.white),
            ["ClothSocks"] = ("T_Ch01_Cloth_Socks", Color.white),
            ["ClothDress"] = ("T_Ch01_Cloth_Dress", Color.white),
            ["LeavesA"] = ("T_Ch01_Leaves_A", Color.white),
            ["LeavesB"] = ("T_Ch01_Leaves_B", Color.white),
            ["LeavesC"] = ("T_Ch01_Leaves_C", Color.white),
            ["Tree1"] = ("Tree/T_Ch01_Tree_Dark_01", Color.white),
            ["Tree2"] = ("Tree/T_Ch01_Tree_Dark_02", Color.white),
            ["Tree3"] = ("Tree/T_Ch01_Tree_Dark_03", Color.white),
            ["Tree4"] = ("Tree/T_Ch01_Tree_Dark_04", Color.white),
            ["Tree5"] = ("Tree/T_Ch01_Tree_Dark_05", Color.white),
            ["TreeTrunk"] = ("Tree/T_Ch01_Tree_Trunk", Color.white),
            ["TreeBranchA"] = ("Tree/T_Ch01_Tree_Branches", Color.white),
            ["TreeBranchAM"] = ("Tree/T_Ch01_Tree_Branches", Color.white),
            ["TreeBranchB"] = ("Tree/T_Ch01_Tree_Branches", Color.white),
            ["TreeBranchBM"] = ("Tree/T_Ch01_Tree_Branches", Color.white),
            ["TreeBranchC"] = ("Tree/T_Ch01_Tree_Branches", Color.white),
            ["TreeBranchCM"] = ("Tree/T_Ch01_Tree_Branches", Color.white),
            // 建筑补充（裁切）：百叶窗、招牌旗、木挂架（M 为左右镜像）、条纹雨棚、阳台、成品木箱
            ["SpriteShutter"] = ("T_Ch01_Window_Shutter", new Color(.82f, .82f, .84f)),   // 百叶与窗框比推拉窗鲜亮，压暗到屏幕上与推拉窗亮度相近
            ["SpriteBanner1"] = ("T_Ch01_Banner_01", Color.white),
            ["SpriteBanner2"] = ("T_Ch01_Banner_02", Color.white),
            ["SpriteBracket"] = ("T_Ch01_Awning_Bracket", Color.white),
            ["SpriteBracketM"] = ("T_Ch01_Awning_Bracket", Color.white),
            ["SpriteBracketLamp"] = ("T_Ch01_Awning_Bracket", Color.white),   // 街灯的木挂架：不受局部光影响
            ["SpriteStripe1"] = ("T_Ch01_Awning_Stripe_01", Color.white),
            ["SpriteStripe2"] = ("T_Ch01_Awning_Stripe_02", Color.white),
            ["SpriteBalcony"] = ("T_Ch01_Balcony", Color.white),
            ["SpriteCrate1"] = ("Prop/T_Ch01_Crate_01", Color.white),
            ["SpriteCrate2"] = ("Prop/T_Ch01_Crate_02", Color.white),
            ["SpriteCrate3"] = ("Prop/T_Ch01_Crate_03", Color.white),
            ["SpriteCrate4"] = ("Prop/T_Ch01_Crate_04", Color.white),
            ["Crate"] = ("Prop/T_Ch01_Crate_Front", Color.white),
        };

        private static bool Cutout(string key) =>
            key.StartsWith("Cloth") || key.StartsWith("Tree") || key.StartsWith("Leaves") || key.StartsWith("Sprite");

        private static string TexturePath(string name) => (name.Contains('/') ? FuneralDir : TextureDir) + name + ".png";

        // 沿街可穿过的房屋：类型按尺寸与第 1 章的街景手定（G 为殡葬店，H 为宽山墙的仓库）
        private static readonly Dictionary<char, HouseType> PassableTypes = new()
        {
            ['A'] = HouseType.ShopDwelling, ['B'] = HouseType.Terrace, ['C'] = HouseType.Tenement, ['D'] = HouseType.LodgingHouse,
            ['E'] = HouseType.Tenement, ['F'] = HouseType.PublicHouse, ['G'] = HouseType.Undertaker, ['H'] = HouseType.Warehouse,
            ['I'] = HouseType.ShopDwelling, ['J'] = HouseType.LodgingHouse, ['K'] = HouseType.LodgingHouse,
        };

        private const string CutawayName = "Cutaway";
        private const float CutawayOffset = 65;

        // 整件贴图：竖直的面把贴图中的这块（像素，原点左下；空矩形为整张）拉满，门窗的过梁、窗台等透明外沿不用；顶面与底面取中心色
        private static readonly Dictionary<string, RectInt> Fitted = new()
        {
            ["Window"] = new RectInt(11, 15, 27, 42),
            ["WindowGlow"] = new RectInt(0, 0, GlowWidth, GlowHeight),
            ["Door"] = new RectInt(3, 4, 37, 78),
            ["DoorBack"] = new RectInt(40, 4, -37, 78),
            ["DoorArch"] = new RectInt(0, 1, 32, 73),
            ["Close"] = default,
            ["Poster"] = default,
            ["Sign"] = default,
            ["SignHang"] = default,
            ["Lamp"] = default,
            ["Laundry"] = default,
            ["Pot"] = default,
            ["IntFireplace"] = default,
            ["IntShelf"] = default,
            ["IntWardrobe"] = default,
            ["IntPicture"] = default,
            ["ClothShirt"] = default,
            ["ClothTrousers"] = default,
            ["ClothSheet"] = default,
            ["ClothApron"] = default,
            ["ClothSocks"] = default,
            ["ClothDress"] = default,
            ["LeavesA"] = default,
            ["LeavesB"] = default,
            ["LeavesC"] = default,
            ["Tree1"] = default,
            ["Tree2"] = default,
            ["Tree3"] = default,
            ["Tree4"] = default,
            ["Tree5"] = default,
            ["TreeTrunk"] = default,
            // 树枝图里三根枝（宽为负的是左右镜像）：A、C 粗端在右，B 粗端在左
            ["TreeBranchA"] = new RectInt(3, 78, 55, 24),
            ["TreeBranchAM"] = new RectInt(58, 78, -55, 24),
            ["TreeBranchB"] = new RectInt(48, 48, 67, 46),
            ["TreeBranchBM"] = new RectInt(115, 48, -67, 46),
            ["TreeBranchC"] = new RectInt(8, 15, 55, 26),
            ["TreeBranchCM"] = new RectInt(63, 15, -55, 26),
            ["SpriteShutter"] = new RectInt(4, 2, 41, 42),
            ["SpriteBanner1"] = default,
            ["SpriteBanner2"] = default,
            ["SpriteBracket"] = new RectInt(1, 0, 43, 59),
            ["SpriteBracketM"] = new RectInt(44, 0, -43, 59),
            ["SpriteBracketLamp"] = new RectInt(1, 0, 43, 59),
            ["SpriteStripe1"] = default,
            ["SpriteStripe2"] = default,
            ["SpriteBalcony"] = new RectInt(9, 6, 59, 70),
            ["SpriteCrate1"] = default,
            ["SpriteCrate2"] = default,
            ["SpriteCrate3"] = default,
            ["SpriteCrate4"] = default,
            ["Crate"] = default,
        };

        // 后景房屋整体再暗、再冷一点，与前景拉开层次
        private static readonly Color BackShade = new(.86f, .87f, .92f);

        [MenuItem("Tools/TeachersCat/House Sandbox/Generate Facades")]
        private static void GenerateActive() => Generate(SceneManager.GetActiveScene(), true);

        /// <summary>批处理入口：打开 House 沙盒，生成全部小镇房屋并烘焙静态阴影后保存。</summary>
        public static void GenerateSandbox()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Generate(scene, true);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("Tools/TeachersCat/House Sandbox/Generate Into Ch01_Funeral")]
        private static void GenerateChapterMenu()
        {
            if (EditorUtility.DisplayDialog("生成到第 1 章", "把房屋、室内、洞口平台与楼间物体生成到 Ch01_Funeral，并按路径收窄可见碰撞、加洞口平台碰撞。继续？", "生成", "取消"))
                GenerateChapter();
        }

        /// <summary>和批处理入口相同，供 BuildRequestRunner 调用：打开 House 沙盒，生成后保存。</summary>
        [MenuItem("Tools/TeachersCat/House Sandbox/Generate House Sandbox (No Prompt)")]
        private static void GenerateSandboxNoPrompt() => GenerateSandbox();

        /// <summary>和菜单相同但不弹确认框，供 BuildRequestRunner 调用。</summary>
        [MenuItem("Tools/TeachersCat/House Sandbox/Generate Into Ch01_Funeral (No Prompt)")]
        private static void GenerateChapterNoPrompt() => GenerateChapter();

        /// <summary>批处理入口：打开 Ch01_Funeral，在原位置生成全部房屋与楼间物体后保存（网格与材质写到 Ch01_Funeral/Houses）。</summary>
        public static void GenerateChapter()
        {
            var scene = EditorSceneManager.OpenScene(ChapterScenePath, OpenSceneMode.Single);
            MaterialDir = ChapterMaterialDir;
            MeshDir = ChapterMeshDir;
            _chapter = true;
            try
            {
                EnsureFolder(MeshDir);
                EnsureFolder(MaterialDir.TrimEnd('/'));
                Generate(scene, false);
            }
            finally
            {
                MaterialDir = SandboxMaterialDir;
                MeshDir = SandboxMeshDir;
                _chapter = false;
            }
            EditorSceneManager.SaveScene(scene);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // 沙盒：[Environment]/Lineup 的 Front、Back 两组；章节：[Environment]/Town 中有 Body 的房子，
        // 猫身上 SeeThroughFocus 的遮挡物列表里的为前景，前景、后景各按 x 排序（与沙盒排列区的顺序一致，类型与随机种子相同）
        private static List<(Transform House, bool Front)> SmallHouses(Scene scene, Transform env)
        {
            var result = new List<(Transform, bool)>();
            var lineup = env.Find("Lineup");
            if (lineup)
            {
                foreach (var (group, front) in new[] { ("Front", true), ("Back", false) })
                    if (lineup.Find(group))
                        foreach (Transform house in lineup.Find(group)) result.Add((house, front));
                return result;
            }
            var town = env.Find("Town");
            if (!town) return result;
            var focus = Object.FindObjectsByType<SeeThroughFocus>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(f => f.gameObject.scene == scene);
            var occluders = new HashSet<Transform>();
            if (focus)
            {
                var list = new SerializedObject(focus).FindProperty("_occluders");
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue is Transform t) occluders.Add(t);
            }
            var bodies = town.Cast<Transform>().Where(h => h.Find("Body")).ToList();
            foreach (bool front in new[] { true, false })
                result.AddRange(bodies.Where(h => occluders.Contains(h) == front).OrderBy(h => h.Find("Body").position.x).Select(h => (h, front)));
            return result;
        }

        public static void Generate(Scene scene, bool bake)
        {
            var env = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "[Environment]");
            var small = env ? SmallHouses(scene, env.transform) : new List<(Transform House, bool Front)>();
            if (small.Count == 0)
            {
                Debug.LogError("[HouseFacadeGenerator] 找不到 [Environment]/Lineup 或 [Environment]/Town 里的房屋");
                return;
            }

            var houses = new List<(Transform Root, TexelBlock Body, TexelBlock Roof, FacadePlanner.HouseInput Input)>();
            foreach (var (house, front) in small)
            {
                var body = house.Find("Body") ? house.Find("Body").GetComponent<TexelBlock>() : null;
                if (!body) continue;
                var roof = house.Find("Roof") ? house.Find("Roof").GetComponent<TexelBlock>() : null;
                var custom = house.GetComponent<HouseTypeOverride>();
                houses.Add((house, body, roof, new FacadePlanner.HouseInput
                {
                    Name = house.name,
                    Width = Mathf.Max(4, Mathf.Round(body.Size.x)),
                    Depth = Mathf.Max(4, Mathf.Round(body.Size.z)),
                    BodyHeight = body.Size.y,
                    Pitched = roof,
                    Front = front,
                    Override = custom ? custom.Type : null,
                    SeedOffset = custom ? custom.SeedOffset : 0,
                }));
            }

            var types = FacadePlanner.Assign(houses.Select(h => h.Input).ToList());
            EnsureFolder(MeshDir);
            for (int i = 0; i < houses.Count; i++)
                Build(houses[i].Root, houses[i].Body, houses[i].Roof, houses[i].Input, types[i]);
            int passable = GeneratePassable(scene, env.transform);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);

            var summary = string.Join("，", types.GroupBy(t => t).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"));
            Debug.Log($"[HouseFacadeGenerator] {(_chapter ? "第 1 章" : "沙盒")}：生成 {houses.Count} 栋：{summary}；可穿过的房屋 {passable} 栋（含室内、洞口平台、楼间空隙{(_chapter ? "" : "与剖面副本")}）");
            if (bake) BakeStaticShadows(scene);
        }

        private static void Build(Transform house, TexelBlock body, TexelBlock roof, FacadePlanner.HouseInput input, HouseType type)
        {
            var parts = FacadePlanner.Plan(input, type);
            var lit = !input.Front && body.transform.position.z - body.Size.z / 2 < FirstBackRowZ ? LightBackRowWindows(parts, input.Name) : new List<Vector3>();
            var generated = Emit(ArtOf(house), $"{GeneratedName} ({type})", body.transform.position - new Vector3(0, body.Size.y / 2, 0), parts, house.name, input.Front,
                _chapter && input.Front);
            EmitLights(generated, lit, BackWindowIntensity, BackWindowRange);
            backRowWindows += lit.Count;

            // 灰盒体量只关掉显示，保留尺寸供下次生成
            foreach (var r in new[] { body.GetComponent<Renderer>(), roof ? roof.GetComponent<Renderer>() : null })
                if (r) r.enabled = false;
        }

        // 后景第一排（立面在雾层之前）：朝街的窗一部分亮起来，每扇窗前一盏小灯把窗框和窗下的墙照出来
        private const float FirstBackRowZ = 29, BackWindowIntensity = 2f, BackWindowRange = 3f;
        private const int BackWindowGlowPercent = 60;
        private static int backRowWindows;

        private static List<Vector3> LightBackRowWindows(List<FacadePlanner.Part> parts, string seed)
        {
            var lights = new List<Vector3>();
            float face = parts.Count > 0 ? parts.Min(p => p.Center.z) : 0;
            int hash = seed.Aggregate(17, (h, c) => h * 31 + c);
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                if (part.Key != "Window" || part.Size.x < .4f || part.Center.z > face + 1) continue;
                lights.Add(part.Center + new Vector3(0, -.3f, -1.1f));
                int roll = Mathf.Abs(hash + Mathf.RoundToInt(part.Center.x * 7) * 31 + Mathf.RoundToInt(part.Center.y * 13) * 131) % 100;
                if (roll >= BackWindowGlowPercent) continue;
                part.Key = "WindowGlow";
                parts[i] = part;
            }
            return lights;
        }

        private static Transform ArtOf(Transform house)
        {
            var art = house.Find("Art");
            if (!art)
            {
                art = new GameObject("Art").transform;
                art.SetParent(house, false);
            }
            foreach (Transform child in art.Cast<Transform>().ToArray())
                if (child.name.StartsWith(GeneratedName)) Object.DestroyImmediate(child.gameObject);
            return art;
        }

        // 部件按材质合并成网格，存为一个网格资源，挂到 parent 下名为 name、原点在 origin 的新物体上
        /// <summary>供其他沙盒复用：把部件按材质合并后生成到 parent 下，网格写到 meshDir/assetName.asset，材质用本沙盒的 M_House_*（前景）。</summary>
        internal static Transform EmitParts(Transform parent, string name, Vector3 origin, List<FacadePlanner.Part> parts, string meshDir, string assetName, bool front = true, bool occluder = false)
        {
            string previous = MeshDir;
            MeshDir = meshDir;
            try { return Emit(parent, name, origin, parts, assetName, front, occluder); }
            finally { MeshDir = previous; }
        }

        private static Transform Emit(Transform parent, string name, Vector3 origin, List<FacadePlanner.Part> parts, string assetName, bool front, bool occluder = false)
        {
            var generated = new GameObject(name).transform;
            generated.SetParent(parent, false);
            generated.SetPositionAndRotation(origin, Quaternion.identity);

            string meshPath = $"{MeshDir}/{assetName}.asset";
            AssetDatabase.DeleteAsset(meshPath);
            Object container = null;
            foreach (var (key, mesh) in Combine(parts, assetName))
            {
                if (!container) { AssetDatabase.CreateAsset(mesh, meshPath); container = mesh; }
                else AssetDatabase.AddObjectToAsset(mesh, container);

                var go = new GameObject(key, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(generated, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = MaterialFor(key, front, occluder);
                renderer.shadowCastingMode = ShadowCastingMode.On;
            }
            return generated;
        }

        // 点光源（不投影）：挂在生成物体下，随下次生成一起重建；位置为 origin 起的本地坐标
        private static readonly Color LampColor = new(1f, .72f, .42f);
        private const int GlowWidth = 27, GlowHeight = 42;

        // 透光的窗：程序画的占位贴图。深色窗框和窗帘，光从窗格透出来，下面亮、上面暗，整体比被照亮的平台暗。交付美术后同名替换
        private static void EnsureGlowTexture()
        {
            string path = TexturePath("T_Ch01_Window_Glow");
            if (File.Exists(path)) return;
            var pixels = new Color32[GlowWidth * GlowHeight];
            Color32 frame = new(44, 30, 22, 255), curtain = new(58, 38, 26, 255);
            Color low = new(.62f, .42f, .22f), high = new(.2f, .13f, .08f);
            for (int y = 0; y < GlowHeight; y++)
            for (int x = 0; x < GlowWidth; x++)
            {
                bool isFrame = x < 2 || x >= GlowWidth - 2 || y < 2 || y >= GlowHeight - 2 || Mathf.Abs(x - GlowWidth / 2) < 1 || Mathf.Abs(y - GlowHeight / 2) < 1;
                // 窗帘从两侧垂下，越往下收得越开
                int drape = 7 - (int)(4f * (GlowHeight - y) / GlowHeight);
                bool isCurtain = x < drape + 2 || x >= GlowWidth - drape - 2;
                float t = Mathf.Pow(y / (float)GlowHeight, .8f), glow = 1 - Mathf.Abs(x - GlowWidth / 2f) / GlowWidth * .9f;
                Color pane = Color.Lerp(low, high, t) * glow;
                pixels[y * GlowWidth + x] = isFrame ? frame : isCurtain ? curtain : (Color32)new Color(pane.r, pane.g, pane.b, 1);
            }
            var texture = new Texture2D(GlowWidth, GlowHeight, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply(false);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
        }

        private static void EmitLights(Transform generated, IEnumerable<Vector3> positions, float intensity, float range)
        {
            int i = 0;
            foreach (var p in positions)
            {
                var go = new GameObject($"Light_{i++:00}");
                go.transform.SetParent(generated, false);
                go.transform.localPosition = p;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = LampColor;
                light.intensity = intensity;
                light.range = range;
                light.shadows = LightShadows.None;
            }
        }

        // 向下的聚光灯（不投影）：锥形罩住平台，强度按高度补偿
        private static void EmitCones(Transform generated, IEnumerable<FacadeLedgePlanner.Cone> cones)
        {
            int i = 0;
            foreach (var cone in cones)
            {
                var go = new GameObject($"Cone_{i++:00}");
                go.transform.SetParent(generated, false);
                go.transform.localPosition = cone.Position;
                go.transform.rotation = Quaternion.Euler(90, 0, 0);
                var light = go.AddComponent<Light>();
                light.type = LightType.Spot;
                light.color = LampColor;
                light.spotAngle = cone.Angle;
                light.innerSpotAngle = cone.Angle * .2f;   // 内角很小：从中心一路渐隐到边缘，没有硬边
                light.intensity = (cone.Brightness > 0 ? cone.Brightness : CueBrightness) * cone.Height * cone.Height;
                light.range = cone.Height + 1f;
                light.shadows = LightShadows.None;
            }
        }

        // ---------- 可穿过的房屋 ----------

        private const string LedgeGroup = "Ledges", AlleyName = "Alleys";
        private const float InteriorLampIntensity = 2.4f, InteriorLampRange = 4.5f, StreetLampIntensity = 1.4f, StreetLampRange = 6f;
        // 平台的提示光：比其它灯亮，范围小，只照亮平台和它身后的一小块墙
        private const float CueBrightness = 3.4f;   // 平台顶面的亮度：灯强 = 亮度 × 高度²，灯高低不同时平台一样亮
        private const float MouthBrightness = 1.6f;   // 巷口地面
        private const float RoofBrightness = 3.2f, RoofCueHeight = 2.4f, RoofCueSpacing = 2.2f;   // 可踩坡屋顶的泛光
        private static int mouthCount;
        private const float SideCueIntensity = 2.4f, SideCueRange = 1.7f;      // 平台侧面：范围够不到墙，墙上不留圆斑
        private const float EndCueGap = .75f, EndCueIntensity = 1.6f, EndCueRange = 1.25f;   // 平台两端的面
        private const float EntranceIntensity = 1.3f, EntranceRange = 3.2f;    // 一楼入口：不是平台，比提示光淡

        // 猫走的那条路的进深：猫的 CharacterController 半径 0.28 米，第 1 章只有一条路径 P1、没有路径切换，
        // 可见的碰撞（M_Graybox_Platform）只留路径两侧各 0.6 米；路径斜的地方按块的宽度把偏移加上
        private const float Lane = 1.2f;

        /// <summary>
        /// 按 Town 下每栋的灰盒外壳生成外观与室内，外壳与已装饰的碰撞块只关掉显示；每栋正前方 CutawayOffset 米放一个去掉正面墙的副本
        /// （x 与原件相同，在游戏镜头身后，挡不住沿街画面），并加到比例猫的站点。
        /// 侧墙离地的洞口两侧加小平台（OpeningPlanner），碰撞块放在 [Collision]/Ledges（每次重建；以后要同步到第 1 章正式场景）；
        /// 相邻两栋之间的空隙由 AlleyPlanner 装饰，放在 [Environment]/Alleys。
        /// 灰盒是否可见按材质判断（M_Graybox_Platform 为可见的白模，M_Graybox_Wall 为埋在外墙里的），重复运行结果相同。
        /// </summary>
        private static int GeneratePassable(Scene scene, Transform env)
        {
            var town = env.Find("Town");
            var collision = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "[Collision]");
            if (!town || !collision) return 0;
            var houses = town.Cast<Transform>().Where(h => h.Find("FrontWall") && h.Find("BackWall"))
                .OrderBy(h => h.Find("FrontWall").position.x).ToList();
            var route = RouteOf(scene);
            if (route.Length < 2)
            {
                Debug.LogError("[HouseFacadeGenerator] 比例猫上没有游戏平面折线（_route），无法按路径收窄碰撞");
                return 0;
            }

            int narrowed = NarrowCollision(collision.transform, route, houses.First().Find("FrontWall").position.x - 20, houses.Last().Find("FrontWall").position.x + 20);
            var raised = RaiseHouses(houses, collision.GetComponentsInChildren<TexelBlock>(true).Where(b => b.transform.position.y > -.5f && !IsLedge(b)).ToList());
            var ledgeParts = BuildLedges(houses.Where(IsEntered).ToList(), collision.transform, route, out int ledgeCount, out var bareOpenings, out var groundOpenings);
            var gameplay = collision.GetComponentsInChildren<TexelBlock>(true).Where(b => b.transform.position.y > -.5f).ToList();   // 不含地面

            var cutRoot = env.Find(CutawayName);
            if (cutRoot) Object.DestroyImmediate(cutRoot.gameObject);
            if (!_chapter)
            {
                cutRoot = new GameObject(CutawayName).transform;
                cutRoot.SetParent(env, false);
            }
            var stops = new List<HouseStreetWalker.Stop>();
            var bands = new Dictionary<Transform, Vector2>();
            var levelLog = new List<string>();
            var purposeLog = new List<string>();
            var clipLog = new List<string>();
            int cueCount = 0, entranceCount = 0, underCount = 0;
            var talkWindows = new Dictionary<string, Vector3>();
            var entranceLog = new List<string>();
            EnsureGlowTexture();   // 不进入的房屋对齐平台后的楼层高度
            var inside = new HashSet<TexelBlock>();
            int count = 0;

            foreach (var house in houses)
            {
                var front = house.Find("FrontWall").GetComponent<TexelBlock>();
                var back = house.Find("BackWall").GetComponent<TexelBlock>();
                if (!front || !back) continue;

                float width = Mathf.Round(front.Size.x), height = front.Size.y;
                float zf = front.transform.position.z - front.Size.z / 2 + .35f;            // 立面墙背面（立面墙厚 0.35 米，正面与灰盒正面平齐）
                float depth = back.transform.position.z + back.Size.z / 2 - zf;
                var origin = new Vector3(front.transform.position.x, 0, zf + depth / 2);
                bool gableHouse = house.Find("Gable");

                var shell = new List<(Vector3 Center, Vector3 Size)>();
                var sides = new List<(Vector3 Center, Vector3 Size)>();
                float roofBottom = float.MaxValue;
                foreach (Transform child in house)
                {
                    var tb = child.GetComponent<TexelBlock>();
                    if (!tb) continue;
                    var entry = (child.position - origin, tb.Size);
                    if (child.name.StartsWith("Side")) { shell.Add(entry); sides.Add(entry); }
                    else if (child.name == "BackWall") shell.Add(entry);
                    else if (child.name.StartsWith("Roof") && !gableHouse)
                    {
                        shell.Add(entry);
                        roofBottom = Mathf.Min(roofBottom, child.position.y - tb.Size.y / 2);
                    }
                }

                float x0 = origin.x - front.Size.x / 2 - .05f, x1 = origin.x + front.Size.x / 2 + .05f;
                var mine = gameplay.Where(b => b.transform.position.x > x0 && b.transform.position.x < x1 && b.transform.position.y < height + 3).ToList();
                inside.UnionWith(mine);
                var core = mine.Where(b => !IsLedge(b)).ToList();
                // 碰撞带：收窄后的可见碰撞（埋在墙里的不收窄，不算）
                var lane = core.Where(b => b.BlockShape == TexelBlock.Shape.Box && Dressable(b)).ToList();
                if (lane.Count == 0) lane = core;
                var band = new Vector2(lane.Min(b => b.transform.position.z - b.Size.z / 2), lane.Max(b => b.transform.position.z + b.Size.z / 2)) - Vector2.one * origin.z;
                bands[house] = band + Vector2.one * origin.z;
                var platforms = core.Where(b => b.Size.y < .4f).Select(b => b.transform.position.z - origin.z).OrderBy(z => z).ToList();
                float pathZ = platforms.Count > 0 ? platforms[platforms.Count / 2] : (band.x + band.y) / 2;

                bool entered = IsEntered(house);
                float face = -depth / 2 - .35f;   // 立面正面（本地 z）
                FacadePlanner.GableSpec? gable = null;
                var triangles = core.Where(b => b.BlockShape == TexelBlock.Shape.Wedge).ToList();
                if (gableHouse && triangles.Count > 0)
                    gable = new FacadePlanner.GableSpec
                    {
                        Apex = triangles.Max(t => t.transform.position.y + t.Size.y / 2),
                        Slope = triangles[0].Size.y / triangles[0].Size.x,
                        Span = triangles.Max(t => t.transform.position.x + t.Size.x / 2) - triangles.Min(t => t.transform.position.x - t.Size.x / 2),
                        Back = depth / 2,
                        FrontOverhang = entered ? 0 : face - band.x + .1f,   // 猫在立面前方：前檐挑到路的前沿，猫走在挑檐上
                    };

                var type = TypeOf(house);
                // 不进入的房屋：立面前方的碰撞装成阳台、雨棚、墙垛等立面构件，立面让出这些位置并开阳台门
                // 楼层先对齐平台（FacadePlanner.PassableLevels），平台再按与楼层的关系选构件
                var houseInput = new FacadePlanner.HouseInput
                {
                    Name = house.name, Width = width, Depth = depth, BodyHeight = height, Pitched = gable != null, Front = true,
                    Hollow = true, Stack = height - .8f, Shell = shell, Gable = gable, Band = band, Entrances = new List<Vector3>(),
                };
                FacadeLedgePlanner.Result ledgesOutside = default;
                if (!entered)
                {
                    var ledgeInput = new FacadeLedgePlanner.Input
                    {
                        Name = house.name, Type = type, Width = width, Face = face, LaneFront = band.x, LaneBack = band.y, Top = height,
                        Blocks = core.Where(b => b.BlockShape == TexelBlock.Shape.Box).Select(b => new InteriorPlanner.Block
                        {
                            Shape = b.BlockShape, Center = b.transform.position - origin, Size = b.Size, Visible = true,
                        }).ToList(),
                    };
                    houseInput.FloorTargets = FacadeLedgePlanner.Targets(ledgeInput);
                    ledgeInput.Levels = FacadePlanner.PassableLevels(ref houseInput, type);
                    if (gable is { } roof) ledgeInput.RoofAt = x => roof.Apex - roof.Slope * Mathf.Abs(x);
                    ledgesOutside = FacadeLedgePlanner.Plan(ledgeInput);
                    houseInput.Reserved = ledgesOutside.Reserved;
                    houseInput.Windows = ledgesOutside.Windows;
                    houseInput.Canopied = ledgesOutside.Canopied;
                    purposeLog.Add($"{house.name[^1]}: {string.Join("，", ledgesOutside.Purposes.OrderBy(p => p.Top).Select(p => $"{p.Top:0.#}米{p.Purpose}"))}");
                    houseInput.Courses = ledgesOutside.Courses;
                    levelLog.Add($"{house.name[^1]}: {string.Join("/", ledgeInput.Levels.Select(l => l.ToString("0.##")))}");
                }
                var exterior = FacadePlanner.PlanPassable(houseInput, type, out var levels);
                entranceLog.Add($"{house.name} x={origin.x:0} {type}: {string.Join("/", houseInput.Entrances.Select(e => (e.x + origin.x).ToString("0.#")))}");

                if (!entered)
                {
                    var resolved = FacadeLedgePlanner.Resolve(exterior, ledgesOutside, out int clippedParts, out int removedParts);
                    clipLog.Add($"{house.name[^1]}: 切 {clippedParts} 去 {removedParts}");
                    // 窗内对话：说话的位置放到离目标最近的真实窗户，这扇窗亮起来
                    if (TalkTargets.TryGetValue(house.name[^1], out var talkOutside))
                    {
                        var target = new Vector2(talkOutside.Target.x - origin.x, talkOutside.Target.y);
                        int nearest = Enumerable.Range(0, resolved.Count)
                            .Where(i => resolved[i].Key is "Window" or "WindowGlow" && resolved[i].Center.z < face + .6f && resolved[i].Size.x >= .4f)
                            .OrderBy(i => Vector2.Distance(new Vector2(resolved[i].Center.x, resolved[i].Center.y), target))
                            .DefaultIfEmpty(-1).First();
                        if (nearest >= 0)
                        {
                            var window = resolved[nearest];
                            window.Key = "WindowGlow";
                            resolved[nearest] = window;
                            var talkAt = new Vector3(window.Center.x, window.Center.y, face - .1f);   // 窗是凹进墙面的，说话位置放在墙面前
                            talkWindows[talkOutside.Marker] = talkAt + origin;
                        }
                    }
                    var builtFacade = Emit(ArtOf(house), $"{GeneratedName} ({type})", origin, resolved, house.name, true);
                    EmitCones(builtFacade, ledgesOutside.Cues);
                    EmitLights(builtFacade, ledgesOutside.SideCues, SideCueIntensity, SideCueRange);
                    EmitCones(builtFacade, ledgesOutside.UnderCues);
                    underCount += ledgesOutside.UnderCues.Count;
                    EmitLights(builtFacade, houseInput.Entrances, EntranceIntensity, EntranceRange);
                    entranceCount += houseInput.Entrances.Count;
                    cueCount += ledgesOutside.Cues.Count;
                    foreach (Transform child in house)
                        if (child.TryGetComponent(out TexelBlock _) && child.TryGetComponent(out Renderer shellRenderer)) shellRenderer.enabled = false;
                    foreach (var b in mine)
                        if (b.TryGetComponent(out Renderer r)) r.enabled = false;
                    count++;
                    continue;
                }

                var interiorLights = new List<Vector3>();
                var talkInside = new List<Vector3>();
                bool hasTalk = TalkTargets.TryGetValue(house.name[^1], out var talkTarget);
                var interior = InteriorPlanner.Plan(new InteriorPlanner.Input
                {
                    TalkWindow = hasTalk ? new Vector2(talkTarget.Target.x - origin.x, talkTarget.Target.y) : null,
                    TalkWindows = talkInside,
                    Name = house.name, Type = type,
                    X0 = sides.Where(s => s.Center.x < 0).Select(s => s.Center.x + s.Size.x / 2).DefaultIfEmpty(-width / 2 + 1).Max(),
                    X1 = sides.Where(s => s.Center.x > 0).Select(s => s.Center.x - s.Size.x / 2).DefaultIfEmpty(width / 2 - 1).Min(),
                    Front = -depth / 2,
                    Back = back.transform.position.z - back.Size.z / 2 - origin.z,
                    Top = Mathf.Min(roofBottom, levels[^1]),
                    PathZ = pathZ, Band = band, Levels = levels, SideWalls = sides,
                    Blocks = mine.Select(b => new InteriorPlanner.Block
                    {
                        Shape = b.BlockShape, Center = b.transform.position - origin, Size = b.Size, Visible = Dressable(b),
                    }).ToList(),
                }, interiorLights);
                if (hasTalk && talkInside.Count > 0) talkWindows[talkTarget.Marker] = talkInside[0] + origin;
                // 洞口的平台、隅石与过梁（世界坐标转到房屋本地）；剖面副本里也要有
                interior.AddRange(ledgeParts[house].Select(p => { p.Center -= origin; return p; }));

                // 章节里立面正面（立面墙背面之前）的部件随猫进屋半透明，与原来灰盒的正面墙一样
                var shown = _chapter
                    ? exterior.Select(p => { if (p.Center.z < -depth / 2 + .02f) p.Key += SeeThroughSuffix; return p; }).ToList()
                    : exterior;
                var built = Emit(ArtOf(house), $"{GeneratedName} ({type})", origin, shown.Concat(interior).ToList(), house.name, true);
                EmitLights(built, houseInput.Entrances, EntranceIntensity, EntranceRange);
                entranceCount += houseInput.Entrances.Count;
                if (groundOpenings.TryGetValue(house, out var openingCones))
                {
                    EmitCones(built, openingCones.Select(c => { c.Position -= origin; return c; }));
                    Debug.Log($"[HouseFacadeGenerator] {house.name} 落地入口灯：{string.Join("，", openingCones.Select(c => $"x={c.Position.x:0.#} 高 {c.Height:0.#}"))}");
                }
                EmitCones(built, interiorLights.Select(p => new FacadeLedgePlanner.Cone { Position = p, Height = 1.9f, Angle = 90 }));   // 室内灯：照亮走廊上的跳跃平台
                foreach (Transform child in house)
                    if (child.TryGetComponent(out TexelBlock _) && child.TryGetComponent(out Renderer shellRenderer)) shellRenderer.enabled = false;
                foreach (var b in mine)
                    if (b.BlockShape == TexelBlock.Shape.Box && Dressable(b) && b.TryGetComponent(out Renderer r)) r.enabled = false;

                count++;
                if (_chapter) continue;
                // 剖面副本：去掉立面墙与墙前的一切（中心在立面墙背面之前的部件），保留侧墙、后墙、屋顶与室内
                var cutaway = exterior.Where(p => p.Center.z > -depth / 2 + .2f).Concat(interior).ToList();
                var holder = new GameObject($"{house.name} (剖面)").transform;
                holder.SetParent(cutRoot, false);
                Emit(holder, $"{GeneratedName} ({type})", new Vector3(origin.x, 0, origin.z - CutawayOffset), cutaway, $"Cutaway_{house.name}", true);
                stops.Add(new HouseStreetWalker.Stop { Name = $"{CutawayName}/{house.name}", X = origin.x, OnRoute = false, Z = -6.25f - 3f - CutawayOffset });
            }

            var backdrop = env.Find("Background") ? env.Find("Background").GetComponentsInChildren<TexelBlock>(true).ToList() : new List<TexelBlock>();
            int alleys = BuildAlleys(env, houses, gameplay.Where(b => !inside.Contains(b)).ToList(), gameplay, backdrop, bands, route);

            var walker = Object.FindObjectsByType<HouseStreetWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(w => w.gameObject.scene == scene);
            if (walker)
            {
                var so = new SerializedObject(walker);
                var array = so.FindProperty("_stops");
                for (int i = array.arraySize - 1; i >= 0; i--)
                    if (array.GetArrayElementAtIndex(i).FindPropertyRelative("Name").stringValue.StartsWith(CutawayName + "/")) array.DeleteArrayElementAtIndex(i);
                foreach (var stop in stops)
                {
                    array.InsertArrayElementAtIndex(array.arraySize);
                    var e = array.GetArrayElementAtIndex(array.arraySize - 1);
                    e.FindPropertyRelative("Name").stringValue = stop.Name;
                    e.FindPropertyRelative("X").floatValue = stop.X;
                    e.FindPropertyRelative("OnRoute").boolValue = stop.OnRoute;
                    e.FindPropertyRelative("Z").floatValue = stop.Z;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            Debug.Log($"[HouseFacadeGenerator] 按路径收窄碰撞 {narrowed} 块（进深 {Lane} 米）；" +
                      (raised.Count > 0 ? $"加高 {string.Join("，", raised)}；" : "") + $"洞口小平台 {ledgeCount} 块（碰撞在 [Collision]/{LedgeGroup}）；楼间空隙 {alleys} 处" +
                      (bareOpenings.Count > 0 ? $"；离地但没放平台的洞口：{string.Join("，", bareOpenings)}" : "") +
                      (levelLog.Count > 0 ? $"；立面楼层 {string.Join("，", levelLog)}" : ""));
            PlaceTalkMarkers(scene, talkWindows, route);
            EnsureVolumetricFog(scene);
            // 透视时不再保留不透的最下面一排：可穿过房屋的正面墙整面透；前景遮挡房屋只有侧墙最下面一格不透（_veilSolidBase，见 HD2DOccluderVeil）
            foreach (var focus in Object.FindObjectsByType<SeeThroughFocus>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(f => f.gameObject.scene == scene))
            {
                var focusSo = new SerializedObject(focus);
                focusSo.FindProperty("_solidBase").floatValue = 0;
                focusSo.ApplyModifiedPropertiesWithoutUndo();
            }
            Debug.Log($"[HouseFacadeGenerator] 平台用途（高度 用途）：{string.Join("；", purposeLog)}");
            Debug.Log($"[HouseFacadeGenerator] 一楼入口：{string.Join("；", entranceLog)}");
            Debug.Log($"[HouseFacadeGenerator] 消除穿插：{string.Join("；", clipLog)}");
            Debug.Log($"[HouseFacadeGenerator] 平台提示光：沿街立面 {cueCount} 盏（另有同样多的侧面光），其余平台补 {FillPlatformCues(scene)} 盏；一楼入口灯 {entranceCount} 盏；巷口灯累计 {mouthCount} 盏；突出物下方灯 {underCount} 盏");
            return count;
        }

        // 后景的体积雾：雾层都在沿街房屋和后景第一排之后，从第二排房屋开始，排到最后一排，越往后越浓；
        // 镜头和猫之间没有雾层。按相机距离加的雾关掉，镜头拉远时猫不会变灰
        private static readonly float[] FogSlices = { 29f, 36f, 44f, 52f, 60f, 68f, 78f, 90f };

        private static void EnsureVolumetricFog(Scene scene)
        {
            var lighting = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "[Lighting]");
            if (!lighting) return;
            var holder = lighting.transform.Find("VolumetricFog");
            if (!holder)
            {
                holder = new GameObject("VolumetricFog").transform;
                holder.SetParent(lighting.transform, false);
            }
            var fog = holder.GetComponent<VolumetricFog>();
            if (!fog) fog = holder.gameObject.AddComponent<VolumetricFog>();
            var so = new SerializedObject(fog);
            var slices = so.FindProperty("_slices");
            slices.arraySize = FogSlices.Length;
            for (int i = 0; i < FogSlices.Length; i++) slices.GetArrayElementAtIndex(i).floatValue = FogSlices[i];
            so.FindProperty("_texelsPerMeter").intValue = 10;   // 最远一层离镜头约 150 米：屏幕上一格雾约 1.6 像素，近的层约 2 像素
            so.FindProperty("_opacity").floatValue = .1f;
            so.FindProperty("_farOpacity").floatValue = .38f;
            so.FindProperty("_levels").intValue = 8;   // 分档多一些，边缘过渡更细
            so.FindProperty("_nearLift").floatValue = 1.4f;   // 离地约一格，越远越贴地，最后一层贴地
            so.FindProperty("_bottomSway").floatValue = .55f;
            so.FindProperty("_bottomFade").floatValue = 1.6f;
            so.FindProperty("_depthFade").floatValue = 3f;   // 见 HD2D_VolumetricFog 的合成通道
            so.FindProperty("_noiseScale").floatValue = 10f;
            so.FindProperty("_noiseStrength").floatValue = .6f;
            so.FindProperty("_wind").vector2Value = new Vector2(.25f, 0);
            so.FindProperty("_worldHeightFalloff").floatValue = 34f;
            so.ApplyModifiedPropertiesWithoutUndo();

            foreach (var sky in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SkyController>(true)))
            {
                var skySo = new SerializedObject(sky);
                skySo.FindProperty("_fog").objectReferenceValue = fog;
                skySo.FindProperty("_distanceFog").boolValue = false;
                skySo.ApplyModifiedPropertiesWithoutUndo();
            }
            RenderSettings.fog = false;
        }

        // 窗内对话（第 1 章触发点 3、6）：哪栋房子、离哪里最近的窗、对应的说话位置和镜头注视点
        private static readonly Dictionary<char, (string Marker, string Focus, Vector2 Target)> TalkTargets = new()
        {
            ['C'] = ("Window_T3", "Focus_T3", new Vector2(53f, 8.5f)),   // 猫在楼内：内墙上的窗
            ['F'] = ("Window_T6", "Focus_T6", new Vector2(110.5f, 12.5f)),   // 猫在街面一侧：外立面的窗
        };

        // 说话位置（文字浮在它上方）移到真实的窗，占位色块不再显示；注视点按原来的约定放在路线平面上。沙盒里没有这些物体，不处理
        private static void PlaceTalkMarkers(Scene scene, Dictionary<string, Vector3> windows, Vector3[] route)
        {
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            var log = new List<string>();
            foreach (var (marker, focusName, _) in TalkTargets.Values)
            {
                var speaker = all.FirstOrDefault(t => t.name == marker);
                if (!speaker) continue;
                if (speaker.TryGetComponent(out Renderer renderer)) renderer.enabled = false;
                EditorUtility.SetDirty(speaker.gameObject);
                if (!windows.TryGetValue(marker, out var at))
                {
                    Debug.LogError($"[HouseFacadeGenerator] {marker} 没有找到可用的窗");
                    continue;
                }
                speaker.position = at;
                var focus = all.FirstOrDefault(t => t.name == focusName);
                if (focus) focus.position = new Vector3(at.x, at.y - .5f, RouteZ(route, at.x));
                log.Add($"{marker} ({at.x:0.##}, {at.y:0.##}, {at.z:0.##})");
            }
            if (log.Count > 0) Debug.Log($"[HouseFacadeGenerator] 窗内对话：{string.Join("；", log)}");
        }

        // 其余能站的方块（巷子、墓地等）没有被照到时，上方补一盏看不见的灯，放在 [Lighting]/PlatformCues，每次重建
        private static int FillPlatformCues(Scene scene)
        {
            GameObject Root(string n) => scene.GetRootGameObjects().FirstOrDefault(g => g.name == n);
            var lighting = Root("[Lighting]");
            var collision = Root("[Collision]");
            if (!lighting || !collision) return 0;
            var old = lighting.transform.Find("PlatformCues");
            if (old) Object.DestroyImmediate(old.gameObject);
            var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(l => l.type is LightType.Point or LightType.Spot && l.gameObject.scene == scene)
                .Select(l => (l.transform.position, range: l.type == LightType.Spot ? l.range * 2 : l.range)).ToList();
            var blocks = collision.GetComponentsInChildren<TexelBlock>(true).Where(b => b.BlockShape == TexelBlock.Shape.Box && b.GetComponent<BoxCollider>()).ToList();
            var positions = new List<Vector3>();
            var sides = new List<Vector3>();
            var ends = new List<Vector3>();
            // 进入的房屋：路线在立面墙后面，侧面光不能放到立面外，否则立面上一片片圆光斑，看起来像室内灯透出来
            var enteredFronts = new List<(float X0, float X1, float Inner)>();
            var town = Root("[Environment]") ? Root("[Environment]").transform.Find("Town") : null;
            if (town)
                foreach (Transform house in town)
                    if (IsEntered(house) && house.Find("FrontWall") is { } wall && wall.TryGetComponent(out TexelBlock front))
                        enteredFronts.Add((wall.position.x - front.Size.x / 2, wall.position.x + front.Size.x / 2, wall.position.z - front.Size.z / 2 + .35f));
            foreach (var b in blocks)
            {
                Vector3 c = b.transform.position, s = b.Size;
                float top = c.y + s.y / 2;
                if (top < .5f || s.x < .5f) continue;   // 地面不算；竖平台站不上去
                // 平台左右两端朝外的面：贴着别的方块就不用了；灯放在街这一侧，范围够不到身后的墙
                foreach (float sign in new[] { -1f, 1f })
                {
                    var end = new Vector3(c.x + sign * (s.x / 2 + EndCueGap), top - .3f, c.z - .5f);
                    if (!blocks.Any(o => o != b && Mathf.Abs(o.transform.position.x - end.x) < o.Size.x / 2 + .1f && Mathf.Abs(o.transform.position.y - end.y) < o.Size.y / 2 + .1f && Mathf.Abs(o.transform.position.z - c.z) < o.Size.z / 2 + .5f))
                        ends.Add(end);
                }
                int n = Mathf.Max(1, Mathf.RoundToInt(s.x / 3f));
                for (int i = 0; i < n; i++)
                {
                    float x = c.x - s.x / 2 + s.x * (i + .5f) / n;
                    // 上面贴着别的方块：站不上去
                    if (blocks.Any(o => o != b && Mathf.Abs(o.transform.position.x - x) < o.Size.x / 2 && o.transform.position.y - o.Size.y / 2 < top + .6f && o.transform.position.y + o.Size.y / 2 > top + .05f)) continue;
                    var point = new Vector3(x, top, c.z);
                    // 朝街那一面：前方没有低位的灯就补一盏
                    var face = new Vector3(x, top - .1f, c.z - s.z / 2);
                    if (!lights.Any(l => l.position.z < face.z && l.position.y <= top + .1f && Vector3.Distance(l.position, face) < l.range * .75f) &&
                        !sides.Any(p => Vector3.Distance(p, face) < SideCueRange * .75f))
                    {
                        var side = face + new Vector3(0, -.25f, -1.1f);
                        foreach (var (fx0, fx1, inner) in enteredFronts)
                            if (x > fx0 && x < fx1 && side.z < inner + .05f) side.z = Mathf.Min(face.z - .05f, inner + .05f);
                        sides.Add(side);
                    }
                    if (lights.Concat(positions.Select(p => (p, 4f))).Any(l => l.Item1.y > top + .2f && Vector3.Distance(l.Item1, point) < l.Item2 * .6f)) continue;
                    positions.Add(point + new Vector3(0, 1.8f, 0));
                }
            }
            // 可踩的坡屋顶：沿路线整段铺一排柔和的泛光，整片屋面都看得出能走
            var roofCues = new List<FacadeLedgePlanner.Cone>();
            Physics.SyncTransforms();
            foreach (var w in collision.GetComponentsInChildren<TexelBlock>(true).Where(b => b.BlockShape == TexelBlock.Shape.Wedge))
            {
                var hit = w.GetComponent<Collider>();
                if (!hit) continue;
                Vector3 c = w.transform.position, s = w.Size;
                int n = Mathf.Max(1, Mathf.RoundToInt(s.x / RoofCueSpacing));
                for (int i = 0; i < n; i++)
                {
                    float x = c.x - s.x / 2 + s.x * (i + .5f) / n;
                    if (!hit.Raycast(new Ray(new Vector3(x, c.y + s.y + 5, c.z), Vector3.down), out var surface, s.y + 10)) continue;
                    roofCues.Add(new FacadeLedgePlanner.Cone
                    {
                        Position = surface.point + Vector3.up * RoofCueHeight, Height = RoofCueHeight, Brightness = RoofBrightness,
                        Angle = FacadeLedgePlanner.Cone.AngleFor(s.x / n + .5f, RoofCueHeight),
                    });
                }
            }
            if (positions.Count + sides.Count + roofCues.Count == 0) return 0;
            var group = new GameObject("PlatformCues").transform;
            group.SetParent(lighting.transform, false);
            var roofGroup = new GameObject("Roofs").transform;
            roofGroup.SetParent(group, false);
            EmitCones(roofGroup, roofCues);
            Debug.Log($"[HouseFacadeGenerator] 坡屋顶泛光 {roofCues.Count} 盏");
            EmitCones(group, positions.Select(p => new FacadeLedgePlanner.Cone { Position = p, Height = 1.8f, Angle = FacadeLedgePlanner.Cone.AngleFor(3, 1.8f) }));
            var sideGroup = new GameObject("Sides").transform;
            sideGroup.SetParent(group, false);
            EmitLights(sideGroup, sides, SideCueIntensity, SideCueRange);
            var endGroup = new GameObject("Ends").transform;
            endGroup.SetParent(group, false);
            EmitLights(endGroup, ends, EndCueIntensity, EndCueRange);
            Debug.Log($"[HouseFacadeGenerator] 平台两端的侧面光 {ends.Count} 盏；后景第一排窗前灯 {backRowWindows} 盏");
            backRowWindows = 0;
            return positions.Count + sides.Count;
        }

        // 猫进入的房屋（见 Docs/chapter1/第1章房屋与路线规划.md）：只有这两栋有室内、正面透视与洞口平台，其余猫在立面前方攀爬
        public static readonly HashSet<char> Entered = new() { 'C', 'I' };

        private static bool IsEntered(Transform house) => Entered.Contains(house.name[^1]);

        private static HouseType TypeOf(Transform house) => PassableTypes.TryGetValue(house.name[^1], out var t) ? t : HouseType.LodgingHouse;

        private static bool IsLedge(TexelBlock b) => b.transform.parent && b.transform.parent.name == LedgeGroup;

        // 要装饰的白模：材质为 M_Graybox_Platform（埋在墙里的是 M_Graybox_Wall），洞口平台另有外观
        private static bool Dressable(TexelBlock b) =>
            !IsLedge(b) && b.TryGetComponent(out Renderer r) && r.sharedMaterial && r.sharedMaterial.name == "M_Graybox_Platform";

        private static Bounds BoundsOf(TexelBlock b) => new(b.transform.position, b.Size);

        // 游戏平面折线（世界坐标，按 x 递增）：沙盒取比例猫的 _route，章节按 0.5 米间隔采样玩法路径 P1
        private static Vector3[] RouteOf(Scene scene)
        {
            var walker = Object.FindObjectsByType<HouseStreetWalker>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(w => w.gameObject.scene == scene);
            if (!walker)
            {
                var path = Object.FindObjectsByType<TeachersCat.Core.GameplayPath>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(g => g.gameObject.scene == scene && g.name == "P1");
                if (!path || !path.IsValid) return Array.Empty<Vector3>();
                var points = new List<Vector3>();
                for (float t = 0; t < path.Length; t += .5f) points.Add(path.Evaluate(t));
                points.Add(path.Evaluate(path.Length));
                return points.OrderBy(q => q.x).ToArray();
            }
            var array = new SerializedObject(walker).FindProperty("_route");
            return Enumerable.Range(0, array.arraySize).Select(i => array.GetArrayElementAtIndex(i).vector3Value).ToArray();
        }

        private static float RouteZ(Vector3[] route, float x)
        {
            if (x <= route[0].x) return route[0].z;
            for (int i = 1; i < route.Length; i++)
            {
                if (x > route[i].x) continue;
                float span = route[i].x - route[i - 1].x;
                return Mathf.Lerp(route[i - 1].z, route[i].z, span > 1e-4f ? (x - route[i - 1].x) / span : 1);
            }
            return route[^1].z;
        }

        // x0..x1 这一段上猫走的那条路（z 范围）：路径在两端与中间各折点的 z，再向两侧各放宽 Lane / 2
        private static Vector2 LaneOf(Vector3[] route, float x0, float x1)
        {
            var zs = route.Where(p => p.x > x0 && p.x < x1).Select(p => p.z).Append(RouteZ(route, x0)).Append(RouteZ(route, x1)).ToList();
            return new Vector2(zs.Min() - Lane / 2, zs.Max() + Lane / 2);
        }

        // 可见的方块碰撞（M_Graybox_Platform）只留猫走的那条路：宽、高与位置的 x、y 不变，z 收到路径两侧；
        // 只收不放（比路宽的才改），重复运行结果相同。埋在墙里的（M_Graybox_Wall）、三角形与洞口平台不动
        private static int NarrowCollision(Transform collision, Vector3[] route, float xMin, float xMax)
        {
            int count = 0;
            foreach (var b in collision.GetComponentsInChildren<TexelBlock>(true))
            {
                var p = b.transform.position;
                if (b.BlockShape != TexelBlock.Shape.Box || !Dressable(b) || p.y < -.5f || p.x < xMin || p.x > xMax) continue;
                var lane = LaneOf(route, p.x - b.Size.x / 2, p.x + b.Size.x / 2);
                if (b.Size.z <= lane.y - lane.x + .01f) continue;
                b.Size = new Vector3(b.Size.x, b.Size.y, lane.y - lane.x);
                b.transform.position = new Vector3(p.x, p.y, (lane.x + lane.y) / 2);
                b.Rebuild();
                if (b.TryGetComponent(out BoxCollider box)) { box.size = b.Size; box.center = Vector3.zero; }
                EditorUtility.SetDirty(b);
                count++;
            }
            return count;
        }

        // 猫要的头顶净空：跳高 2 米加猫的身高
        private const float Headroom = 2.5f;

        /// <summary>
        /// 屋顶下沿离室内最高可站面（不含埋在侧墙里的碰撞）不到 Headroom 的房屋整体加高，加高量取整米：屋顶上移，前后墙与通到墙顶的侧墙分段拉长；
        /// 原来通到墙顶的侧墙洞口，上沿留到"原墙顶"与"两侧 2.5 米内最高可站面 + Headroom"中较高者，上面补一段墙（离新墙顶不到 1 米就不补）。
        /// 外壳没有碰撞，玩法不变；山墙屋顶的坡面就是碰撞，不动；已够高的不动，重复运行结果相同。返回"房屋 米数"列表。
        /// </summary>
        private static List<string> RaiseHouses(List<Transform> houses, List<TexelBlock> gameplay)
        {
            var log = new List<string>();
            var tops = gameplay.Select(BoundsOf).ToList();
            foreach (var house in houses)
            {
                if (house.Find("Gable")) continue;
                var roofs = house.Cast<Transform>().Where(t => t.name.StartsWith("Roof") && t.GetComponent<TexelBlock>()).Select(t => t.GetComponent<TexelBlock>()).ToList();
                if (roofs.Count == 0) continue;
                float roofBottom = roofs.Min(r => r.transform.position.y - r.Size.y / 2);
                var walls = new[] { "SideLFront", "SideRFront" }.Select(n => house.Find(n)).Where(t => t).Select(t => BoundsOf(t.GetComponent<TexelBlock>())).ToList();
                var front = house.Find("FrontWall").GetComponent<TexelBlock>();
                float x0 = front.transform.position.x - front.Size.x / 2, x1 = front.transform.position.x + front.Size.x / 2;
                var standing = tops.Where(b => b.center.x > x0 && b.center.x < x1 && b.max.y <= roofBottom + .05f
                                               && !walls.Any(w => b.min.x >= w.min.x - .05f && b.max.x <= w.max.x + .05f)).ToList();
                if (standing.Count == 0) continue;
                float lift = Mathf.Ceil(standing.Max(b => b.max.y) + Headroom - roofBottom - .01f);
                if (lift <= 0) continue;

                // 洞口上沿先按加高前的分段算
                var caps = new List<(Transform Front, Transform Back, float Y0, float Y1)>();
                foreach (string prefix in new[] { "SideL", "SideR" })
                {
                    Transform f = house.Find(prefix + "Front"), b = house.Find(prefix + "Back");
                    if (!f || !b) continue;
                    var fb = BoundsOf(f.GetComponent<TexelBlock>());
                    float oldTop = fb.max.y;
                    float midTop = house.Cast<Transform>().Where(t => t.name.StartsWith(prefix + "Mid") && t.GetComponent<TexelBlock>())
                        .Select(t => BoundsOf(t.GetComponent<TexelBlock>()).max.y).DefaultIfEmpty(0).Max();
                    if (oldTop - midTop < .1f) continue;   // 侧墙在猫走的那段本来就通到墙顶
                    float near = tops.Where(o => o.max.x > fb.min.x - 2.5f && o.min.x < fb.max.x + 2.5f && o.max.y <= oldTop + 1.5f)
                        .Select(o => o.max.y).DefaultIfEmpty(0).Max();
                    float cap = Mathf.Ceil(Mathf.Max(oldTop, near + Headroom) * 2) / 2;
                    if (oldTop + lift - cap >= 1f) caps.Add((f, b, cap, oldTop + lift));
                }

                foreach (Transform child in house)
                {
                    if (!child.TryGetComponent(out TexelBlock block) || child.name == "Gable") continue;
                    if (child.name.StartsWith("Roof")) child.position += Vector3.up * lift;
                    else if (child.position.y + block.Size.y / 2 >= roofBottom - .05f)
                    {
                        block.Size += new Vector3(0, lift, 0);
                        child.position += Vector3.up * (lift / 2);
                    }
                    else continue;
                    block.Rebuild();
                    EditorUtility.SetDirty(block);
                }
                foreach (var (f, b, y0, y1) in caps)
                {
                    var fb = BoundsOf(f.GetComponent<TexelBlock>());
                    var bb = BoundsOf(b.GetComponent<TexelBlock>());
                    var piece = Object.Instantiate(f.gameObject, house);
                    piece.name = $"{f.name[..5]}Mid_{y0:0.#}";
                    piece.transform.position = new Vector3(fb.center.x, (y0 + y1) / 2, (fb.max.z + bb.min.z) / 2);
                    var block = piece.GetComponent<TexelBlock>();
                    block.Size = new Vector3(fb.size.x, y1 - y0, bb.min.z - fb.max.z);
                    block.Rebuild();
                    EditorUtility.SetDirty(block);
                }
                log.Add($"{house.name} {lift:0} 米");
            }
            return log;
        }

        private static List<OpeningPlanner.Piece> SidePieces(Transform house, string prefix) =>
            house.Cast<Transform>().Where(t => t.name.StartsWith(prefix) && t.GetComponent<TexelBlock>())
                .Select(t => new OpeningPlanner.Piece { Name = t.name, Center = t.position, Size = t.GetComponent<TexelBlock>().Size }).ToList();

        // I 左墙室内的两块小平台会卡住猫，不放；洞口下沿本来就能站，路线不受影响
        private static readonly HashSet<string> NoLedge = new() { "Ledge_House_08_I_L9_In", "Ledge_House_08_I_L11_In" };

        // 洞口两侧的小平台：重建 [Collision]/Ledges 下的碰撞块，返回每栋的外观部件（世界坐标）
        private static Dictionary<Transform, List<FacadePlanner.Part>> BuildLedges(List<Transform> houses, Transform collision, Vector3[] route,
            out int count, out List<string> bare, out Dictionary<Transform, List<FacadeLedgePlanner.Cone>> groundOpenings)
        {
            groundOpenings = new Dictionary<Transform, List<FacadeLedgePlanner.Cone>>();
            var old = collision.Find(LedgeGroup);
            if (old) Object.DestroyImmediate(old.gameObject);
            var group = new GameObject(LedgeGroup).transform;
            group.SetParent(collision, false);

            var solid = collision.GetComponentsInChildren<TexelBlock>(true).Where(b => b.transform.position.y > -.5f).Select(BoundsOf).ToList();
            var shells = houses.SelectMany(h => h.Cast<Transform>()).Where(t => t.name != "Gable")
                .Select(t => t.GetComponent<TexelBlock>()).Where(b => b).Select(BoundsOf).ToList();
            var material = AssetDatabase.LoadAssetAtPath<Material>(GrayboxPlatform);
            var result = new Dictionary<Transform, List<FacadePlanner.Part>>();
            count = 0;
            bare = new List<string>();
            foreach (var house in houses)
            {
                var parts = new List<FacadePlanner.Part>();
                foreach (bool right in new[] { false, true })
                {
                    var pieces = SidePieces(house, right ? "SideR" : "SideL");
                    float wallX = pieces.Count > 0 ? pieces[0].Center.x : 0;
                    var side = new OpeningPlanner.Side
                    {
                        House = house.name, Right = right, Bare = TypeOf(house) == HouseType.Warehouse,
                        Excluded = NoLedge,
                        Pieces = pieces, Lane = LaneOf(route, wallX - .5f - OpeningPlanner.Reach, wallX + .5f + OpeningPlanner.Reach),
                    };
                    var (p, ledges, openings) = OpeningPlanner.Plan(side, solid, shells);
                    parts.AddRange(p);
                    foreach (var l in ledges)
                    {
                        var go = new GameObject(l.Name, typeof(MeshFilter), typeof(MeshRenderer));
                        go.transform.SetParent(group, false);
                        go.transform.position = l.Center;
                        var block = go.AddComponent<TexelBlock>();
                        block.BlockShape = TexelBlock.Shape.Box;
                        block.Size = l.Size;
                        block.Rebuild();
                        var renderer = go.GetComponent<MeshRenderer>();
                        renderer.sharedMaterial = material;
                        renderer.shadowCastingMode = ShadowCastingMode.Off;
                        renderer.enabled = false;
                        go.AddComponent<BoxCollider>().size = l.Size;
                        var oneWay = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("TeachersCat.Gameplay.OneWayPlatform")).FirstOrDefault(t => t != null);
                        if (oneWay != null) go.AddComponent(oneWay);   // 与其他横向平台一样，从下面可以跳上来
                        solid.Add(new Bounds(l.Center, l.Size));
                        count++;
                    }
                    foreach (var (y0, y1, ledged) in openings)
                    {
                        if (y0 >= .5f && !ledged) bare.Add($"{house.name} {(right ? "右" : "左")} {y0:0.#} 米");
                        if (y0 >= .5f) continue;
                        // 落地的入口：洞口两边各一盏向下的灯，墙里墙外的地面都照到
                        float h = Mathf.Min(y1, 3.4f);
                        if (!groundOpenings.TryGetValue(house, out var cones)) groundOpenings[house] = cones = new List<FacadeLedgePlanner.Cone>();
                        foreach (float offset in new[] { 1.2f, -1f })   // 墙外一盏（立面挡不住，在街上看得到）、墙内一盏
                        cones.Add(new FacadeLedgePlanner.Cone
                        {
                            Position = new Vector3(wallX + (right ? offset : -offset), h, (side.Lane.x + side.Lane.y) / 2), Height = h, Brightness = 6f, Angle = FacadeLedgePlanner.Cone.AngleFor(3.5f, h),
                        });
                    }
                }
                result[house] = parts;
            }
            return result;
        }

        // 相邻两栋之间的空隙：外侧碰撞里的白模平台与 [Environment]/Background 的背景白模由 AlleyPlanner 装饰并关掉显示，空隙里另加院墙、杂物、晾衣绳与树
        private static int BuildAlleys(Transform env, List<Transform> houses, List<TexelBlock> outside, List<TexelBlock> gameplay, List<TexelBlock> backdrop,
            Dictionary<Transform, Vector2> bands, Vector3[] route)
        {
            var root = env.Find(AlleyName);
            if (root) Object.DestroyImmediate(root.gameObject);
            root = new GameObject(AlleyName).transform;
            root.SetParent(env, false);
            int count = 0;
            for (int i = 0; i + 1 < houses.Count; i++)
            {
                Transform a = houses[i], b = houses[i + 1];
                var right = SidePieces(a, "SideR");
                var left = SidePieces(b, "SideL");
                if (right.Count == 0 || left.Count == 0 || !bands.ContainsKey(a) || !bands.ContainsKey(b)) continue;
                float x0 = right.Max(p => p.Center.x + p.Size.x / 2), x1 = left.Min(p => p.Center.x - p.Size.x / 2);
                if (x1 - x0 < .3f) continue;

                var dressed = outside.Where(g => g.transform.position.x > x0 && g.transform.position.x < x1 && Dressable(g)).ToList();
                var near = gameplay.Where(g => g.transform.position.x + g.Size.x / 2 > x0 - .6f && g.transform.position.x - g.Size.x / 2 < x1 + .6f).ToList();
                var behind = backdrop.Where(g => g.transform.position.x > x0 && g.transform.position.x < x1).ToList();
                float bandFront = Mathf.Min(bands[a].x, bands[b].x), bandBack = Mathf.Max(bands[a].y, bands[b].y);
                foreach (var g in dressed)
                {
                    bandFront = Mathf.Min(bandFront, g.transform.position.z - g.Size.z / 2);
                    bandBack = Mathf.Max(bandBack, g.transform.position.z + g.Size.z / 2);
                }
                var walls = right.Concat(left).Select(p => new Bounds(p.Center, p.Size))
                    .Concat(new[] { a, b }.SelectMany(h => new[] { h.Find("BackWall"), h.Find("FrontWall") }).Select(t => BoundsOf(t.GetComponent<TexelBlock>())))
                    .ToList();

                string name = $"Alley_{a.name[^1]}_{b.name[^1]}";
                var parts = AlleyPlanner.Plan(new AlleyPlanner.Input
                {
                    Name = name, X0 = x0, X1 = x1, BandFront = bandFront, BandBack = bandBack,
                    BackLeft = BackOf(a), BackRight = BackOf(b), Walls = walls,
                    Blocks = near.Select(g => new InteriorPlanner.Block
                    {
                        Shape = g.BlockShape, Center = g.transform.position, Size = g.Size, Visible = dressed.Contains(g),
                    }).ToList(),
                    Backdrop = behind.Select(BoundsOf).ToList(),
                    LaneBack = x => LaneOf(route, x - .5f, x + .5f).y,
                });
                // 街灯：巷口左侧墙上一只木挂架挑出煤气灯（在猫身后），照亮街面与巷口的平台，砖路在灯下闪
                var lamps = new List<Vector3>();
                if (x1 - x0 >= 1.8f)
                {
                    float lz = bandBack + .35f, ly = 3.4f;
                    parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = new Vector3(1.34f, 1.84f, .02f), Center = new Vector3(x0 + .67f, ly + .32f, lz + .05f), Key = "SpriteBracketLamp", Euler = Vector3.zero });
                    parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = new Vector3(.03f, .25f, .03f), Center = new Vector3(x0 + 1.2f, ly + .27f, lz), Key = "Pipe", Euler = Vector3.zero });
                    parts.Add(new FacadePlanner.Part { Shape = TexelBlock.Shape.Box, Size = new Vector3(.2f, .3f, .2f), Center = new Vector3(x0 + 1.2f, ly, lz), Key = "Lamp", Euler = Vector3.zero });
                    lamps.Add(new Vector3(x0 + 1.2f, ly - .25f, lz - .3f));
                }
                var origin = new Vector3((x0 + x1) / 2, 0, 0);
                var holder = new GameObject(name).transform;
                holder.SetParent(root, false);
                var alleyBuilt = Emit(holder, GeneratedName, origin, parts.Select(p => { p.Center -= origin; return p; }).ToList(), name, true);
                EmitLights(alleyBuilt, lamps.Select(l => l - origin), StreetLampIntensity, StreetLampRange);
                // 巷口：上方一盏向下的柔光照亮地面，让人看得出这里能走进去；比平台的提示光淡
                if (x1 - x0 >= .8f)
                {
                    const float mouthHeight = 3.4f;
                    EmitCones(alleyBuilt, new[]
                    {
                        new FacadeLedgePlanner.Cone
                        {
                            Position = new Vector3((x0 + x1) / 2, mouthHeight, bandBack + .8f) - origin, Height = mouthHeight, Brightness = MouthBrightness,
                            Angle = FacadeLedgePlanner.Cone.AngleFor(x1 - x0 + 1, mouthHeight),
                        },
                    });
                    mouthCount++;
                }
                foreach (var g in dressed.Concat(behind))
                    if (g.BlockShape == TexelBlock.Shape.Box && g.TryGetComponent(out Renderer r)) r.enabled = false;
                count++;
            }
            return count;
        }

        private static float BackOf(Transform house)
        {
            var wall = house.Find("BackWall").GetComponent<TexelBlock>();
            return wall.transform.position.z + wall.Size.z / 2;
        }

        // 同材质的部件合并为一个网格；UV 保持以米为单位，第二套 UV 为"未烘焙"（不进静态阴影图集，视为受光）
        private static List<(string Key, Mesh Mesh)> Combine(List<FacadePlanner.Part> parts, string houseName)
        {
            var temp = new GameObject("TexelBlockTemp", typeof(MeshFilter), typeof(MeshRenderer));
            var block = temp.AddComponent<TexelBlock>();
            var result = new List<(string, Mesh)>();
            try
            {
                foreach (var group in parts.GroupBy(p => p.Key))
                {
                    var combine = new List<CombineInstance>();
                    string baseKey = BaseKey(group.Key);
                    Texture2D fitTexture = Fitted.ContainsKey(baseKey) ? LoadTexture(baseKey) : null;
                    foreach (var p in group)
                    {
                        block.BlockShape = p.Shape;
                        block.Size = p.Size;
                        block.SolidCorner = p.Corner;
                        block.Rebuild();
                        var part = Object.Instantiate(block.BuiltMesh);
                        if (fitTexture) FitFaces(part, p.Size, Fitted[baseKey], fitTexture);
                        if (Cutout(baseKey)) KeepFrontAndBack(part);
                        else if (baseKey == "Roof" && p.Euler.x > 0) FlipTop(part, p.Size);
                        combine.Add(new CombineInstance
                        {
                            mesh = part,
                            transform = Matrix4x4.TRS(p.Center, Quaternion.Euler(p.Euler), Vector3.one),
                        });
                    }
                    var mesh = new Mesh
                    {
                        name = $"{houseName}_{group.Key}",
                        indexFormat = combine.Sum(c => c.mesh.vertexCount) > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                    };
                    mesh.CombineMeshes(combine.ToArray(), true, true);
                    mesh.RecalculateBounds();
                    foreach (var c in combine) Object.DestroyImmediate(c.mesh);
                    result.Add((group.Key, mesh));
                }
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }
            return result;
        }

        private static Texture2D LoadTexture(string key) => AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath(Surfaces[key].Texture));

        // 整件贴图：每个竖直面（朝 ±z 的面宽为 size.x，朝 ±x 的为 size.z）的 UV 拉满所选区域，顶面与底面取该区域中心；
        // 区域宽为负时从 x 向左取，即左右镜像
        private static void FitFaces(Mesh mesh, Vector3 size, RectInt pixels, Texture2D texture)
        {
            if (pixels.width == 0) pixels = new RectInt(0, 0, texture.width, texture.height);
            var scale = new Vector2(1f / texture.width, 1f / texture.height);
            Vector2 min = Vector2.Scale(new Vector2(pixels.x, pixels.y), scale), extent = Vector2.Scale(new Vector2(pixels.width, pixels.height), scale);
            var normals = mesh.normals;
            var uvs = mesh.uv;
            for (int i = 0; i < uvs.Length; i++)
            {
                if (Mathf.Abs(normals[i].y) > .5f) { uvs[i] = min + extent / 2; continue; }
                float width = Mathf.Abs(normals[i].x) > .5f ? size.z : size.x;
                uvs[i] = min + Vector2.Scale(new Vector2(uvs[i].x / width, uvs[i].y / size.y), extent);
            }
            mesh.uv = uvs;
        }

        // 裁切的薄片（衣物、叶团、树）只留朝 ±z 的两面：顶、底与侧面会取到贴图中心的不透明色，在薄片四周描出一圈细框
        private static void KeepFrontAndBack(Mesh mesh)
        {
            var normals = mesh.normals;
            var kept = new List<int>();
            var triangles = mesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
                if (Mathf.Abs(normals[triangles[i]].z) > .5f) kept.AddRange(new[] { triangles[i], triangles[i + 1], triangles[i + 2] });
            mesh.triangles = kept.ToArray();
        }

        // 坡屋面：TexelBlock 顶面的 v 沿本地 +z，后倾的那片（绕 x 正转）+z 朝下坡，翻过来让两片的瓦都朝屋脊叠
        private static void FlipTop(Mesh mesh, Vector3 size)
        {
            var normals = mesh.normals;
            var uvs = mesh.uv;
            for (int i = 0; i < uvs.Length; i++)
                if (normals[i].y > .5f) uvs[i].y = size.z - uvs[i].y;
            mesh.uv = uvs;
        }

        // 材质：前后景都用 EnvLit（裁切薄片勾选 Alpha Clip）（写深度，Scene 视图里网格与 Gizmo 不会画到房子上；遮挡物图层的透视在沙盒中不用），后景整体压暗一档；
        // 平铺按贴图的米数（像素 / 32）设置，每次生成时按表刷新贴图与颜色
        private static string BaseKey(string key) => key.EndsWith(SeeThroughSuffix) ? key[..^SeeThroughSuffix.Length] : key;

        // occluder：章节里游戏平面前方的房子，用 HD2D/GrayboxOccluder（画进遮挡物图层，挡住猫时半透明、镜头进入时消失）；
        // 键带 ~ST 的为可穿过房屋立面正面，EnvLit 勾选 See Through
        private static Material MaterialFor(string key, bool front, bool occluder = false)
        {
            bool seeThrough = key.EndsWith(SeeThroughSuffix);
            key = BaseKey(key);
            bool cutout = Cutout(key);
            string variant = occluder ? "_Occluder" : seeThrough ? "_SeeThrough" : "";
            string path = $"{MaterialDir}M_House_{key}{(front ? "_Front" : "")}{variant}.mat";
            var (textureName, tint) = Surfaces[key];
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = !material;
            bool glow = key.EndsWith("Glow");
            var shader = Shader.Find(glow ? "Universal Render Pipeline/Unlit" : occluder ? "HD2D/GrayboxOccluder" : "HD2D/EnvLit");
            if (created) material = new Material(shader);
            else if (material.shader != shader) material.shader = shader;
            // 裁切薄片：同一着色器勾选 Alpha Clip，受光、透视、遮挡物淡出与墙面一致，放进 AlphaTest 队列
            material.SetFloat("_AlphaClip", cutout ? 1 : 0);
            material.SetFloat("_Cutoff", .5f);
            if (cutout) material.EnableKeyword("_ALPHATEST_ON");
            else material.DisableKeyword("_ALPHATEST_ON");
            material.renderQueue = cutout ? (int)RenderQueue.AlphaTest : -1;
            if (shader.name == "HD2D/EnvLit")
            {
                material.SetFloat("_SeeThrough", seeThrough ? 1 : 0);
                material.SetFloat("_NoLocalLight", key == "SpriteBracketLamp" ? 1 : 0);
            }

            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath(textureName));
            material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", Fitted.ContainsKey(key)
                ? Vector2.one
                : new Vector2(TexelBlock.TexelsPerMeter / (float)texture.width, TexelBlock.TexelsPerMeter / (float)texture.height));
            material.SetColor("_BaseColor", front ? tint : tint * BackShade);
            if (created) AssetDatabase.CreateAsset(material, path);
            else EditorUtility.SetDirty(material);
            return material;
        }

        private static void BakeStaticShadows(Scene scene)
        {
            var bake = Object.FindObjectsByType<StaticShadowBake>(FindObjectsSortMode.None).FirstOrDefault(b => b.gameObject.scene == scene);
            var baker = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("TeachersCat.Editor.StaticShadowBaker")).FirstOrDefault(t => t != null);
            if (!bake || baker == null) return;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var blocks = baker.GetMethod("CollectBlocks", flags).Invoke(null, new object[] { scene });
            var hash = baker.GetMethod("ComputeHash", flags).Invoke(null, new[] { bake, blocks });
            baker.GetMethod("Bake", flags).Invoke(null, new[] { bake, blocks, hash });
        }
    }
}
