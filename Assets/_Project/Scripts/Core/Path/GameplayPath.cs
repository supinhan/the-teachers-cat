using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TeachersCat.Core
{
    /// <summary>
    /// 玩法路径：角色水平运动所沿的样条曲线，以水平弧长 s（米）为参数。
    /// 路径正方向（s 增大）在屏幕上表现为向右，相机位于 CameraSide 一侧。
    /// 运行时路径不得移动；编辑器中修改样条或移动物体后自动重建查找表。
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(SplineContainer))]
    public class GameplayPath : MonoBehaviour
    {
        /// <summary>相邻采样点的最大水平间距（米）。</summary>
        public const float MaxSampleStep = .1f;
        /// <summary>转弯半径低于此值时视为过急（米）。</summary>
        public const float MinRecommendedTurnRadius = 3f;
        /// <summary>相机平滑切线的半窗口（米）。</summary>
        public const float CameraTangentHalfWindow = 3f;

        [Tooltip("使用 SplineContainer 中的第几条样条")]
        [SerializeField, Min(0)] private int _splineIndex;

        [Header("Scene 视图辅助显示")]
        [SerializeField, Min(.5f)] private float _arrowSpacing = 2f;
        [SerializeField, Min(1f)] private float _labelSpacing = 5f;

        private SplineContainer _container;
        private ArcLengthTable _table;
        private bool _dirty = true;
        private readonly List<PathLink> _outgoingLinks = new();
#if UNITY_EDITOR
        private Matrix4x4 _builtMatrix;
#endif

        /// <summary>样条有效且已构建查找表。</summary>
        public bool IsValid
        {
            get
            {
                EnsureBuilt();
                return _table != null;
            }
        }

        public ArcLengthTable Table
        {
            get
            {
                EnsureBuilt();
                if (_table == null) throw new InvalidOperationException($"GameplayPath '{name}' 的样条无效（至少需要两个节点）");
                return _table;
            }
        }

        public float Length => Table.Length;

        /// <summary>s 处的位置。y 为路径曲线自身的高度，仅供参考；角色高度由物理决定。</summary>
        public Vector3 Evaluate(float s)
        {
            var table = Table;
            var p = table.Evaluate(s);
            p.y = table.EvaluateHeight(s);
            return p;
        }

        public Vector3 Tangent(float s) => Table.Tangent(s);

        public Vector3 CameraSide(float s) => Table.CameraSide(s);

        /// <summary>供相机使用的平滑切线。</summary>
        public Vector3 SmoothTangent(float s, float halfWindow = CameraTangentHalfWindow) => Table.SmoothTangent(s, halfWindow);

        public float TurnRadius(float s) => Table.TurnRadius(s);

        public float Project(Vector3 position) => Table.Project(position);

        /// <summary>只在 hint ± searchRadius 范围内搜索，供每帧连续查询使用。</summary>
        public float Project(Vector3 position, float hint, float searchRadius) => Table.Project(position, hint, searchRadius);

        /// <summary>以本路径为来源的路径连接点，由 PathLink 自行注册。</summary>
        public IReadOnlyList<PathLink> OutgoingLinks => _outgoingLinks;

        internal void RegisterLink(PathLink link)
        {
            if (!_outgoingLinks.Contains(link)) _outgoingLinks.Add(link);
        }

        internal void UnregisterLink(PathLink link) => _outgoingLinks.Remove(link);

        public void Rebuild()
        {
            _dirty = false;
            _table = null;
            if (!_container) _container = GetComponent<SplineContainer>();
            if (!_container || _splineIndex >= _container.Splines.Count) return;

            var spline = _container.Splines[_splineIndex];
            if (spline.Count < 2) return;
            if (spline.Closed) Debug.LogWarning($"GameplayPath '{name}' 使用了闭合样条，将按开放路径处理", this);

            var matrix = _container.transform.localToWorldMatrix;
#if UNITY_EDITOR
            _builtMatrix = matrix;
#endif
            _table = new ArcLengthTable(Sample(spline, matrix));
        }

        // 按 t 均匀采样，再把水平间距超过 MaxSampleStep 的区间细分
        private static List<Vector3> Sample(Spline spline, Matrix4x4 matrix)
        {
            float length = spline.CalculateLength((float4x4)matrix);
            int count = Mathf.Max(2, Mathf.CeilToInt(length / MaxSampleStep) + 1);
            var samples = new List<Vector3>(count + count / 4);

            Vector3 At(float t) => matrix.MultiplyPoint3x4((Vector3)spline.EvaluatePosition(t));

            float prevT = 0;
            var prev = At(0);
            samples.Add(prev);
            for (int i = 1; i < count; i++)
            {
                float t = i / (float)(count - 1);
                var p = At(t);
                float dx = p.x - prev.x, dz = p.z - prev.z;
                int sub = Mathf.CeilToInt(Mathf.Sqrt(dx * dx + dz * dz) / MaxSampleStep);
                for (int j = 1; j < sub; j++) samples.Add(At(Mathf.Lerp(prevT, t, j / (float)sub)));
                samples.Add(p);
                prev = p;
                prevT = t;
            }
            return samples;
        }

        private void EnsureBuilt()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying && _container && _container.transform.localToWorldMatrix != _builtMatrix) _dirty = true;
