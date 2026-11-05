using TeachersCat.Gameplay;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>猫动画试验：猫进入盒子即眩晕（代替第 2 章的落雷），用来检查被电动画与眩晕规则。</summary>
    public sealed class StunPad : SweptTriggerBox
    {
        [SerializeField, Min(.1f)] private float _duration = 1f;

        protected override Color ZoneColor => new(1f, .3f, .2f, .25f);

        protected override void OnPlayerEntered(PlayerController player) => player.Stun(_duration);
    }
}
