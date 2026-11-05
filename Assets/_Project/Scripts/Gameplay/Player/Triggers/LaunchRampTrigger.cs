using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>加速状态经过出口时沿当前路径方向弹射；角度相对路径水平面。</summary>
    [DisallowMultipleComponent, AddComponentMenu("Teachers Cat/加速跳台出口")]
    public sealed class LaunchRampTrigger : SweptTriggerBox
    {
        [SerializeField, Range(0f, 89f), Tooltip("相对路径水平面的向上弹射角，度；方向继承当前加速方向。")] private float _angleDegrees = 45f;

        public void Configure(float angleDegrees)
        {
            if (float.IsNaN(angleDegrees) || float.IsInfinity(angleDegrees) || angleDegrees < 0 || angleDegrees > 89)
                throw new ArgumentOutOfRangeException(nameof(angleDegrees), "弹射角必须在0到89度之间。");
            _angleDegrees = angleDegrees;
        }

        protected override void OnPlayerEntered(PlayerController player) => player.TryLaunchAcceleration(_angleDegrees);
        protected override Color ZoneColor => new Color(1f, .65f, .1f, .25f);
    }
}
