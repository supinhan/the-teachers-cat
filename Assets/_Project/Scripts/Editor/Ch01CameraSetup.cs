using System.Linq;
using TeachersCat.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 第 1 章的游玩镜头：放大倍率 2，开启动态跟随，按房屋手工摆各段构图，加景深和光晕。
    /// 只改 Ch01_Funeral 和它自己的 Volume 配置，可重复运行。
    /// </summary>
    public static class Ch01CameraSetup
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private const string ProfilePath = "Assets/_Project/Rendering/Volumes/VP_Ch01_Funeral.asset";
        private const float Magnification = 2;
        private const float ViewRight = 224;       // 地面的右边缘（x -66 起 290 米），再往右没有东西
        // 景深：猫身后多远开始虚、多远虚到最大；前景房子模糊的半径（1080p 像素）
        private const float BlurStart = 6, BlurEnd = 20, ForegroundRadius = 2.5f;
        private const float ReferenceFocus = 38;   // 1080p、倍率 2、FOV 25° 时猫到镜头的距离；运行时由镜头每帧换算景深范围

        // 房屋（取它的实际 x 范围）或 x 范围，高度下限，构图
        private static readonly (string Name, string House, float XMin, float XMax, float YMin, CameraComposition Composition)[] Zones =
        {
            // 起点：压低镜头，上方留出天空，领先多一点，看得到要去的街
            ("Zone_Start", null, -60, 0, -1000, new CameraComposition { Pitch = -4, Yaw = -3, Offset = new Vector3(0, 1.5f, 0), Lead = .3f }),
            // C：竖向的楼梯井，推近，低一点，领先减半
            ("Zone_C_Stairwell", "House_02_C", 0, 0, -1000, new CameraComposition { ZoomIn = .22f, Pitch = -3, Yaw = 3, Offset = new Vector3(0, 1, 0), Lead = -.5f }),
            // D：走在山墙挑檐上，抬高俯角看屋面
            ("Zone_D_Gable", "House_03_D", 0, 0, 9, new CameraComposition { Pitch = 5, Yaw = 3, ZoomIn = .08f }),
            // E、F：沿立面走，水平角换到另一边，前后景错开
            ("Zone_E_Facade", "House_04_E", 0, 0, -1000, new CameraComposition { Yaw = 4, Lead = .2f }),
            ("Zone_F_Tavern", "House_05_F", 0, 0, -1000, new CameraComposition { Yaw = -6, Pitch = -2 }),
            // H：宽山墙，站高看远
            ("Zone_H_Gable", "House_07_H", 0, 0, 9, new CameraComposition { Pitch = 6, Yaw = 2, Lead = .3f }),
            // I：穿过阁楼，贴近
            ("Zone_I_Attic", "House_08_I", 0, 0, -1000, new CameraComposition { ZoomIn = .22f, Pitch = -3, Yaw = -3, Lead = -.5f }),
            // K：结尾爬到屋顶，慢慢拉开角度，略微倾斜
            ("Zone_K_Ending", "House_10_K", 0, 0, -1000, new CameraComposition { ZoomIn = .1f, Yaw = -9, Pitch = 3, Roll = .5f, Offset = new Vector3(0, 1, 0), Lead = -.3f }),
        };

        [MenuItem("Tools/TeachersCat/Setup Ch01 Camera")]
        private static void FromMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        public static void Apply(Scene scene)
        {
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToList();
            var camera = all.Select(t => t.GetComponent<PathOrbitCamera>()).First(c => c);
            var volume = all.Select(t => t.GetComponent<Volume>()).First(v => v && v.name == "SkyVolume");
            volume.sharedProfile = Profile();
            EditorUtility.SetDirty(volume);
            ApplyCamera(camera, volume, ViewRight);

            var old = all.FirstOrDefault(t => t.name == "CameraZones");
            if (old)
            {
                Object.DestroyImmediate(old.gameObject);
                all.RemoveAll(t => !t);
            }
            var parent = new GameObject("CameraZones").transform;
            parent.SetParent(camera.transform.parent, false);
            foreach (var (name, house, xMin, xMax, yMin, composition) in Zones)
            {
                var range = new Vector2(xMin, xMax);
                if (house != null)
                {
                    var root = all.FirstOrDefault(t => t.name == house);
                    if (!root)
                    {
                        Debug.LogError($"[Ch01CameraSetup] 缺少 {house}");
                        continue;
                    }
                    var renderers = root.GetComponentsInChildren<Renderer>(true);
                    range = new Vector2(renderers.Min(r => r.bounds.min.x), renderers.Max(r => r.bounds.max.x));
                }
                AddZone(parent, name, range, yMin, -7.15f, composition);
                Debug.Log($"[Ch01CameraSetup] {name} x {range.x:0.#}…{range.y:0.#} y≥{yMin:0.#}");
            }
        }

        /// <summary>一段路上的构图（第 2 章也用）。</summary>
        public static void AddZone(Transform parent, string name, Vector2 range, float yMin, float z, CameraComposition composition)
        {
            var zone = new GameObject(name).AddComponent<CameraZone>();
            zone.transform.SetParent(parent, false);
            zone.transform.position = new Vector3((range.x + range.y) / 2, 0, z);
            var data = new SerializedObject(zone);
            data.FindProperty("_xRange").vector2Value = range;
            data.FindProperty("_yRange").vector2Value = new Vector2(yMin, 1000);
            var c = data.FindProperty("_composition");
            c.FindPropertyRelative("Offset").vector3Value = composition.Offset;
            c.FindPropertyRelative("ZoomIn").floatValue = composition.ZoomIn;
            c.FindPropertyRelative("Pitch").floatValue = composition.Pitch;
            c.FindPropertyRelative("Yaw").floatValue = composition.Yaw;
            c.FindPropertyRelative("Roll").floatValue = composition.Roll;
            c.FindPropertyRelative("Lead").floatValue = composition.Lead;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>放大倍率、动态跟随和景深（第 2 章也用）。viewRight：画面右边不超过这里。</summary>
        public static void ApplyCamera(PathOrbitCamera camera, Volume volume, float viewRight)
        {
            var so = new SerializedObject(camera);
            so.FindProperty("_magnification").floatValue = Magnification;
            so.FindProperty("_targetOffset").vector3Value = new Vector3(0, 2.2f, 0);   // 猫在画面中线以下
            so.FindProperty("_dynamic").boolValue = true;
            so.FindProperty("_limitViewRight").boolValue = true;
            so.FindProperty("_viewRight").floatValue = viewRight;
            so.FindProperty("_focusVolume").objectReferenceValue = volume;
            so.FindProperty("_blurStart").floatValue = BlurStart;
            so.FindProperty("_blurEnd").floatValue = BlurEnd;
            so.FindProperty("_zoneBlendTime").floatValue = 1.6f;
            so.FindProperty("_idleZoomIn").floatValue = .04f;
            so.FindProperty("_moveYaw").floatValue = .6f;
            so.FindProperty("_handheldShift").floatValue = .015f;
            so.FindProperty("_handheldRoll").floatValue = .02f;
            so.FindProperty("_handheldRate").floatValue = .12f;
            var follow = new CameraFollowSettings();
            var followData = so.FindProperty("_follow");
            foreach (var field in typeof(CameraFollowSettings).GetFields())
                followData.FindPropertyRelative(field.Name).floatValue = (float)field.GetValue(follow);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static VolumeProfile Profile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (!profile)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }
            var bloom = Component<Bloom>(profile);
            bloom.threshold.Override(.95f);
            bloom.intensity.Override(1.4f);
            bloom.scatter.Override(.8f);
            bloom.highQualityFiltering.Override(true);

            var dof = Component<DepthOfField>(profile);
            // Bokeh 的焦外受焦距上限限制：镜头离猫 38 米时最多只有约 2.6 像素，所以用 Gaussian（只模糊远处）
            dof.mode.Override(DepthOfFieldMode.Gaussian);
            dof.gaussianStart.Override(ReferenceFocus + BlurStart);
            dof.gaussianEnd.Override(ReferenceFocus + BlurEnd);
            dof.gaussianMaxRadius.Override(1.5f);   // URP 的上限，再虚只能把范围收紧
            dof.highQualitySampling.Override(true);
            Component<ForegroundBlur>(profile).radius.Override(ForegroundRadius);   // 前景房子不进深度图，景深管不到，由 OccluderLayerFeature 模糊
            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static T Component<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T component)) return component;
            component = profile.Add<T>();
            component.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }
    }
}
