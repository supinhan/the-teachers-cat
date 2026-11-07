using UnityEngine;
using UnityEngine.Rendering;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 天空与时段：按时间参数（0 傍晚，1 夜晚）插值两套预设，驱动天空盒全局参数、方向光、环境光、雾、静态阴影、体积雾与夕阳眩光。
    /// 编辑模式下即时生效；运行时由触发器、过场等调用 TransitionTo / ToggleTimeOfDay 平滑过渡（试验场的按键切换见 Sandbox）。
    /// 太阳放在有限远处，镜头平移时在画面中产生视差，眩光随之移动；方向光与可见太阳分开设置，避免完全逆光使正面全暗。
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(1000)]   // 在相机 LateUpdate 之后计算太阳方向并摆放眩光源
    public sealed class SkyController : MonoBehaviour
    {
        [SerializeField, Range(0, 1)] private float _timeOfDay;
        [SerializeField, Min(0.1f)] private float _transitionSeconds = 4f;

        [Header("引用")]
        [SerializeField] private Light _light;
        [SerializeField] private Camera _camera;
        [SerializeField] private LensFlareComponentSRP _sunFlare;

        [Header("像素阴影")]
        [Tooltip("指定后，傍晚与夜晚的方向光方向用于静态阴影烘焙，并按时间在两组烘焙结果间切换")]
        [SerializeField] private StaticShadowBake _shadowBake;
        [Tooltip("影子中的像素为受光时的比例")]
        [SerializeField, Range(0, 1)] private float _shadowBrightness = .55f;

        [Header("体积雾")]
        [Tooltip("指定后，雾的受光色取地平线色与方向光色的混合，影子中的雾取雾色乘以影子色")]
        [SerializeField] private VolumetricFog _fog;
        [Tooltip("受光雾色中方向光颜色所占的比例")]
        [SerializeField, Range(0, 1)] private float _fogLightTint = .35f;
        [Tooltip("按到相机的距离加雾。关掉后镜头拉远时猫前面不会变灰，远景的雾由体积雾负责")]
        [SerializeField] private bool _distanceFog = true;

        [Header("地平线")]
        [Tooltip("指定后，天空地平线每帧取相机看到的地面轮廓，镜头升降时两者始终重合；为空时使用下面的固定仰角")]
        [SerializeField] private HorizonGround _ground;

        [Header("太阳位置（度）")]
        [Tooltip("参考地平线仰角：未指定地面时的天空地平线，以及确定太阳基准高度的地平线。相机默认俯视 20°，地平线须低于水平面才会出现在画面中")]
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
        [Tooltip("关闭后太阳只随镜头水平移动产生视差；镜头升降时太阳方向不变（视为无穷远），也不做上面的最低高度抬升")]
        [SerializeField] private bool _verticalParallax = true;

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
        [SerializeField] private SkyPreset _dusk = SkyPreset.Dusk();
        [SerializeField] private SkyPreset _night = SkyPreset.Night();

        private float _target;
        private bool _transitioning;
        private float _saturation = 1f;
        private float _flareIntensity;

        public float TimeOfDay
        {
            get => _timeOfDay;
            set => _timeOfDay = Mathf.Clamp01(value);
        }

        private void OnEnable() => Apply();

        /// <summary>以 Inspector 中的过渡时长平滑变化到目标时段（0 傍晚，1 夜晚）。</summary>
        public void TransitionTo(float timeOfDay)
        {
            _target = Mathf.Clamp01(timeOfDay);
            _transitioning = true;
        }

        /// <summary>在傍晚与夜晚之间切换：当前更接近哪一端，就过渡到另一端。</summary>
        public void ToggleTimeOfDay() => TransitionTo(_timeOfDay < .5f ? 1 : 0);

        private void Update()
        {
            if (!Application.isPlaying) return;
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
            float horizon = CurrentHorizon();
            _saturation = Mathf.Lerp(_dusk.Saturation, _night.Saturation, t);
            Vector3 sun = SunDirection(horizon);

            Shader.SetGlobalVector(ShaderIds.SunDir, new Vector4(sun.x, sun.y, sun.z, sunVisible));
            Shader.SetGlobalColor(ShaderIds.SkyZenith, Desaturate(Color.Lerp(_dusk.Zenith, _night.Zenith, t)));
            Shader.SetGlobalColor(ShaderIds.SkyHorizon, Desaturate(Color.Lerp(_dusk.Horizon, _night.Horizon, t)));
            Shader.SetGlobalColor(ShaderIds.SkyAbyss, Desaturate(Color.Lerp(_dusk.Abyss, _night.Abyss, t)));
            Shader.SetGlobalColor(ShaderIds.SunGlow, Desaturate(Color.Lerp(_dusk.SunGlow, _night.SunGlow, t)));
            Shader.SetGlobalColor(ShaderIds.SunColor, Desaturate(_sunColor));
            Shader.SetGlobalVector(ShaderIds.SkyParams,
                new Vector4(horizon * Mathf.Deg2Rad, Mathf.Lerp(_dusk.Stars, _night.Stars, t), 0, 0));

            if (_light != null)
            {
                float azimuth = Mathf.Lerp(_sunAzimuth + _lightAzimuthOffset, _nightLightAzimuth, t);
                _light.transform.rotation = Quaternion.LookRotation(-Direction(azimuth, _lightElevation));
                _light.color = Desaturate(Color.Lerp(_dusk.LightColor, _night.LightColor, t));
                _light.intensity = Mathf.Lerp(_dusk.LightIntensity, _night.LightIntensity, t);
            }

            // 影子略偏向天顶色
            Color zenith = Desaturate(Color.Lerp(_dusk.Zenith, _night.Zenith, t));
            float peak = Mathf.Max(zenith.r, Mathf.Max(zenith.g, zenith.b), 1e-3f);
            Color tint = Color.Lerp(Color.white, zenith / peak, .3f) * _shadowBrightness;
            tint.a = 1f;
            if (_shadowBake != null)
            {
                _shadowBake.SetLightDirections(Direction(_sunAzimuth + _lightAzimuthOffset, _lightElevation),
                    Direction(_nightLightAzimuth, _lightElevation));
                _shadowBake.SetBlend(t);
                _shadowBake.SetShadowColor(tint);
            }

            Color fogColor = Desaturate(Color.Lerp(_dusk.FogColor, _night.FogColor, t));
            if (_fog != null)
            {
                Color horizonColor = Desaturate(Color.Lerp(_dusk.Horizon, _night.Horizon, t));
                Color lightColor = Desaturate(Color.Lerp(_dusk.LightColor, _night.LightColor, t));
                Color lit = Color.Lerp(horizonColor, lightColor, _fogLightTint);
                Color shadow = fogColor * tint;
                _fog.SetColors(new Color(lit.r, lit.g, lit.b, 1f), new Color(shadow.r, shadow.g, shadow.b, 1f));
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Desaturate(Color.Lerp(_dusk.AmbientSky, _night.AmbientSky, t));
            RenderSettings.ambientEquatorColor = Desaturate(Color.Lerp(_dusk.AmbientEquator, _night.AmbientEquator, t));
            RenderSettings.ambientGroundColor = Desaturate(Color.Lerp(_dusk.AmbientGround, _night.AmbientGround, t));
            RenderSettings.fog = _distanceFog;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = Mathf.Lerp(_dusk.FogDensity, _night.FogDensity, t);

            ApplyFlare(sun, horizon, Mathf.Lerp(_dusk.FlareIntensity, _night.FlareIntensity, t) * sunVisible);
        }

        // 向亮度灰阶靠拢，保持明度不变；透明度通道（光晕强度）不受影响
        private Color Desaturate(Color c)
        {
            float luma = c.r * .2126f + c.g * .7152f + c.b * .0722f;
            return new Color(Mathf.LerpUnclamped(luma, c.r, _saturation), Mathf.LerpUnclamped(luma, c.g, _saturation),
                Mathf.LerpUnclamped(luma, c.b, _saturation), c.a);
        }

        // 地面的轮廓随相机高度变化（升高时地平线下沉），天空地平线跟随它，二者不会错开
        private float CurrentHorizon() =>
            _ground && _camera ? Mathf.Clamp(_ground.HorizonElevation(_camera.transform.position), -89f, 0f) : _horizonElevation;

        // 太阳放在参考相机位置沿设定方向 _sunDistance 处；镜头离开参考点时方向随之偏移
        private Vector3 SunDirection(float horizonDeg)
        {
            Vector3 sun = Direction(_sunAzimuth, _horizonElevation + _sunHeight);
            if (_camera == null) return sun;
            Vector3 eye = _camera.transform.position;
            if (!_verticalParallax) eye.y = _parallaxReference.y;
            Vector3 toSun = _parallaxReference + sun * _sunDistance - eye;
            if (toSun.sqrMagnitude < 1f) return sun;
            sun = toSun.normalized;
            if (!_verticalParallax) return sun;
            // 在与天空相同的倾斜坐标中判断高出地平线的角度
            float horizon = horizonDeg * Mathf.Deg2Rad;
            Vector3 tilted = SkyCloudSampler.TiltToHorizon(sun, horizon);
            float minHeight = _minSunHeight * Mathf.Deg2Rad;
            if (Mathf.Asin(Mathf.Clamp(tilted.y, -1f, 1f)) < minHeight)
            {
                var flat = new Vector3(tilted.x, 0, tilted.z).normalized;
                tilted = flat * Mathf.Cos(minHeight) + Vector3.up * Mathf.Sin(minHeight);
                sun = SkyCloudSampler.UntiltFromHorizon(tilted, horizon);
            }
            return sun;
        }

        private void ApplyFlare(Vector3 sun, float horizonDeg, float baseIntensity)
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
            if (sky != null && sky.HasProperty(ShaderIds.CloudCoverage))
            {
                float clouds = SkyCloudSampler.Coverage(sun, horizonDeg * Mathf.Deg2Rad,
                    Time.timeSinceLevelLoad * sky.GetFloat(ShaderIds.CloudSpeed),
                    sky.GetFloat(ShaderIds.CloudCoverage), sky.GetFloat(ShaderIds.CirrusAmount),
                    sky.GetFloat(ShaderIds.CloudScale), BlockAngle(sky));
                target *= 1 - clouds * _cloudOcclusion;
            }
            target *= baseIntensity;

            _flareIntensity = Application.isPlaying && _flareSmoothing > 0
                ? Mathf.Lerp(_flareIntensity, target, 1 - Mathf.Exp(-Time.deltaTime / _flareSmoothing))
                : target;
            _sunFlare.intensity = _flareIntensity;
            _sunFlare.scale = Mathf.Lerp(_edgeScale, _centerScale, centered);
        }

        // 与天空着色器相同：一个美术像素（屏幕高度 / 像素行数，取整）对应的视角
        private float BlockAngle(Material sky)
        {
            float rows = sky.HasProperty(ShaderIds.PixelRows) ? sky.GetFloat(ShaderIds.PixelRows) : 360f;
            float height = Mathf.Max(1, Application.isPlaying ? GraphicsSettingsApplier.RenderHeight : Screen.height);   // 4K 下按 1080p 渲染再放大，着色器的屏幕高度是渲染高度
            float block = Mathf.Max(1f, Mathf.Round(height / Mathf.Max(1f, rows)));
            return _camera.fieldOfView * Mathf.Deg2Rad * block / height;
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float k = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return k * k * (3 - 2 * k);
        }

        private static Vector3 Direction(float azimuth, float elevation) =>
            Quaternion.Euler(-elevation, azimuth, 0) * Vector3.forward;
    }
}
