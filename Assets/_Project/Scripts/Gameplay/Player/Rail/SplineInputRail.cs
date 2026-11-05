using System;
using UnityEngine;
using UnityEngine.Splines;

namespace TeachersCat.Gameplay
{
    [Serializable]
    public sealed class RailInputSection
    {
        [Range(0, 1)] public float StartNormalized;
        [Tooltip("此段持续按住的方向：右1、左-1，不改变轨道前进方向。")] public int RequiredInput = 1;
        [Min(.001f)] public float Acceleration = 30;
        [Min(.001f)] public float TargetSpeed = 20;
        [Min(.001f)] public float WrongDeceleration = 15;
        public RailInputSection(float startNormalized, int requiredInput, float acceleration = 30,
            float targetSpeed = 20, float wrongDeceleration = 15)
        { StartNormalized = startNormalized; RequiredInput = requiredInput; Acceleration = acceleration; TargetSpeed = targetSpeed; WrongDeceleration = wrongDeceleration; }
        internal RailInputSection Copy() => new RailInputSection(StartNormalized, RequiredInput, Acceleration, TargetSpeed, WrongDeceleration);
    }

    /// <summary>世界竖直平面内的开放样条；固定弧长缓存保留垂直和倒悬段，不采用水平GameplayPath投影。</summary>
    [RequireComponent(typeof(SplineContainer)), DisallowMultipleComponent]
    public sealed class SplineInputRail : MonoBehaviour
    {
        [SerializeField] private RailInputSection[] _sections = { new RailInputSection(0, 1) };
        [SerializeField, Min(.001f)] private float _captureDistance = .5f;
        [SerializeField, Min(.001f)] private float _captureLength = 1.5f;
        [SerializeField, Min(.001f)] private float _maxDuration = 20;
        private const int Samples = 1024;
        private Vector3[] _points, _tangents;
        private float[] _distances;
        private RailInputSection[] _cachedSections;
        private Matrix4x4 _matrix;
        private int _knotCount;
        private BezierKnot[] _knots;
        private Vector3 _planeNormal;
        private bool _valid;
        private float _projectionReach;
        public bool IsValid
        {
            get
            {
                if (!_valid || _points == null || _matrix != transform.localToWorldMatrix) return false;
                var spline = GetComponent<SplineContainer>().Spline;
                if (spline == null || spline.Count != _knotCount || spline.Closed) return false;
                for (int i = 0; i < _knotCount; i++) if (!spline[i].Equals(_knots[i])) return false;
                return true;
            }
        }
        public float Length => _distances == null ? 0 : _distances[Samples];
        public Vector3 Axis => transform.right.normalized;
        public Vector3 EntryPosition => IsValid ? _points[0] : transform.position;
        public float EntryCaptureDistance => _captureDistance;
        public float CaptureStartS => 0;
        public float CaptureEndS => Mathf.Min(_captureLength, Length);
        public float MaxDuration => _maxDuration;
        public float ProjectionReach => _projectionReach;
        private void Awake() => Rebuild();
        private void OnValidate() { _valid = false; }
        public void Configure(RailInputSection[] sections, float captureDistance = .5f,
            float captureLength = 1.5f, float maxDuration = 20)
        {
            ValidateSections(sections);
            Positive(captureDistance, nameof(captureDistance)); Positive(captureLength, nameof(captureLength)); Positive(maxDuration, nameof(maxDuration));
            _sections = Array.ConvertAll(sections, s => s.Copy());
            _captureDistance = captureDistance; _captureLength = captureLength; _maxDuration = maxDuration;
            Rebuild();
        }
        public bool Rebuild()
        {
            _valid = false;
            try
            {
                ValidateSections(_sections);
                Positive(_captureDistance, nameof(_captureDistance)); Positive(_captureLength, nameof(_captureLength)); Positive(_maxDuration, nameof(_maxDuration));
                var container = GetComponent<SplineContainer>();
                var spline = container.Spline;
                if (spline == null || spline.Count < 2 || spline.Closed || Vector3.Dot(transform.up, Vector3.up) < .99999f) return false;
                _matrix = transform.localToWorldMatrix; _knotCount = spline.Count;
                _knots = new BezierKnot[_knotCount];
                for (int k = 0; k < _knotCount; k++) _knots[k] = spline[k];
                _points = new Vector3[Samples + 1]; _tangents = new Vector3[Samples + 1]; _distances = new float[Samples + 1];
                _planeNormal = Vector3.Cross(Axis, Vector3.up).normalized;
                _projectionReach = 0;
                for (int i = 0; i <= Samples; i++)
                {
                    float t = (float)i / Samples;
                    Vector3 p = _matrix.MultiplyPoint3x4((Vector3)SplineUtility.EvaluatePosition(spline, t));
                    Vector3 tangent = _matrix.MultiplyVector((Vector3)SplineUtility.EvaluateTangent(spline, t));
                    // Linear节点的Bezier导数可为零：开放端点采用单边弦，
                    // 内部节点只在前后方向未折返时使用有限差分，真正尖点仍拒绝。
                    if (Finite(tangent) && tangent.sqrMagnitude < .00000001f)
                    {
                        Vector3 before = i > 0 ? _matrix.MultiplyPoint3x4((Vector3)SplineUtility.EvaluatePosition(spline, (float)(i - 1) / Samples)) : p;
                        Vector3 after = i < Samples ? _matrix.MultiplyPoint3x4((Vector3)SplineUtility.EvaluatePosition(spline, (float)(i + 1) / Samples)) : p;
                        Vector3 incoming = p - before, outgoing = after - p;
                        if (i > 0 && i < Samples && (incoming.sqrMagnitude < .000000000001f ||
                            outgoing.sqrMagnitude < .000000000001f || Vector3.Dot(incoming.normalized, outgoing.normalized) < -.1f)) return false;
                        tangent = after - before;
                    }
                    if (!Finite(p) || !Finite(tangent) || tangent.sqrMagnitude < .000000000001f) return false;
                    _points[i] = p; _tangents[i] = tangent.normalized;
                    if (Mathf.Abs(Vector3.Dot(p - _points[0], _planeNormal)) > .005f ||
                        Mathf.Abs(Vector3.Dot(_tangents[i], _planeNormal)) > .001f) return false;
                    if (i > 0)
                    {
                        float ds = Vector3.Distance(p, _points[i - 1]);
                        if (ds < .0000001f || Vector3.Dot(_tangents[i - 1], _tangents[i]) < -.1f) return false;
                        _distances[i] = _distances[i - 1] + ds;
                    }
                    Vector3 flat = p - _points[0]; flat.y = 0;
                    _projectionReach = Mathf.Max(_projectionReach, flat.magnitude + _captureDistance);
                }
                if (!Finite(Length) || Length < .01f) return false;
                _cachedSections = Array.ConvertAll(_sections, s => s.Copy());
                _valid = true;
                return true;
            }
            catch (ArgumentException) { return false; }
        }
        public Vector3 EvaluateDistance(float s) { Locate(s, out int i, out float t); return Vector3.Lerp(_points[i], _points[i + 1], t); }
        public Vector3 TangentDistance(float s) { Locate(s, out int i, out float t); return Vector3.Slerp(_tangents[i], _tangents[i + 1], t).normalized; }
        public Vector3 UpDistance(float s) => Vector3.Cross(_planeNormal, TangentDistance(s)).normalized;
        public RailInputSection GetSection(float s)
        {
            if (!IsValid || !Finite(s)) throw new InvalidOperationException("输入轨道缓存无效，请先Rebuild。");
            float n = Mathf.Clamp01(s / Length);
            for (int i = _cachedSections.Length - 1; i >= 0; i--)
                if (n >= _cachedSections[i].StartNormalized) return _cachedSections[i].Copy();
            return _cachedSections[0].Copy();
        }
        public int GetRequiredInput(float s) => GetSection(s).RequiredInput;
        private void Locate(float s, out int index, out float t)
        {
            if (!IsValid || !Finite(s)) throw new InvalidOperationException("输入轨道缓存无效，请先Rebuild。");
            s = Mathf.Clamp(s, 0, Length);
            int found = Array.BinarySearch(_distances, s);
            index = found >= 0 ? Mathf.Min(found, Samples - 1) : Mathf.Clamp(~found - 1, 0, Samples - 1);
            t = Mathf.InverseLerp(_distances[index], _distances[index + 1], s);
        }
        public bool TryCapture(Vector3 foot, out float s, out Vector3 point)
        {
            s = 0; point = default;
            if (!IsValid || !Finite(foot)) return false;
            float best = float.PositiveInfinity;
            for (int i = 0; i < Samples && _distances[i] < CaptureEndS; i++)
            {
                float end = Mathf.Min(_distances[i + 1], CaptureEndS);
                Vector3 a = _points[i], b = EvaluateDistance(end), segment = b - a;
                float fraction = segment.sqrMagnitude > 0 ? Mathf.Clamp01(Vector3.Dot(foot - a, segment) / segment.sqrMagnitude) : 0;
                Vector3 p = a + segment * fraction;
                float sq = (p - foot).sqrMagnitude;
                if (sq >= best) continue;
                best = sq; s = Mathf.Lerp(_distances[i], end, fraction); point = p;
            }
            return best <= _captureDistance * _captureDistance;
        }
        private static void ValidateSections(RailInputSection[] sections)
        {
            if (sections == null || sections.Length == 0 || sections.Length > 32) throw new ArgumentException("轨道需要1至32段输入配置。");
            float previous = -1;
            foreach (var section in sections)
            {
                if (section == null || !Finite(section.StartNormalized) || section.StartNormalized < 0 || section.StartNormalized >= 1 ||
                    section.StartNormalized <= previous || (section.RequiredInput != -1 && section.RequiredInput != 1)) throw new ArgumentException("输入段须从0开始严格递增，方向只能为-1或1。");
                Positive(section.Acceleration, nameof(section.Acceleration)); Positive(section.TargetSpeed, nameof(section.TargetSpeed)); Positive(section.WrongDeceleration, nameof(section.WrongDeceleration));
                previous = section.StartNormalized;
            }
            if (sections[0].StartNormalized != 0) throw new ArgumentException("首段必须从0开始。");
        }
        internal static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
        private static bool Finite(Vector3 p) => Finite(p.x) && Finite(p.y) && Finite(p.z);
        private static void Positive(float f, string name) { if (!Finite(f) || f <= 0) throw new ArgumentOutOfRangeException(name); }
    }
}
