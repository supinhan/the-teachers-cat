using System;

namespace TeachersCat.Gameplay
{
    /// <summary>机关加速滑行参数；与普通短冲、A/B跳配置独立。</summary>
    public sealed class AccelerationMotionConfig
    {
        public float TargetSpeed { get; }
        public float Acceleration { get; }
        public float MaxDuration { get; }

        public AccelerationMotionConfig(float targetSpeed = 20f, float acceleration = 30f, float maxDuration = 5f)
        {
            TargetSpeed = Positive(targetSpeed, nameof(targetSpeed));
            Acceleration = Positive(acceleration, nameof(acceleration));
            MaxDuration = Positive(maxDuration, nameof(maxDuration));
        }

        private static float Positive(float value, string name)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0)
                throw new ArgumentOutOfRangeException(name, "[AccelerationMotionConfig] 参数必须为大于零的有限数值。");
            return value;
        }
    }
}
