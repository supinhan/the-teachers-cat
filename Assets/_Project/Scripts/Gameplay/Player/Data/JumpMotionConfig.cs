using System;

namespace TeachersCat.Gameplay
{
    /// <summary>不可变单段跳跃参数；基础重力和初速由参考弹道推导，手感倍率另行改变实际轨迹。</summary>
    public class JumpMotionConfig
    {
        public JumpMotionConfig(float jumpHeight = 2f, float apexTime = 0.3651484f,
            float horizontalRange = 3.286335f, float airControlAcceleration = 30f,
            bool instantAirControl = true, float fallGravityMultiplier = 1f,
            float apexGravityMultiplier = 1f, float apexSpeedThreshold = .75f,
            float apexHangTime = 0f)
        {
            JumpHeight = Check(jumpHeight, nameof(jumpHeight));
            ApexTime = Check(apexTime, nameof(apexTime));
            HorizontalRange = Check(horizontalRange, nameof(horizontalRange), true);
            AirControlAcceleration = Check(airControlAcceleration, nameof(airControlAcceleration), true);
            InstantAirControl = instantAirControl;
            FallGravityMultiplier = Check(fallGravityMultiplier, nameof(fallGravityMultiplier));
            ApexGravityMultiplier = Check(apexGravityMultiplier, nameof(apexGravityMultiplier));
            if (ApexGravityMultiplier > 1f) throw new ArgumentOutOfRangeException(nameof(apexGravityMultiplier), "[JumpMotionConfig] 顶点减重倍率应大于零且不大于1。");
            ApexSpeedThreshold = Check(apexSpeedThreshold, nameof(apexSpeedThreshold), true);
            ApexHangTime = Check(apexHangTime, nameof(apexHangTime), true);
            Gravity = Check(2f * JumpHeight / (ApexTime * ApexTime), nameof(Gravity));
            JumpSpeed = Check(Gravity * ApexTime, nameof(JumpSpeed));
            HorizontalJumpSpeed = Check(HorizontalRange / (2f * ApexTime), nameof(HorizontalJumpSpeed), true);
        }

        public float JumpHeight { get; }
        public float ApexTime { get; }
        public float HorizontalRange { get; }
        /// <summary>非瞬时模式下空中水平速度的调整加速度，单位米每平方秒；零不调整。</summary>
        public float AirControlAcceleration { get; }
        public bool InstantAirControl { get; }
        /// <summary>普通下落重力倍率；冲刺专用下落不使用。</summary>
        public float FallGravityMultiplier { get; }
        public float ApexGravityMultiplier { get; }
        public float ApexSpeedThreshold { get; }
        public float ApexHangTime { get; }
        /// <summary>向下加速度的正值大小。</summary>
        public float Gravity { get; }
        public float JumpSpeed { get; }
        public float HorizontalJumpSpeed { get; }

        protected static float Check(float value, string name, bool allowZero = false)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f || (!allowZero && value == 0f))
                throw new ArgumentOutOfRangeException(name, value, "[JumpMotionConfig] 数值必须有限且" + (allowZero ? "不小于零。" : "大于零。"));
            return value;
        }
    }
}
