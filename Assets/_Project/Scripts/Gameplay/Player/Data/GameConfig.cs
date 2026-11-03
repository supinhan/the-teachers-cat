using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>可编辑的独立运动参数；章节装配时转换一次，规则不直接读取可变资产。</summary>
    [CreateAssetMenu(fileName = "GameConfig", menuName = "TeachersCat/Game Config")]
    public sealed class GameConfig : ScriptableObject
    {
        [SerializeField, Min(0f), Tooltip("地面行走速度，单位为米每秒。")] private float _walkSpeed = 4.5f;
        [Header("A跳基础配置（墙跳沿用A跳）")]
        [SerializeField, Min(.001f), Tooltip("基础参考跳高，单位为米；启用顶点减重后实际跳高可能增加。")] private float _jumpHeight = 2f;
        [SerializeField, Min(.001f), Tooltip("基础参考顶点时间，单位为秒；顶点减重会改变实际顶点时间。")] private float _apexTime = .3651484f;
        [SerializeField, Min(0f), Tooltip("完整基础跳跃的参考水平距离，单位为米。")] private float _horizontalRange = 3.286335f;
        [SerializeField, Min(0f), Tooltip("离开地面后仍可起跳的宽限时间，单位为秒。")] private float _coyoteTime = .1f;
        [SerializeField, Min(0f), Tooltip("落地前跳跃输入的保留时间，单位为秒。")] private float _jumpBufferTime = .12f;
        [SerializeField, Tooltip("A跳/墙跳空中有方向输入时立即切换水平速度；关闭则使用空中调整加速度。松键保持速度，冲刺不受影响。")] private bool _instantAirControl = true;
        [SerializeField, Min(0f), Tooltip("非瞬时模式空中水平调整加速度，米每平方秒；零表示不调整。目标速度沿用跳跃水平速度。")] private float _airControlAcceleration = 30f;
        [Header("跳跃手感：减重会改变跳高、滞空时间与参考距离")]
        [SerializeField, Min(.001f), Tooltip("下落重力倍率；1恢复对称重力，不用于冲刺专用下落。")] private float _fallGravityMultiplier = 1.6f;
        [SerializeField, Range(.001f, 1f), Tooltip("接近顶点时相对基础重力的倍率；1关闭减重。")] private float _apexGravityMultiplier = .4f;
        [SerializeField, Min(0f), Tooltip("进入顶点减重区的竖直速度绝对值，米每秒；0关闭。")] private float _apexSpeedThreshold = .75f;
        [SerializeField, Min(0f), Tooltip("每段A跳/墙跳顶点减重的最长时间，秒；0关闭，撞头取消。")] private float _apexHangTime = .08f;
        [SerializeField, Tooltip("允许真实脚部覆盖的微小边缘顶面支撑，含单向平台；不抬升、不吸附、不扩大脚部半径。")] private bool _edgeLandingTolerance = true;
        [Header("通用有限贴坡：仅延续已有连续坡面支撑")]
        [SerializeField] private bool _groundSnapEnabled = true;
        [SerializeField, Min(0f), Tooltip("单次运动可增加的最大下坡贴合距离，米；0关闭。不抬升，不跨间隙吸向下层。")] private float _groundSnapDistance = .15f;
        [SerializeField, Range(0f, 89f), Tooltip("允许贴坡的最大角度，仍受控制器Slope Limit限制。")] private float _groundSnapMaxAngle = 60f;
        [SerializeField, Min(.001f), Tooltip("路径碰撞细分的最大步长，单位为米。")] private float _maxPathStep = .1f;
        [SerializeField, Min(0f), Tooltip("初始化和重置时的接地探测距离，单位为米。")] private float _groundProbeDistance = .08f;
        [SerializeField, Tooltip("工作策略：空中无二段跳资格时，新的跳跃按下可在缓冲期限内等待落地后触发 A。")] private bool _bufferUnavailableAirJump = true;
        [Header("高级动作调参：工作数值，不代表正式解锁安排")]
        [SerializeField, Min(.001f), Tooltip("同向双击的最大输入间隔，单位为秒。")] private float _doubleTapWindow = .25f;
        [SerializeField, Min(.001f), Tooltip("冲刺速度，单位为米每秒。")] private float _dashSpeed = 10f;
        [SerializeField, Min(.001f), Tooltip("冲刺持续时间，单位为秒。")] private float _dashDuration = .2f;
        [SerializeField, Min(0f), Tooltip("球形态移动速度，单位为米每秒。")] private float _ballSpeed = 4.5f;
        [SerializeField, Min(.001f), Tooltip("进入待机伸展前的等待时间，单位为秒。")] private float _idleStretchDelay = 5f;
        [SerializeField, Min(.001f), Tooltip("曲线路径细分允许的最大弦中点误差，单位为米。")] private float _maxPathChordError = .01f;
        [SerializeField, Range(.001f, 1f), Tooltip("有效墙面法线判定阈值，范围为大于零至1。")] private float _wallNormalThreshold = .5f;

        [Header("B跳独立配置")]

        [SerializeField] private JumpSettings _bJump = new JumpSettings();

        private static float ResolveNumber(string text, float inherited, string field)
        {
            if (string.IsNullOrWhiteSpace(text)) return inherited;
            if (!float.TryParse(text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float value) ||
                float.IsNaN(value) || float.IsInfinity(value))
                throw new System.ArgumentException("[GameConfig] B跳 " + field + " 必须留空或填写有限数字（小数点使用.）。");
            return value;
        }

        private static bool ResolveBool(string text, bool inherited)
        {
            if (string.IsNullOrWhiteSpace(text)) return inherited;
            if (!bool.TryParse(text.Trim(), out bool value))
                throw new System.ArgumentException("[GameConfig] B跳 InstantAirControl 必须留空或填写true/false。");
            return value;
        }

        [System.Serializable]
        private sealed class JumpSettings
        {
            [Tooltip("留空继承A跳；填写数字覆盖，0是实际数值。")] public string JumpHeight = "";
            public string ApexTime = "";
            public string HorizontalRange = "";
            [Tooltip("留空继承A跳；填写true或false。")] public string InstantAirControl = "";
            public string AirControlAcceleration = "";
            public string FallGravityMultiplier = "";
            public string ApexGravityMultiplier = "";
            public string ApexSpeedThreshold = "";
            public string ApexHangTime = "";

            public JumpMotionConfig Create(JumpMotionConfig a) => new JumpMotionConfig(
                jumpHeight: ResolveNumber(JumpHeight, a.JumpHeight, nameof(JumpHeight)),
                apexTime: ResolveNumber(ApexTime, a.ApexTime, nameof(ApexTime)),
                horizontalRange: ResolveNumber(HorizontalRange, a.HorizontalRange, nameof(HorizontalRange)),
                instantAirControl: ResolveBool(InstantAirControl, a.InstantAirControl),
                airControlAcceleration: ResolveNumber(AirControlAcceleration, a.AirControlAcceleration, nameof(AirControlAcceleration)),
                fallGravityMultiplier: ResolveNumber(FallGravityMultiplier, a.FallGravityMultiplier, nameof(FallGravityMultiplier)),
                apexGravityMultiplier: ResolveNumber(ApexGravityMultiplier, a.ApexGravityMultiplier, nameof(ApexGravityMultiplier)),
                apexSpeedThreshold: ResolveNumber(ApexSpeedThreshold, a.ApexSpeedThreshold, nameof(ApexSpeedThreshold)),
                apexHangTime: ResolveNumber(ApexHangTime, a.ApexHangTime, nameof(ApexHangTime)));
        }

        public PlayerMotionConfig CreateMotionConfig()
        {
            var a = CreateWithB(null);
            return CreateWithB(_bJump.Create(a));
        }

        private PlayerMotionConfig CreateWithB(JumpMotionConfig b) => new PlayerMotionConfig(
            walkSpeed: _walkSpeed, jumpHeight: _jumpHeight, apexTime: _apexTime,
            horizontalRange: _horizontalRange, coyoteTime: _coyoteTime, jumpBufferTime: _jumpBufferTime,
            maxPathStep: _maxPathStep, groundProbeDistance: _groundProbeDistance,
            doubleTapWindow: _doubleTapWindow, dashSpeed: _dashSpeed, dashDuration: _dashDuration,
            ballSpeed: _ballSpeed, idleStretchDelay: _idleStretchDelay,
            maxPathChordError: _maxPathChordError, wallNormalThreshold: _wallNormalThreshold,
            bufferUnavailableAirJump: _bufferUnavailableAirJump, airControlAcceleration: _airControlAcceleration, instantAirControl: _instantAirControl,
            fallGravityMultiplier: _fallGravityMultiplier, apexGravityMultiplier: _apexGravityMultiplier,
            apexSpeedThreshold: _apexSpeedThreshold, apexHangTime: _apexHangTime, edgeLandingTolerance: _edgeLandingTolerance,
            bJump: b, groundSnapEnabled: _groundSnapEnabled,
            groundSnapDistance: _groundSnapDistance, groundSnapMaxAngle: _groundSnapMaxAngle);
    }
}
