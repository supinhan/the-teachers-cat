using System.Collections.Generic;
using System.Linq;
using TeachersCat.Core;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using ComponentCopy = UnityEditorInternal.ComponentUtility;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 把第 1 章的画面表现用到第 2 章（雷雨天，天空比第 1 章暗、太阳更白）：天空盒与 SkyController、太阳、环境光、Volume（景深、光晕、前景模糊）、体积雾、静态阴影、
    /// 地平线与远景、镜头（放大倍率、动态跟随）、面光（WalkableLights，平台整块同样亮，后面的墙上有光晕）、平台提示光（PlatformCues，和第 1 章一样，但不烘焙，只照猫和 NPC）、透视参数和教堂洞口；还有本章自己的：可踩大树的叶子半透明、相邻屋顶的屋檐不再重叠、可踩的斜屋顶贴合平台和墙、教堂的台基和地面、亮着的窗、按房屋摆的镜头构图、把半木构房子压到和第 1 章的石墙差不多暗。
    /// 天空、雾、阴影等从 Ch01_Funeral 复制，第 1 章调了再跑一次就同步；灯和面光按第 2 章的路线和碰撞生成。
    /// 只改 Ch02_Rain 和它的屋顶网格，可重复运行；局部光源暂不烘焙，房屋按实时光源受光。Build Ch02 Scene 会重设太阳和镜头，Build House2 Into Ch02_Rain 会重新生成房屋，跑完都要再跑一次。
    /// </summary>
    public static class Ch02LookSetup
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch02_Rain.unity";
        private const string SourcePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string CuesName = "PlatformCues", OldWindowLights = "WindowLights", AreaName = "WalkableLights", CurveName = "Ground_Curve";
        private const float GroundStartX = 0;       // 第 2 章整条路都在镇上
        private const float VeilRadius = 0;         // 透不透由画面范围决定，不再看猫周围
        private const float VeilScreenMargin = 1f / 6;   // 前景房子离画面左右边缘只剩 1/6 以内才不透明
        private const float VeilOpacity = .08f;     // 四排叠在一起也不挡
        private const float VeilSolidBase = 0;      // 侧面和正面一样从地面透起
        private const float FrontMargin = 1.02f;    // 与 Ch01SeeThroughOpenings 一致
        private const float RoomReach = 1f;         // 与 Ch01SeeThroughOpenings 一致

        // 雷雨天：比第 1 章的阴天暗，太阳光接近纯白
        private static readonly Color Zenith = new(.13f, .15f, .2f), Horizon_ = new(.3f, .33f, .38f), Abyss = new(.2f, .22f, .27f), SunGlow = new(.6f, .62f, .66f, .06f);
        private static readonly Color SunLight = new(.95f, .96f, 1f);
        private static readonly Color AmbientSky = new(.27f, .29f, .35f), AmbientEquator = new(.25f, .27f, .31f), AmbientGround = new(.14f, .14f, .17f), FogColor = new(.3f, .33f, .38f);
        private const float Saturation = .25f;

        private const float AreaTopReach = .7f;     // 平台顶面一直照到立面（盒子停在立面前）
        // 下面的数值取自第 1 章量出来的受光：墙上的光峰值 1～1.4、到平台上方约 1 米就没了，墙的正面离顶 2 米就暗到打底，地面的光峰值约 1.5
        private const float AreaHalo = 1.2f;        // 平台后面墙上的光晕
        private const float AreaWallFade = 1.6f;    // 竖直的面从顶上往下渐暗
        private const float AreaPool = 1.6f;        // 低处平台下方的地面
        // 第 1 章的石墙平均亮度约 0.05，浅色的线脚 0.12；第 2 章的白灰墙 0.4、木柱和封檐 0.45，同样的光下亮好几倍，风格就不一样了。平均亮度压到这里，色调不变
        private const float PlasterLuminance = .12f, TimberLuminance = .06f;

        private const string TownArt = "Assets/_Project/Art/Environment/Ch02_Rain/Town/";
        private const string BuildingArt = "Assets/_Project/Art/Environment/Ch01_Funeral/Building/";
        private const string GroundTexture = "Assets/_Project/Art/Environment/Ch01_Funeral/Ground/T_Ch01_Ground_01.png";
        private const string HouseMaterials = "Assets/_Project/Art/Environment/Ch02_Rain/Houses/Materials/";
        private const float ChurchFloorY = 3;       // 地图上教堂的地面在土丘顶上；模型自带的石板在 y = 0，被土丘埋住了

        // 雾层：第 2 章后景第一排在 z 25–30，最后一排到 z 105。和第 1 章一样从第二排排到最后一排，越往后越浓
        private static readonly float[] FogSlices = { 33, 40, 48, 56, 64, 74, 86, 100 };

        // 平台提示光：数值与 HouseFacadeGenerator 的 FillPlatformCues 一致；只照精灵（AreaLightField 的 lightsSpritesOnly），环境靠面光和光晕
        private static readonly Color LampColor = new(1f, .72f, .42f);
        private const float CueBrightness = 3.4f, CueHeight = 1.8f, CueWidth = 3f;
        private const float RoofBrightness = 3.2f, RoofCueHeight = 2.4f, RoofCueSpacing = 2.2f;
        private const float SideCueIntensity = 2.4f, SideCueRange = 1.7f;
        private const float EndCueGap = .75f, EndCueIntensity = 1.6f, EndCueRange = 1.25f;

        // 亮着的窗：比例同第 1 章；只有窗自己亮，不往墙上照
        private const string WindowGlowMaterial = HouseMaterials + "M_House_WindowGlow_Front.mat";
        private const string AddedGlowName = "WindowGlow~Added";
        private const int RouteGlowPercent = 10, BackGlowPercent = 7;   // 第 1 章路线上整章只亮十几扇，后面几排约 7%
        private const float WindowInset = .04f, WindowMinSize = .4f;
        private static readonly Vector2[] TalkWindows = { new(34, 8.83f), new(50.4f, 17.65f), new(97.5f, 12.68f) };   // Ch02FlowBuilder 的 Window_T1–3：说话的窗一定亮着

        // 镜头构图：做法同第 1 章，按房屋的实际 x 范围（名字前缀）；null 是教堂外到路尽头
        private static readonly (string Name, string Row, float YMin, CameraComposition Composition)[] Zones =
        {
            // 起点：压低镜头，上方留出天空，领先多一点，看得到要去的街
            ("Zone_Start", "起点", -1000, new CameraComposition { Pitch = -4, Yaw = -3, Offset = new Vector3(0, 1.5f, 0), Lead = .3f }),
            // A、B：沿立面走，水平角一左一右，前后景错开
            ("Zone_A", "A_", -1000, new CameraComposition { Yaw = 4, Lead = .2f }),
            ("Zone_B", "B ", -1000, new CameraComposition { Yaw = -3, Pitch = -2 }),
            // C：往上爬到屋顶小窗，推近，低一点，领先减半
            ("Zone_C", "C ", -1000, new CameraComposition { ZoomIn = .15f, Pitch = -3, Yaw = 3, Offset = new Vector3(0, 1, 0), Lead = -.5f }),
            ("Zone_E", "E ", -1000, new CameraComposition { Yaw = 4, Lead = .2f }),
            // F：可踩的大树，换到另一边
            ("Zone_F", "F ", -1000, new CameraComposition { Yaw = -6, Pitch = -2 }),
            // G：斜屋顶上，抬高俯角看屋面
            ("Zone_G", "G ", 9, new CameraComposition { Pitch = 5, Yaw = 3, ZoomIn = .08f }),
            // H：宽立面，站高看远
            ("Zone_H", "H ", 9, new CameraComposition { Pitch = 6, Yaw = 2, Lead = .3f }),
            // I：全章高点，往下看一点、看得远
            ("Zone_I", "I ", 14, new CameraComposition { Pitch = 6, Yaw = -3, Lead = .3f }),
            ("Zone_K", "K_", -1000, new CameraComposition { ZoomIn = .08f, Pitch = 3, Yaw = 4 }),
            // 教堂里：贴近
            ("Zone_Church", "教堂", -1000, new CameraComposition { ZoomIn = .22f, Pitch = -3, Yaw = -3, Lead = -.5f }),
            // 结尾：门外，慢慢拉开角度，略微倾斜
            ("Zone_Ending", null, -1000, new CameraComposition { ZoomIn = .1f, Yaw = -9, Pitch = 3, Roll = .5f, Offset = new Vector3(0, 1, 0), Lead = -.3f }),
        };

        [MenuItem("Tools/TeachersCat/Setup Ch02 Look")]
        private static void FromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var source = EditorSceneManager.OpenScene(SourcePath, OpenSceneMode.Additive);
            try
            {
                Apply(scene, source);
            }
            finally
            {
                SceneManager.SetActiveScene(scene);
                EditorSceneManager.CloseScene(source, true);
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();   // 屋顶网格和材质
        }

        private static void Apply(Scene scene, Scene source)
        {
            var lighting = Root(scene, "[Lighting]");
            var baked = lighting.Find("LocalLightBake");   // 先不烘焙
            if (baked) Object.DestroyImmediate(baked.gameObject);
            var env = Root(scene, "[Environment]");
            var collision = Root(scene, "[Collision]");
            var sourceLighting = Root(source, "[Lighting]");
            var orbit = Find<PathOrbitCamera>(scene);
            var camera = orbit.GetComponent<Camera>();

            CopyEnvironment(scene, source);
            camera.clearFlags = CameraClearFlags.Skybox;
            Paste(Find<PathOrbitCamera>(source).GetComponent<Camera>().GetUniversalAdditionalCameraData(), camera.GetUniversalAdditionalCameraData());
            EditorUtility.SetDirty(camera);

            var sun = lighting.Find("Sun").GetComponent<Light>();
            var sourceSun = sourceLighting.Find("Sun").GetComponent<Light>();
            Paste(sourceSun, sun);
            Paste(sourceSun.GetUniversalAdditionalLightData(), sun.GetUniversalAdditionalLightData());

            // 从第 1 章复制过来；引用都指向第 1 章的物体，下面改到第 2 章
            var volume = Clone(sourceLighting.Find("SkyVolume"), lighting).GetComponent<Volume>();
            var flare = Clone(sourceLighting.Find("SunFlare"), lighting).GetComponent<LensFlareComponentSRP>();
            var fog = Clone(sourceLighting.Find("VolumetricFog"), lighting).GetComponent<VolumetricFog>();
            var bake = Clone(sourceLighting.Find("StaticShadows"), lighting).GetComponent<StaticShadowBake>();
            var sky = Clone(sourceLighting.Find("Sky"), lighting).GetComponent<SkyController>();
            var ground = Horizon(env, Root(source, "[Environment]"), camera);
            var far = Clone(Root(source, "[Environment]").Find("Far"), env);
            Set(far.GetComponent<ParallaxLayer>(), so => so.FindProperty("_camera").objectReferenceValue = camera.transform);

            Set(sky, so =>
            {
                so.FindProperty("_light").objectReferenceValue = sun;
                so.FindProperty("_camera").objectReferenceValue = camera;
                so.FindProperty("_sunFlare").objectReferenceValue = flare;
                so.FindProperty("_shadowBake").objectReferenceValue = bake;
                so.FindProperty("_fog").objectReferenceValue = fog;
                so.FindProperty("_ground").objectReferenceValue = ground;
                var dusk = so.FindProperty("_dusk");
                dusk.FindPropertyRelative("_zenith").colorValue = Zenith;
                dusk.FindPropertyRelative("_horizon").colorValue = Horizon_;
                dusk.FindPropertyRelative("_abyss").colorValue = Abyss;
                dusk.FindPropertyRelative("_sunGlow").colorValue = SunGlow;
                dusk.FindPropertyRelative("_lightColor").colorValue = SunLight;
                dusk.FindPropertyRelative("_ambientSky").colorValue = AmbientSky;
                dusk.FindPropertyRelative("_ambientEquator").colorValue = AmbientEquator;
                dusk.FindPropertyRelative("_ambientGround").colorValue = AmbientGround;
                dusk.FindPropertyRelative("_fogColor").colorValue = FogColor;
                dusk.FindPropertyRelative("_saturation").floatValue = Saturation;
            });
            Set(fog, so =>
            {
                var slices = so.FindProperty("_slices");
                slices.arraySize = FogSlices.Length;
                for (int i = 0; i < FogSlices.Length; i++) slices.GetArrayElementAtIndex(i).floatValue = FogSlices[i];
            });
            // 第 1 章的烘焙结果不能用，StaticShadowBaker 发现哈希不对会按第 2 章重新烘焙
            Set(bake, so =>
            {
                so.FindProperty("_atlas").objectReferenceValue = null;
                so.FindProperty("_bakedHash").stringValue = "";
            });
            foreach (var probe in Finds<StaticShadowProbe>(scene))
                Set(probe, so => so.FindProperty("_bake").objectReferenceValue = bake);

            float viewRight = env.Find("Ground_Ch02").GetComponent<Renderer>().bounds.max.x;
            Ch01CameraSetup.ApplyCamera(orbit, volume, viewRight);

            var church = env.Find("Town/Street").Cast<Transform>().First(t => t.name.Contains("Church"));
            var sides = church.Cast<Transform>().Where(t => t.name.StartsWith("Side_")).Select(t => t.GetComponent<TexelBlock>()).ToList();
            var openings = SeeThrough(scene, sides, church);
            int leaves = TreeLeaves(scene, env);
            var trimmed = TrimEaves(env.Find("House2"));
            TrimTriangleRoofs(env.Find("House2"));
            int ground2 = ChurchGround(env, collision);

            var path = Finds<GameplayPath>(scene).First(p => p.name == "P1");
            float RouteZ(float x) => path.Evaluate(path.Project(new Vector3(x, 0, 0))).z;
            var blocks = collision.GetComponentsInChildren<TexelBlock>(true).Where(b => b.GetComponent<Collider>()).ToList();
            var (churchX0, churchX1) = (sides.Min(Left), sides.Max(Right));
            var sideWalls = sides.Select(s => (Left(s), Right(s))).Distinct().ToList();
            var boxes = Ch01WalkableLights.RouteBoxes(blocks, RouteZ, new List<(float, float)> { (churchX0, churchX1) }, sideWalls, GroundStartX, true, out int deep);
            var old = lighting.Find(AreaName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var area = new GameObject(AreaName);
            area.transform.SetParent(lighting, false);
            int most = Ch01WalkableLights.Write(area, camera, boxes, AreaTopReach, AreaHalo, true, AreaWallFade, AreaPool);

            int cues = PlatformCues(lighting, collision, RouteZ);
            int glowing = WindowGlows(lighting, env);
            int darkened = DarkenHouses();
            int veils = MostVeils(scene, camera, path);
            int zones = CameraZones(orbit, env, viewRight, RouteZ);
            Debug.Log($"[Ch02LookSetup] 镜头右边界 x {viewRight:0.#}；面光 {boxes.Count} 个，其中 {deep} 堵落地的墙，镜头 40 米内最多 {most} 个，上限 {AreaLightField.MaxActive}；提示光 {cues} 盏（只照精灵）；新亮的窗 {glowing} 扇；压暗材质 {darkened} 个；镜头分区 {zones} 段；画面内最多同时透 {veils} 栋（上限 16）；教堂洞口 {openings} 个；大树叶子 {leaves} 组；修剪屋檐 {string.Join("，", trimmed)}；教堂地面改了 {ground2} 块");
        }

        private static float Left(TexelBlock b) => b.transform.position.x - b.Size.x / 2;
        private static float Right(TexelBlock b) => b.transform.position.x + b.Size.x / 2;

        // 天空盒、环境光：RenderSettings 属于场景，要切换活动场景才读得到
        private static void CopyEnvironment(Scene scene, Scene source)
        {
            SceneManager.SetActiveScene(source);
            var (skybox, mode, skyColor, equator, groundColor, intensity, fog) = (RenderSettings.skybox, RenderSettings.ambientMode, RenderSettings.ambientSkyColor,
                RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor, RenderSettings.ambientIntensity, RenderSettings.fog);
            SceneManager.SetActiveScene(scene);
            RenderSettings.skybox = skybox;
            RenderSettings.ambientMode = mode;
            RenderSettings.ambientSkyColor = skyColor;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = groundColor;
            RenderSettings.ambientIntensity = intensity;
            RenderSettings.fog = fog;
        }

        // 地平线：换成第 1 章会弯下去的地面，露出天空，接在第 2 章地面后面；原来的平面只关掉显示
        private static HorizonGround Horizon(Transform env, Transform sourceEnv, Camera camera)
        {
            var parent = env.Find("Horizon");
            var flat = parent.Find("Ground");
            if (flat && flat.TryGetComponent(out Renderer flatRenderer))
            {
                flatRenderer.enabled = false;
                EditorUtility.SetDirty(flatRenderer);
            }
            var curve = Clone(sourceEnv.Find("Horizon/Ground"), parent, CurveName).GetComponent<HorizonGround>();
            Set(curve, so =>
            {
                so.FindProperty("_followTarget").objectReferenceValue = camera.transform;
                so.FindProperty("_nearGround").objectReferenceValue = env.Find("Ground_Ch02").GetComponent<Renderer>();
            });
            return curve;
        }

        // 透视：参数与第 1 章一致，教堂的两个侧门算洞口。其他栋猫不进去
        private static int SeeThrough(Scene scene, List<TexelBlock> sides, Transform church)
        {
            var focus = Find<SeeThroughFocus>(scene);
            var sourceFocus = Find<SeeThroughFocus>(SceneManager.GetSceneByPath(SourcePath));
            var from = new SerializedObject(sourceFocus);
            var openings = new List<SeeThroughFocus.Opening>();
            float middle = (sides.Min(Left) + sides.Max(Right)) / 2;
            foreach (bool right in new[] { false, true })
            {
                var wall = sides.Where(s => s.transform.position.x > middle == right).OrderBy(s => s.transform.position.z).ToList();
                if (wall.Count < 2) continue;
                TexelBlock front = wall[0], back = wall[^1];
                float sign = right ? 1 : -1;
                float outer = front.transform.position.x + sign * front.Size.x / 2, room = front.transform.position.x - sign * (front.Size.x / 2 + RoomReach);
                float z0 = front.transform.position.z + front.Size.z / 2, z1 = back.transform.position.z - back.Size.z / 2;
                float top = front.transform.position.y + front.Size.y / 2;
                if (z1 <= z0) continue;
                var box = new Bounds();
                box.SetMinMax(new Vector3(Mathf.Min(outer, room), 0, z0), new Vector3(Mathf.Max(outer, room), top, z1));
                openings.Add(new SeeThroughFocus.Opening { Box = box, Mounted = new Bounds[0] });
            }
            Set(focus, so =>
            {
                foreach (string name in new[] { "_solidBase", "_opacity", "_cameraMargin", "_fadeTime" })
                    so.FindProperty(name).floatValue = from.FindProperty(name).floatValue;
                so.FindProperty("_frontMargin").floatValue = FrontMargin;
                so.FindProperty("_veilRadius").floatValue = VeilRadius;
                so.FindProperty("_veilScreenMargin").floatValue = VeilScreenMargin;
                so.FindProperty("_veilOpacity").floatValue = VeilOpacity;
                so.FindProperty("_veilSolidBase").floatValue = VeilSolidBase;
                var list = so.FindProperty("_openings");
                list.arraySize = openings.Count;
                for (int i = 0; i < openings.Count; i++)
                {
                    var item = list.GetArrayElementAtIndex(i);
                    item.FindPropertyRelative("Box").boundsValue = openings[i].Box;
                    item.FindPropertyRelative("Sill").boundsValue = new Bounds();
                    item.FindPropertyRelative("Stand").boundsValue = new Bounds();
                    item.FindPropertyRelative("Mounted").arraySize = 0;
                    item.FindPropertyRelative("House").intValue = 0;
                }
            });
            return openings.Count;
        }

        // 沿路走一遍，画面中间最多同时有几栋前景房子要透（着色器最多 16 栋，再多会有房子不透）
        private static int MostVeils(Scene scene, Camera camera, GameplayPath path)
        {
            var focus = new SerializedObject(Find<SeeThroughFocus>(scene));
            var list = focus.FindProperty("_occluders");
            var bounds = new List<Bounds>();
            for (int i = 0; i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue is not Transform root) continue;
                var renderers = root.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) continue;
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                bounds.Add(b);
            }
            var orbit = new SerializedObject(camera.GetComponent<PathOrbitCamera>());
            float pitch = orbit.FindProperty("_pitch").floatValue, yaw = orbit.FindProperty("_yaw").floatValue;
            float distance = 1080 / (2 * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad) * orbit.FindProperty("_referencePpu").intValue * orbit.FindProperty("_magnification").floatValue);
            var direction = Quaternion.Euler(pitch, yaw, 0) * Vector3.back;
            var (position, rotation) = (camera.transform.position, camera.transform.rotation);
            camera.aspect = 16f / 9;
            int most = 0;
            for (float s = 0; s < path.Length; s += 1)
                foreach (float height in new[] { 0f, 8, 16 })
                {
                    var look = path.Evaluate(s) + Vector3.up * (height + 2.2f);
                    camera.transform.position = look + direction * distance;
                    camera.transform.LookAt(look);
                    most = Mathf.Max(most, bounds.Count(b => SeeThroughFocus.InScreenBand(camera, b, VeilScreenMargin)));
                }
            camera.ResetAspect();
            camera.transform.SetPositionAndRotation(position, rotation);
            return most;
        }

        // 可踩的大树（F）：叶子换成勾选 See Through 的材质，树的范围算一栋可进入的“房屋”，猫进了树里叶子就半透明，树干和树枝不透
        private static int TreeLeaves(Scene scene, Transform env)
        {
            var tree = env.Find("House2").Cast<Transform>().First(t => t.name.StartsWith("F "));
            var leaves = tree.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.sharedMaterials.Any(m => m && m.name.Contains("Leaves"))).ToList();
            if (leaves.Count == 0)
            {
                Debug.LogError("[Ch02LookSetup] F 大树上没有叶子");
                return 0;
            }
            var crown = leaves[0].bounds;
            foreach (var r in leaves)
            {
                crown.Encapsulate(r.bounds);
                r.sharedMaterials = r.sharedMaterials.Select(m => m && m.name.Contains("Leaves") ? SeeThroughVariant(m) : m).ToArray();
                EditorUtility.SetDirty(r);
            }
            var volume = new Bounds();
            volume.SetMinMax(new Vector3(crown.min.x, 0, crown.min.z - 1), new Vector3(crown.max.x, crown.max.y, crown.max.z + 1));
            Set(Find<SeeThroughFocus>(scene), so =>
            {
                var houses = so.FindProperty("_houses");
                houses.arraySize = 2;   // 第 0 个是教堂
                var item = houses.GetArrayElementAtIndex(1);
                item.FindPropertyRelative("Interior").boundsValue = volume;
                item.FindPropertyRelative("WalkableRoof").arraySize = 0;
            });
            return leaves.Count;
        }

        private static Material SeeThroughVariant(Material material)
        {
            string name = material.name.EndsWith("_SeeThrough") ? material.name : material.name + "_SeeThrough";
            if (material.name == name) return material;
            string path = HouseMaterials + name + ".mat";
            var variant = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!variant)
            {
                variant = new Material(material);
                AssetDatabase.CreateAsset(variant, path);
            }
            variant.CopyPropertiesFromMaterial(material);
            variant.SetFloat("_SeeThrough", 1);
            EditorUtility.SetDirty(variant);
            return variant;
        }

        // 拆开并排的几栋：相邻两栋顺街的坡屋面各挑出 0.37 米，叠在一起。把屋面和屋脊的顶点收到接缝上；碰到山墙朝街的屋面，就收到它的边上
        private static List<string> TrimEaves(Transform houses)
        {
            var log = new List<string>();
            static List<MeshRenderer> Of(Transform piece, params string[] keys) =>
                piece.GetComponentsInChildren<MeshRenderer>(true).Where(r => keys.Any(k => r.name.StartsWith(k))).ToList();
            static Bounds? Span(List<MeshRenderer> list)
            {
                if (list.Count == 0) return null;
                var b = list[0].bounds;
                foreach (var r in list) b.Encapsulate(r.bounds);
                return b;
            }
            foreach (Transform row in houses)
            {
                var pieces = row.Cast<Transform>().Where(p => Of(p, "HTRoofX", "HTRoofZ").Count > 0).OrderBy(p => Span(Of(p, "HTRoofX", "HTRoofZ")).Value.center.x).ToList();
                for (int i = 0; i + 1 < pieces.Count; i++)
                {
                    List<MeshRenderer> a = Of(pieces[i], "HTRoofX", "HTRidge"), b = Of(pieces[i + 1], "HTRoofX", "HTRidge");
                    Bounds? aZ = Span(Of(pieces[i], "HTRoofZ")), bZ = Span(Of(pieces[i + 1], "HTRoofZ")), aX = Span(Of(pieces[i], "HTRoofX")), bX = Span(Of(pieces[i + 1], "HTRoofX"));
                    if (aX.HasValue && bX.HasValue && aX.Value.max.x > bX.Value.min.x + .01f && aX.Value.max.x - bX.Value.min.x < 2)
                    {
                        float seam = (aX.Value.max.x + bX.Value.min.x) / 2;
                        Clamp(a, float.MinValue, seam);
                        Clamp(b, seam, float.MaxValue);
                        log.Add($"{row.name} x {seam:0.##}");
                    }
                    else if (aX.HasValue && bZ.HasValue && aX.Value.max.x > bZ.Value.min.x + .01f && aX.Value.max.x - bZ.Value.min.x < 2)
                    {
                        Clamp(a, float.MinValue, bZ.Value.min.x);
                        log.Add($"{row.name} x {bZ.Value.min.x:0.##}");
                    }
                    else if (aZ.HasValue && bX.HasValue && aZ.Value.max.x > bX.Value.min.x + .01f && aZ.Value.max.x - bX.Value.min.x < 2)
                    {
                        Clamp(b, aZ.Value.max.x, float.MaxValue);
                        log.Add($"{row.name} x {aZ.Value.max.x:0.##}");
                    }
                }
            }
            return log;
        }

        private static void Clamp(List<MeshRenderer> renderers, float min, float max)
        {
            foreach (var r in renderers)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var world = r.transform.TransformPoint(vertices[i]);
                    world.x = Mathf.Clamp(world.x, min, max);
                    vertices[i] = r.transform.InverseTransformPoint(world);
                }
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
            }
        }

        // 可踩的斜屋顶（地图上的三角块）：G 上那块原来比下面的平台往前多出 0.85 米、低的一头插进平台、后面穿进墙；K 上那块穿进 J 的墙和 K 的山墙。碰撞不变
        private static void TrimTriangleRoofs(Transform houses)
        {
            const float frontOld = -1;   // 山墙面原来的 z；屋面和封檐板在它前面，跟着一起挪
            foreach (var r in houses.Find("TriangleRoofs").GetComponentsInChildren<MeshRenderer>(true))
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var p = r.transform.TransformPoint(vertices[i]);
                    bool onG = p.x < 130;
                    float back = onG ? 2.08f : 2.03f;   // G 立面的横梁、K 山墙的封檐
                    if (onG)
                    {
                        const float frontNew = -.15f;   // 平台的前沿
                        const float platformTop = 8;
                        if (p.z <= frontOld + .001f) p.z += frontNew - frontOld;
                        p.y = Mathf.Max(p.y, platformTop);
                    }
                    else p.x = Mathf.Max(p.x, 173);     // J 的墙
                    p.z = Mathf.Min(p.z, back);
                    vertices[i] = r.transform.InverseTransformPoint(p);
                }
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
                EditorUtility.SetDirty(mesh);
            }
        }

        // 半木构房子的墙和木料压暗：按贴图的平均亮度算，重复运行不会越压越暗
        private static int DarkenHouses()
        {
            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { HouseMaterials.TrimEnd('/') }))
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                float target = material.name.StartsWith("M_House2_HTPlaster") ? PlasterLuminance
                    : material.name.StartsWith("M_House2_HTPost") || material.name.StartsWith("M_House2_HTFascia") ? TimberLuminance : 0;
                if (target <= 0 || !material.HasProperty("_BaseColor")) continue;
                float current = Luminance(material);
                if (current <= 0 || Mathf.Abs(current / target - 1) < .01f) continue;
                var color = material.GetColor("_BaseColor").linear * (target / current);
                color.a = 1;
                material.SetColor("_BaseColor", color.gamma);
                EditorUtility.SetDirty(material);
                count++;
            }
            return count;
        }

        // 贴图的平均线性亮度（不透明部分）乘材质颜色
        private static float Luminance(Material material)
        {
            static float Of(Color c) => c.r * .3f + c.g * .59f + c.b * .11f;
            float average = 1;
            if (material.GetTexture("_BaseMap") is Texture2D texture)
            {
                const int size = 32;
                var target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                Graphics.Blit(texture, target);
                var active = RenderTexture.active;
                RenderTexture.active = target;
                var read = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
                read.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                average = read.GetPixels().Where(p => p.a > .5f).Select(Of).DefaultIfEmpty(0).Average();
                Object.DestroyImmediate(read);
            }
            return average * Of(material.GetColor("_BaseColor").linear);
        }

        // 窗：把窗的网格按连通的部分拆开，叠在一起的算一扇。选中的窗前面贴一块亮窗（贴图同第 1 章的 WindowGlow）
        private static int WindowGlows(Transform lighting, Transform env)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(WindowGlowMaterial);
            if (!material)
            {
                Debug.LogError($"[Ch02LookSetup] 缺少 {WindowGlowMaterial}");
                return 0;
            }
            foreach (var old in env.GetComponentsInChildren<Transform>(true).Where(t => t && t.name == AddedGlowName).ToList())
                Object.DestroyImmediate(old.gameObject);
            var oldLights = lighting.Find(OldWindowLights);
            if (oldLights) Object.DestroyImmediate(oldLights.gameObject);
            int glowing = 0;
            void House(Transform root, int percent)
            {
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (!r.enabled || r.name.EndsWith("~ST")) continue;
                    if (r.name != "Window" && r.name != "HTWindow") continue;
                    var chosen = new List<Bounds>();
                    foreach (var w in WindowsOf(r))
                    {
                        Vector3 c = w.center;
                        int roll = Mathf.Abs(Mathf.RoundToInt(c.x * 7) * 31 + Mathf.RoundToInt(c.y * 13) * 131 + 17) % 100;
                        bool on = roll < percent || TalkWindows.Any(t => Mathf.Abs(t.x - c.x) < w.extents.x + .1f && Mathf.Abs(t.y - c.y) < w.extents.y + .1f);
                        if (on) chosen.Add(w);
                    }
                    if (chosen.Count == 0) continue;
                    glowing += chosen.Count;
                    AddGlow(r, chosen, material);
                }
            }
            foreach (Transform row in env.Find("House2"))
                if (row.name != "TriangleRoofs" && !row.name.StartsWith("教堂")) House(row, RouteGlowPercent);
            var back = env.Find("Town/Back");
            if (back) House(back, BackGlowPercent);
            return glowing;
        }

        // 一个渲染器里的每扇窗：只算朝街的（有宽有高），一个世界坐标的范围
        private static List<Bounds> WindowsOf(MeshRenderer renderer)
        {
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var parent = Enumerable.Range(0, vertices.Length).ToArray();
            int Root(int i)
            {
                while (parent[i] != i) i = parent[i] = parent[parent[i]];
                return i;
            }
            for (int i = 0; i < triangles.Length; i += 3)
            {
                parent[Root(triangles[i + 1])] = Root(triangles[i]);
                parent[Root(triangles[i + 2])] = Root(triangles[i]);
            }
            var parts = Enumerable.Range(0, vertices.Length).GroupBy(Root).Select(g =>
            {
                var box = new Bounds(renderer.transform.TransformPoint(vertices[g.First()]), Vector3.zero);
                foreach (int i in g) box.Encapsulate(renderer.transform.TransformPoint(vertices[i]));
                return box;
            }).ToList();
            // 窗框、玻璃叠在一起的算一扇
            for (bool merged = true; merged;)
            {
                merged = false;
                for (int i = 0; i < parts.Count && !merged; i++)
                    for (int j = i + 1; j < parts.Count && !merged; j++)
                    {
                        Bounds a = parts[i], b = parts[j];
                        if (a.max.x + .01f < b.min.x || b.max.x + .01f < a.min.x || a.max.y + .01f < b.min.y || b.max.y + .01f < a.min.y) continue;
                        a.Encapsulate(b);
                        parts[i] = a;
                        parts.RemoveAt(j);
                        merged = true;
                    }
            }
            return parts.Where(p => p.size.x >= WindowMinSize && p.size.y >= WindowMinSize).ToList();
        }

        private static void AddGlow(MeshRenderer window, List<Bounds> windows, Material material)
        {
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var w in windows)
            {
                int start = vertices.Count;
                float z = w.min.z - .01f;
                vertices.Add(new Vector3(w.min.x + WindowInset, w.min.y + WindowInset, z));
                vertices.Add(new Vector3(w.min.x + WindowInset, w.max.y - WindowInset, z));
                vertices.Add(new Vector3(w.max.x - WindowInset, w.max.y - WindowInset, z));
                vertices.Add(new Vector3(w.max.x - WindowInset, w.min.y + WindowInset, z));
                uv.AddRange(new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right });
                normals.AddRange(Enumerable.Repeat(Vector3.back, 4));
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
            var mesh = new Mesh { name = AddedGlowName };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            var go = new GameObject(AddedGlowName, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(window.transform.parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static int CameraZones(PathOrbitCamera camera, Transform env, float viewRight, System.Func<float, float> routeZ)
        {
            var old = camera.transform.parent.Find("CameraZones");
            if (old) Object.DestroyImmediate(old.gameObject);
            var parent = new GameObject("CameraZones").transform;
            parent.SetParent(camera.transform.parent, false);
            var rows = env.Find("House2").Cast<Transform>().ToList();
            float churchRight = 0;
            int count = 0;
            foreach (var (name, prefix, yMin, composition) in Zones)
            {
                Vector2 range;
                if (prefix == null) range = new Vector2(churchRight, viewRight);
                else
                {
                    var row = rows.FirstOrDefault(t => t.name.StartsWith(prefix));
                    if (!row)
                    {
                        Debug.LogError($"[Ch02LookSetup] 没有 {prefix} 开头的房屋");
                        continue;
                    }
                    var renderers = row.GetComponentsInChildren<Renderer>(true);
                    range = new Vector2(renderers.Min(r => r.bounds.min.x), renderers.Max(r => r.bounds.max.x));
                    if (prefix == "教堂") churchRight = range.y;
                }
                Ch01CameraSetup.AddZone(parent, name, range, yMin, routeZ((range.x + range.y) / 2), composition);
                count++;
            }
            return count;
        }

        // 教堂的台基（土丘的三层）换成石板路面，教堂里铺石板；和台基同高的灰色碰撞方块、教堂里灰色的背景方块只关掉显示
        private static int ChurchGround(Transform env, Transform collision)
        {
            int count = 0;
            var stone = GroundMaterial("M_Ch02_ChurchGround", GroundTexture, new Color(.62f, .63f, .66f));
            var flags = GroundMaterial("M_Ch02_ChurchFloor", BuildingArt + "T_Ch01_Stone_Trim.png", new Color(.8f, .8f, .82f));
            var mound = env.Find("Mound");
            foreach (Transform terrace in mound)
                if (terrace.name.StartsWith("Terrace") && terrace.TryGetComponent(out MeshRenderer r))
                {
                    r.sharedMaterial = stone;
                    EditorUtility.SetDirty(r);
                    count++;
                }
            foreach (var b in collision.GetComponentsInChildren<TexelBlock>(true).Concat(env.Find("Background").GetComponentsInChildren<TexelBlock>(true)))
                if (b.TryGetComponent(out MeshRenderer r) && r.enabled && r.sharedMaterial && r.sharedMaterial.name.StartsWith("M_Graybox") && b.transform.position.x > 190 && b.transform.position.x < 230)
                {
                    r.enabled = false;
                    EditorUtility.SetDirty(r);
                    count++;
                }
            var old = mound.Find("ChurchFloor");
            if (old) Object.DestroyImmediate(old.gameObject);
            var interior = new SerializedObject(Find<SeeThroughFocus>(env.gameObject.scene)).FindProperty("_houses").GetArrayElementAtIndex(0).FindPropertyRelative("Interior").boundsValue;
            var floor = new GameObject("ChurchFloor", typeof(MeshFilter), typeof(MeshRenderer));
            floor.transform.SetParent(mound, false);
            floor.transform.position = new Vector3(interior.center.x, ChurchFloorY + .01f, interior.center.z);
            floor.GetComponent<MeshRenderer>().sharedMaterial = flags;
            var block = floor.AddComponent<TexelBlock>();
            block.Size = new Vector3(interior.size.x, .02f, interior.size.z);
            block.Rebuild();
            return count + 1;
        }

        private static Material GroundMaterial(string name, string texture, Color color)
        {
            string path = TownArt + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(AssetDatabase.LoadAssetAtPath<Material>(TownArt + "M_Ch02_White_Mound.mat"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texture));
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        // 每个能站的方块：路中线上方一盏向下的聚光灯，朝街的面和两端补点光源；可踩的坡屋顶沿路铺泛光。算法同 HouseFacadeGenerator.FillPlatformCues
        private static int PlatformCues(Transform lighting, Transform collision, System.Func<float, float> routeZ)
        {
            var old = lighting.Find(CuesName);
            if (old) Object.DestroyImmediate(old.gameObject);
            var blocks = collision.GetComponentsInChildren<TexelBlock>(true).Where(b => b.BlockShape == TexelBlock.Shape.Box && b.GetComponent<BoxCollider>()).ToList();
            var tops = new List<Vector3>();
            var faces = new List<Vector3>();
            var ends = new List<Vector3>();
            foreach (var b in blocks)
            {
                Vector3 c = b.transform.position, s = b.Size;
                float top = c.y + s.y / 2;
                if (top < .5f || s.x < .5f) continue;   // 地面不算；竖平台站不上去
                foreach (float sign in new[] { -1f, 1f })
                {
                    var end = new Vector3(c.x + sign * (s.x / 2 + EndCueGap), top - .3f, routeZ(c.x) - .5f);
                    if (!blocks.Any(o => o != b && Mathf.Abs(o.transform.position.x - end.x) < o.Size.x / 2 + .1f && Mathf.Abs(o.transform.position.y - end.y) < o.Size.y / 2 + .1f))
                        ends.Add(end);
                }
                int n = Mathf.Max(1, Mathf.RoundToInt(s.x / CueWidth));
                for (int i = 0; i < n; i++)
                {
                    float x = c.x - s.x / 2 + s.x * (i + .5f) / n;
                    // 上面贴着别的方块：站不上去
                    if (blocks.Any(o => o != b && Mathf.Abs(o.transform.position.x - x) < o.Size.x / 2 && o.transform.position.y - o.Size.y / 2 < top + .6f && o.transform.position.y - o.Size.y / 2 >= top - .01f)) continue;
                    tops.Add(new Vector3(x, top + CueHeight, routeZ(x)));
                    var face = new Vector3(x, top - .1f, routeZ(x) - .8f);
                    if (!faces.Any(p => Vector3.Distance(p, face) < SideCueRange * .75f)) faces.Add(face + new Vector3(0, -.25f, -1.1f));
                }
            }

            var group = new GameObject(CuesName).transform;
            group.SetParent(lighting, false);
            int count = 0;
            Physics.SyncTransforms();
            var roofs = Child(group, "Roofs");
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
                    Cone(roofs, ref count, surface.point + Vector3.up * RoofCueHeight, RoofCueHeight, RoofBrightness, s.x / n + .5f);
                }
            }
            foreach (var p in tops) Cone(group, ref count, p, CueHeight, CueBrightness, CueWidth);
            var sides = Child(group, "Sides");
            foreach (var p in faces) Point(sides, ref count, p, SideCueIntensity, SideCueRange);
            var endGroup = Child(group, "Ends");
            foreach (var p in ends) Point(endGroup, ref count, p, EndCueIntensity, EndCueRange);
            return count;
        }

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static void Cone(Transform parent, ref int count, Vector3 position, float height, float brightness, float width)
        {
            var light = NewLight(parent, ref count, position, LightType.Spot);
            light.transform.rotation = Quaternion.Euler(90, 0, 0);
            light.spotAngle = Sandbox.FacadeLedgePlanner.Cone.AngleFor(width, height);
            light.innerSpotAngle = light.spotAngle * .2f;   // 内角很小：从中心一路渐隐到边缘，没有硬边
            light.intensity = brightness * height * height;
            light.range = height + 1f;
        }

        private static void Point(Transform parent, ref int count, Vector3 position, float intensity, float range)
        {
            var light = NewLight(parent, ref count, position, LightType.Point);
            light.intensity = intensity;
            light.range = range;
        }

        private static Light NewLight(Transform parent, ref int count, Vector3 position, LightType type)
        {
            var go = new GameObject($"Light_{count++:000}");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var light = go.AddComponent<Light>();
            light.type = type;
            light.color = LampColor;
            light.shadows = LightShadows.None;
            return light;
        }

        private static GameObject Clone(Transform original, Transform parent, string name = null)
        {
            name ??= original.name;
            var old = parent.Find(name);
            if (old) Object.DestroyImmediate(old.gameObject);
            var copy = Object.Instantiate(original.gameObject, parent);
            copy.name = name;
            return copy;
        }

        private static void Paste(Component from, Component to)
        {
            ComponentCopy.CopyComponent(from);
            ComponentCopy.PasteComponentValues(to);
            EditorUtility.SetDirty(to);
        }

        private static void Set(Object target, System.Action<SerializedObject> change)
        {
            var so = new SerializedObject(target);
            change(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform Root(Scene scene, string name) => scene.GetRootGameObjects().First(g => g.name == name).transform;
        private static IEnumerable<T> Finds<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true));
        private static T Find<T>(Scene scene) where T : Component => Finds<T>(scene).First();
    }
}
