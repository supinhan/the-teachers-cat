using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>固定步准备(-200) → 平台事务(-100) → 角色自身运动(0)。输入和规则每步只执行一次。</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(-200)]
    public sealed class PlayerPlatformStepPreparation : MonoBehaviour
    {
        private PlayerController _player;
        private void Awake() => _player = GetComponent<PlayerController>();
        private void FixedUpdate()
        {
            if (!_player) _player = GetComponent<PlayerController>();
            if (_player) _player.PreparePlatformFixedStep();
        }
    }
}
