namespace TeachersCat.Gameplay
{
    /// <summary>显示层只读持续事实，不暴露可写规则状态。</summary>
    public readonly struct PlayerRenderSnapshot
    {
        public readonly int Facing;
        public readonly bool Grounded, Jumping;
        public readonly float VerticalSpeed;
        public readonly long ActionId;
        public readonly JumpPhase JumpPhase;
        public readonly float JumpElapsed, JumpDuration;
        public readonly bool WallJumpArmed;
        public readonly bool DashActive, DashAirborne, DashFall, DashBlocked;
        public readonly float DashElapsed, DashRemaining;
        public readonly bool IdleStretchActive;
        public readonly float IdleElapsed;
        public readonly long IdleStretchActionId;
        public readonly float GroundSpeed;
        public readonly SurfaceType SurfaceType;
        public readonly bool Stunned;
        /// <summary>加速触发区或圆环 / 输入轨道驱动中。</summary>
        public readonly bool Accelerating;
        /// <summary>圆环 / 输入轨道驱动中（同时 Accelerating 为真）。</summary>
        public readonly bool OnRail;
        public PlayerRenderSnapshot(PlayerRules rules) : this(rules.Facing, rules.IsGrounded, rules.IsJumping,
            rules.VerticalSpeed, rules.ActionInstanceId, rules.JumpPhase, rules.JumpElapsed, rules.JumpDuration, rules.WallJumpArmed,
            rules.DashActive, rules.DashAirborne, rules.DashFall, rules.DashBlocked, rules.DashElapsed, rules.DashRemaining,
            rules.IdleStretchActive, rules.IdleElapsed, rules.IdleStretchActionId, rules.GroundSpeed, rules.SurfaceType, rules.StunActive,
            rules.AccelerationActive || rules.RailMotionActive, rules.RailMotionActive) { }

        /// <summary>值类型快照入口，供显示适配与测试注入，不暴露可写规则对象。</summary>
        public PlayerRenderSnapshot(int facing, bool grounded, bool jumping, float verticalSpeed,
            long actionId, JumpPhase jumpPhase, float jumpElapsed, float jumpDuration, bool wallJumpArmed = false,
            bool dashActive = false, bool dashAirborne = false, bool dashFall = false, bool dashBlocked = false,
            float dashElapsed = 0, float dashRemaining = 0, bool idleStretchActive = false,
            float idleElapsed = 0, long idleStretchActionId = 0, float groundSpeed = 0,
            SurfaceType surfaceType = TeachersCat.Gameplay.SurfaceType.Normal, bool stunned = false, bool accelerating = false, bool onRail = false)
        {
            Facing = facing; Grounded = grounded; Jumping = jumping;
            VerticalSpeed = verticalSpeed; ActionId = actionId; JumpPhase = jumpPhase;
            JumpElapsed = jumpElapsed; JumpDuration = jumpDuration;
            WallJumpArmed = wallJumpArmed;
            DashActive = dashActive; DashAirborne = dashAirborne; DashFall = dashFall; DashBlocked = dashBlocked;
            DashElapsed = dashElapsed; DashRemaining = dashRemaining;
            IdleStretchActive = idleStretchActive; IdleElapsed = idleElapsed;
            IdleStretchActionId = idleStretchActionId;
            GroundSpeed = groundSpeed; SurfaceType = surfaceType; Stunned = stunned; Accelerating = accelerating; OnRail = onRail;
        }
    }
}
