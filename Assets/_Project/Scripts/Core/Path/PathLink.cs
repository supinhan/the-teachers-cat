using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>
    /// 路径连接点：角色位于本物体的判定盒内且满足条件时，自动从来源路径切换到目标路径。
    /// 判定盒以本物体为中心、沿本物体局部坐标轴对齐；高度范围即判定盒的上下边界（用于区分屋顶与地面）。
    /// 只做单向切换，返回须另放一个连接点。两条路径在连接点处的位置与方向须连续。
    /// </summary>
    [ExecuteAlways]
    public class PathLink : MonoBehaviour
    {
        [SerializeField] private GameplayPath _from;
        [SerializeField] private GameplayPath _to;
        [Tooltip("判定盒尺寸（米），以本物体为中心")]
        [SerializeField] private Vector3 _size = new(1f, 2f, 4f);
        [SerializeField] private PathTravelDirection _direction = PathTravelDirection.Forward;
        [Tooltip("仅在角色着地时切换")]
        [SerializeField] private bool _requireGrounded;

        private GameplayPath _registeredFrom;

        public GameplayPath From => _from;

        public GameplayPath To => _to;

        public bool Contains(Vector3 worldPosition)
        {
            var local = transform.InverseTransformPoint(worldPosition);
            return Mathf.Abs(local.x) <= _size.x * .5f && Mathf.Abs(local.y) <= _size.y * .5f && Mathf.Abs(local.z) <= _size.z * .5f;
        }

        public bool CanTraverse(Vector3 worldPosition, float travelSpeed, bool grounded) =>
            _to && _to != _from &&
            PathLinkRules.Allows(_direction, travelSpeed, _requireGrounded, grounded) &&
            Contains(worldPosition);

        private void OnEnable() => Register();

        private void OnDisable() => Unregister();

        private void OnValidate()
        {
            if (!isActiveAndEnabled) return;
            Unregister();
            Register();
        }

        private void Register()
        {
            if (!_from) return;
            _from.RegisterLink(this);
            _registeredFrom = _from;
        }

        private void Unregister()
        {
            if (_registeredFrom) _registeredFrom.UnregisterLink(this);
            _registeredFrom = null;
        }

#if UNITY_EDITOR
        private static readonly Color LinkColor = new(1f, .6f, .1f);
        private static readonly Color ErrorColor = new(1f, .25f, .2f);

        private void OnDrawGizmos()
        {
            bool valid = true;
            Vector3 fromPoint = transform.position, toPoint = transform.position;
            if (_from && _to && _from.IsValid && _to.IsValid)
            {
                float fromS = _from.Project(transform.position), toS = _to.Project(transform.position);
                fromPoint = _from.Evaluate(fromS);
                toPoint = _to.Evaluate(toS);
                // 连接点处两条路径须基本重合且方向一致
                float gap = Vector2.Distance(new Vector2(fromPoint.x, fromPoint.z), new Vector2(toPoint.x, toPoint.z));
                valid = gap < .1f && Vector3.Dot(_from.Tangent(fromS), _to.Tangent(toS)) >= PathLinkRules.MinTangentAlignment;
            }
            else valid = false;

            Gizmos.color = valid ? LinkColor : ErrorColor;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, _size);
            Gizmos.matrix = Matrix4x4.identity;
            if (_to && _to.IsValid) Gizmos.DrawLine(transform.position, toPoint);
        }
#endif
    }
}
