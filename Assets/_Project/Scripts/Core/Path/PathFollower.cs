using System;
using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>
    /// 记录物体当前所在的玩法路径与弧长 s，并按 PathLink 自动切换路径。
    /// 移动由使用方（如 PlayerController）负责；相机等通过本组件得知当前路径。
    /// </summary>
    [DisallowMultipleComponent]
    public class PathFollower : MonoBehaviour
    {
        [Tooltip("初始路径")]
        [SerializeField] private GameplayPath _path;
        [Tooltip("切换路径后，在该时间内不再检测连接点，防止来回切换（秒）")]
        [SerializeField, Min(0)] private float _switchCooldown = .2f;

        private float _cooldownTimer;

        public GameplayPath Path => _path;

        /// <summary>当前路径上的弧长（米）。</summary>
        public float S { get; private set; }

        /// <summary>切换路径时触发，参数为（原路径，新路径）。</summary>
        public event Action<GameplayPath, GameplayPath> PathChanged;

        public bool HasPath => _path && _path.IsValid;

        private void Awake()
        {
            if (HasPath) S = _path.Project(transform.position);
        }

        /// <summary>显式绑定出生路径；不会自动寻找其他路径或改变世界位置。</summary>
        public void Initialize(GameplayPath path, float s)
        {
            if (!path || !path.IsValid) throw new ArgumentException("[PathFollower] 初始路径无效。", nameof(path));
            _path = path;
            S = path.Table.Clamp(s);
            _cooldownTimer = 0;
        }

        /// <summary>Motor 完成碰撞后唯一提交实际弧长，不执行路径切换。</summary>
        public void CommitPosition(float s)
        {
            if (!HasPath) throw new InvalidOperationException("[PathFollower] 角色没有有效路径。");
            S = _path.Table.Clamp(s);
        }

        /// <summary>按当前位置更新 s，只在上一次 s 附近搜索。</summary>
        public void Resync(float searchRadius) => S = _path.Project(transform.position, S, searchRadius);

        /// <summary>
        /// 检测当前路径的连接点并在满足条件时切换。
        /// directionScale 为切换前后路径正方向的一致性（1 或 -1），使用方据此换算沿路径的速度。
        /// </summary>
        public bool TryTraverseLinks(float travelSpeed, bool grounded, out float directionScale)
        {
            directionScale = 1;
            if (_cooldownTimer > 0)
            {
                _cooldownTimer -= Time.deltaTime;
                return false;
            }

            var links = _path.OutgoingLinks;
            for (int i = 0; i < links.Count; i++)
            {
                var link = links[i];
                if (!link.CanTraverse(transform.position, travelSpeed, grounded) || !link.To.IsValid) continue;
                directionScale = SwitchTo(link.To);
                return true;
            }
            return false;
        }

        /// <summary>立即切换到指定路径，返回方向一致性（1 或 -1）。</summary>
        public float SwitchTo(GameplayPath path)
        {
            var previous = _path;
            var oldTangent = previous.Tangent(S);
            _path = path;
            S = path.Project(transform.position);
            _cooldownTimer = _switchCooldown;
            PathChanged?.Invoke(previous, path);
            return Vector3.Dot(oldTangent, path.Tangent(S)) >= 0 ? 1 : -1;
        }
    }
}
