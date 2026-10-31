using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>位于显式配置的两路径共同接缝处的单向入口；不移动角色。</summary>
    [ExecuteAlways]
    public class PathLink : MonoBehaviour
    {
        public const float SeamTolerance = .01f;
        [SerializeField] private GameplayPath _from;
        [SerializeField] private GameplayPath _to;
        [Tooltip("来源接缝的显式弧长；未配置的历史连接在运行时拒绝通过。")]
        [SerializeField] private float _fromS = -1f;
        [SerializeField] private float _toS = -1f;
        [SerializeField] private float _range = .5f;
        [Tooltip("入口在局部坐标中的尺寸（米）")]
        [SerializeField] private Vector3 _size = new(1f, 2f, 4f);
        [SerializeField] private PathTravelDirection _direction = PathTravelDirection.Forward;
        [SerializeField] private bool _requireGrounded;
        private GameplayPath _registeredFrom;

        public GameplayPath From => _from;
        public GameplayPath To => _to;
        public float FromS => _fromS;
        public float ToS => _toS;
        public float Range => _range;

        public bool IsConfigurationValid(out string reason)
        {
            reason = null;
            if (!_from || !_to || _from == _to) reason = "必须配置不同的来源路径和目标路径。";
            else if (!ValidMatrix(transform) || !ValidMatrix(_from.transform) || !ValidMatrix(_to.transform))
                reason = "入口和路径的世界矩阵必须有限且可逆。";
            else if (!PathLinkSweep.IsFinite(_size) || _size.x <= 0 || _size.y <= 0 || _size.z <= 0)
                reason = "入口尺寸必须是有限正数。";
            else if (!PathLinkSweep.IsFinite(_fromS) || !PathLinkSweep.IsFinite(_toS) ||
                !PathLinkSweep.IsFinite(_range) || _fromS < 0 || _toS < 0 || _range <= 0)
                reason = "必须显式配置有限的来源/目标锚点和正数投影范围。";
            else if (!_from.IsValid || !_to.IsValid) reason = "来源或目标路径无效。";
            else if (_fromS > _from.Length || _toS > _to.Length) reason = "接缝锚点超出路径范围。";
            else
            {
                var a = _from.Evaluate(_fromS);
                var b = _to.Evaluate(_toS);
                var ta = _from.Tangent(_fromS);
                var tb = _to.Tangent(_toS);
                if (!PathLinkSweep.IsFinite(a) || !PathLinkSweep.IsFinite(b) ||
                    !PathLinkSweep.IsFinite(ta) || !PathLinkSweep.IsFinite(tb) ||
                    PathLinkSweep.GapXZ(a, b) > SeamTolerance)
                    reason = "来源和目标锚点必须具有有限的共同 XZ 接缝，间距不得超过 0.01 米。";
                else if (Vector3.Dot(ta, tb) < PathLinkRules.MinTangentAlignment)
                    reason = "来源和目标路径的正向切线不满足一致性要求。";
            }
            return reason == null;
        }

        private static bool ValidMatrix(Transform value)
        {
            var matrix = value.localToWorldMatrix;
            return PathLinkSweep.IsFinite(matrix) && PathLinkSweep.IsFinite(matrix.determinant) &&
                Mathf.Abs(matrix.determinant) > 1e-12f && PathLinkSweep.IsFinite(value.worldToLocalMatrix);
        }

        public bool Contains(Vector3 worldPosition) => IntersectsGate(worldPosition, worldPosition);

        public bool IntersectsGate(Vector3 footStart, Vector3 footEnd) => ValidMatrix(transform) &&
            PathLinkSweep.TryBox(transform.worldToLocalMatrix, _size, footStart, footEnd, out _, out _);

        public bool CanTraverse(Vector3 worldPosition, float travelSpeed, bool grounded) =>
            IsConfigurationValid(out _) && PathLinkSweep.IsFinite(travelSpeed) &&
            PathLinkRules.Allows(_direction, travelSpeed, _requireGrounded, grounded) && Contains(worldPosition);

        /// <summary>直线来源运动段的便捷扫掠；Motor 应优先传入已知弧长。</summary>
        public bool TrySweep(Vector3 footStart, Vector3 footEnd, float travelSpeed, bool grounded,
            out float fraction, out float targetS)
        {
            fraction = 0; targetS = 0;
            if (!IsConfigurationValid(out _) || !PathLinkSweep.IsFinite(footStart) || !PathLinkSweep.IsFinite(footEnd)) return false;
            // 通过接缝的 XZ 位置恢复运动段参数，避免端点投影截断改变比例。
            var seam = _from.Evaluate(_fromS);
            double dx = (double)footEnd.x - footStart.x, dz = (double)footEnd.z - footStart.z;
            double length2 = dx * dx + dz * dz;
            if (length2 <= 1e-16) return false;
            float t = (float)(((seam.x - (double)footStart.x) * dx + (seam.z - (double)footStart.z) * dz) / length2);
            if (t < 0 || t > 1) return false;
            return TryAtFraction(footStart, footEnd, travelSpeed, grounded, t, out fraction, out targetS);
        }

        /// <summary>来源运动到达 FromS 才允许切换；进入判定盒本身不代表到达接缝。</summary>
        public bool TryGetTransition(float startS, float endS, Vector3 footStart, Vector3 footEnd,
            float travelSpeed, bool grounded, out float fraction, out float targetS)
        {
            fraction = 0; targetS = 0;
            if (!PathLinkSweep.IsFinite(startS) || !PathLinkSweep.IsFinite(endS) || startS == endS ||
                !IsConfigurationValid(out _)) return false;
            float t = (_fromS - startS) / (endS - startS);
            if (!PathLinkSweep.IsFinite(t) || t < 0 || t > 1) return false;
            return TryAtFraction(footStart, footEnd, travelSpeed, grounded, t, out fraction, out targetS);
        }

        private bool TryAtFraction(Vector3 start, Vector3 end, float speed, bool grounded, float t,
            out float fraction, out float targetS)
        {
            fraction = 0; targetS = 0;
            if (!PathLinkSweep.IsFinite(speed) || !PathLinkSweep.IsFinite(start) || !PathLinkSweep.IsFinite(end) ||
                !PathLinkRules.Allows(_direction, speed, _requireGrounded, grounded) ||
                !PathLinkSweep.TryBox(transform.worldToLocalMatrix, _size, start, end, out float entry, out float exit) ||
                t < entry - 1e-6f || t > exit + 1e-6f) return false;
            var candidate = Vector3.LerpUnclamped(start, end, t);
            float sourceS = _from.Table.ProjectIntervalXZ(candidate, _fromS - _range, _fromS + _range);
            float projected = _to.Table.ProjectIntervalXZ(candidate, _toS - _range, _toS + _range);
            if (PathLinkSweep.GapXZ(candidate, _from.Evaluate(_fromS)) > SeamTolerance ||
                PathLinkSweep.GapXZ(candidate, _from.Evaluate(sourceS)) > SeamTolerance ||
                PathLinkSweep.GapXZ(candidate, _to.Evaluate(projected)) > SeamTolerance ||
                Vector3.Dot(_from.Tangent(sourceS), _to.Tangent(projected)) < PathLinkRules.MinTangentAlignment) return false;
            fraction = t;
            targetS = projected;
            return true;
        }

        private void OnEnable() => Register();
        private void OnDisable() => Unregister();
        private void OnValidate()
        {
            if (!isActiveAndEnabled) return;
            Unregister(); Register();
        }
        private void Register()
        {
            if (!_from) return;
            _from.RegisterLink(this); _registeredFrom = _from;
        }
        private void Unregister()
        {
            if (_registeredFrom) _registeredFrom.UnregisterLink(this);
            _registeredFrom = null;
        }
#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Gizmos.color = IsConfigurationValid(out _) ? new Color(1f, .6f, .1f) : new Color(1f, .25f, .2f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, _size);
            Gizmos.matrix = Matrix4x4.identity;
            if (_to && _to.IsValid && _toS >= 0) Gizmos.DrawLine(transform.position, _to.Evaluate(_toS));
        }
#endif
    }
}
