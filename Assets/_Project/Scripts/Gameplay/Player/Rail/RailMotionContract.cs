using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>轨道驱动的统一运动契约；调用方执行胶囊碰撞与安全超时。</summary>
    public interface IRailMotion
    {
        Component Source { get; }
        bool Valid { get; }
        float Speed { get; }
        float Elapsed { get; }
        Vector3 Position { get; }
        Vector3 Tangent { get; }
        Vector3 Up { get; }
        bool Completed { get; }
        float ProjectionReach { get; }
        float MaxDuration { get; }
        void Advance(float dt, float input);
    }
}
