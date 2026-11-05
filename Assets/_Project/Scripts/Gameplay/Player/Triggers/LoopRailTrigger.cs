using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>将有效加速滑行接入圆环；捕获距离、路径方向和状态由角色入口统一验证。</summary>
    [DisallowMultipleComponent, AddComponentMenu("Teachers Cat/圆环轨道入口")]
    public sealed class LoopRailTrigger : SweptTriggerBox
    {
        [SerializeField, Tooltip("绑定圆环；区域本身不是轨道实体碰撞体。")] private CircularLoopRail _rail;
        public void Configure(CircularLoopRail rail)
        {
            if (!rail) throw new ArgumentNullException(nameof(rail));
            _rail = rail;
        }
        protected override void OnPlayerEntered(PlayerController player)
        {
            if (_rail) player.TryEnterLoopRail(_rail);
        }
        protected override Color ZoneColor => new Color(.8f, .3f, 1f, .25f);
    }
}
