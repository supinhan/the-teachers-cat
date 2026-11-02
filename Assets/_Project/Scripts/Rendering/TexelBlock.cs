using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 按世界尺寸生成 UV 的方块、三棱柱、楔形（45° 斜坡）或内凹圆角（弧坡）：1 个 UV 单位 = 1 米。
    /// 配合"1 张贴图 = 1 米"的平铺贴图，任意尺寸的物体纹素密度一致。
    /// 尺寸须通过 Size 调整，不得使用 Transform 缩放。同物体上有 MeshCollider 时自动使用生成的网格。
    /// 第二套 UV 为静态阴影图集坐标（单位：图集纹素）：每个面按像素网格整格放入图集，由编辑器烘焙器写入各面的偏移。
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class TexelBlock : MonoBehaviour
    {
        public enum Shape { Box, Prism, Wedge, Fillet }

        /// <summary>楔形与圆角的实心角（侧视 XY 平面）。</summary>
        public enum Corner { BottomLeft, BottomRight, TopLeft, TopRight }

        private const int FilletSegments = 8;
        public const int TexelsPerMeter = 32;
        /// <summary>未烘焙的面使用的 UV2，着色器据此视为不在阴影中。</summary>
        public static readonly Vector2 UnbakedShadowUV = new(-1, -1);
        /// <summary>烘焙器对看不到的面（背面、底面）写入的平移，表示该面不进图集。</summary>
        public static readonly Vector2 SkippedChart = new(-1e6f, -1e6f);

        [FormerlySerializedAs("shape")]
        [SerializeField] private Shape _shape = Shape.Box;

        [FormerlySerializedAs("size")]
        [Tooltip("尺寸（米）。Prism 为沿 X 延伸的三角屋山：y 为高，z 为底宽")]
        [SerializeField] private Vector3 _size = Vector3.one;

        [Tooltip("Wedge / Fillet 的实心角")]
        [SerializeField] private Corner _corner = Corner.BottomRight;

        [SerializeField, HideInInspector] private Vector2[] _shadowChartShift = System.Array.Empty<Vector2>();

        private Mesh _mesh;
        private bool _dirty = true;

        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<int> _triangles = new();
        private readonly List<Vector2> _shadowUVs = new();
        private readonly List<int> _chartOfVertex = new();
        private readonly List<RectInt> _chartRects = new();
        private readonly List<Vector3> _chartNormals = new();

        public Shape BlockShape
        {
            get => _shape;
            set { _shape = value; _dirty = true; }
        }

        public Vector3 Size
        {
            get => _size;
            set { _size = value; _dirty = true; }
        }

        public Corner SolidCorner
        {
            get => _corner;
            set { _corner = value; _dirty = true; }
        }

        /// <summary>当前网格；编辑器烘焙器读取。</summary>
        public Mesh BuiltMesh => _mesh;
        /// <summary>每个顶点所属的面（图集块）。</summary>
        public IReadOnlyList<int> ChartOfVertex => _chartOfVertex;
        /// <summary>各面在本面 UV（米 × 32）中覆盖的整数纹素范围。</summary>
        public IReadOnlyList<RectInt> ChartTexelRects => _chartRects;
        /// <summary>各面的本地法线。</summary>
        public IReadOnlyList<Vector3> ChartNormals => _chartNormals;

        /// <summary>由烘焙器写入：各面从本面纹素坐标到图集纹素坐标的平移；长度与面数不符时视为未烘焙。</summary>
        public void SetShadowChartShifts(Vector2[] shifts)
        {
            _shadowChartShift = shifts ?? System.Array.Empty<Vector2>();
            Rebuild();
        }

        private void OnEnable() => Rebuild();

        private void OnValidate() => _dirty = true;

        private void Update()
        {
            if (_dirty) Rebuild();
        }

        private void OnDestroy()
        {
            if (!_mesh) return;
            if (Application.isPlaying) Destroy(_mesh);
            else DestroyImmediate(_mesh);
        }

        public void Rebuild()
        {
            _dirty = false;
            if (!_mesh) _mesh = new Mesh { name = "TexelBlock", hideFlags = HideFlags.HideAndDontSave };
            _vertices.Clear();
            _normals.Clear();
            _uvs.Clear();
            _triangles.Clear();

            float hx = _size.x / 2, hy = _size.y / 2, hz = _size.z / 2;
            if (_shape == Shape.Box)
            {
                AddQuad(new(-hx, -hy, -hz), new(hx, -hy, -hz), new(hx, hy, -hz), new(-hx, hy, -hz), _size.x, _size.y); // 前 -z
                AddQuad(new(hx, -hy, hz), new(-hx, -hy, hz), new(-hx, hy, hz), new(hx, hy, hz), _size.x, _size.y);     // 后 +z
                AddQuad(new(hx, -hy, -hz), new(hx, -hy, hz), new(hx, hy, hz), new(hx, hy, -hz), _size.z, _size.y);     // 右 +x
                AddQuad(new(-hx, -hy, hz), new(-hx, -hy, -hz), new(-hx, hy, -hz), new(-hx, hy, hz), _size.z, _size.y); // 左 -x
                AddQuad(new(-hx, hy, -hz), new(hx, hy, -hz), new(hx, hy, hz), new(-hx, hy, hz), _size.x, _size.z);     // 顶
                AddQuad(new(hx, -hy, -hz), new(-hx, -hy, -hz), new(-hx, -hy, hz), new(hx, -hy, hz), _size.x, _size.z); // 底
            }
            else if (_shape == Shape.Wedge || _shape == Shape.Fillet)
            {
                AddExtrudedPolygon(CornerPolygon(hx, hy, _shape == Shape.Fillet), hx, hy, hz);
            }
            else
            {
                float slope = Mathf.Sqrt(hz * hz + _size.y * _size.y);
                AddTriangle(new(hx, -hy, -hz), new(hx, hy, 0), new(hx, -hy, hz), hz);
                AddTriangle(new(-hx, -hy, hz), new(-hx, hy, 0), new(-hx, -hy, -hz), hz);
                AddQuad(new(-hx, -hy, -hz), new(hx, -hy, -hz), new(hx, hy, 0), new(-hx, hy, 0), _size.x, slope);
                AddQuad(new(hx, -hy, hz), new(-hx, -hy, hz), new(-hx, hy, 0), new(hx, hy, 0), _size.x, slope);
                AddQuad(new(hx, -hy, -hz), new(-hx, -hy, -hz), new(-hx, -hy, hz), new(hx, -hy, hz), _size.x, _size.z);
            }

            BuildShadowCharts();

            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetUVs(1, _shadowUVs);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
            if (TryGetComponent(out MeshCollider meshCollider))
            {
                meshCollider.sharedMesh = null;
                meshCollider.sharedMesh = _mesh;
            }
        }

        // 每个面的顶点互不共用，三角形相连的顶点即同一个面；面内 UV 以米为单位，乘 32 即纹素序号
        private void BuildShadowCharts()
        {
            int count = _vertices.Count;
            _chartOfVertex.Clear();
            for (int i = 0; i < count; i++) _chartOfVertex.Add(-1);
            _chartRects.Clear();
            _chartNormals.Clear();
            for (int t = 0; t < _triangles.Count; t += 3)
            {
                int chart = -1;
                for (int k = 0; k < 3 && chart < 0; k++) chart = _chartOfVertex[_triangles[t + k]];
                if (chart < 0)
                {
                    chart = _chartRects.Count;
                    _chartRects.Add(new RectInt(int.MaxValue, int.MaxValue, 0, 0));
                    _chartNormals.Add(_normals[_triangles[t]]);
                }
                for (int k = 0; k < 3; k++) _chartOfVertex[_triangles[t + k]] = chart;
            }

            var min = new Vector2Int[_chartRects.Count];
            var max = new Vector2Int[_chartRects.Count];
            for (int c = 0; c < min.Length; c++) { min[c] = new Vector2Int(int.MaxValue, int.MaxValue); max[c] = new Vector2Int(int.MinValue, int.MinValue); }
            for (int i = 0; i < count; i++)
            {
                int c = _chartOfVertex[i];
                if (c < 0) continue;
                Vector2 texel = _uvs[i] * TexelsPerMeter;
                min[c] = Vector2Int.Min(min[c], new Vector2Int(Mathf.FloorToInt(texel.x + .001f), Mathf.FloorToInt(texel.y + .001f)));
                max[c] = Vector2Int.Max(max[c], new Vector2Int(Mathf.CeilToInt(texel.x - .001f), Mathf.CeilToInt(texel.y - .001f)));
            }
            for (int c = 0; c < min.Length; c++)
                _chartRects[c] = new RectInt(min[c], Vector2Int.Max(max[c] - min[c], Vector2Int.one));

            bool baked = _shadowChartShift != null && _shadowChartShift.Length == _chartRects.Count;
            _shadowUVs.Clear();
            for (int i = 0; i < count; i++)
            {
                int c = _chartOfVertex[i];
                _shadowUVs.Add(baked && c >= 0 && _shadowChartShift[c].x > SkippedChart.x * .5f ? _uvs[i] * TexelsPerMeter + _shadowChartShift[c] : UnbakedShadowUV);
            }
        }

        // 侧视轮廓：从实心角出发，经水平相邻角，（圆角时沿弧线）到竖直相邻角
        private List<Vector2> CornerPolygon(float hx, float hy, bool fillet)
        {
            float sx = _corner is Corner.BottomRight or Corner.TopRight ? 1 : -1;
            float sy = _corner is Corner.TopLeft or Corner.TopRight ? 1 : -1;
            var c = new Vector2(sx * hx, sy * hy);
            var a1 = new Vector2(-sx * hx, sy * hy);   // 水平相邻角
            var a2 = new Vector2(sx * hx, -sy * hy);   // 竖直相邻角
            var o = new Vector2(-sx * hx, -sy * hy);   // 对角（圆心）

            var points = new List<Vector2> { c, a1 };
            if (fillet)
                for (int i = 1; i < FilletSegments; i++)
                {
                    float phi = Mathf.PI / 2 * i / FilletSegments;
                    points.Add(o + (a1 - o) * Mathf.Cos(phi) + (a2 - o) * Mathf.Sin(phi));
                }
            points.Add(a2);
            return points;
        }

        // 沿 Z 挤出侧视多边形。多边形须对 points[0] 呈星形（扇形三角化）
        private void AddExtrudedPolygon(List<Vector2> points, float hx, float hy, float hz)
        {
            int n = points.Count;
            for (int face = 0; face < 2; face++)
            {
                float z = face == 0 ? -hz : hz;
                var normal = new Vector3(0, 0, face == 0 ? -1 : 1);
                int start = _vertices.Count;
                foreach (var p in points)
                {
                    _vertices.Add(new Vector3(p.x, p.y, z));
                    _normals.Add(normal);
                    _uvs.Add(new Vector2(p.x + hx, p.y + hy));
                }
                for (int i = 1; i < n - 1; i++) AddTriangleFacing(start, start + i, start + i + 1, normal);
            }

            // 按多边形绕向确定外法线；内凹圆角的弧线会越过形心，不能用"背离形心"判断
            float area = 0;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = points[i], b = points[(i + 1) % n];
                area += a.x * b.y - b.x * a.y;
            }
            float side = area > 0 ? 1 : -1;
            float u = 0;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = points[i], b = points[(i + 1) % n];
                var edge = b - a;
                var outward = new Vector2(edge.y, -edge.x).normalized * side;
                var normal = new Vector3(outward.x, outward.y, 0);
                float len = edge.magnitude;
                int start = _vertices.Count;
                _vertices.Add(new Vector3(a.x, a.y, -hz)); _vertices.Add(new Vector3(b.x, b.y, -hz));
                _vertices.Add(new Vector3(b.x, b.y, hz)); _vertices.Add(new Vector3(a.x, a.y, hz));
                for (int k = 0; k < 4; k++) _normals.Add(normal);
                _uvs.Add(new Vector2(u, 0)); _uvs.Add(new Vector2(u + len, 0));
                _uvs.Add(new Vector2(u + len, _size.z)); _uvs.Add(new Vector2(u, _size.z));
                AddTriangleFacing(start, start + 1, start + 2, normal);
                AddTriangleFacing(start, start + 2, start + 3, normal);
                u += len;
            }
        }

        // 按期望法线调整三角形绕序（Unity 正面为观察方向顺时针）
        private void AddTriangleFacing(int i0, int i1, int i2, Vector3 normal)
        {
            var face = Vector3.Cross(_vertices[i1] - _vertices[i0], _vertices[i2] - _vertices[i0]);
            if (Vector3.Dot(face, normal) < 0) (i1, i2) = (i2, i1);
            _triangles.Add(i0); _triangles.Add(i1); _triangles.Add(i2);
        }

        // a 左下、b 右下、c 右上、d 左上（从外侧观察）
        private void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uvWidth, float uvHeight)
        {
            int i = _vertices.Count;
            var n = Vector3.Cross(d - a, b - a).normalized;
            _vertices.Add(a); _vertices.Add(b); _vertices.Add(c); _vertices.Add(d);
            for (int k = 0; k < 4; k++) _normals.Add(n);
            _uvs.Add(new(0, 0)); _uvs.Add(new(uvWidth, 0)); _uvs.Add(new(uvWidth, uvHeight)); _uvs.Add(new(0, uvHeight));
            _triangles.Add(i); _triangles.Add(i + 3); _triangles.Add(i + 2);
            _triangles.Add(i); _triangles.Add(i + 2); _triangles.Add(i + 1);
        }

        // 屋山三角形：a 左下、top 顶点、b 右下（从外侧观察），UV 使用世界尺寸
        private void AddTriangle(Vector3 a, Vector3 top, Vector3 b, float halfBase)
        {
            int i = _vertices.Count;
            var n = Vector3.Cross(top - a, b - a).normalized;
            _vertices.Add(a); _vertices.Add(top); _vertices.Add(b);
            for (int k = 0; k < 3; k++) _normals.Add(n);
            _uvs.Add(new(0, 0)); _uvs.Add(new(halfBase, _size.y)); _uvs.Add(new(halfBase * 2, 0));
            _triangles.Add(i); _triangles.Add(i + 1); _triangles.Add(i + 2);
        }
    }
}
