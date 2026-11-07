using System;

namespace TeachersCat.Core
{
    /// <summary>
    /// 单生产者、单消费者队列，构造后不再分配内存。按住状态属性表示最新观测状态，
    /// 而非消费者模拟边界时的历史状态。
    /// 溢出时丢弃存在歧义的历史，只发出重置命令，不凭空生成按下事件。
    /// </summary>
    public sealed class InputCommandQueue
    {
        private readonly GameplayInputCommand[] _commands;
        private int _head;
        private int _count;
        private long _sequence;
        private double _lastTimestamp = double.NegativeInfinity;

        public InputCommandQueue(int capacity = 128)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity), "[InputCommandQueue] 队列容量必须至少为 1。");
            _commands = new GameplayInputCommand[capacity];
        }

        public int Count => _count;
        public int Capacity => _commands.Length;
        public long OverflowCount { get; private set; }
        public float Move { get; private set; }
        public bool JumpHeld { get; private set; }
        public bool CrouchHeld { get; private set; }
        public bool GameplayEnabled { get; private set; } = true;

        public void RecordMove(float move, double timestamp)
        {
            move = move > 0f ? 1f : move < 0f ? -1f : 0f;
            if (Move == move) return;
            Move = move;
            Record(GameplayInputCommandKind.MoveChanged, timestamp);
        }

        public void RecordJump(bool held, double timestamp)
        {
            if (JumpHeld == held) return;
            JumpHeld = held;
            Record(held ? GameplayInputCommandKind.JumpPressed : GameplayInputCommandKind.JumpReleased, timestamp);
        }

        public void RecordCrouch(bool held, double timestamp)
        {
            if (CrouchHeld == held) return;
            CrouchHeld = held;
            Record(held ? GameplayInputCommandKind.CrouchPressed : GameplayInputCommandKind.CrouchReleased, timestamp);
        }

        /// <summary>丢弃历史并同步按住状态，不合成任何按下事件。</summary>
        public void ClearGameplayState(double timestamp, float move, bool jumpHeld, bool crouchHeld)
        {
            Move = move > 0f ? 1f : move < 0f ? -1f : 0f;
            JumpHeld = jumpHeld;
            CrouchHeld = crouchHeld;
            _head = 0;
            _count = 0;
            Append(GameplayInputCommandKind.Reset, timestamp);
        }

        public void SetGameplayEnabled(bool enabled, double timestamp)
        {
            if (GameplayEnabled == enabled) return;
            GameplayEnabled = enabled;
            ClearGameplayState(timestamp, Move, JumpHeld, CrouchHeld);
        }

        public bool TryDequeue(out GameplayInputCommand command)
        {
            if (_count == 0)
            {
                command = default;
                return false;
            }
            command = _commands[_head];
            _head = (_head + 1) % Capacity;
            --_count;
            return true;
        }

        /// <summary>时间边界包含端点；未来的队首命令继续留在队列中。非数值时间戳不消费任何命令。</summary>
        public bool TryDequeueThrough(double timestamp, out GameplayInputCommand command)
        {
            if (_count == 0 || !(_commands[_head].Timestamp <= timestamp))
            {
                command = default;
                return false;
            }
            return TryDequeue(out command);
        }

        /// <summary>独立方向边沿用于手势，不改变合成移动轴。</summary>
        public void RecordDirection(int direction, bool pressed, double timestamp)
        {
            if (direction != -1 && direction != 1) throw new ArgumentOutOfRangeException(nameof(direction));
            Record(pressed ? GameplayInputCommandKind.DirectionPressed : GameplayInputCommandKind.DirectionReleased, timestamp, direction);
        }

        /// <summary>单键加速的按下边沿；方向由消费者按当时的移动方向和朝向决定。</summary>
        public void RecordDash(double timestamp) => Record(GameplayInputCommandKind.DashPressed, timestamp);

        private void Record(GameplayInputCommandKind kind, double timestamp, int direction = 0)
        {
            if (!GameplayEnabled) return;
            if (_count == Capacity)
            {
                ++OverflowCount;
                _head = 0;
                _count = 0;
                Append(GameplayInputCommandKind.Reset, timestamp);
                return;
            }
            Append(kind, timestamp, direction);
        }

        private void Append(GameplayInputCommandKind kind, double timestamp, int direction = 0)
        {
            // 迟到的回调保留先进先出顺序，并从前一个边沿的时间开始允许消费。
            if (double.IsNaN(timestamp) || double.IsInfinity(timestamp))
                throw new ArgumentOutOfRangeException(nameof(timestamp), "[InputCommandQueue] 时间戳必须为有限数值。");
            timestamp = Math.Max(timestamp, _lastTimestamp);
            _lastTimestamp = timestamp;
            _commands[(_head + _count) % Capacity] =
                new GameplayInputCommand(++_sequence, timestamp, kind, Move, JumpHeld, CrouchHeld, direction);
            ++_count;
        }
    }
}
