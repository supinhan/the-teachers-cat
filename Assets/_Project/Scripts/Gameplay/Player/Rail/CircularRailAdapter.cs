using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>保留既有电机辅助圆环行为，和输入驱动曲线共用碰撞及生命周期。</summary>
    internal sealed class CircularRailAdapter : IRailMotion
    {
        private readonly LoopRailMotion _motion;
        public CircularRailAdapter(LoopRailMotion motion) { _motion = motion; }
        public Component Source => _motion.Rail;
        public bool Valid => _motion.Rail && _motion.Rail.isActiveAndEnabled && _motion.Rail.IsValid;
        public float Speed => _motion.Speed;
        public float Elapsed => _motion.Elapsed;
        public float MaxDuration => _motion.Rail.MaxDuration;
        public Vector3 Position => _motion.Position;
        public Vector3 Tangent => _motion.Tangent;
        public Vector3 Up => _motion.Up;
        public bool Completed => _motion.Completed;
        public float ProjectionReach => _motion.Rail.Radius * 2 + _motion.Rail.EntryCaptureDistance;
        public void Advance(float dt, float input) { _motion.Advance(dt); }
    }
}
