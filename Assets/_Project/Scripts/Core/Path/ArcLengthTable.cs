using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>
    /// 以水平弧长 s（米）为参数的折线查找表。由密集采样点构建，运行时查询仅做查表与插值，不分配内存。
    /// 只计算 XZ 平面上的长度；采样点的 y 仅作为路径曲线自身的高度保留，不参与弧长计算。
    /// </summary>
    public sealed class ArcLengthTable
    {
        private const float DuplicateEpsilon = 1e-5f;

        private readonly Vector3[] _points;    // 采样点，y = 0
        private readonly float[] _heights;     // 采样点原始高度
        private readonly float[] _lengths;     // 各采样点处的累计弧长
        private readonly Vector3[] _tangents;  // 各采样点处的切线（相邻线段方向的平均）

        public ArcLengthTable(IReadOnlyList<Vector3> samples)
        {
            if (samples == null) throw new ArgumentNullException(nameof(samples));

            var points = new List<Vector3>(samples.Count);
            var heights = new List<float>(samples.Count);
            foreach (var p in samples)
            {
                var flat = new Vector3(p.x, 0, p.z);
                if (points.Count > 0 && (flat - points[^1]).sqrMagnitude < DuplicateEpsilon * DuplicateEpsilon) continue;
                points.Add(flat);
                heights.Add(p.y);
            }
            if (points.Count < 2) throw new ArgumentException("路径至少需要两个水平位置不同的采样点", nameof(samples));

            _points = points.ToArray();
            _heights = heights.ToArray();
            int n = _points.Length;

            _lengths = new float[n];
            for (int i = 1; i < n; i++) _lengths[i] = _lengths[i - 1] + Vector3.Distance(_points[i - 1], _points[i]);

            _tangents = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var before = i > 0 ? (_points[i] - _points[i - 1]).normalized : Vector3.zero;
                var after = i < n - 1 ? (_points[i + 1] - _points[i]).normalized : Vector3.zero;
                var t = before + after;
                _tangents[i] = t.sqrMagnitude > 1e-12f ? t.normalized : (after != Vector3.zero ? after : before);
            }
        }

        public float Length => _lengths[^1];

        public int SampleCount => _points.Length;

        public float Clamp(float s) => Mathf.Clamp(s, 0, Length);

        /// <summary>s 处的水平位置（y = 0）。超出范围时取端点。</summary>
        public Vector3 Evaluate(float s)
        {
            int i = FindSegment(s, out float k);
            return Vector3.LerpUnclamped(_points[i], _points[i + 1], k);
        }

        /// <summary>s 处路径曲线自身的高度。</summary>
        public float EvaluateHeight(float s)
        {
            int i = FindSegment(s, out float k);
            return Mathf.LerpUnclamped(_heights[i], _heights[i + 1], k);
        }

        /// <summary>s 处的水平切线（单位向量，指向 s 增大方向）。</summary>
        public Vector3 Tangent(float s)
        {
            int i = FindSegment(s, out float k);
            var t = Vector3.LerpUnclamped(_tangents[i], _tangents[i + 1], k);
            return t.sqrMagnitude > 1e-12f ? t.normalized : _tangents[i];
        }

        /// <summary>相机所在一侧的水平法线：Cross(up, tangent)。</summary>
        public Vector3 CameraSide(float s) => Vector3.Cross(Vector3.up, Tangent(s));

        /// <summary>
        /// [s - halfWindow, s + halfWindow] 范围内切线的平均方向。
        /// 以弧长为参数时，切线的积分等于端点之差，因此直接取弦方向即可。
        /// </summary>
        public Vector3 SmoothTangent(float s, float halfWindow)
        {
            var chord = Evaluate(s + halfWindow) - Evaluate(s - halfWindow);
            return chord.sqrMagnitude > 1e-8f ? chord.normalized : Tangent(s);
        }

        /// <summary>
        /// s 附近的转弯半径（米），以 s 前后各 halfWindow 处的切线夹角估算；直线返回正无穷。
        /// </summary>
        public float TurnRadius(float s, float halfWindow = .5f)
        {
            float a = Clamp(s - halfWindow), b = Clamp(s + halfWindow);
            if (b - a < 1e-4f) return float.PositiveInfinity;
            float angle = Vector3.Angle(Tangent(a), Tangent(b)) * Mathf.Deg2Rad;
            return angle < 1e-4f ? float.PositiveInfinity : (b - a) / angle;
        }

        /// <summary>世界坐标投影到路径上最近点的弧长（在整条路径上搜索）。</summary>
        public float Project(Vector3 position) => ProjectRange(position, 0, _points.Length - 2);

        /// <summary>只在 hint ± searchRadius 范围内搜索，供每帧连续查询使用。</summary>
        public float Project(Vector3 position, float hint, float searchRadius)
        {
            int first = FindSegment(hint - searchRadius, out _);
            int last = FindSegment(hint + searchRadius, out _);
            return ProjectRange(position, first, last);
        }

        private float ProjectRange(Vector3 position, int firstSegment, int lastSegment)
        {
            var p = new Vector3(position.x, 0, position.z);
            float bestDistance = float.PositiveInfinity, bestS = 0;
            for (int i = firstSegment; i <= lastSegment; i++)
            {
                var a = _points[i];
                var ab = _points[i + 1] - a;
                float k = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
                float d = (a + ab * k - p).sqrMagnitude;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    bestS = Mathf.Lerp(_lengths[i], _lengths[i + 1], k);
                }
            }
            return bestS;
        }

        // 返回 s 所在线段的起点下标 i（0 ≤ i ≤ n-2）及段内插值系数 k
        private int FindSegment(float s, out float k)
        {
            s = Clamp(s);
            int lo = 0, hi = _lengths.Length - 2;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (_lengths[mid] <= s) lo = mid;
                else hi = mid - 1;
            }
            float span = _lengths[lo + 1] - _lengths[lo];
            k = span > 0 ? (s - _lengths[lo]) / span : 0;
            return lo;
        }
    }
}