#endif
            if (_dirty) Rebuild();
        }

        private void OnEnable()
        {
            _container = GetComponent<SplineContainer>();
            _dirty = true;
            Spline.Changed += OnSplineChanged;
        }

        private void OnDisable() => Spline.Changed -= OnSplineChanged;

        private void OnValidate() => _dirty = true;

        private void OnSplineChanged(Spline spline, int knotIndex, SplineModification modification)
        {
            if (_container && _splineIndex < _container.Splines.Count && _container.Splines[_splineIndex] == spline) _dirty = true;
        }

#if UNITY_EDITOR
        private static readonly Color PathColor = new(.2f, .85f, 1f);
        private static readonly Color SharpTurnColor = new(1f, .25f, .2f);
        private static readonly Color CameraSideColor = new(1f, .85f, .3f);

        private void OnDrawGizmos()
        {
            if (!IsValid) return;
            var table = _table;
            float length = table.Length;

            // 路径线：转弯过急的部分标红
            const float step = .25f;
            var prev = Evaluate(0);
            for (float s = step; s < length + step; s += step)
            {
                float cs = Mathf.Min(s, length);
                var p = Evaluate(cs);
                Gizmos.color = table.TurnRadius(cs - step * .5f) < MinRecommendedTurnRadius ? SharpTurnColor : PathColor;
                Gizmos.DrawLine(prev, p);
                prev = p;
            }

            // 方向箭头：指向 s 增大方向（屏幕向右）
            Gizmos.color = PathColor;
            for (float s = _arrowSpacing; s < length; s += _arrowSpacing)
            {
                var p = Evaluate(s);
                var t = table.Tangent(s);
                var side = table.CameraSide(s);
                Gizmos.DrawLine(p, p - t * .3f + side * .15f);
                Gizmos.DrawLine(p, p - t * .3f - side * .15f);
            }

            // 起点、终点与相机所在侧
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(Evaluate(0), .15f);
            Gizmos.color = Color.red;
            Gizmos.DrawSphere(Evaluate(length), .15f);
            Gizmos.color = CameraSideColor;
            var start = Evaluate(0);
            Gizmos.DrawLine(start, start + table.CameraSide(0) * 1.5f);

            // 弧长刻度
            Handles.color = PathColor;
            for (float s = 0; s <= length; s += _labelSpacing) Handles.Label(Evaluate(s) + Vector3.up * .3f, $"{s:0}m");
            Handles.Label(Evaluate(length) + Vector3.up * .3f, $"{length:0.0}m");
        }
#endif
    }
}
