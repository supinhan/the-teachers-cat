using System;

namespace TeachersCat.Gameplay
{
    /// <summary>本次推进发生了什么：预警亮起、真正劈下（只在劈下时判定命中）。</summary>
    public readonly struct LightningEvent
    {
        public readonly bool Warned, Struck, Hit;
        public readonly int Column;

        public LightningEvent(bool warned, bool struck, bool hit, int column)
        {
            Warned = warned;
            Struck = struck;
            Hit = hit;
            Column = column;
        }
    }

    /// <summary>
    /// 第 2 章落雷纯规则。两次真正落雷间隔为 [MinInterval, MaxInterval] 内的随机数；劈下前 WarningTime 秒预警，
    /// 预警时以猫当前所在列为基准，在左右各 Radius 列内选定一列，之后不再改变；命中只看劈下那一刻猫是否在这一列。
    /// 随机数由外部注入（返回 [0, 1)），时间只在被调用时推进，所以演出时不调用即暂停。
    /// </summary>
    public sealed class LightningSchedule
    {
        public const float DefaultMinInterval = 8f, DefaultMaxInterval = 10f, DefaultWarningTime = 1.25f;
        public const int DefaultRadius = 5;

        private readonly Func<double> _random;
        private readonly float _minInterval, _maxInterval, _warningTime;
        private readonly int _radius, _minColumn, _maxColumn;
        private float _untilStrike;
        private bool _warned;
        private int? _forcedOffset;

        /// <summary>当前预警的列；未预警时无意义。</summary>
        public int Column { get; private set; }
        public bool IsWarning => _warned;
        public float UntilStrike => _untilStrike;

        public LightningSchedule(Func<double> random, int minColumn = int.MinValue / 2, int maxColumn = int.MaxValue / 2,
            float minInterval = DefaultMinInterval, float maxInterval = DefaultMaxInterval,
            float warningTime = DefaultWarningTime, int radius = DefaultRadius)
        {
            _random = random ?? throw new ArgumentNullException(nameof(random), "[LightningSchedule] 必须注入随机数。");
            if (warningTime < 0 || minInterval < warningTime || maxInterval < minInterval)
                throw new ArgumentOutOfRangeException(nameof(minInterval), "[LightningSchedule] 间隔必须不小于预警时长，且最大值不小于最小值。");
            if (radius < 0 || maxColumn < minColumn) throw new ArgumentOutOfRangeException(nameof(radius), "[LightningSchedule] 列范围无效。");
            _minInterval = minInterval;
            _maxInterval = maxInterval;
            _warningTime = warningTime;
            _radius = radius;
            _minColumn = minColumn;
            _maxColumn = maxColumn;
            Restart();
        }

        /// <summary>取消当前预警，重新开始一次等待。</summary>
        public void Restart()
        {
            _warned = false;
            _untilStrike = _minInterval + (float)Roll() * (_maxInterval - _minInterval);
        }

        /// <summary>演示用（技能演示录制）：untilStrike 秒后落雷，预警列取猫所在列加 offset。</summary>
        public void ScheduleNext(float untilStrike, int offset)
        {
            _warned = false;
            _untilStrike = Math.Max(_warningTime, untilStrike);
            _forcedOffset = offset;
        }

        public LightningEvent Advance(float dt, int catColumn)
        {
            if (dt < 0 || float.IsNaN(dt) || float.IsInfinity(dt)) throw new ArgumentOutOfRangeException(nameof(dt), "[LightningSchedule] 时间步长必须为非负有限数值。");
            _untilStrike -= dt;
            bool warnedNow = false;
            if (!_warned && _untilStrike <= _warningTime)
            {
                _warned = warnedNow = true;
                int span = 2 * _radius + 1;
                int offset = _forcedOffset ?? Math.Min((int)(Roll() * span), span - 1) - _radius;
                _forcedOffset = null;
                long column = (long)catColumn + offset;
                Column = (int)Math.Max(_minColumn, Math.Min(_maxColumn, column));
            }
            if (_untilStrike > 0) return new LightningEvent(warnedNow, false, false, Column);

            bool hit = catColumn == Column;
            int struck = Column;
            float overshoot = -_untilStrike;
            Restart();
            _untilStrike = Math.Max(_warningTime, _untilStrike - overshoot);
            return new LightningEvent(warnedNow, true, hit, struck);
        }

        private double Roll()
        {
            double value = _random();
            if (double.IsNaN(value) || value < 0 || value >= 1) throw new InvalidOperationException("[LightningSchedule] 随机数必须在 [0, 1) 内。");
            return value;
        }
    }

    /// <summary>被劈中时音符的掉落规则：掉落数量为 1 到当前收集数，散落在猫所在的格子和左右各 Cells 格（共 7 格）里的某一格。</summary>
    public static class NoteDrop
    {
        public const int Cells = 3;

        /// <param name="roll">[0, 1) 的随机数</param>
        public static int Count(int held, double roll)
        {
            if (held <= 0) return 0;
            return Math.Max(1, Math.Min(held, 1 + (int)(roll * held)));
        }

        /// <param name="roll">[0, 1) 的随机数</param>
        public static float Offset(double roll, int cells = Cells) =>
            Math.Min(cells, (int)Math.Floor(roll * (2 * cells + 1)) - cells);
    }
}
