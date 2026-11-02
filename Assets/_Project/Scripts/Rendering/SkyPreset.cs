using System;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>天空的一套时段预设（傍晚或夜晚），由 SkyController 按时间参数插值。</summary>
    [Serializable]
    public sealed class SkyPreset
    {
        [Header("天空")]
        [SerializeField] private Color _zenith;
        [SerializeField] private Color _horizon;
        [Tooltip("地平线以下的云海")]
        [SerializeField] private Color _abyss;
        [Tooltip("a 为夕阳光晕强度")]
        [SerializeField] private Color _sunGlow;
        [SerializeField, Range(0, 1)] private float _stars;

        [Header("方向光与环境光")]
        [SerializeField] private Color _lightColor;
        [SerializeField, Min(0)] private float _lightIntensity;
        [SerializeField] private Color _ambientSky;
        [SerializeField] private Color _ambientEquator;
        [SerializeField] private Color _ambientGround;

        [Header("雾与眩光")]
        [SerializeField] private Color _fogColor;
        [SerializeField, Range(0, 0.05f)] private float _fogDensity;
        [SerializeField, Min(0)] private float _flareIntensity;
        [Tooltip("本预设所有颜色的饱和度：1 为原色，0 为灰度")]
        [SerializeField, Range(0, 1)] private float _saturation = 1f;

        public Color Zenith => _zenith;
        public Color Horizon => _horizon;
        public Color Abyss => _abyss;
        public Color SunGlow => _sunGlow;
        public float Stars => _stars;
        public Color LightColor => _lightColor;
        public float LightIntensity => _lightIntensity;
        public Color AmbientSky => _ambientSky;
        public Color AmbientEquator => _ambientEquator;
        public Color AmbientGround => _ambientGround;
        public Color FogColor => _fogColor;
        public float FogDensity => _fogDensity;
        public float FlareIntensity => _flareIntensity;
        public float Saturation => _saturation;

        public static SkyPreset Dusk() => new()
        {
            _zenith = new Color(0.20f, 0.22f, 0.45f),
            _horizon = new Color(1.00f, 0.62f, 0.38f),
            _abyss = new Color(0.55f, 0.40f, 0.55f),
            _sunGlow = new Color(1.00f, 0.55f, 0.25f, 1f),
            _stars = 0f,
            _lightColor = new Color(1.00f, 0.70f, 0.45f),
            _lightIntensity = 1.3f,
            _ambientSky = new Color(0.55f, 0.45f, 0.60f),
            _ambientEquator = new Color(0.70f, 0.50f, 0.45f),
            _ambientGround = new Color(0.30f, 0.25f, 0.35f),
            _fogColor = new Color(0.85f, 0.55f, 0.50f),
            _fogDensity = 0.004f,
            _flareIntensity = 1f,
            _saturation = 0.4f,
        };

        public static SkyPreset Night() => new()
        {
            // 色相取自夜色参考：靛蓝天顶、长春花蓝地平线、薰衣草色下沿，饱和度降到六成
            _zenith = new Color(0.09f, 0.10f, 0.40f),
            _horizon = new Color(0.42f, 0.55f, 0.92f),
            _abyss = new Color(0.70f, 0.62f, 0.88f),
            _sunGlow = new Color(0.75f, 0.85f, 1.00f, 0f),
            _stars = 1f,
            _lightColor = new Color(0.66f, 0.72f, 1.00f),
            _lightIntensity = 0.5f,
            _ambientSky = new Color(0.30f, 0.35f, 0.72f),
            _ambientEquator = new Color(0.36f, 0.40f, 0.74f),
            _ambientGround = new Color(0.16f, 0.16f, 0.36f),
            _fogColor = new Color(0.30f, 0.38f, 0.75f),
            _fogDensity = 0.004f,
            _flareIntensity = 0f,
            _saturation = 0.6f,
        };
    }
}
