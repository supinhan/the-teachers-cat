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
        public static GroundSurfaceMotion Normal => default;

        public GroundSurfaceMotion(SurfaceType surfaceType, float speedMultiplier = 1f,
            float acceleration = 0f, float deceleration = 0f)
        {
            if (surfaceType != SurfaceType.Normal && surfaceType != SurfaceType.Ice && surfaceType != SurfaceType.Slow)
                throw new ArgumentOutOfRangeException(nameof(surfaceType), surfaceType, "[GroundSurfaceMotion] 未知表面类型。");
            Type = surfaceType;
            _speedMultiplier = Check(speedMultiplier, nameof(speedMultiplier));
            Acceleration = Check(acceleration, nameof(acceleration));
            Deceleration = Check(deceleration, nameof(deceleration));
            _configured = true;
        }

        private static float Check(float value, string name)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0)
                throw new ArgumentOutOfRangeException(name, value, "[GroundSurfaceMotion] 数值必须有限且不小于零；加减速为零表示瞬时响应。");
            return value;
        }
    }
}
