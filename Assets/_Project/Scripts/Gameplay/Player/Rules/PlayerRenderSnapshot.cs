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
        public PlayerRenderSnapshot(PlayerRules rules) : this(rules.Facing, rules.IsGrounded, rules.IsJumping,
            rules.VerticalSpeed, rules.ActionInstanceId, rules.JumpPhase, rules.JumpElapsed, rules.JumpDuration) { }

        /// <summary>值类型快照入口，供显示适配与测试注入，不暴露可写规则对象。</summary>
        public PlayerRenderSnapshot(int facing, bool grounded, bool jumping, float verticalSpeed,
            long actionId, JumpPhase jumpPhase, float jumpElapsed, float jumpDuration)
        {
            Facing = facing; Grounded = grounded; Jumping = jumping;
            VerticalSpeed = verticalSpeed; ActionId = actionId; JumpPhase = jumpPhase;
            JumpElapsed = jumpElapsed; JumpDuration = jumpDuration;
        }
    }
}
