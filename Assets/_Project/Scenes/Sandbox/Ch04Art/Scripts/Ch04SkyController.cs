using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 第四章天空试验：按时间参数（0 傍晚，1 夜晚）插值两套预设，驱动天空盒全局参数、方向光、环境光、雾与夕阳眩光。
    /// 编辑模式下即时生效；运行时按 T 在傍晚与夜晚之间过渡。仅用于 Sandbox，直接读取键盘属规范允许的例外。
    /// 太阳放在有限远处，镜头平移时在画面中产生视差，眩光随之移动；方向光与可见太阳分开设置，避免完全逆光使正面全暗。
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(1000)]   // 在相机 LateUpdate 之后计算太阳方向并摆放眩光源
    public sealed class Ch04SkyController : MonoBehaviour
    {
        [SerializeField, Range(0, 1)] private float _timeOfDay;
        [SerializeField, Min(0.1f)] private float _transitionSeconds = 4f;

        [Header("引用")]
        [SerializeField] private Light _light;
        [SerializeField] private Camera _camera;
        [SerializeField] private LensFlareComponentSRP _sunFlare;

        [Header("太阳位置（度）")]
        [Tooltip("地平线仰角。相机默认俯视 20°，地平线须低于水平面才会出现在画面中（高空俯瞰时地平线本就下沉）")]
        [SerializeField, Range(-45, 0)] private float _horizonElevation = -24f;
        [Tooltip("相机位于视差参考点时太阳的方位角")]
        [SerializeField, Range(-60, 60)] private float _sunAzimuth = 14f;
        [Tooltip("相机位于视差参考点时太阳高出地平线的角度")]
        [SerializeField, Range(0, 30)] private float _sunHeight = 6f;
        [Tooltip("方向光相对太阳向外偏开的方位角")]
        [SerializeField, Range(0, 90)] private float _lightAzimuthOffset = 35f;
        [SerializeField, Range(-90, 90)] private float _nightLightAzimuth = -50f;
        [SerializeField, Range(5, 85)] private float _lightElevation = 32f;

        [Header("太阳视差")]
        [Tooltip("太阳的等效距离（米）。越近，镜头平移时太阳在画面中移动越多")]
        [SerializeField, Min(100)] private float _sunDistance = 1200f;
        [Tooltip("相机位于此处时，太阳恰好位于上面设定的方位与高度（默认为关卡中段贴地时的相机位置）")]
        [SerializeField] private Vector3 _parallaxReference = new(130f, 11.14f, -23.87f);
        [Tooltip("太阳至少高出地平线的角度，防止镜头升高时沉入地平线")]
        [SerializeField, Range(0, 10)] private float _minSunHeight = 1f;

        [Header("眩光随画面变化")]
        [Tooltip("眩光源与相机的距离，须小于相机远裁剪面")]
        [SerializeField, Min(10)] private float _flareDistance = 300f;
        [SerializeField, Min(0)] private float _edgeIntensity = .55f;
        [SerializeField, Min(0)] private float _centerIntensity = 1.25f;
        [SerializeField, Min(0)] private float _edgeScale = .85f;
        [SerializeField, Min(0)] private float _centerScale = 1.15f;
        [Tooltip("太阳在画面边缘内外这一范围（视口比例）内淡入淡出")]
        [SerializeField, Range(0.01f, .3f)] private float _edgeFade = .06f;
        [Tooltip("云完全遮住太阳时眩光减弱的比例")]
        [SerializeField, Range(0, 1)] private float _cloudOcclusion = .85f;
        [Tooltip("强度变化的平滑时间（秒），避免平台与云的像素边缘扫过时闪烁")]
        [SerializeField, Min(0)] private float _flareSmoothing = .15f;
        [SerializeField, Range(0, .3f)] private float _occlusionRadius = .06f;
        [SerializeField, Range(1, 64)] private int _occlusionSamples = 32;

        [Header("太阳颜色")]
        [SerializeField, ColorUsage(false, true)] private Color _sunColor = new(6f, 4.2f, 2.4f);

        [Header("预设")]
        [SerializeField] private Ch04SkyPreset _dusk = Ch04SkyPreset.Dusk();
        [SerializeField] private Ch04SkyPreset _night = Ch04SkyPreset.Night();

        private float _target;
        private bool _transitioning;
        private float _flareIntensity;

        public float TimeOfDay
        {
            get => _timeOfDay;
            set => _timeOfDay = Mathf.Clamp01(value);
        }

        private void OnEnable() => Apply();

        private void Update()
        {
            if (!Application.isPlaying) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tKey.wasPressedThisFrame)
            {
                _target = _timeOfDay < .5f ? 1 : 0;
                _transitioning = true;
            }
            if (_transitioning)
            {
                _timeOfDay = Mathf.MoveTowards(_timeOfDay, _target, Time.deltaTime / _transitionSeconds);
                _transitioning = _timeOfDay != _target;
            }
        }

        private void LateUpdate() => Apply();

        public void Apply()
        {
            float t = _timeOfDay;
            float sunVisible = 1 - Mathf.SmoothStep(0, .6f, t);
            Vector3 sun = SunDirection();

            Shader.SetGlobalVector(Ch04ArtShaderIds.SunDir, new Vector4(sun.x, sun.y, sun.z, sunVisible));
            Shader.SetGlobalColor(Ch04ArtShaderIds.SkyZenith, Color.Lerp(_dusk.Zenith, _night.Zenith, t));
            Shader.SetGlobalColor(Ch04ArtShaderIds.SkyHorizon, Color.Lerp(_dusk.Horizon, _night.Horizon, t));
            Shader.SetGlobalColor(Ch04ArtShaderIds.SkyAbyss, Color.Lerp(_dusk.Abyss, _night.Abyss, t));
            Shader.SetGlobalColor(Ch04ArtShaderIds.SunGlow, Color.Lerp(_dusk.SunGlow, _night.SunGlow, t));
            Shader.SetGlobalColor(Ch04ArtShaderIds.SunColor, _sunColor);
            Shader.SetGlobalVector(Ch04ArtShaderIds.SkyParams,
                new Vector4(_horizonElevation * Mathf.Deg2Rad, Mathf.Lerp(_dusk.Stars, _night.Stars, t), 0, 0));

            if (_light != null)
            {
                float azimuth = Mathf.Lerp(_sunAzimuth + _lightAzimuthOffset, _nightLightAzimuth, t);
                _light.transform.rotation = Quaternion.LookRotation(-Direction(azimuth, _lightElevation));
                _light.color = Color.Lerp(_dusk.LightColor, _night.LightColor, t);
                _light.intensity = Mathf.Lerp(_dusk.LightIntensity, _night.LightIntensity, t);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(_dusk.AmbientSky, _night.AmbientSky, t);
            RenderSettings.ambientEquatorColor = Color.Lerp(_dusk.AmbientEquator, _night.AmbientEquator, t);
            RenderSettings.ambientGroundColor = Color.Lerp(_dusk.AmbientGround, _night.AmbientGround, t);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(_dusk.FogColor, _night.FogColor, t);
            RenderSettings.fogDensity = Mathf.Lerp(_dusk.FogDensity, _night.FogDensity, t);

            ApplyFlare(sun, Mathf.Lerp(_dusk.FlareIntensity, _night.FlareIntensity, t) * sunVisible);
        }

        // 太阳放在参考相机位置沿设定方向 _sunDistance 处；镜头离开参考点时方向随之偏移
        private Vector3 SunDirection()
        {
            Vector3 sun = Direction(_sunAzimuth, _horizonElevation + _sunHeight);
            if (_camera == null) return sun;
            Vector3 toSun = _parallaxReference + sun * _sunDistance - _camera.transform.position;
            if (toSun.sqrMagnitude < 1f) return sun;
            sun = toSun.normalized;
            float minElevation = (_horizonElevation + _minSunHeight) * Mathf.Deg2Rad;
            if (Mathf.Asin(sun.y) < minElevation)
            {
                var flat = new Vector3(sun.x, 0, sun.z).normalized;
                sun = flat * Mathf.Cos(minElevation) + Vector3.up * Mathf.Sin(minElevation);
            }
            return sun;
        }

        private void ApplyFlare(Vector3 sun, float baseIntensity)
        {
            if (_sunFlare == null || _camera == null) return;
            Transform cameraTransform = _camera.transform;
            _sunFlare.transform.position = cameraTransform.position + sun * _flareDistance;
            _sunFlare.allowOffScreen = true;
            _sunFlare.occlusionRadius = _occlusionRadius;
            _sunFlare.sampleCount = (uint)_occlusionSamples;

            // 太阳越靠近画面中心眩光越强、越大；离开画面时平滑淡出
            Vector3 viewport = _camera.WorldToViewportPoint(cameraTransform.position + sun);
            float target = 0, centered = 0;
            if (viewport.z > 0)
            {
                float edge = Mathf.Min(Mathf.Min(viewport.x, 1 - viewport.x), Mathf.Min(viewport.y, 1 - viewport.y));
                float edgeFade = SmoothStep(-_edgeFade, _edgeFade, edge);
                float aspect = _camera.aspect;
                var offset = new Vector2((viewport.x - .5f) * aspect, viewport.y - .5f);
                centered = 1 - Mathf.Clamp01(offset.magnitude / (.5f * Mathf.Sqrt(aspect * aspect + 1)));
                target = Mathf.Lerp(_edgeIntensity, _centerIntensity, centered) * edgeFade;
            }

            var sky = RenderSettings.skybox;
            if (sky != null && sky.HasProperty(Ch04ArtShaderIds.CloudCoverage))
            {
                float clouds = Ch04SkyCloudSampler.Coverage(sun, _horizonElevation * Mathf.Deg2Rad,
                    Time.timeSinceLevelLoad * sky.GetFloat(Ch04ArtShaderIds.CloudSpeed),
                    sky.GetFloat(Ch04ArtShaderIds.CloudCoverage), sky.GetFloat(Ch04ArtShaderIds.CirrusAmount),
                    sky.GetFloat(Ch04ArtShaderIds.CloudScale));
                target *= 1 - clouds * _cloudOcclusion;
            }
            target *= baseIntensity;

            _flareIntensity = Application.isPlaying && _flareSmoothing > 0
                ? Mathf.Lerp(_flareIntensity, target, 1 - Mathf.Exp(-Time.deltaTime / _flareSmoothing))
                : target;
            _sunFlare.intensity = _flareIntensity;
            _sunFlare.scale = Mathf.Lerp(_edgeScale, _centerScale, centered);
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float k = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return k * k * (3 - 2 * k);
        }

        private static Vector3 Direction(float azimuth, float elevation) =>
            Quaternion.Euler(-elevation, azimuth, 0) * Vector3.forward;

        private void OnGUI()
        {
            if (!Application.isPlaying) return;
            GUI.Label(new Rect(10, Screen.height - 30, 400, 24), $"T 切换傍晚 / 夜晚    时间 {_timeOfDay:F2}");
        }
    }
}
