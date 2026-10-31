using System;

namespace TeachersCat.Gameplay
{
    /// <summary>按输入命令时钟识别同逻辑方向双击；首次输入不延迟行走，不读取物理键。</summary>
    public sealed class DirectionDoubleTap
    {
        private readonly double _window;
        private int _held, _candidate;
        private double _firstTime;
        private long _lastSequence;
        private bool _released;
        private int _pressedDirections;

        public DirectionDoubleTap(double window)
        {
            if (double.IsNaN(window) || double.IsInfinity(window) || window <= 0)
                throw new ArgumentOutOfRangeException(nameof(window), "[DirectionDoubleTap] 双击窗口必须为大于零的有限数值。");
            _window = window;
        }

        /// <summary>每个 MoveChanged 调用一次；返回一次性的 -1/+1 冲刺意图，零代表无意图。</summary>
        public int Observe(float move, double timestamp, long sequence)
        {
            if (double.IsNaN(timestamp) || double.IsInfinity(timestamp))
                throw new ArgumentOutOfRangeException(nameof(timestamp), "[DirectionDoubleTap] 输入时间戳必须为有限数值。");
            if (sequence <= _lastSequence) return 0;
            _lastSequence = sequence;
            int direction = Sign(move);
            if (direction == _held) return 0;
            _held = direction;
            if (direction == 0)
            {
                _released = true;
                return 0;
            }
            if (_released && direction == _candidate && timestamp >= _firstTime && timestamp - _firstTime <= _window)
            {
                _candidate = 0; _released = false;
                return direction;
            }
            // 反向、超时或尚未释放，均仅把当前按下作为新的首击。
            _candidate = direction; _firstTime = timestamp; _released = false;
            return 0;
        }

        /// <summary>独立方向边沿不受左右移动轴抵消影响；释放另一方向不应覆盖当前候选。</summary>
        public int ObserveDirection(int direction, bool pressed, double timestamp, long sequence)
        {
            if (direction != -1 && direction != 1) throw new ArgumentOutOfRangeException(nameof(direction));
            if (double.IsNaN(timestamp) || double.IsInfinity(timestamp)) throw new ArgumentOutOfRangeException(nameof(timestamp));
            if (sequence <= _lastSequence) return 0;
            _lastSequence = sequence;
            int bit = direction < 0 ? 1 : 2;
            if (!pressed)
            {
                _pressedDirections &= ~bit;
            }
            else
            {
                if ((_pressedDirections & bit) != 0) return 0;
                _pressedDirections |= bit;
            }
            if (!pressed)
            {
                if (_candidate == direction) _released = true;
                return 0;
            }
            if (_released && direction == _candidate && timestamp >= _firstTime && timestamp - _firstTime <= _window)
            {
                _candidate = 0; _released = false;
                return direction;
            }
            _candidate = direction; _firstTime = timestamp; _released = false;
            return 0;
        }

        /// <summary>暂停/溢出/重绑后只同步按住方向，不把恢复时按住的键变成首击。</summary>
        public void Reset(float heldMove = 0)
        {
            _held = Sign(heldMove); _candidate = 0; _released = false;
            _pressedDirections = _held < 0 ? 1 : _held > 0 ? 2 : 0;
        }
        private static int Sign(float move) => move > .01f ? 1 : move < -.01f ? -1 : 0;
    }
}
