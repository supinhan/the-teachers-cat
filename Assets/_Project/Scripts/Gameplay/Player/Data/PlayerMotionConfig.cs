using System;

namespace TeachersCat.Gameplay
{
    /// <summary>不可变的独立运动参数；弹道数值由高度、到达顶点时间和水平距离推导。</summary>
    public sealed class PlayerMotionConfig
    {
        public static PlayerMotionConfig Default { get; } = new PlayerMotionConfig();

        public PlayerMotionConfig(float walkSpeed = 4.5f, float jumpHeight = 2f,
            float apexTime = 0.3651484f, float horizontalRange = 3.286335f,
            float coyoteTime = .1f, float jumpBufferTime = .12f,
            float maxPathStep = .1f, float groundProbeDistance = .08f,
            float doubleTapWindow = .25f, float dashSpeed = 10f, float dashDuration = .2f,
            float ballSpeed = 4.5f, float idleStretchDelay = 5f,
            float maxPathChordError = .01f, float wallNormalThreshold = .5f,
            bool bufferUnavailableAirJump = true, float airControlAcceleration = 30f, bool instantAirControl = true)
        {
            BufferUnavailableAirJump = bufferUnavailableAirJump;
            AirControlAcceleration = Check(airControlAcceleration, nameof(airControlAcceleration), true);
            InstantAirControl = instantAirControl;
            WalkSpeed = Check(walkSpeed, nameof(walkSpeed), true);
            JumpHeight = Check(jumpHeight, nameof(jumpHeight));
            ApexTime = Check(apexTime, nameof(apexTime));
            HorizontalRange = Check(horizontalRange, nameof(horizontalRange), true);
            CoyoteTime = Check(coyoteTime, nameof(coyoteTime), true);
            JumpBufferTime = Check(jumpBufferTime, nameof(jumpBufferTime), true);
            MaxPathStep = Check(maxPathStep, nameof(maxPathStep));
            GroundProbeDistance = Check(groundProbeDistance, nameof(groundProbeDistance), true);
            DoubleTapWindow = Check(doubleTapWindow, nameof(doubleTapWindow));
            DashSpeed = Check(dashSpeed, nameof(dashSpeed));
            DashDuration = Check(dashDuration, nameof(dashDuration));
            BallSpeed = Check(ballSpeed, nameof(ballSpeed), true);
            IdleStretchDelay = Check(idleStretchDelay, nameof(idleStretchDelay));
            MaxPathChordError = Check(maxPathChordError, nameof(maxPathChordError));
            WallNormalThreshold = Check(wallNormalThreshold, nameof(wallNormalThreshold));
            if (WallNormalThreshold > 1f) throw new ArgumentOutOfRangeException(nameof(wallNormalThreshold), "[PlayerMotionConfig] 墙面法线阈值不得大于1。");
            Gravity = Check(2f * JumpHeight / (ApexTime * ApexTime), nameof(Gravity));
            JumpSpeed = Check(Gravity * ApexTime, nameof(JumpSpeed));
            HorizontalJumpSpeed = Check(HorizontalRange / (2f * ApexTime), nameof(HorizontalJumpSpeed), true);
        }

        /// <summary>工作策略：空中不能触发 B 的新按下，是否保留为落地 A 缓冲。</summary>
        public bool BufferUnavailableAirJump { get; }
        public float WalkSpeed { get; }
        public float JumpHeight { get; }
        public float ApexTime { get; }
        public float HorizontalRange { get; }
        public float CoyoteTime { get; }
        public float JumpBufferTime { get; }
        /// <summary>非瞬时模式下空中水平速度的调整加速度，单位米每平方秒；零不调整。</summary>
        public float AirControlAcceleration { get; }
        public bool InstantAirControl { get; }
        public float MaxPathStep { get; }
        public float GroundProbeDistance { get; }
        public float DoubleTapWindow { get; }
        public float DashSpeed { get; }
        public float DashDuration { get; }
        public float BallSpeed { get; }
        public float IdleStretchDelay { get; }
        public float MaxPathChordError { get; }
        public float WallNormalThreshold { get; }
        /// <summary>向下加速度的正值大小。</summary>
        public float Gravity { get; }
        public float JumpSpeed { get; }
        public float HorizontalJumpSpeed { get; }

        private static float Check(float value, string name, bool allowZero = false)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f || (!allowZero && value == 0f))
                throw new ArgumentOutOfRangeException(name, value, "[PlayerMotionConfig] 数值必须有限且" + (allowZero ? "不小于零。" : "大于零。"));
            return value;
        }
    }
}
