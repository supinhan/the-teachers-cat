namespace TeachersCat.Gameplay
{
    public enum PlayerPresentationEventKind
    {
        JumpStarted, WallJumpStarted, WallRefreshed, Landed, DashStarted, DashEnded, IdleStretchStarted
    }

    /// <summary>按模拟顺序同步交付的一次性表现消息；序号用于去重，动作编号用于关联，不驱动规则。</summary>
    public readonly struct PlayerPresentationEvent
    {
        public readonly long Sequence, ActionId;
        public readonly PlayerPresentationEventKind Kind;
        public PlayerPresentationEvent(long sequence, long actionId, PlayerPresentationEventKind kind)
        {
            Sequence = sequence; ActionId = actionId; Kind = kind;
        }
    }
}
