using System;
using System.Linq;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 在 CatAnim 试验场里重建一条 300 米的白盒关卡，依次用到全部动作：跳、二段跳、空中短冲、蹬墙重置、湿滑、
    /// 单向平台、移动平台、45° 上下坡、加速与出口弹射、圆环轨道、输入轨道、眩晕；并配置猫的动画帧、全部技能与光源。
    /// 只替换 [Collision]、[Gameplay] 与 [Lighting]/Lamps 下的内容和 P1_SinglePath 的样条，其余保持不变；可重复运行。
    /// </summary>
    public static class CatAnimCourseBuilder
    {
        private const string Root = "Assets/_Project/Scenes/Sandbox/CatAnim";
        private const string ScenePath = Root + "/CatAnim.unity";
        private const string MaterialDir = Root + "/Materials";
        private const string CatArt = "Assets/_Project/Art/Characters/Cat";
        private const float Depth = 4;
        private const float CourseLength = 300;

        [MenuItem("Tools/TeachersCat/Build CatAnim Course")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("[CatAnimCourseBuilder] 请退出运行模式后再生成。");
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects().ToDictionary(g => g.name, g => g.transform);
            Transform top = roots.TryGetValue("CatAnim", out var named) ? named : roots.Values.First();
            Transform Section(string name) => top.Find(name) ?? throw new InvalidOperationException("[CatAnimCourseBuilder] 场景缺少 " + name);

            Transform paths = Section("[Paths]"), collision = Section("[Collision]"), gameplay = Section("[Gameplay]");
            Transform lighting = Section("[Lighting]"), system = Section("[System]");
            Transform player = system.Find("Player") ?? throw new InvalidOperationException("[CatAnimCourseBuilder] 场景缺少 Player");
            Clear(collision);
            Clear(gameplay);
            var oldLamps = lighting.Find("Lamps");
            if (oldLamps) UnityEngine.Object.DestroyImmediate(oldLamps.gameObject);

            var path = BuildPath(paths);
            var m = new Materials();
            BuildCourse(collision, gameplay, m);
            BuildLighting(lighting, m, player);
            ConfigurePlayer(player, system, path);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("[CatAnimCourseBuilder] 无法保存 " + ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[CatAnimCourseBuilder] CatAnim 白盒关卡已生成：300 米，向右依次经过各动作站点。");
        }

        // ---------- 路径：一条直线，猫从 x = 2 出发 ----------
        private static GameplayPath BuildPath(Transform paths)
        {
            var pathObject = paths.Find("P1_SinglePath") ?? throw new InvalidOperationException("[CatAnimCourseBuilder] 场景缺少 P1_SinglePath");
            var container = pathObject.GetComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(new Vector3(CourseLength, 0, 0)), TangentMode.Linear);
            container.Spline = spline;
            var path = pathObject.GetComponent<GameplayPath>();
            path.Rebuild();
            return path;
        }

        // ---------- 关卡：地面顶面 y = 0，深 4 米；站点从左到右 ----------
        private static void BuildCourse(Transform collision, Transform gameplay, Materials m)
        {
            // A 起点：屋檐（检查猫进出影子）、眩晕垫、跳台
            Floor(collision, "A_Floor", -2, 26, m.Floor);
            Block(collision, "A_Canopy_Shadow", new Vector3(6, 3.15f, 0), new Vector3(4, .3f, Depth), m.House, castShadow: true);
            Pad(gameplay, collision, "A_StunPad", 11, m.Stun).AddComponent<StunPad>();
            Block(collision, "A_JumpStep_2.5m", new Vector3(18, 1.25f, 0), new Vector3(2, 2.5f, Depth), m.Wall);
            Label(gameplay, "眩晕垫（踩上去）", new Vector3(11, 1.6f, 0));
            Label(gameplay, "跳 2.5 米", new Vector3(18, 3.2f, 0));

            // B 3 米缺口：普通跳
            Label(gameplay, "跳过 3 米缺口", new Vector3(27.5f, 2, 0));
            CatchFloor(collision, "B_Catch", 26, 29, m.Floor);

            // C 4.5 米台：二段跳
            Floor(collision, "C_Floor", 29, 48, m.Floor);
            Block(collision, "C_DoubleJumpLedge_4.5m", new Vector3(38, 2.25f, 0), new Vector3(4, 4.5f, Depth), m.Wall);
            Label(gameplay, "二段跳上 4.5 米", new Vector3(38, 5.3f, 0));

            // D 9 米缺口：跳 + 空中短冲
            Label(gameplay, "跳 + 空中短冲（9 米）", new Vector3(52.5f, 2.5f, 0));
            CatchFloor(collision, "D_Catch", 48, 57, m.Floor);

            // E 6.5 米墙：蹬墙重置二段跳
            Floor(collision, "E_Floor", 57, 80, m.Floor);
            Block(collision, "E_WallReset_6.5m", new Vector3(73, 3.25f, 0), new Vector3(6, 6.5f, Depth), m.Wall);
            Label(gameplay, "跳 → 二段跳 → 贴墙 → 再二段跳", new Vector3(68, 7.2f, 0));

            // F 湿滑地面
            var wet = Floor(collision, "F_WetFloor", 80, 100, m.Wet);
            var surface = wet.AddComponent<WorldSurface>();
            surface.Type = SurfaceType.Wet;
            surface.InstantReverse = true;
            surface.Deceleration = GroundSurfaceMotion.WetDeceleration(5f, .5f, Time.fixedDeltaTime);
            Label(gameplay, "湿滑：松键多滑，反向立刻转身", new Vector3(90, 1.6f, 0));

            // G 单向平台
            Floor(collision, "G_Floor", 100, 116, m.Floor);
            OneWay(collision, "G_OneWay_2.5m", new Vector3(105.5f, 2.35f, 0), 3, m.OneWay);
            OneWay(collision, "G_OneWay_5m", new Vector3(109.5f, 4.85f, 0), 3, m.OneWay);
            Label(gameplay, "单向平台：从下面跳上去", new Vector3(107.5f, 6.4f, 0));

            // H 移动平台（缺口下有坑底，可二段跳爬回）
            var moving = Block(collision, "H_MovingPlatform", new Vector3(118, -.2f, 0), new Vector3(3, .4f, 3), m.Moving);
            var body = moving.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.None;
            moving.AddComponent<MovingPlatform>();
            var driver = new SerializedObject(moving.AddComponent<MovingPlatformPathDriver>());
            driver.FindProperty("_endOffset").vector3Value = new Vector3(9, 0, 0);
            driver.FindProperty("_speed").floatValue = 2.5f;
            driver.FindProperty("_waitAtEnds").floatValue = .6f;
            driver.ApplyModifiedPropertiesWithoutUndo();
            Block(collision, "H_PitFloor", new Vector3(123, -4.5f, 0), new Vector3(14, 1, Depth), m.Floor);
            Label(gameplay, "移动平台", new Vector3(123, 1.8f, 0));

            // I 45° 上坡、坡顶、45° 下坡
            Floor(collision, "I_Floor_Start", 130, 134, m.Floor);
            Wedge(collision, "I_Uphill45", new Vector3(136, 2, 0), new Vector3(4, 4, Depth), TexelBlock.Corner.BottomRight, m.Floor);
            Block(collision, "I_Plateau", new Vector3(140, 1.5f, 0), new Vector3(4, 5, Depth), m.Floor);   // 顶面 y = 4
            Wedge(collision, "I_Downhill45", new Vector3(144, 2, 0), new Vector3(4, 4, Depth), TexelBlock.Corner.BottomLeft, m.Floor);
            Floor(collision, "I_Floor_End", 146, 160, m.Floor);
            Label(gameplay, "45° 上坡 / 下坡", new Vector3(140, 5.6f, 0));

            // J 加速触发 + 45° 上坡出口弹射
            var accelJ = Zone(gameplay, "J_Acceleration_20mps", new Vector3(162, 1, 0), m.Accel);
            accelJ.AddComponent<AccelerationTrigger>().Configure(new AccelerationMotionConfig(20, 30, 5), 1);
            Floor(collision, "J_Runway", 160, 172, m.Floor);
            Wedge(collision, "J_LaunchUphill45", new Vector3(174, 2, 0), new Vector3(4, 4, Depth), TexelBlock.Corner.BottomRight, m.Floor);
            var outlet = Zone(gameplay, "J_LaunchOutlet_45", new Vector3(175.85f, 4.6f, 0), m.Launch, .25f);
            outlet.AddComponent<LaunchRampTrigger>().Configure(45);
            CatchFloor(collision, "J_Catch", 176, 192, m.Floor);
            Floor(collision, "J_Landing", 192, 214, m.Floor);
            Label(gameplay, "绿色：加速  橙色：出口弹射", new Vector3(168, 2.5f, 0));

            // K 加速 + 圆环轨道（半径 4 米）：与 main 的圆环试验场相同，入口地面止于圆环前，绕完落到低 3 米的地面
            Floor(collision, "K_Approach", 214, 223.7f, m.Floor);
            Block(collision, "K_Landing", new Vector3(236, -3.5f, 0), new Vector3(20, 1, 6), m.Floor);
            var accelK = Zone(gameplay, "K_Acceleration", new Vector3(218, .7f, 0), m.Accel, .2f);
            accelK.AddComponent<AccelerationTrigger>().Configure(new AccelerationMotionConfig(20, 100, 15), 1);
            var loopObject = Child(gameplay, "K_CircularLoop_R4", new Vector3(224, .03f, 0));
            var loop = loopObject.AddComponent<CircularLoopRail>();
            loop.Configure(4, 360, .5f, 2, 15);
            var loopLine = loopObject.AddComponent<LineRenderer>();
            loopLine.sharedMaterial = m.Launch; loopLine.useWorldSpace = true; loopLine.widthMultiplier = .09f; loopLine.positionCount = 129;
            for (int i = 0; i <= 128; i++)
            {
                float a = i * Mathf.PI * 2 / 128;
                loopLine.SetPosition(i, loopObject.transform.position + new Vector3(4 * Mathf.Sin(a), 4 * (1 - Mathf.Cos(a)), 0));
            }
            var loopEntry = Zone(gameplay, "K_LoopEntry", new Vector3(223.9f, .6f, 0), null, .3f);
            loopEntry.AddComponent<LoopRailTrigger>().Configure(loop);
            Label(gameplay, "加速进圆环", new Vector3(224, 9, 0));

            // L 加速 + 输入轨道（先按右，过黄色标记后按左）
            Floor(collision, "L_Approach", 246, 256, m.Floor);
            var accelL = Zone(gameplay, "L_Acceleration", new Vector3(250, .6f, 0), m.Accel, .2f);
            accelL.AddComponent<AccelerationTrigger>().Configure(new AccelerationMotionConfig(20, 100, 20), 1);
            var railObject = Child(gameplay, "L_InputSpline_RightThenLeft", new Vector3(256, .03f, 0));
            var railContainer = railObject.AddComponent<SplineContainer>();
            var railSpline = new Spline();
            foreach (var p in new[] { Vector3.zero, new Vector3(5, -2, 0), new Vector3(10, 0, 0), new Vector3(12, 6, 0), new Vector3(8, 10, 0), new Vector3(4, 6, 0), new Vector3(8, 2, 0), new Vector3(12, 6, 0) })
                railSpline.Add(new BezierKnot(p), TangentMode.AutoSmooth);
            railContainer.Spline = railSpline;
            var rail = railObject.AddComponent<SplineInputRail>();
            rail.Configure(new[] { new RailInputSection(0, 1, 60, 20, 45), new RailInputSection(.45f, -1, 60, 20, 45) }, .5f, 1.5f, 20);
            rail.Rebuild();
            var railLine = railObject.AddComponent<LineRenderer>();
            railLine.sharedMaterial = m.Accel; railLine.useWorldSpace = true; railLine.widthMultiplier = .08f; railLine.positionCount = 257;
            for (int i = 0; i <= 256; i++)
                railLine.SetPosition(i, railObject.transform.TransformPoint((Vector3)SplineUtility.EvaluatePosition(railSpline, i / 256f)));
            Vector3 switchPoint = rail.EvaluateDistance(rail.Length * .45f);
            Block(gameplay, "L_SwitchMarker_VisualOnly", switchPoint + Vector3.down * .15f, new Vector3(2, .1f, 2), m.OneWay, collider: false);
            var railEntry = Zone(gameplay, "L_InputRailCapture", new Vector3(255.9f, .6f, 0), null, .3f);
            railEntry.AddComponent<InputRailTrigger>().Configure(rail);
            Block(collision, "L_Landing", new Vector3(279, -6.5f, 0), new Vector3(46, 1, 8), m.Floor);
            Label(gameplay, "输入轨道：先按右，过黄色标记后按左", new Vector3(262, 12, 0));

            // 终点墙与兜底地面
            Block(collision, "End_Wall", new Vector3(CourseLength + .5f, 3, 0), new Vector3(1, 20, Depth), m.Wall);
            Block(collision, "SafetyFloor", new Vector3(CourseLength / 2, -12.5f, 0), new Vector3(CourseLength + 20, 1, 12), m.Floor);
        }

        // ---------- 光源：太阳硬阴影 + 沿途几盏点光源 ----------
        private static void BuildLighting(Transform lighting, Materials m, Transform player)
        {
            var sun = lighting.GetComponentsInChildren<Light>(true).FirstOrDefault(l => l.type == LightType.Directional);
            if (sun)
            {
                sun.transform.rotation = Quaternion.Euler(50, -35, 0);
                sun.color = new Color(1f, .93f, .82f);
                sun.intensity = 1.2f;
                sun.shadows = LightShadows.Hard;
                RenderSettings.sun = sun;
            }
            var lamps = Child(lighting, "Lamps", Vector3.zero).transform;
            (float x, float y, Color color)[] spots =
            {
                (14, 2.2f, new Color(1f, .7f, .4f)), (44, 2.2f, new Color(1f, .7f, .4f)), (90, 2.2f, new Color(.45f, .7f, 1f)),
                (112, 2.2f, new Color(1f, .7f, .4f)), (152, 2.2f, new Color(1f, .55f, .3f)), (220, 2.2f, new Color(.5f, 1f, .6f)),
            };
            foreach (var (x, y, color) in spots)
            {
                var lamp = Child(lamps, $"Lamp_{x:0}", new Vector3(x, y, -1.2f));
                var light = lamp.AddComponent<Light>();
                light.type = LightType.Point;
                light.color = color;
                light.intensity = 3;
                light.range = 6;
                light.shadows = LightShadows.None;
                var bulb = Block(lamp.transform, "Bulb", lamp.transform.position, new Vector3(.2f, .2f, .2f), m.Glow, collider: false);
                bulb.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                Block(lamp.transform, "Post", new Vector3(x, y / 2 - .1f, -1.2f), new Vector3(.08f, y - .2f, .08f), m.Wall, collider: false);
            }

            // 起点的可拖动测试光源，左上角调太阳与光源亮度
            var tester = Child(lamps, "DraggableLight", new Vector3(4.5f, 1.2f, -1f));
            var testLight = tester.AddComponent<Light>();
            testLight.type = LightType.Point;
            testLight.color = new Color(1f, .75f, .45f);
            testLight.intensity = 7;
            testLight.range = 4;
            testLight.shadows = LightShadows.None;
            var testBulb = Block(tester.transform, "Bulb", tester.transform.position, new Vector3(.2f, .2f, .2f), m.Glow, collider: false);
            testBulb.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var testerData = new SerializedObject(tester.AddComponent<DraggableLightTester>());
            testerData.FindProperty("_sun").objectReferenceValue = sun;
            var flipbook = player.GetComponentInChildren<PlayerSpriteFlipbook>(true);
            if (flipbook)
                testerData.FindProperty("_sprite").objectReferenceValue = new SerializedObject(flipbook).FindProperty("_renderer").objectReferenceValue;
            testerData.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- 猫：正式手感参数、全部技能、动画帧、轨道显示根、预览组件 ----------
        private static void ConfigurePlayer(Transform player, Transform system, GameplayPath path)
        {
            var setup = new SerializedObject(player.GetComponent<PlayerRuntimeSetup>());
            setup.FindProperty("_gameConfig").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/_Project/Data/Player/GameConfig_Player.asset");
            setup.FindProperty("_chapterDatabase").objectReferenceValue = AssetDatabase.LoadAssetAtPath<ChapterDatabase>("Assets/_Project/Data/Player/ChapterDatabase_Player.asset");
            var abilities = setup.FindProperty("_debugAbilities");
            foreach (string field in new[] { "OverrideChapter", "Jump", "DoubleJump", "WallReset", "Dash", "AirDash", "Roll", "Crouch", "IdleStretch" })
                abilities.FindPropertyRelative(field).boolValue = true;
            setup.ApplyModifiedPropertiesWithoutUndo();

            var controller = player.GetComponent<PlayerController>();
            var visualRoot = player.Find("VisualRoot");
            var controllerData = new SerializedObject(controller);
            controllerData.FindProperty("_railVisualRoot").objectReferenceValue = visualRoot;
            controllerData.ApplyModifiedPropertiesWithoutUndo();

            var flipbook = player.GetComponentInChildren<PlayerSpriteFlipbook>(true);
            var frames = new SerializedObject(flipbook);
            foreach (var (field, folder) in new[] { ("_idle", "Idle"), ("_run", "Run"), ("_jump", "Jump"), ("_dash", "Dash"), ("_ball", "Ball"), ("_bristle", "Bristle"), ("_shock", "Shock") })
                SetFrames(frames.FindProperty(field), folder);
            frames.ApplyModifiedPropertiesWithoutUndo();

            var spawn = system.Find("PlayerSpawn");
            Vector3 start = path.Evaluate(2f) + Vector3.up * .03f;
            if (spawn) spawn.position = start;
            player.position = start;

            var previewObject = system.Find("CatAnimPreview")?.gameObject ?? new GameObject("CatAnimPreview");
            previewObject.transform.SetParent(system, false);
            var preview = previewObject.GetComponent<CatAnimPreview>() ?? previewObject.AddComponent<CatAnimPreview>();
            var previewData = new SerializedObject(preview);
            previewData.FindProperty("_flipbook").objectReferenceValue = flipbook;
            previewData.FindProperty("_player").objectReferenceValue = controller;
            previewData.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFrames(SerializedProperty list, string folder)
        {
            var textures = AssetDatabase.FindAssets("t:Texture2D", new[] { $"{CatArt}/{folder}" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal)
                .Select(AssetDatabase.LoadAssetAtPath<Texture2D>).ToList();
            list.arraySize = textures.Count;
            for (int i = 0; i < textures.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = textures[i];
        }

        // ---------- 构件 ----------
        private sealed class Materials
        {
            public readonly Material Floor = Load("Assets/_Project/Rendering/Materials/M_Graybox_Floor.mat");
            public readonly Material Wall = Load("Assets/_Project/Rendering/Materials/M_Graybox_Wall.mat");
            public readonly Material House = Load("Assets/_Project/Rendering/Materials/M_Graybox_House.mat");
            public readonly Material Accel = Marker("M_Course_Acceleration", new Color(.2f, .9f, .4f));
            public readonly Material Launch = Marker("M_Course_Launch", new Color(1f, .6f, .1f));
            public readonly Material Wet = Marker("M_Course_Wet", new Color(.35f, .5f, .75f), lit: true);
            public readonly Material OneWay = Marker("M_Course_OneWay", new Color(.95f, .85f, .3f), lit: true);
            public readonly Material Moving = Marker("M_Course_Moving", new Color(.6f, .45f, .9f), lit: true);
            public readonly Material Stun = Marker("M_Course_Stun", new Color(.95f, .3f, .25f));
            public readonly Material Glow = Marker("M_Course_LampGlow", new Color(1f, .85f, .6f));

            private static Material Load(string path) =>
                AssetDatabase.LoadAssetAtPath<Material>(path) ?? throw new InvalidOperationException("[CatAnimCourseBuilder] 缺少材质 " + path);

            private static Material Marker(string name, Color color, bool lit = false)
            {
                string path = $"{MaterialDir}/{name}.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!material)
                {
                    if (!AssetDatabase.IsValidFolder(MaterialDir)) AssetDatabase.CreateFolder(Root, "Materials");
                    material = new Material(Shader.Find(lit ? "Universal Render Pipeline/Lit" : "Universal Render Pipeline/Unlit")) { name = name };
                    AssetDatabase.CreateAsset(material, path);
                }
                material.SetColor("_BaseColor", color);
                if (lit) material.SetFloat("_Smoothness", 0);
                EditorUtility.SetDirty(material);
                return material;
            }
        }

        private static GameObject Floor(Transform parent, string name, float x0, float x1, Material material) =>
            Block(parent, name, new Vector3((x0 + x1) / 2, -.5f, 0), new Vector3(x1 - x0, 1, Depth), material);

        // 缺口下方 6 米的坑底（掉下去按 R 重来）
        private static void CatchFloor(Transform parent, string name, float x0, float x1, Material material) =>
            Block(parent, name, new Vector3((x0 + x1) / 2, -6.5f, 0), new Vector3(x1 - x0, 1, Depth), material);

        private static GameObject Block(Transform parent, string name, Vector3 center, Vector3 size, Material material,
            bool collider = true, bool castShadow = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            var block = go.AddComponent<TexelBlock>();
            block.Size = size;
            block.Rebuild();
            if (collider) go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        private static void Wedge(Transform parent, string name, Vector3 center, Vector3 size, TexelBlock.Corner corner, Material material)
        {
            var go = Block(parent, name, center, size, material, collider: false);
            var block = go.GetComponent<TexelBlock>();
            block.BlockShape = TexelBlock.Shape.Wedge;
            block.SolidCorner = corner;
            go.AddComponent<MeshCollider>();
            block.Rebuild();
        }

        private static void OneWay(Transform parent, string name, Vector3 center, float width, Material material) =>
            Block(parent, name, center, new Vector3(width, .3f, 3), material).AddComponent<OneWayPlatform>();

        // 贴地的薄标记 + 同位置的扫掠触发盒
        private static GameObject Pad(Transform gameplay, Transform collision, string name, float x, Material material)
        {
            Block(gameplay, name + "_Marker", new Vector3(x, .02f, 0), new Vector3(.8f, .04f, 3), material, collider: false, castShadow: false);
            var zone = Child(gameplay, name, new Vector3(x, .8f, 0));
            zone.AddComponent<BoxCollider>().size = new Vector3(.8f, 1.6f, 3);
            return zone;
        }

        private static GameObject Zone(Transform gameplay, string name, Vector3 center, Material marker, float width = .3f)
        {
            var zone = Child(gameplay, name, center);
            zone.AddComponent<BoxCollider>().size = new Vector3(width, 2, 3);
            if (marker) Block(gameplay, name + "_Marker", new Vector3(center.x, .02f, 0), new Vector3(width, .04f, 3), marker, collider: false, castShadow: false);
            return zone;
        }

        private static void Label(Transform parent, string text, Vector3 position)
        {
            var go = Child(parent, "Label_" + text, position + Vector3.back * 2.2f);
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.characterSize = .12f;
            mesh.fontSize = 48;
            mesh.color = new Color(1, 1, 1, .9f);
        }

        private static GameObject Child(Transform parent, string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            return go;
        }

        private static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(parent.GetChild(i).gameObject);
        }
    }
}
