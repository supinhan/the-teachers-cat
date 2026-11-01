namespace TeachersCat.Core
{
    /// <summary>使用设备时钟的输入边沿；序号在队列整个生命周期内唯一。</summary>
    public readonly struct GameplayInputCommand
    {
        public readonly long Sequence;
        public readonly double Timestamp;
        public readonly GameplayInputCommandKind Kind;
        public readonly float Move;
        public readonly int Direction;
        public readonly bool JumpHeld, CrouchHeld;

        public GameplayInputCommand(long sequence, double timestamp, GameplayInputCommandKind kind, float move,
            bool jumpHeld = false, bool crouchHeld = false, int direction = 0)
        {
            Sequence = sequence;
            Timestamp = timestamp;
            Kind = kind;
            Move = move;
            Direction = direction;
            JumpHeld = jumpHeld;
            CrouchHeld = crouchHeld;
        }
    }
}
