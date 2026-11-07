using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 一道分叉的闪电：启用时从屏幕上方劈到下面的地面，显示期间隔几帧换一个形状，看起来在分裂、抖动。
    /// 主芯外包一层冷色光晕，都是连续的带子，边缘平滑。
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class LightningBoltView : MonoBehaviour
    {
        [SerializeField, Min(1), Tooltip("顶端比地面高多少（米）")] private float _height = 40;
        [SerializeField, Min(.01f), Tooltip("主干主芯宽度（米）")] private float _width = .22f;
        [SerializeField, Min(1), Tooltip("光晕是主芯的几倍宽")] private float _glowScale = 3.5f;
        [SerializeField, Min(.01f), Tooltip("隔多久换一个形状（秒）")] private float _reshapeEvery = .07f;

        private readonly System.Random _random = new();
        private readonly List<Vector3> _vertices = new();
        private readonly List<Color32> _colors = new();
        private readonly List<int> _triangles = new();
        private Mesh _mesh;
        private float _sinceReshape;

        private void Awake()
        {
            _mesh = new Mesh { name = "LightningBolt" };
            _mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        private void OnDestroy()
        {
            if (_mesh) Destroy(_mesh);
        }

        private void OnEnable()
        {
            if (_mesh) Reshape();
        }

        private void Update()
        {
            _sinceReshape += Time.deltaTime;
            if (_sinceReshape >= _reshapeEvery) Reshape();
        }

        private void Reshape()
        {
            _sinceReshape = 0;
            var position = transform.position;
            float ground = Physics.Raycast(new Vector3(position.x, position.y + _height, position.z), Vector3.down, out var hit, _height * 2, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? hit.point.y : 0;
            // 顶端随机偏一点，每次方向不同
            var top = new Vector2((float)(_random.NextDouble() - .5) * 8, ground - position.y + _height);
            var bottom = new Vector2(0, ground - position.y);
            var segments = LightningBolt.Generate(_random, top, bottom, _width);

            _vertices.Clear();
            _colors.Clear();
            _triangles.Clear();
            AddRibbon(segments, _glowScale, 0);
            AddRibbon(segments, 1, 255);
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles, 0);
            _mesh.RecalculateBounds();
        }

        // 连着的几段拼成一条带子，接头处两段共用斜接的边，不再一节一节断开；横截面中间亮、两边淡到 0（顶点颜色的 r），边缘是平滑的
        private void AddRibbon(IReadOnlyList<LightningBolt.Segment> segments, float widthScale, byte core)
        {
            for (int i = 0; i < segments.Count; i++)
            {
                var s = segments[i];
                var normal = Normal(s);
                bool joinsPrevious = i > 0 && segments[i - 1].B == s.A, joinsNext = i + 1 < segments.Count && segments[i + 1].A == s.B;
                var sideA = Miter(normal, joinsPrevious ? Normal(segments[i - 1]) : normal) * (s.Width * widthScale / 2);
                float widthB = joinsNext ? segments[i + 1].Width : s.Width;
                var sideB = Miter(normal, joinsNext ? Normal(segments[i + 1]) : normal) * (widthB * widthScale / 2);
                int start = _vertices.Count;
                AddSection(s.A, sideA, core);
                AddSection(s.B, sideB, core);
                for (int k = 0; k < 2; k++)
                {
                    _triangles.Add(start + k);
                    _triangles.Add(start + k + 1);
                    _triangles.Add(start + k + 3);
                    _triangles.Add(start + k + 1);
                    _triangles.Add(start + k + 4);
                    _triangles.Add(start + k + 3);
                }
            }
        }

        private void AddSection(Vector2 center, Vector2 side, byte core)
        {
            AddVertex(center - side, new Color32(0, 0, 0, core));
            AddVertex(center, new Color32(255, 0, 0, core));
            AddVertex(center + side, new Color32(0, 0, 0, core));
        }

        private void AddVertex(Vector2 position, Color32 color)
        {
            _vertices.Add(new Vector3(position.x, position.y, 0));
            _colors.Add(color);
        }

        private static Vector2 Normal(in LightningBolt.Segment s)
        {
            var direction = (s.B - s.A).normalized;
            return new Vector2(-direction.y, direction.x);
        }

        private static Vector2 Miter(Vector2 a, Vector2 b)
        {
            var sum = (a + b).normalized;
            return sum / Mathf.Max(Vector2.Dot(sum, a), .5f);
        }
    }
}
