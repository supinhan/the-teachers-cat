using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 静态像素阴影的场景数据：烘焙图集与烘焙所用的两组光源方向，并把它们设为全局着色参数。
    /// 图集为单通道，每个纹素对应表面上的一个美术像素（1/32 米）：最高位为光源方向 A（如傍晚）下是否受光，
    /// 低 7 位为光源由 A 转向 B 的过程中该像素进出影子的时刻（0–126 对应 Blend 0–1，127 表示全程不变）。
    /// 运行时按 Blend 读取，影子随光源转动逐像素扫过，不做任何阴影计算。图集由编辑器在几何或光源方向改变后自动重新烘焙。
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(-100)]
    public sealed class StaticShadowBake : MonoBehaviour
    {
        [Tooltip("指向光源的方向 A（世界坐标）。为零时取场景太阳光")]
        [SerializeField] private Vector3 _toLightA;
        [Tooltip("指向光源的方向 B；为零时与 A 相同")]
        [SerializeField] private Vector3 _toLightB;
        [Tooltip("影子中的像素变为受光时的比例与色调")]
        [SerializeField] private Color _shadowColor = new(.55f, .55f, .58f, 1f);
        [Tooltip("影子扫动前沿的碎点范围：各像素翻转时刻与随机时刻的混合比例。0 为整齐扫过，1 为整片随机")]
        [SerializeField, Range(0, 1)] private float _ditherSpread = .25f;
        [Tooltip("光源由 A 转向 B 的进度：0 为 A，1 为 B")]
        [SerializeField, Range(0, 1)] private float _blend;

        [Header("烘焙结果（由编辑器写入）")]
        [SerializeField] private Texture2D _atlas;
        [SerializeField] private string _bakedHash = "";

        public Texture2D Atlas => _atlas;
        public string BakedHash => _bakedHash;
        public float Blend => _blend;
        public Color ShadowColor => _shadowColor;

        public Vector3 ToLightA => Resolve(_toLightA);
        public Vector3 ToLightB => _toLightB.sqrMagnitude > 1e-6f ? _toLightB.normalized : ToLightA;
        /// <summary>当前的指向光源方向，供动态物体的阴影探测。</summary>
        public Vector3 CurrentToLight => ToLightAt(_blend);

        /// <summary>
        /// 由 A 转向 B 过程中 t 时刻的指向光源方向：方位角（取最短方向）与仰角分别线性插值，
        /// 与天空控制器转动方向光的方式一致，烘焙得到的进出影子时刻因此与画面上的光源同步。
        /// </summary>
        public Vector3 ToLightAt(float t)
        {
            Vector3 a = ToLightA, b = ToLightB;
            float yawA = Mathf.Atan2(a.x, a.z) * Mathf.Rad2Deg, yawB = Mathf.Atan2(b.x, b.z) * Mathf.Rad2Deg;
            float pitchA = Mathf.Asin(Mathf.Clamp(a.y, -1f, 1f)) * Mathf.Rad2Deg, pitchB = Mathf.Asin(Mathf.Clamp(b.y, -1f, 1f)) * Mathf.Rad2Deg;
            float yaw = yawA + Mathf.DeltaAngle(yawA, yawB) * t;
            float pitch = Mathf.Lerp(pitchA, pitchB, t);
            return Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
        }

        /// <summary>由天空控制器每帧调用；方向变化时编辑器会自动重新烘焙。</summary>
        public void SetLightDirections(Vector3 toLightA, Vector3 toLightB)
        {
            _toLightA = toLightA.normalized;
            _toLightB = toLightB.normalized;
        }

        public void SetBlend(float blend)
        {
            _blend = Mathf.Clamp01(blend);
            Apply();
        }

        public void SetShadowColor(Color color)
        {
            _shadowColor = color;
            Shader.SetGlobalColor(ShaderIds.ShadowColor, _shadowColor);
        }

        /// <summary>由编辑器烘焙器写入结果。</summary>
        public void SetBakeResult(Texture2D atlas, string hash)
        {
            _atlas = atlas;
            _bakedHash = hash;
            Apply();
        }

        private void OnEnable() => Apply();

        private void OnValidate() => Apply();

        private void OnDisable()
        {
            Shader.SetGlobalVector(ShaderIds.StaticShadowParams, Vector4.zero);
        }

        private void Apply()
        {
            Shader.SetGlobalTexture(ShaderIds.StaticShadowAtlas, _atlas ? _atlas : Texture2D.whiteTexture);
            Shader.SetGlobalVector(ShaderIds.StaticShadowParams, new Vector4(_atlas ? 1 : 0, _blend, _ditherSpread, 0));
            Shader.SetGlobalColor(ShaderIds.ShadowColor, _shadowColor);
        }

        private static Vector3 Resolve(Vector3 toLight)
        {
            if (toLight.sqrMagnitude > 1e-6f) return toLight.normalized;
            Light sun = RenderSettings.sun;
            return sun ? -sun.transform.forward : Vector3.up;
        }
    }
}
