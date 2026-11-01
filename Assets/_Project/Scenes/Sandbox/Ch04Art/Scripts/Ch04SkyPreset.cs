using System;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>天空试验的一套时段预设（傍晚或夜晚），由 Ch04SkyController 按时间参数插值。</summary>
    [Serializable]
    public sealed class Ch04SkyPreset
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

        public static Ch04SkyPreset Dusk() => new()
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
        };

        public static Ch04SkyPreset Night() => new()
        {
            _zenith = new Color(0.03f, 0.04f, 0.10f),
            _horizon = new Color(0.16f, 0.20f, 0.32f),
            _abyss = new Color(0.06f, 0.07f, 0.14f),
            _sunGlow = new Color(1.00f, 0.55f, 0.25f, 0f),
            _stars = 1f,
            _lightColor = new Color(0.62f, 0.72f, 0.95f),
            _lightIntensity = 0.45f,
            _ambientSky = new Color(0.16f, 0.19f, 0.30f),
            _ambientEquator = new Color(0.13f, 0.15f, 0.24f),
            _ambientGround = new Color(0.05f, 0.05f, 0.09f),
            _fogColor = new Color(0.12f, 0.15f, 0.25f),
            _fogDensity = 0.004f,
            _flareIntensity = 0f,
        };
    }
}
