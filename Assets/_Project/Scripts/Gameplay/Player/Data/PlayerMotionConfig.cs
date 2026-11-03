using System;

namespace TeachersCat.Gameplay
{
    /// <summary>不可变运动参数；继承 A 跳参数，并持有独立 B 跳配置。</summary>
    public sealed class PlayerMotionConfig : JumpMotionConfig
    {
        public static PlayerMotionConfig Default { get; } = new PlayerMotionConfig();

        public PlayerMotionConfig(float walkSpeed = 4.5f, float jumpHeight = 2f,
            float apexTime = 0.3651484f, float horizontalRange = 3.286335f,
            float coyoteTime = .1f, float jumpBufferTime = .12f,
            float maxPathStep = .1f, float groundProbeDistance = .08f,
            float doubleTapWindow = .25f, float dashSpeed = 10f, float dashDuration = .2f,
            float ballSpeed = 4.5f, float idleStretchDelay = 5f,
            float maxPathChordError = .01f, float wallNormalThreshold = .5f,
            bool bufferUnavailableAirJump = true, float airControlAcceleration = 30f, bool instantAirControl = true,
            float fallGravityMultiplier = 1f, float apexGravityMultiplier = 1f,
            float apexSpeedThreshold = .75f, float apexHangTime = 0f, bool edgeLandingTolerance = true,
            JumpMotionConfig bJump = null, bool groundSnapEnabled = true,
            float groundSnapDistance = .15f, float groundSnapMaxAngle = 60f)
            : base(jumpHeight, apexTime, horizontalRange, airControlAcceleration, instantAirControl,
                fallGravityMultiplier, apexGravityMultiplier, apexSpeedThreshold, apexHangTime)
        {
            BJump = bJump ?? this;
            GroundSnapEnabled = groundSnapEnabled;
            GroundSnapDistance = Check(groundSnapDistance, nameof(groundSnapDistance), true);
            GroundSnapMaxAngle = Check(groundSnapMaxAngle, nameof(groundSnapMaxAngle), true);
            if (GroundSnapMaxAngle >= 90f) throw new ArgumentOutOfRangeException(nameof(groundSnapMaxAngle), "[PlayerMotionConfig] 贴坡角度必须小于90度。");
            BufferUnavailableAirJump = bufferUnavailableAirJump;
            EdgeLandingTolerance = edgeLandingTolerance;
            WalkSpeed = Check(walkSpeed, nameof(walkSpeed), true);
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
        }

        /// <summary>工作策略：空中不能触发 B 的新按下，是否保留为落地 A 缓冲。</summary>
        public bool BufferUnavailableAirJump { get; }
        /// <summary>B 跳参数；未指定时使用 A 跳的完整参数，指定后使用独立配置。</summary>
        public JumpMotionConfig BJump { get; }
        public float WalkSpeed { get; }
        public float CoyoteTime { get; }
        public float JumpBufferTime { get; }
        /// <summary>只补充真实脚部覆盖范围内的顶面支撑，不增加跳高或吸附。</summary>
        public bool EdgeLandingTolerance { get; }
        public bool GroundSnapEnabled { get; }
        /// <summary>单次Move有限贴坡的最大额外下降距离，零关闭。</summary>
        public float GroundSnapDistance { get; }
        /// <summary>仍受CharacterController坡度限制约束。</summary>
        public float GroundSnapMaxAngle { get; }
        public float MaxPathStep { get; }
        public float GroundProbeDistance { get; }
        public float DoubleTapWindow { get; }
        public float DashSpeed { get; }
        public float DashDuration { get; }
        public float BallSpeed { get; }
        public float IdleStretchDelay { get; }
        public float MaxPathChordError { get; }
        public float WallNormalThreshold { get; }
    }
}
