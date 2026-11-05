using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>输入驱动曲线轨道的有界接轨入口。</summary>
    [DisallowMultipleComponent, AddComponentMenu("Teachers Cat/输入轨道入口")]
    public sealed class InputRailTrigger : SweptTriggerBox
    {
        [SerializeField] private SplineInputRail _rail;
        public void Configure(SplineInputRail rail)
        {
            if (!rail) throw new ArgumentNullException(nameof(rail));
            _rail = rail;
        }
        protected override void OnPlayerEntered(PlayerController player)
        {
            if (_rail) player.TryEnterInputRail(_rail);
        }
        protected override Color ZoneColor => new Color(.3f, 1f, .6f, .25f);
    }
}
