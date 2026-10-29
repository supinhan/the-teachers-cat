namespace TeachersCat.Gameplay
{
    /// <summary>显示层只读持续事实，不暴露可写规则状态。</summary>
    public readonly struct PlayerRenderSnapshot
    {
        public readonly int Facing;
        public readonly bool Grounded, Jumping;
        public readonly float VerticalSpeed;
        public readonly long ActionId;
        public PlayerRenderSnapshot(PlayerRules rules)
        {
            Facing = rules.Facing; Grounded = rules.IsGrounded; Jumping = rules.IsJumping;
            VerticalSpeed = rules.VerticalSpeed; ActionId = rules.ActionInstanceId;
        }
    }
}
