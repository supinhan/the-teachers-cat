using System;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 不可变表面运动参数。default 与 Normal 都是倍率 1、即时起停；
    /// 加/减速度单位为米/秒²，0 明确定义为瞬时响应，而非永不响应。
    /// 分类本身不隐式选择数值：冰面/慢地的数值必须由场景显式配置。
    /// </summary>
    public readonly struct GroundSurfaceMotion
    {
        private readonly bool _configured;
        private readonly float _speedMultiplier;
        public SurfaceType Type { get; }
        public float SpeedMultiplier => _configured ? _speedMultiplier : 1f;
        public float Acceleration { get; }
        public float Deceleration { get; }
        /// <summary>按反方向键时立刻转身，不经过减速（湿滑）。</summary>
        public bool InstantReverse { get; }
        public static GroundSurfaceMotion Normal => default;

        public GroundSurfaceMotion(SurfaceType surfaceType, float speedMultiplier = 1f,
            float acceleration = 0f, float deceleration = 0f, bool instantReverse = false)
        {
            if (surfaceType != SurfaceType.Normal && surfaceType != SurfaceType.Ice && surfaceType != SurfaceType.Slow && surfaceType != SurfaceType.Wet)
                throw new ArgumentOutOfRangeException(nameof(surfaceType), surfaceType, "[GroundSurfaceMotion] 未知表面类型。");
            Type = surfaceType;
            _speedMultiplier = Check(speedMultiplier, nameof(speedMultiplier));
            Acceleration = Check(acceleration, nameof(acceleration));
            Deceleration = Check(deceleration, nameof(deceleration));
            InstantReverse = instantReverse;
            _configured = true;
        }

        /// <summary>湿滑：起步与转身即时，只有松开方向键后按 deceleration 减速。</summary>
        public static GroundSurfaceMotion Wet(float deceleration) =>
            new(SurfaceType.Wet, 1f, 0f, deceleration, true);

        /// <summary>
        /// 满速松开方向键后向前多滑 slideDistance 米所需的减速度。
        /// 规则按末速度积分位移（每步少走约 v·dt/2），这里按固定步长补偿，使实际滑行距离等于策划值。
        /// </summary>
        public static float WetDeceleration(float walkSpeed, float slideDistance, float fixedDeltaTime)
        {
            if (walkSpeed <= 0 || slideDistance <= 0 || fixedDeltaTime <= 0)
                throw new ArgumentOutOfRangeException(nameof(slideDistance), "[GroundSurfaceMotion] 速度、滑行距离和步长必须大于零。");
            return walkSpeed * walkSpeed / (2 * (slideDistance + walkSpeed * fixedDeltaTime / 2));
        }

        private static float Check(float value, string name)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0)
                throw new ArgumentOutOfRangeException(name, value, "[GroundSurfaceMotion] 数值必须有限且不小于零；加减速为零表示瞬时响应。");
            return value;
        }
    }
}
