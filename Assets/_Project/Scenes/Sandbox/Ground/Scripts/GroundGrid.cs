using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>
    /// 地面试验：在 XZ 平面上生成 _width × _depth 格的网格（每格 _cellSize 米，默认 1 米 = 一块 32 px 地砖）。
    /// 原点为第 (0, 0) 格的左下角，格 (x, z) 覆盖 [x, x+1) × [z, z+1)。每 _majorEvery 格画一条粗线并标注格号。
    /// 网格为一个三子网格的 Mesh：底色面片、细线、粗线，材质依次对应。后续程序化地面在此网格上按格放置地砖。
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class GroundGrid : MonoBehaviour
    {
        [SerializeField, Min(1)] private int _width = 100;
        [SerializeField, Min(1)] private int _depth = 100;
        [SerializeField, Min(.01f)] private float _cellSize = 1f;
        [SerializeField, Min(1)] private int _majorEvery = 10;
        [SerializeField] private bool _showLines = true;
        [SerializeField] private bool _showLabels = true;
        [SerializeField] private Camera _camera;

        private Mesh _mesh;

        public int Width => _width;
        public int Depth => _depth;
        public float CellSize => _cellSize;

        /// <summary>是否显示网格线（铺上地砖后可关掉）。</summary>
        public bool ShowLines
        {
            get => _showLines;
            set
            {
                _showLines = value;
                Rebuild();
            }
        }

        /// <summary>格 (x, z) 中心的世界坐标。</summary>
        public Vector3 CellCenter(int x, int z) => transform.TransformPoint(new Vector3((x + .5f) * _cellSize, 0, (z + .5f) * _cellSize));

        private void OnEnable() => Rebuild();

        private void OnValidate()
        {
            if (isActiveAndEnabled) Rebuild();
        }

        private void OnDisable()
        {
            if (_mesh) DestroyImmediate(_mesh);
            _mesh = null;
        }

        private void Rebuild()
        {
            if (!_mesh)
            {
                _mesh = new Mesh { name = "GroundGrid", hideFlags = HideFlags.DontSave };
                GetComponent<MeshFilter>().sharedMesh = _mesh;
            }

            float w = _width * _cellSize, d = _depth * _cellSize;
            const float lineLift = .002f;   // 线略高于底色，避免深度冲突
            int lines = _width + 1 + _depth + 1;
            var vertices = new Vector3[4 + lines * 2];
            vertices[0] = new Vector3(0, 0, 0);
            vertices[1] = new Vector3(0, 0, d);
            vertices[2] = new Vector3(w, 0, d);
            vertices[3] = new Vector3(w, 0, 0);

            var minor = new List<int>();
            var major = new List<int>();
            int v = 4;
            for (int x = 0; x <= _width; x++, v += 2)
            {
                vertices[v] = new Vector3(x * _cellSize, lineLift, 0);
                vertices[v + 1] = new Vector3(x * _cellSize, lineLift, d);
                if (_showLines) AddLine(x % _majorEvery == 0 || x == _width ? major : minor, v);
            }
            for (int z = 0; z <= _depth; z++, v += 2)
            {
                vertices[v] = new Vector3(0, lineLift, z * _cellSize);
                vertices[v + 1] = new Vector3(w, lineLift, z * _cellSize);
                if (_showLines) AddLine(z % _majorEvery == 0 || z == _depth ? major : minor, v);
            }

            _mesh.Clear();
            _mesh.vertices = vertices;
            _mesh.subMeshCount = 3;
            _mesh.SetIndices(new[] { 0, 1, 2, 0, 2, 3 }, MeshTopology.Triangles, 0);
            _mesh.SetIndices(minor, MeshTopology.Lines, 1);
            _mesh.SetIndices(major, MeshTopology.Lines, 2);
            _mesh.RecalculateBounds();
        }

        private static void AddLine(List<int> list, int v)
        {
            list.Add(v);
            list.Add(v + 1);
        }

        // 粗线交点处标注格号（运行时）
        private void OnGUI()
        {
            if (!_showLines || !_showLabels || !_camera) return;
            for (int x = 0; x <= _width; x += _majorEvery)
            for (int z = 0; z <= _depth; z += _majorEvery)
            {
                Vector3 screen = _camera.WorldToScreenPoint(transform.TransformPoint(new Vector3(x * _cellSize, 0, z * _cellSize)));
                if (screen.z < 0) continue;
                GUI.Label(new Rect(screen.x + 3, Screen.height - screen.y + 1, 80, 20), $"{x},{z}");
            }
        }
    }
}
