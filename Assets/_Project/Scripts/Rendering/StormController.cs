using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 暴雨与闪光：按 StormCurve 写雨量，落雷（Strike）时写闪光强度和位置，远处偶尔自己打闪。
    /// 画面由 StormRainFeature 绘制；场景里没有启用的 StormController 时不画。
    /// </summary>
    [ExecuteAlways]
    public sealed class StormController : MonoBehaviour
    {
        public static StormController Active { get; private set; }

        [SerializeField, Tooltip("远处打闪的间隔（秒）")] private Vector2 _farFlashEvery = new(9, 20);
        [SerializeField, Range(0, 1), Tooltip("远处打闪的亮度")] private float _farFlash = .3f;
        [SerializeField, Range(0, 1), Tooltip("落雷闪光的亮度（11-07 测试反馈：原来 1，晃眼睛）")] private float _strikeFlash = .5f;
        [SerializeField] private Color _haze = new(.16f, .2f, .27f, 1);
        [SerializeField, Min(1), Tooltip("镜头到猫所在平面的距离（米，PathOrbitCamera 放大倍率 2 时）：雨幕的前后按它分")] private float _catDistance = 38;
        [SerializeField, Min(1), Tooltip("镜头前多远（米）开始分层变淡")] private float _planeDistance = 24;
        [SerializeField, Min(1), Tooltip("分层一直淡到多远（米）")] private float _planeRange = 70;
        [SerializeField, Range(0, 1), Tooltip("最远一层混入雾色的比例")] private float _planeHaze = .62f;
        [SerializeField, Range(0, 1), Tooltip("暗部偏冷、亮部偏暖的强度")] private float _splitTone = .45f;

        /// <summary>当前雨量，0 到 1。</summary>
        public float Rain { get; private set; }
        /// <summary>远处自己打闪的那一刻（运行时）。</summary>
        public event System.Action FarFlashed;

        private float _sinceStrike = float.MaxValue;
        private Vector3 _strike;
        private float _sinceFar = float.MaxValue, _nextFar;

        private void OnEnable()
        {
            Active = this;
            _nextFar = _farFlashEvery.x;
            Update();   // 编辑模式不一定马上跑 Update，先把全局参数写上
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
            Shader.SetGlobalVector(ShaderIds.StormFlash, Vector4.zero);
        }

        /// <summary>落雷：闪光从 position 向两边衰减，雨丝和场景都被照亮。</summary>
        public void Strike(Vector3 position)
        {
            _strike = position;
            _sinceStrike = 0;
        }

        private void Update()
        {
            float time = Application.isPlaying ? Time.time : 40;   // 编辑模式固定一个中等雨量，便于看画面
            float dt = Application.isPlaying ? Time.deltaTime : 0;
            _sinceStrike += dt;
            _sinceFar += dt;
            if (Application.isPlaying && _sinceFar > _nextFar + Envelope.Length)
            {
                _sinceFar = 0;
                FarFlashed?.Invoke();
                _nextFar = Random.Range(_farFlashEvery.x, _farFlashEvery.y);
            }

            Rain = StormCurve.Rain(time);
            Shader.SetGlobalVector(ShaderIds.Storm, new Vector4(Rain, 0, time, _catDistance));
            Shader.SetGlobalVector(ShaderIds.StormFlash, new Vector4(Envelope.At(_sinceStrike) * _strikeFlash, _strike.x, _strike.z, Envelope.At(_sinceFar) * _farFlash));
            Shader.SetGlobalColor(ShaderIds.StormHaze, _haze);
            Shader.SetGlobalVector(ShaderIds.StormPlanes, new Vector4(_planeDistance, _planeRange, _planeHaze, _splitTone));
        }

        // 一次闪光：亮、暗一下、再亮、拖尾
        private static class Envelope
        {
            public const float Length = .9f;

            public static float At(float t)
            {
                if (t < 0 || t > Length) return 0;
                if (t < .06f) return 1;
                if (t < .13f) return .2f;
                if (t < .2f) return .8f;
                return .8f * Mathf.Exp(-(t - .2f) * 7);
            }
        }
    }
}
