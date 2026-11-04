using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 远景地平线地面：沿 x 的长条，近处平坦，远处（+z）以圆弧向下弯折，让地面在远处"沉"下去露出天空。
    /// UV 以米为单位（u = x，v = 沿剖面的弧长），配合 1 米网格贴图。参数修改后即时重建网格。
    /// 平坦段越长、弯折半径越大，地面越宽，但地平线也越高、遮住的天空越多；Inspector 显示参考相机看到的地平线角度。
    /// 指定跟随目标后，地面高度始终保持在目标下方固定距离，地平线在画面中的位置不随镜头升降而变化。
    /// 指定近处地面（如程序化铺设的整块地面）后改为接在它后面：与它同高、平坦段延伸到它的远边再向下弯折，
    /// 地平线即为近处地面向远处的延续，不再被近处地面的远边挡住；此时不跟随相机升降。
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(900), RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]   // 在相机之后、天空控制器之前
    public sealed class HorizonGround : MonoBehaviour
    {
        [Header("范围（米，物体本地坐标）")]
        [SerializeField] private float _xMin = -100f;
        [SerializeField] private float _xMax = 360f;
        [Tooltip("近端（相机一侧）")]
        [SerializeField] private float _zNear = -80f;
        [Tooltip("平坦段结束、开始向下弯折的位置")]
        [SerializeField] private float _flatEnd = 80f;

        [Header("弯折")]
        [SerializeField, Min(1f)] private float _curveRadius = 150f;
        [SerializeField, Range(1f, 90f)] private float _curveAngle = 90f;

        [Header("网格密度")]
        [SerializeField, Min(.5f)] private float _cellSize = 10f;
        [SerializeField, Range(4, 64)] private int _curveSegments = 24;

        [Header("跟随")]
        [Tooltip("通常为主相机。指定后地面只在高度上跟随它，水平方向保持不动，网格贴图不会滑动")]
        [SerializeField] private Transform _followTarget;
        [Tooltip("地面平坦段位于跟随目标下方的距离（米）。越大地平线越低")]
        [SerializeField, Min(1f)] private float _depthBelowTarget = 51.14f;

        [Header("接续近处地面")]
        [Tooltip("指定后地平线地面与它同高（略低 2 厘米，藏在它下面），平坦段延伸到它的远边（+z）之后再弯折；跟随与平坦段结束位置的设置不再生效")]
        [SerializeField] private Renderer _nearGround;
        [Tooltip("近处地面远边之后再平坦延伸的距离（米）")]
        [SerializeField, Min(0f)] private float _flatBeyondNear;

        [Header("参考")]
        [Tooltip("用于估算地平线角度的相机位置（世界坐标），默认为关卡中段贴地时的相机")]
        [SerializeField] private Vector3 _referenceCamera = new(130f, 11.14f, -23.87f);
        [Tooltip("只读：参考相机看到的地面地平线仰角（度）。天空地平线默认为 -24°，地面地平线高于它时会遮住天空下沿与太阳")]
        [SerializeField] private float _horizonAtReference;

        private Mesh _mesh;
        private bool _dirty = true;
        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector4> _tangents = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<int> _triangles = new();
        private readonly List<Vector3> _profile = new();     // (z, y, 弧长)
        private readonly List<Vector2> _profileNormals = new();
        private float _flatEndUsed;
        private const float BelowNearGround = .02f;

        public float HorizonAtReference => _horizonAtReference;

        private void OnEnable() => Rebuild();

        private void OnValidate()
        {
            _xMax = Mathf.Max(_xMax, _xMin + 1f);
            _flatEnd = Mathf.Max(_flatEnd, _zNear);
            _dirty = true;
        }

        private void Update()
        {
            if (_dirty || _nearGround && !Mathf.Approximately(FlatEnd(), _flatEndUsed)) Rebuild();
        }

        private void LateUpdate()
        {
            if (_nearGround)
            {
                AttachToNearGround();
                return;
            }
            if (!_followTarget) return;
            Vector3 p = transform.position;
            float y = _followTarget.position.y - _depthBelowTarget;
            if (p.y != y) transform.position = new Vector3(p.x, y, p.z);
        }

        private void OnDestroy()
        {
            if (!_mesh) return;
            if (Application.isPlaying) Destroy(_mesh);
            else DestroyImmediate(_mesh);
        }

        // 平坦段结束位置（本地 z）：接续近处地面时为它的远边
        private float FlatEnd()
        {
            if (!_nearGround) return _flatEnd;
            float far = transform.InverseTransformPoint(_nearGround.bounds.max).z;
            return Mathf.Max(_zNear, far + _flatBeyondNear);
        }

        private void AttachToNearGround()
        {
            Vector3 p = transform.position;
            float y = _nearGround.bounds.min.y - BelowNearGround;
            if (p.y != y) transform.position = new Vector3(p.x, y, p.z);
        }

        public void Rebuild()
        {
            _dirty = false;
            if (_nearGround) AttachToNearGround();
            if (!_mesh) _mesh = new Mesh { name = "HorizonGround", hideFlags = HideFlags.HideAndDontSave };
            BuildProfile();

            _vertices.Clear(); _normals.Clear(); _tangents.Clear(); _uvs.Clear(); _triangles.Clear();
            int columns = Mathf.Max(1, Mathf.CeilToInt((_xMax - _xMin) / _cellSize));
            for (int r = 0; r < _profile.Count; r++)
            {
                Vector3 p = _profile[r];
                Vector2 n = _profileNormals[r];
                for (int c = 0; c <= columns; c++)
                {
                    float x = Mathf.Lerp(_xMin, _xMax, (float)c / columns);
                    _vertices.Add(new Vector3(x, p.y, p.x));
                    _normals.Add(new Vector3(0, n.x, n.y));
                    _tangents.Add(new Vector4(1, 0, 0, -1));
                    _uvs.Add(new Vector2(x, p.z));
                }
            }
            int stride = columns + 1;
            for (int r = 0; r + 1 < _profile.Count; r++)
                for (int c = 0; c < columns; c++)
                {
                    int a = r * stride + c, b = a + 1, d = a + stride, e = d + 1;
                    // 正面朝上（+y / 弯折后朝外）
                    _triangles.Add(a); _triangles.Add(d); _triangles.Add(b);
                    _triangles.Add(b); _triangles.Add(d); _triangles.Add(e);
                }

            _mesh.Clear();
            _mesh.indexFormat = _vertices.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
            _mesh.SetTangents(_tangents);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            // 跟随时地面与相机的高度差恒定，按该高度差估算
            Vector3 reference = transform.InverseTransformPoint(_referenceCamera);
            if (_followTarget && !_nearGround) reference.y = _depthBelowTarget;
            _horizonAtReference = HorizonFromLocal(reference);
        }

        // 剖面：平坦段按格距细分，弯折段按角度细分；z 记弧长供 v 坐标使用
        private void BuildProfile()
        {
            _profile.Clear(); _profileNormals.Clear();
            float flatEnd = _flatEndUsed = FlatEnd();
            int flatSteps = Mathf.Max(1, Mathf.CeilToInt((flatEnd - _zNear) / _cellSize));
            for (int i = 0; i <= flatSteps; i++)
            {
                float z = Mathf.Lerp(_zNear, flatEnd, (float)i / flatSteps);
                _profile.Add(new Vector3(z, 0, z - _zNear));
                _profileNormals.Add(Vector2.up);
            }
            float flatLength = flatEnd - _zNear;
            for (int i = 1; i <= _curveSegments; i++)
            {
                float t = _curveAngle * Mathf.Deg2Rad * i / _curveSegments;
                _profile.Add(new Vector3(flatEnd + _curveRadius * Mathf.Sin(t), -_curveRadius * (1 - Mathf.Cos(t)), flatLength + _curveRadius * t));
                _profileNormals.Add(new Vector2(Mathf.Cos(t), Mathf.Sin(t)));
            }
        }

        /// <summary>
        /// 从给定位置（世界坐标）看到的地面地平线仰角（度）：到剖面各点的最大仰角。
        /// 地面沿 x 拉伸且不旋转，因此地平线是一条过相机、平行于 x 轴的直线，只需看 z–y 剖面。
        /// </summary>
        public float HorizonElevation(Vector3 worldPosition) => HorizonFromLocal(transform.InverseTransformPoint(worldPosition));

        private float HorizonFromLocal(Vector3 cam)
        {
            if (_profile.Count == 0) BuildProfile();
            float best = -90f;
            for (int i = 0; i < _profile.Count; i++)
            {
                float dz = _profile[i].x - cam.z;
                if (dz <= .01f) continue;
                best = Mathf.Max(best, Mathf.Atan2(_profile[i].y - cam.y, dz) * Mathf.Rad2Deg);
            }
            return best;
        }
    }
}
