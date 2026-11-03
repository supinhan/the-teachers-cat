using System;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>已有地面支撑的玩家进入区域后，沿路径指定方向开始加速。</summary>
    [DisallowMultipleComponent, AddComponentMenu("Teachers Cat/加速触发区")]
    public sealed class AccelerationTrigger : SweptTriggerBox
    {
        [SerializeField, Min(.001f), Tooltip("目标路径水平速度，米每秒。")] private float _targetSpeed = 20f;
        [SerializeField, Min(.001f), Tooltip("加速度，米每二次方秒。")] private float _acceleration = 30f;
        [SerializeField, Min(.001f), Tooltip("加速状态最长持续时间，秒。")] private float _maxDuration = 5f;
        [SerializeField, Tooltip("沿路径前进为1，反向为-1。不是物体的世界朝向。")] private int _direction = 1;

        public void Configure(AccelerationMotionConfig config, int direction)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (direction != -1 && direction != 1)
                throw new ArgumentOutOfRangeException(nameof(direction), "加速方向必须是-1或1。");
            _targetSpeed = config.TargetSpeed;
            _acceleration = config.Acceleration;
            _maxDuration = config.MaxDuration;
            _direction = direction;
        }

        protected override void OnPlayerEntered(PlayerController player)
        {
            if (_direction != -1 && _direction != 1)
                throw new InvalidOperationException("[AccelerationTrigger] 加速方向必须是-1或1。");
            player.TryStartAcceleration(new AccelerationMotionConfig(_targetSpeed, _acceleration, _maxDuration), _direction);
        }
    }
}
