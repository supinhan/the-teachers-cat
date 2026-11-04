using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 解析圆上的强约束运动。速度按重力势能变化；低于电机最低速度时补能，不采用速度不足脱轨模型。
    /// 每次Advance做有界时间/弧长细分；调用方仍须对真实胶囊位移做碰撞扫掠。
    /// </summary>
    public sealed class LoopRailMotion
    {
        private readonly float _gravity;
        private double _energy;
        private double _angle;
        private double _elapsed;
        public CircularLoopRail Rail { get; }
        public float Angle => (float)_angle;
        public float Speed { get; private set; }
        public float Elapsed => (float)_elapsed;
        public bool Completed { get; private set; }
        public Vector3 Position => Rail.Evaluate(Angle);
        public Vector3 Tangent => Rail.Tangent(Angle);
        public Vector3 Up => Rail.Up(Angle);

        public LoopRailMotion(CircularLoopRail rail, float initialSpeed, float gravity)
        {
            if (!rail || !rail.IsValid) throw new ArgumentException("必须提供有效的竖直圆环轨道。", nameof(rail));
            if (!Finite(initialSpeed) || initialSpeed <= 0) throw new ArgumentOutOfRangeException(nameof(initialSpeed));
            if (!Finite(gravity) || gravity <= 0) throw new ArgumentOutOfRangeException(nameof(gravity));
            Rail = rail; _gravity = gravity;
            Speed = Mathf.Max(initialSpeed, rail.MinimumSpeed);
            _energy = (double)Speed * Speed;
        }

        /// <returns>已到达指定出口；完成后再次调用不会推进。</returns>
        public bool Advance(float dt)
        {
            if (!Finite(dt) || dt <= 0) throw new ArgumentOutOfRangeException(nameof(dt));
            if (!Rail || !Rail.IsValid) throw new InvalidOperationException("运行中的圆环轨道已失效。");
            if (Completed) return true;
            // 最低速度补能至多在圆顶发生，后续圆底的速度也必须包含在细分上界内。
            double fastest = Math.Sqrt(Math.Max(_energy,
                (double)Rail.MinimumSpeed * Rail.MinimumSpeed + 4d * _gravity * Rail.Radius));
            double required = Math.Ceiling(Math.Max(dt / .002d, dt * fastest / .025d));
            if (required > 1024) throw new ArgumentOutOfRangeException(nameof(dt), "轨道请求超过1024个安全子步，请缩短时间步或降低速度。");
            int count = Math.Max(1, (int)required);
            double step = dt / count;
            double exit = Rail.ExitDegrees * Math.PI / 180d;
            for (int i = 0; i < count && !Completed; i++)
            {
                double before = _angle;
                double speed = AtSpeed(before);
                // 中点取样使势能速度变化不依赖粗固定步；角度和速度始终单调向前。
                double middle = before + speed * step / (2d * Rail.Radius);
                double delta = AtSpeed(middle) * step / Rail.Radius;
                _angle = Math.Min(exit, before + delta);
                _elapsed += step * Math.Min(1d, (exit - before) / delta);
                double potential = 2d * _gravity * Rail.Radius * (1d - Math.Cos(_angle));
                double minimumEnergy = (double)Rail.MinimumSpeed * Rail.MinimumSpeed + potential;
                if (_energy < minimumEnergy) _energy = minimumEnergy;
                Speed = (float)AtSpeed(_angle);
                Completed = _angle >= exit;
            }
            return Completed;
        }

        private double AtSpeed(double angle) => Math.Sqrt(Math.Max((double)Rail.MinimumSpeed * Rail.MinimumSpeed,
            _energy - 2d * _gravity * Rail.Radius * (1d - Math.Cos(angle))));
        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
