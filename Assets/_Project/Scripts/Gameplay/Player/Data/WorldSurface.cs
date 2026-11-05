using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>挂在地面碰撞体或其父物体的显式表面配置；缺少此组件即 Normal。</summary>
    [DisallowMultipleComponent]
    public sealed class WorldSurface : MonoBehaviour
    {
        public SurfaceType Type = SurfaceType.Normal;
        [Min(0)] public float SpeedMultiplier = 1f;
        [Tooltip("米/秒²；0 表示瞬时加速。")] [Min(0)] public float Acceleration;
        [Tooltip("米/秒²；0 表示瞬时减速；反向先减速至零再加速。")] [Min(0)] public float Deceleration;

        [Tooltip("按反方向键时立刻转身，不经过减速（湿滑）。")] public bool InstantReverse;

        /// <summary>读取时校验配置；负数、NaN、Infinity 或未知分类不会静默进入规则。</summary>
        public GroundSurfaceMotion Motion => new GroundSurfaceMotion(Type, SpeedMultiplier, Acceleration, Deceleration, InstantReverse);
    }
}
