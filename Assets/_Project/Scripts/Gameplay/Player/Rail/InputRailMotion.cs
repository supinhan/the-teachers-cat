using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>方向输入驱动的强约束曲线运动；错误输入减速并允许停滞，不存在保底电机补能。</summary>
    public sealed class InputRailMotion : IRailMotion
    {
        private readonly SplineInputRail _rail;
        private readonly float _gravity;
        private double _s, _elapsed;
        public Component Source => _rail;
        public bool Valid => _rail && _rail.isActiveAndEnabled && _rail.IsValid;
        public float Speed { get; private set; }
        public float Elapsed => (float)_elapsed;
        public Vector3 Position => _rail.EvaluateDistance((float)_s);
        public Vector3 Tangent => _rail.TangentDistance((float)_s);
        public Vector3 Up => _rail.UpDistance((float)_s);
        public bool Completed => _s >= _rail.Length;
        public float ProjectionReach => _rail.ProjectionReach;
        public float MaxDuration => _rail.MaxDuration;
        public int CurrentRequiredInput => _rail.GetRequiredInput((float)_s);
        public float NormalizedProgress => (float)_s / _rail.Length;
        public InputRailMotion(SplineInputRail rail, float initialSpeed, float gravity, float startS = 0)
        {
            if (!rail || !rail.IsValid) throw new ArgumentException("必须绑定有效的竖直平面输入轨道。", nameof(rail));
            if (!SplineInputRail.Finite(initialSpeed) || initialSpeed < 0 || initialSpeed > 100) throw new ArgumentOutOfRangeException(nameof(initialSpeed));
            if (!SplineInputRail.Finite(gravity) || gravity <= 0) throw new ArgumentOutOfRangeException(nameof(gravity));
            if (!SplineInputRail.Finite(startS) || startS < 0 || startS > rail.CaptureEndS) throw new ArgumentOutOfRangeException(nameof(startS));
            _rail = rail; Speed = initialSpeed; _gravity = gravity; _s = startS;
        }
        public void Advance(float dt, float input)
        {
            if (!SplineInputRail.Finite(dt) || dt <= 0 || !SplineInputRail.Finite(input)) throw new ArgumentOutOfRangeException(nameof(dt));
            if (!Valid) throw new InvalidOperationException("输入轨道失效，请重建缓存或取消运动。");
            if (Completed) return;
            // 100m/s是安全上限，且每子步最多推进.025m；调用方仍需沿真实子步碰撞扫掠。
            int count = (int)Math.Ceiling(Math.Max(dt / .002d, dt * 100d / .025d));
            if (count > 1024) throw new ArgumentOutOfRangeException(nameof(dt), "轨道请求超过1024个安全子步。");
            double h = (double)dt / Math.Max(1, count);
            for (int i = 0; i < count && !Completed; i++)
            {
                var section = _rail.GetSection((float)_s);
                bool correct = section.RequiredInput == (input > .01f ? 1 : input < -.01f ? -1 : 0);
                double drive = correct ? (Speed < section.TargetSpeed ? section.Acceleration : 0) : -section.WrongDeceleration;
                double acceleration = drive - _gravity * Tangent.y;
                double nextSpeed = Math.Max(0, Math.Min(100, Speed + acceleration * h));
                // 正确按键的驱动不把速度推过目标；重力下坡仍可自然超过目标速度。
                if (correct && Speed < section.TargetSpeed && acceleration > 0 && Tangent.y >= 0)
                    nextSpeed = Math.Min(nextSpeed, section.TargetSpeed);
                double distance = (Speed + nextSpeed) * .5d * h;
                double available = _rail.Length - _s;
                double fraction = distance > available ? available / distance : 1;
                _s = Math.Min(_rail.Length, _s + distance);
                _elapsed += h * fraction;
                Speed = (float)(Speed + (nextSpeed - Speed) * fraction);
            }
        }
    }
}
