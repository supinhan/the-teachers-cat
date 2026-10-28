using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 按世界尺寸生成 UV 的方块或三棱柱：1 个 UV 单位 = 1 米。
    /// 配合"1 张贴图 = 1 米"的平铺贴图，任意尺寸的物体纹素密度一致。
    /// 尺寸须通过 Size 调整，不得使用 Transform 缩放。
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class TexelBlock : MonoBehaviour
    {
        public enum Shape { Box, Prism }

        [FormerlySerializedAs("shape")]
        [SerializeField] private Shape _shape = Shape.Box;

        [FormerlySerializedAs("size")]
        [Tooltip("尺寸（米）。Prism 为沿 X 延伸的三角屋山：y 为高，z 为底宽")]
        [SerializeField] private Vector3 _size = Vector3.one;

        private Mesh _mesh;
        private bool _dirty = true;

        private readonly List<Vector3> _vertices = new();
        private readonly List<Vector3> _normals = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<int> _triangles = new();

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
            else
            {
                float slope = Mathf.Sqrt(hz * hz + _size.y * _size.y);
                AddTriangle(new(hx, -hy, -hz), new(hx, hy, 0), new(hx, -hy, hz), hz);
                AddTriangle(new(-hx, -hy, hz), new(-hx, hy, 0), new(-hx, -hy, -hz), hz);
                AddQuad(new(-hx, -hy, -hz), new(hx, -hy, -hz), new(hx, hy, 0), new(-hx, hy, 0), _size.x, slope);
                AddQuad(new(hx, -hy, hz), new(-hx, -hy, hz), new(-hx, hy, 0), new(hx, hy, 0), _size.x, slope);
                AddQuad(new(hx, -hy, -hz), new(-hx, -hy, -hz), new(-hx, -hy, hz), new(hx, -hy, hz), _size.x, _size.z);
            }

            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetNormals(_normals);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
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
