using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>仅管理路径身份和弧长；运动与碰撞由调用方负责。</summary>
    [DisallowMultipleComponent]
    public class PathFollower : MonoBehaviour
    {
        [SerializeField] private GameplayPath _path;
        [Tooltip("已穿越入口及其反向配对入口的显式步进冷却（秒）")]
        [SerializeField, Min(0)] private float _switchCooldown = .2f;

        private struct Traversal
        {
            public PathLink Link;
            public float Cooldown;
            public bool LeftGate;
        }
        private readonly List<Traversal> _traversals = new();
        private PathLink _offeredLink;
        private float _offeredTargetS;
        public GameplayPath Path => _path;
        public float S { get; private set; }
        public event Action<GameplayPath, GameplayPath> PathChanged;
        public bool HasPath => _path && _path.IsValid;

        private void Awake()
        {
            if (HasPath) S = _path.Project(transform.position);
        }

        public void Initialize(GameplayPath path, float s)
        {
            if (!path || !path.IsValid || !PathLinkSweep.IsFinite(s))
                throw new ArgumentException("[PathFollower] 初始路径和弧长必须有效。", nameof(path));
            _path = path;
            S = path.Table.Clamp(s);
            _traversals.Clear();
            _offeredLink = null;
        }

        public void CommitPosition(float s)
        {
            if (!HasPath || !PathLinkSweep.IsFinite(s))
                throw new InvalidOperationException("[PathFollower] 不能提交无效路径或弧长。");
            S = _path.Table.Clamp(s);
        }

        public void Resync(float searchRadius) => S = _path.Project(transform.position, S, searchRadius);

        /// <summary>每次完整运动请求调用一次；子段不重复调用，也不隐式读取 Time.deltaTime。</summary>
        public void BeginMotionStep(float deltaTime)
        {
            if (!PathLinkSweep.IsFinite(deltaTime) || deltaTime < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            _offeredLink = null;
            for (int i = 0; i < _traversals.Count; i++)
            {
                var state = _traversals[i];
                state.Cooldown = Mathf.Max(0, state.Cooldown - deltaTime);
                _traversals[i] = state;
            }
        }

        /// <summary>查询不改变路径状态，仅更新防抖记录；grounded 必须是运动段起点的接触事实。</summary>
        public bool TryFindLink(float startS, float endS, Vector3 footStart, Vector3 footEnd,
            float travelSpeed, bool grounded, out PathLink link, out float fraction, out float targetS, out bool blocked)
        {
            link = null; fraction = 0; targetS = 0; blocked = false;
            _offeredLink = null;
            if (!HasPath || !PathLinkSweep.IsFinite(startS) || !PathLinkSweep.IsFinite(endS) ||
                !PathLinkSweep.IsFinite(footStart) || !PathLinkSweep.IsFinite(footEnd) || !PathLinkSweep.IsFinite(travelSpeed))
            {
                blocked = true;
                return false;
            }
            UpdateGateExit(footStart);
            float earliest = float.PositiveInfinity;
            bool ambiguous = false;
            var links = _path.OutgoingLinks;
            for (int i = 0; i < links.Count; i++)
            {
                var candidate = links[i];
                if (!candidate || !candidate.isActiveAndEnabled || candidate.From != _path) continue;
                if (!candidate.IsConfigurationValid(out string reason))
                {
                    if (candidate.IntersectsGate(footStart, footEnd))
                    {
                        blocked = true;
                        Debug.LogWarning($"[PathFollower] 扫掠到无效连接 '{candidate.name}': {reason}", candidate);
                    }
                    continue;
                }
                if (IsSuppressed(candidate) || !candidate.TryGetTransition(startS, endS, footStart, footEnd,
                    travelSpeed, grounded, out float f, out float s)) continue;
                if (f < earliest - 1e-5f)
                {
                    earliest = f; link = candidate; fraction = f; targetS = s; ambiguous = false;
                }
                else if (Mathf.Abs(f - earliest) <= 1e-5f) ambiguous = true;
            }
            if (ambiguous)
            {
                blocked = true;
                Debug.LogWarning("[PathFollower] 最早切换位置存在多个合法连接，本次运动已阻止。", this);
            }
            if (blocked) { link = null; fraction = 0; targetS = 0; return false; }
            if (!link) return false;
            _offeredLink = link; _offeredTargetS = targetS;
            return true;
        }

        private void UpdateGateExit(Vector3 foot)
        {
            for (int i = _traversals.Count - 1; i >= 0; i--)
            {
                var state = _traversals[i];
                if (!state.Link) { _traversals.RemoveAt(i); continue; }
                if (!state.Link.Contains(foot)) state.LeftGate = true;
                if (state.LeftGate && state.Cooldown <= 0) _traversals.RemoveAt(i);
                else _traversals[i] = state;
            }
        }

        private bool IsSuppressed(PathLink candidate)
        {
            foreach (var state in _traversals)
            {
                var previous = state.Link;
                if (!previous) continue;
                if (previous == candidate) return true;
                // 仅配对同一接缝的反向连接；其他连接在本步中仍可使用。
                if (previous.From == candidate.To && previous.To == candidate.From &&
                    Mathf.Abs(previous.ToS - candidate.FromS) <= PathLink.SeamTolerance &&
                    Mathf.Abs(previous.FromS - candidate.ToS) <= PathLink.SeamTolerance) return true;
            }
            return false;
        }

        /// <summary>仅提交最近一次接受的查询；不写入 Transform，也不执行全局投影。</summary>
        public bool CommitLink(PathLink link, float targetS)
        {
            if (!link || link != _offeredLink || !PathLinkSweep.IsFinite(targetS) ||
                Mathf.Abs(targetS - _offeredTargetS) > 1e-5f || link.From != _path ||
                !link.isActiveAndEnabled || !link.IsConfigurationValid(out _)) return false;
            var previous = _path;
            _path = link.To;
            S = targetS;
            _offeredLink = null;
            _traversals.Add(new Traversal { Link = link, Cooldown = PathLinkSweep.IsFinite(_switchCooldown) ? Mathf.Max(0, _switchCooldown) : 0 });
            PathChanged?.Invoke(previous, _path);
            return true;
        }

        [Obsolete("请使用 BeginMotionStep、TryFindLink、CommitLink 和脚底扫掠运动。")]
        public bool TryTraverseLinks(float travelSpeed, bool grounded, out float directionScale)
        {
            directionScale = 1;
            return false;
        }

        [Obsolete("请使用显式查询的 PathLink 切换；禁止通过全局投影切换路径。")]
        public float SwitchTo(GameplayPath path) => throw new InvalidOperationException(
            "[PathFollower] 已禁用隐式路径切换；请查询并提交显式连接。");
    }
}
