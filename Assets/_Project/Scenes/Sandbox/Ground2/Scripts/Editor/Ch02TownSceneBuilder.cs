using System;
using System.Collections.Generic;
using System.IO;
using TeachersCat.Core;
using TeachersCat.Editor;
using TeachersCat.Gameplay;
using TeachersCat.Rendering;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using Object = UnityEngine.Object;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 把 Ground2 沙盒的小镇生成进 Ch02_Rain：烘焙地面贴图，房屋全部为白模（TexelBlock），不写入任何沙盒组件和沙盒资源的引用。
    /// 猫走在街上贴着沿街房屋的外立面，只有教堂是可进入的外壳；关卡白模沿路线前后移动（路线在各建筑处 ±2 米，P1 改为折线），平台贴在立面上；猫的表现、镜头参数向第 1 章看齐；天气只有压暗的光照，不含下雨特效。
    /// 生成后接着调用 Ch02FlowBuilder 搭建流程。可重复运行：先删除上次生成的物体再重建。
    /// </summary>
    public static class Ch02TownSceneBuilder
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";
        private const string Ch01ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string ArtDir = "Assets/_Project/Art/Environment/Ch02_Rain";
        private const string GroundDir = ArtDir + "/Ground";
        private const string TownDir = ArtDir + "/Town";
        private const string BakePath = GroundDir + "/T_Ch02_GroundBake.png";
        private const int Width = 320, Depth = 168, Seed = 3, Offset = 40, PlaneZ = 56;

        // Ground 沙盒使用的第 1 章地砖；第 2 章贴图交付后替换
        private const string Tile03Guid = "b0d46dd7b905ab64d9414886e51ec4b5", Tile04Guid = "029c3ddce1ea1d64b90ce41544a8d1bd", FloorGuid = "81f9666eeaecebb479605259543e9b60";
        private const string GroundMaterialTemplate = "Assets/_Project/Art/Environment/Ch01_Funeral/Ground/M_Ch01_Ground.mat";
        private const string HouseTemplate = "Assets/_Project/Rendering/Materials/M_Graybox_HouseBack.mat";
        private const string ShellPath = "Assets/_Project/Rendering/Materials/M_Graybox_Shell.mat";
        private const string ShellSolidPath = "Assets/_Project/Rendering/Materials/M_Graybox_ShellSolid.mat";

        private static readonly Vector2 StoneHeight = new(6f, 13f), VictorianHeight = new(9f, 18f);
        private static readonly Color StoneColor = new(.66f, .67f, .7f), VictorianColor = new(.9f, .88f, .84f), RoofColor = new(.48f, .5f, .54f), TrimColor = new(.97f, .96f, .92f);

        [MenuItem("Tools/TeachersCat/Build Ch02 Scene (Town + Flow)")]
        public static void BuildFromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("[Ch02TownSceneBuilder] 请退出运行模式后再生成。");
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            Ch02FlowBuilder.Build();
        }

        /// <summary>批处理入口：-executeMethod TeachersCat.Sandbox.Ch02TownSceneBuilder.BuildBatch</summary>
        public static void BuildBatch()
        {
            try
            {
                Build();
                Ch02FlowBuilder.Build();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void Build()
        {
            Directory.CreateDirectory(GroundDir);
            Directory.CreateDirectory(TownDir);
            var town = Ch02TownLayout.Generate(Width, Depth, Seed, Offset, PlaneZ);
            var heights = Heights(town);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var ctx = new Context(scene, town, heights);
            ctx.Clean();
            ctx.BuildPath();
            ctx.MoveLevelToRoute();
            ctx.BuildGround();
            ctx.BuildTown();
            ctx.BuildWeather();
            ctx.MatchChapter1Player();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("[Ch02TownSceneBuilder] 场景保存失败。");
            AssetDatabase.SaveAssets();
            int front = 0, back = 0;
            foreach (var house in town.Houses)
                if (house.Height <= 0)
                {
                    if (house.BackRow > 0) back++;
                    else front++;
                }
            Debug.Log($"[Ch02TownSceneBuilder] 小镇已生成：后景 {town.BackRows} 排 {back} 栋，前景 {front} 栋，关卡建筑 {town.Houses.Count - back - front} 栋。");
        }

        private static float[] Heights(Ch02TownLayout town)
        {
            var random = new System.Random(Seed);
            var heights = new float[town.Houses.Count];
            for (int k = 0; k < heights.Length; k++)
            {
                var house = town.Houses[k];
                var range = house.Style == Ch02Style.Victorian ? VictorianHeight : StoneHeight;
                float height = Mathf.Lerp(range.x, range.y, (float)random.NextDouble());
                heights[k] = house.Height > 0 ? house.Height : height;
            }
            return heights;
        }

        private sealed class Context
        {
            private readonly Scene _scene;
            private readonly Ch02TownLayout _town;
            private readonly float[] _heights;
            private readonly Transform _system, _paths, _collision, _gameplay, _environment;
            private readonly Transform _player, _spawn, _cameraTransform;
            private readonly float _baseZ;
            private readonly System.Random _random = new(Seed + 1);
            private Material _stone, _victorian, _roof, _trim, _stoneFront, _victorianFront, _roofFront, _shell, _shellSolid;

            public Context(Scene scene, Ch02TownLayout town, float[] heights)
            {
                _scene = scene;
                _town = town;
                _heights = heights;
                _baseZ = town.BaseZ;
                _system = Root("[System]");
                _paths = Root("[Paths]");
                _collision = Root("[Collision]");
                _gameplay = Root("[Gameplay]");
                _environment = Root("[Environment]");
                _player = Child(_system, "Player");
                _spawn = Child(_system, "PlayerSpawn");
                _cameraTransform = Child(_system, "Main Camera");
            }

            private Transform Root(string name)
            {
                foreach (var go in _scene.GetRootGameObjects())
                    if (go.name == name) return go.transform;
                throw new InvalidOperationException($"[Ch02TownSceneBuilder] 场景缺少根物体 {name}。");
            }

            private static Transform Child(Transform parent, string path) =>
                parent.Find(path) ?? throw new InvalidOperationException($"[Ch02TownSceneBuilder] 缺少 {parent.name}/{path}。");

            public void Clean()
            {
                foreach (string name in new[] { "Ground_Ch02", "Horizon", "Mound", "Town" })
                {
                    var old = _environment.Find(name);
                    if (old) Object.DestroyImmediate(old.gameObject);
                }
                foreach (string name in new[] { "Rain (placeholder)", "Rain_Heavy (placeholder)" })
                {
                    var rain = _cameraTransform.Find(name);
                    if (rain) Object.DestroyImmediate(rain.gameObject);
                }
            }

            // 路线上第 column 列的 z（场景坐标）；路线起点以西沿用起点
            private float RouteZ(float x)
            {
                int first = Ch02Plane.Buildings[0].X1 + 1, last = Ch02Plane.RouteEnd;
                float column = Mathf.Clamp(x - .5f, first, last);
                int c = Mathf.FloorToInt(column);
                float a = _town.RouteZ(c), b = _town.RouteZ(Mathf.Min(c + 1, last));
                return Mathf.Lerp(a, b, column - c) - _baseZ;
            }

            // ---------- 路径：直线改折线，只在 z 变化处放节点 ----------
            public void BuildPath()
            {
                var path = Child(_paths, "P1");
                var container = path.GetComponent<SplineContainer>();
                var spline = container.Splines[0];
                float start = spline[0].Position.x, end = spline[spline.Count - 1].Position.x;
                spline.Clear();
                var points = new List<Vector3> { new(start, 0, RouteZ(start)) };
                float previous = RouteZ(start);
                for (float x = Mathf.Ceil(start) + .5f; x < end; x += 1)
                {
                    float z = RouteZ(x);
                    float slope = z - previous;
                    float next = RouteZ(x + 1) - z;
                    if (Mathf.Abs(slope - next) > .001f) points.Add(new Vector3(x, 0, z));
                    previous = z;
                }
                points.Add(new Vector3(end, 0, RouteZ(end)));
                foreach (var p in points) spline.Add(new BezierKnot(new float3(p.x, p.y, p.z)), TangentMode.Linear);
                EditorUtility.SetDirty(container);
                path.GetComponent<GameplayPath>().Rebuild();
                _spawn.position = new Vector3(_spawn.position.x, _spawn.position.y, RouteZ(_spawn.position.x));
                _player.position = _spawn.position;
                EditorUtility.SetDirty(_spawn);
                EditorUtility.SetDirty(_player);
                Debug.Log($"[Ch02TownSceneBuilder] P1 共 {points.Count} 个节点。");
            }

            // ---------- 关卡白模跟随路线 ----------
            public void MoveLevelToRoute()
            {
                foreach (string group in new[] { "Terrain", "Platforms", "VerticalPlatforms", "Triangles" })
                {
                    var parent = _collision.Find(group);
                    if (!parent) continue;
                    foreach (Transform t in parent) Fit(t);
                }
                var background = _environment.Find("Background");
                if (background)
                    foreach (Transform t in background)
                    {
                        t.position = new Vector3(t.position.x, t.position.y, RouteZ(t.position.x) + 2.25f);
                        // 沿街的背景块就是立面本身，已由房屋体量代替；教堂里的保留
                        if (t.TryGetComponent(out MeshRenderer renderer)) renderer.enabled = !FacadeCovers(t.position.x);
                    }
                var fragments = _gameplay.Find("Fragments");
                if (fragments)
                    foreach (Transform t in fragments) t.position = new Vector3(t.position.x, t.position.y, RouteZ(t.position.x));
                foreach (Transform t in _gameplay)
                    if (t.name.StartsWith("Goal_", StringComparison.Ordinal)) t.position = new Vector3(t.position.x, t.position.y, RouteZ(t.position.x));
                foreach (Transform t in Child(_gameplay, "Triggers"))
                    t.position = new Vector3(t.position.x, t.position.y, RouteZ(t.position.x));
            }

            private static bool InChurchGrounds(float x) => x >= Ch02Plane.MoundX0 && x <= Ch02Plane.MoundX1 + 1;

            private static bool FacadeCovers(float x)
            {
                foreach (var b in Ch02Plane.Buildings)
                    if (b.Style != Ch02Style.Church && !b.Porch && x >= b.X0 && x <= b.X1 + 1) return true;
                return false;
            }

            // 平台和壁柱贴在立面上：从路线前 0.8 米伸到立面里。地面层和教堂一带仍以路线为中心；地面层不显示，露出烘焙的地面
            private void Fit(Transform t)
            {
                var block = t.GetComponent<TexelBlock>();
                if (!block) return;
                float half = block.Size.x / 2, lo = float.MaxValue, hi = float.MinValue;
                for (float x = t.position.x - half; x <= t.position.x + half + .001f; x += .5f)
                {
                    float z = RouteZ(x);
                    lo = Mathf.Min(lo, z);
                    hi = Mathf.Max(hi, z);
                }
                bool ground = t.position.y + block.Size.y / 2 <= .01f;
                bool box = t.TryGetComponent(out BoxCollider collider);
                bool onFacade = box && !ground && !InChurchGrounds(t.position.x);
                float front = onFacade ? lo - .8f : lo - 1.25f, back = onFacade ? hi + 1.7f : hi + 1.25f;
                t.position = new Vector3(t.position.x, t.position.y, box ? (front + back) / 2 : (lo + hi) / 2);
                if (box)
                {
                    float depth = onFacade ? back - front : Mathf.Max(4, back - front);
                    block.Size = new Vector3(block.Size.x, block.Size.y, depth);
                    block.Rebuild();
                    collider.size = block.Size;
                    collider.center = Vector3.zero;
                    EditorUtility.SetDirty(collider);
                }
                if (ground && t.TryGetComponent(out MeshRenderer renderer)) renderer.enabled = false;
                EditorUtility.SetDirty(block);
                EditorUtility.SetDirty(t);
            }

            // ---------- 地面：逐像素烘焙（含房影与积水）成一张贴图，铺在一块面片上 ----------
            public void BuildGround()
            {
                var sun = RenderSettings.sun;
                if (!sun)
                {
                    var lighting = Root("[Lighting]").Find("Sun");
                    if (lighting) sun = lighting.GetComponent<Light>();
                }
                Vector3 toSun = -(sun ? sun.transform.forward : Quaternion.Euler(50, -35, 0) * Vector3.forward);
                Texture2D Load(string guid) => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid)) ??
                    throw new InvalidOperationException($"[Ch02TownSceneBuilder] 缺少地砖贴图 {guid}。");
                var floorTexture = Load(FloorGuid);
                var image = Ch02GroundPainter.Paint(_town, ReadTile(Load(Tile03Guid), 5), ReadTile(Load(Tile04Guid), 5), Seed, GroundStyle.Default, _heights, toSun,
                    ReadTile(floorTexture, 1), floorTexture.width);
                var albedo = image.Albedo;
                Color32 tint = new Color(.52f, .56f, .7f);
                for (int i = 0; i < albedo.Length; i++)
                    if (image.Shadow[i] == 0)
                        albedo[i] = new Color32((byte)(albedo[i].r * tint.r / 255), (byte)(albedo[i].g * tint.g / 255), (byte)(albedo[i].b * tint.b / 255), 255);
                var texture = new Texture2D(image.Width, image.Height, TextureFormat.RGB24, false);
                texture.SetPixels32(albedo);
                File.WriteAllBytes(BakePath, texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(BakePath, ImportAssetOptions.ForceUpdate);
                var importer = (TextureImporter)AssetImporter.GetAtPath(BakePath);
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.maxTextureSize = 16384;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();

                string materialPath = GroundDir + "/M_Ch02_Ground.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (!material)
                {
                    var template = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialTemplate) ?? throw new InvalidOperationException("[Ch02TownSceneBuilder] 缺少地面材质模板。");
                    material = new Material(template);
                    AssetDatabase.CreateAsset(material, materialPath);
                }
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(BakePath));
                material.SetTextureScale("_BaseMap", new Vector2(1f / _town.Width, 1f / _town.Depth));
                EditorUtility.SetDirty(material);

                string meshPath = GroundDir + "/SM_Ch02_Ground.asset";
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if (!mesh)
                {
                    mesh = new Mesh { name = "SM_Ch02_Ground" };
                    AssetDatabase.CreateAsset(mesh, meshPath);
                }
                float w = _town.Width, d = _town.Depth;
                mesh.Clear();
                mesh.vertices = new[] { new Vector3(0, 0, 0), new Vector3(0, 0, d), new Vector3(w, 0, d), new Vector3(w, 0, 0) };
                mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, d), new Vector2(w, d), new Vector2(w, 0) };
                mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                mesh.tangents = new[] { new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1) };
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);

                var ground = new GameObject("Ground_Ch02");
                ground.transform.SetParent(_environment, false);
                ground.transform.position = new Vector3(-_town.Offset, -.005f, -_baseZ);
                ground.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = ground.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;

                // 地面以外：一大块深色地坪，避免露出天空
                var horizon = new GameObject("Horizon").transform;
                horizon.SetParent(_environment, false);
                Block(horizon, "Ground", new Vector3(_town.Width / 2f - _town.Offset, -.55f, 0), new Vector3(1600, 1, 1200), MakeMaterial("M_Ch02_Horizon", new Color(.27f, .31f, .29f)));
            }

            private static Color32[] ReadTile(Texture2D source, int upscale)
            {
                var rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(source, rt);
                var previous = RenderTexture.active;
                RenderTexture.active = rt;
                var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                copy.Apply();
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                var all = copy.GetPixels32();
                Object.DestroyImmediate(copy);
                int w = source.width / upscale, h = source.height / upscale, offset = upscale / 2;
                var result = new Color32[w * h];
                for (int v = 0; v < h; v++)
                for (int u = 0; u < w; u++)
                    result[v * w + u] = all[(v * upscale + offset) * source.width + u * upscale + offset];
                return result;
            }

            // ---------- 白模材质 ----------
            private static Material MakeMaterial(string name, Color color, bool occluder = false)
            {
                string path = $"{TownDir}/{name}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material)
                {
                    var template = AssetDatabase.LoadAssetAtPath<Material>(HouseTemplate) ?? throw new InvalidOperationException("[Ch02TownSceneBuilder] 缺少白模材质模板。");
                    material = new Material(template);
                    if (occluder) material.shader = Shader.Find("HD2D/GrayboxOccluder") ?? throw new InvalidOperationException("[Ch02TownSceneBuilder] 缺少 HD2D/GrayboxOccluder。");
                    AssetDatabase.CreateAsset(material, path);
                }
                material.SetColor("_BaseColor", color);
                EditorUtility.SetDirty(material);
                return material;
            }

            private void LoadMaterials()
            {
                _stone = MakeMaterial("M_Ch02_White_Stone", StoneColor);
                _victorian = MakeMaterial("M_Ch02_White_Victorian", VictorianColor);
                _roof = MakeMaterial("M_Ch02_White_Roof", RoofColor);
                _trim = MakeMaterial("M_Ch02_White_Trim", TrimColor);
                _stoneFront = MakeMaterial("M_Ch02_White_Stone_Occluder", StoneColor, true);
                _victorianFront = MakeMaterial("M_Ch02_White_Victorian_Occluder", VictorianColor, true);
                _roofFront = MakeMaterial("M_Ch02_White_Roof_Occluder", RoofColor, true);
                _shell = AssetDatabase.LoadAssetAtPath<Material>(ShellPath) ?? throw new InvalidOperationException("[Ch02TownSceneBuilder] 缺少 M_Graybox_Shell。");
                _shellSolid = AssetDatabase.LoadAssetAtPath<Material>(ShellSolidPath) ?? throw new InvalidOperationException("[Ch02TownSceneBuilder] 缺少 M_Graybox_ShellSolid。");
            }

            private static GameObject Block(Transform parent, string name, Vector3 center, Vector3 size, Material material, TexelBlock.Shape shape = TexelBlock.Shape.Box, float yaw = 0)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.position = center;
                go.transform.rotation = Quaternion.Euler(0, yaw, 0);
                go.AddComponent<MeshFilter>();
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                var block = go.AddComponent<TexelBlock>();
                block.BlockShape = shape;
                block.Size = size;
                block.Rebuild();
                return go;
            }

            // 世界坐标：小镇格 (x, z) → 场景
            private float WX(float x) => x - _town.Offset;
            private float WZ(float z) => z - _baseZ;

            // ---------- 房屋白模 ----------
            public void BuildTown()
            {
                LoadMaterials();
                var townRoot = new GameObject("Town").transform;
                townRoot.SetParent(_environment, false);
                var back = new GameObject("Back").transform;
                back.SetParent(townRoot, false);
                var front = new GameObject("Front").transform;
                front.SetParent(townRoot, false);
                var street = new GameObject("Street").transform;
                street.SetParent(townRoot, false);

                var volumes = new List<(Bounds interior, Vector2[] roof)>();
                var occluders = new List<Transform>();
                for (int k = 0; k < _town.Houses.Count; k++)
                {
                    var house = _town.Houses[k];
                    if (house.Style == Ch02Style.Church)
                    {
                        volumes.Add(BuildChurch(street, house));
                        continue;
                    }
                    if (house.Height > 0)
                    {
                        // 沿街房屋：实心体量，猫走在它的外立面前
                        BuildPlainHouse(street, house, house.Height, k, false, true);
                        continue;
                    }
                    // 主街以南的是前景：挡在镜头和猫之间，走遮挡物图层
                    bool isFront = house.BackRow <= 0 && house.Rect.yMax <= _town.BaseZ;
                    var root = BuildPlainHouse(isFront ? front : back, house, _heights[k], k, isFront, false);
                    if (isFront) occluders.Add(root);
                }
                BuildMound();

                var focus = _player.GetComponent<SeeThroughFocus>();
                if (!focus) focus = _player.gameObject.AddComponent<SeeThroughFocus>();
                var so = new SerializedObject(focus);
                so.FindProperty("_camera").objectReferenceValue = _cameraTransform.GetComponent<Camera>();
                var houses = so.FindProperty("_houses");
                houses.arraySize = volumes.Count;
                for (int i = 0; i < volumes.Count; i++)
                {
                    var element = houses.GetArrayElementAtIndex(i);
                    element.FindPropertyRelative("Interior").boundsValue = volumes[i].interior;
                    var roof = element.FindPropertyRelative("WalkableRoof");
                    roof.arraySize = volumes[i].roof.Length;
                    for (int r = 0; r < volumes[i].roof.Length; r++) roof.GetArrayElementAtIndex(r).vector2Value = volumes[i].roof[r];
                }
                var list = so.FindProperty("_occluders");
                list.arraySize = occluders.Count;
                for (int i = 0; i < occluders.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = occluders[i];
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // 教堂：全章唯一进入室内的地方。空心外壳，正面与屋顶随猫进屋半透明；侧墙在路线两侧留出通道，碰撞仍由地图白模负责
            private (Bounds, Vector2[]) BuildChurch(Transform parent, Ch02House house)
            {
                var root = new GameObject($"Street_{house.Name}_{house.Style}").transform;
                root.SetParent(parent, false);
                var r = house.Rect;
                float x0 = WX(r.xMin), x1 = WX(r.xMax), z0 = WZ(r.yMin), z1 = WZ(r.yMax), h = house.Height;
                float cx = (x0 + x1) / 2, cz = (z0 + z1) / 2, w = x1 - x0, d = z1 - z0;
                const float t = .3f;
                float route = RouteZ(cx);
                Block(root, "Front", new Vector3(cx, h / 2, z0 + t / 2), new Vector3(w, h, t), _shell);
                Block(root, "Back", new Vector3(cx, h / 2, z1 - t / 2), new Vector3(w, h, t), _shellSolid);
                float gapLo = route - 2.5f, gapHi = route + 2.5f;
                foreach (float x in new[] { x0 + t / 2, x1 - t / 2 })
                {
                    if (gapLo > z0 + t) Block(root, "Side_Front", new Vector3(x, h / 2, (z0 + gapLo) / 2), new Vector3(t, h, gapLo - z0), _shellSolid);
                    if (gapHi < z1 - t) Block(root, "Side_Back", new Vector3(x, h / 2, (gapHi + z1) / 2), new Vector3(t, h, z1 - gapHi), _shellSolid);
                }
                // 屋脊南北向，山墙朝镜头，与地图的尖顶一致
                float pitch = house.Ridge - h;
                Block(root, "Roof", new Vector3(cx, h + pitch / 2, cz), new Vector3(d, pitch, w), _shell, TexelBlock.Shape.Prism, 90);
                return (new Bounds(new Vector3(cx, h / 2, cz), new Vector3(w, h, d)), Array.Empty<Vector2>());
            }

            private Transform BuildPlainHouse(Transform parent, Ch02House house, float height, int index, bool isFront, bool streetFacade)
            {
                var root = new GameObject($"{(streetFacade ? (house.Name + "_") : "House_")}{index:000}_{house.Style}").transform;
                root.SetParent(parent, false);
                var r = house.Rect;
                float x0 = WX(r.xMin), x1 = WX(r.xMax), z0 = WZ(r.yMin), z1 = WZ(r.yMax);
                float cx = (x0 + x1) / 2, cz = (z0 + z1) / 2, w = x1 - x0, d = z1 - z0;
                bool victorian = house.Style == Ch02Style.Victorian;
                var wall = victorian ? (isFront ? _victorianFront : _victorian) : (isFront ? _stoneFront : _stone);
                var roof = isFront ? _roofFront : _roof;
                Block(root, "Body", new Vector3(cx, height / 2, cz), new Vector3(w, height, d), wall);
                bool alongX = w >= d;
                float pitch = victorian ? Mathf.Lerp(3f, 5f, (float)_random.NextDouble()) : Mathf.Lerp(1.2f, 2.2f, (float)_random.NextDouble());
                Block(root, "Roof", new Vector3(cx, height + pitch / 2, cz), alongX ? new Vector3(w + .4f, pitch, d + .4f) : new Vector3(d + .4f, pitch, w + .4f), roof, TexelBlock.Shape.Prism, alongX ? 0 : 90);
                if (streetFacade)
                    Block(root, "Cornice", new Vector3(cx, height - .15f, z0 - .08f), new Vector3(w + .1f, .3f, .2f), _trim);
                if (!victorian) return root;

                // 维多利亚的体量特征：烟囱；临路时加门廊和凸窗；较大的房子四成有角楼
                float chx = Mathf.Lerp(x0 + 1.5f, x1 - 1.5f, (float)_random.NextDouble()), chz = Mathf.Lerp(z0 + 1.5f, z1 - 1.5f, (float)_random.NextDouble());
                Block(root, "Chimney", new Vector3(chx, height + (pitch + 1) / 2, chz), new Vector3(.8f, pitch + 1, .8f), wall);
                // 沿街立面前就是猫的路线，不放门廊、凸窗和角楼，以免挡住平台
                if (streetFacade) return root;
                var door = house.Door;
                bool onRoad = door.x >= 0 && door.y >= 0 && door.x < _town.Width && door.y < _town.Depth && _town[door.x, door.y] == TownCell.Road;
                if (onRoad)
                {
                    Vector3 outward = house.Facing switch { Facing.South => Vector3.back, Facing.North => Vector3.forward, Facing.West => Vector3.left, _ => Vector3.right };
                    Vector3 along = new(outward.z, 0, -outward.x);
                    Vector3 face = house.Facing switch
                    {
                        Facing.South => new Vector3(WX(door.x + .5f), 0, z0), Facing.North => new Vector3(WX(door.x + .5f), 0, z1),
                        Facing.West => new Vector3(x0, 0, WZ(door.y + .5f)), _ => new Vector3(x1, 0, WZ(door.y + .5f)),
                    };
                    Vector3 Across(float a, float o) => new(Mathf.Abs(along.x) * a + Mathf.Abs(outward.x) * o, 0, Mathf.Abs(along.z) * a + Mathf.Abs(outward.z) * o);
                    var porch = Across(3, 1.2f);
                    Block(root, "Porch", face + outward * .6f + Vector3.up * 1.5f, new Vector3(porch.x, 3, porch.z), isFront ? wall : _trim);
                    int length = house.Facing is Facing.South or Facing.North ? r.width : r.height;
                    if (length >= 9)
                    {
                        var bay = Across(2, .9f);
                        Block(root, "Bay", face + along * 3.5f + outward * .45f + Vector3.up * (height * .35f), new Vector3(bay.x, height * .7f, bay.z), wall);
                    }
                }
                if (Mathf.Min(r.width, r.height) >= 9 && _random.NextDouble() < .4)
                {
                    float tx = house.Facing == Facing.West ? x0 + 1.5f : x1 - 1.5f, tz = house.Facing == Facing.South ? z0 + 1.5f : z1 - 1.5f;
                    Block(root, "Turret", new Vector3(tx, (height + 1) / 2, tz), new Vector3(3, height + 1, 3), wall);
                    Block(root, "Turret_Roof", new Vector3(tx, height + 1 + 1.75f, tz), new Vector3(3.3f, 3.5f, 3.3f), roof, TexelBlock.Shape.Prism);
                }
                return root;
            }

            // 教堂土丘：三层台地，与地图的台阶对齐；无碰撞，碰撞仍是地图的 Terrain
            private void BuildMound()
            {
                var mound = new GameObject("Mound").transform;
                mound.SetParent(_environment, false);
                var material = MakeMaterial("M_Ch02_White_Mound", new Color(.5f, .56f, .46f));
                float z = RouteZ(210.5f);
                // 南边都切在教堂前，留出主街；往北一层比一层窄
                float south = z - 8;
                foreach (var (x0, x1, y, north) in new[] { (192, 229, 1, 11f), (195, 226, 2, 9.5f), (198, 223, 3, 8f) })
                    Block(mound, $"Terrace_{y}", new Vector3((x0 + x1) / 2f, y - .5f - .001f * y, (south + z + north) / 2), new Vector3(x1 - x0, 1, z + north - south), material);
            }

            // ---------- 天气：压暗的中午 ----------
            public void BuildWeather()
            {
                var sunTransform = Root("[Lighting]").Find("Sun");
                if (sunTransform && sunTransform.TryGetComponent(out Light sun))
                {
                    sun.color = new Color(.72f, .78f, .88f);
                    sun.intensity = .6f;
                    EditorUtility.SetDirty(sun);
                }
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.42f, .46f, .52f);

                var camera = _cameraTransform.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.33f, .4f, .45f);
                EditorUtility.SetDirty(camera);
            }

            // ---------- 猫的表现（逐帧动画）与镜头向第 1 章看齐 ----------
            public void MatchChapter1Player()
            {
                var ch01 = EditorSceneManager.OpenScene(Ch01ScenePath, OpenSceneMode.Additive);
                try
                {
                    GameObject source = null;
                    foreach (var go in ch01.GetRootGameObjects())
                        if (go.name == "[System]") source = go.transform.Find("Player/Visual")?.gameObject;
                    if (!source) throw new InvalidOperationException("[Ch02TownSceneBuilder] 第 1 章缺少 Player/Visual。");
                    var oldVisual = Child(_player, "Visual").gameObject;
                    var clone = Object.Instantiate(source, _player);
                    clone.name = "Visual";
                    clone.transform.localPosition = source.transform.localPosition;
                    clone.transform.localRotation = source.transform.localRotation;
                    Remap(oldVisual, clone);
                    Object.DestroyImmediate(oldVisual);
                }
                finally
                {
                    EditorSceneManager.CloseScene(ch01, true);
                }

                var so = new SerializedObject(_cameraTransform.GetComponent<PathOrbitCamera>());
                so.FindProperty("_magnification").floatValue = 1.4f;
                so.FindProperty("_pitch").floatValue = 10;
                so.FindProperty("_yaw").floatValue = 5;
                so.FindProperty("_lockAngle").boolValue = true;
                so.FindProperty("_zoomRange").vector2Value = new Vector2(1.4f, 4f);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // 把 Player 上指向旧 Visual 的引用换成新的
            private void Remap(GameObject oldVisual, GameObject clone)
            {
                foreach (var component in _player.GetComponents<MonoBehaviour>())
                {
                    if (!component) continue;
                    var so = new SerializedObject(component);
                    var it = so.GetIterator();
                    bool changed = false;
                    while (it.NextVisible(true))
                    {
                        if (it.propertyType != SerializedPropertyType.ObjectReference || !it.objectReferenceValue) continue;
                        Object value = it.objectReferenceValue;
                        Object replacement = null;
                        if (value == oldVisual) replacement = clone;
                        else if (value is Component c && c.gameObject.transform.IsChildOf(oldVisual.transform))
                        {
                            string path = c.transform == oldVisual.transform ? "" : RelativePath(oldVisual.transform, c.transform);
                            var target = path.Length == 0 ? clone.transform : clone.transform.Find(path);
                            replacement = target ? target.GetComponent(c.GetType()) : null;
                        }
                        if (!replacement) continue;
                        it.objectReferenceValue = replacement;
                        changed = true;
                    }
                    if (changed) so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            private static string RelativePath(Transform root, Transform target)
            {
                string path = target.name;
                for (var t = target.parent; t && t != root; t = t.parent) path = t.name + "/" + path;
                return path;
            }
        }
    }
}
