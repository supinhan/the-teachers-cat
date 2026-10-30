using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 移动平台的固定步往返驱动。只提交位移请求，不直接改 Transform/Rigidbody 位置。
    /// 起点使用挂载时的世界位置，终点由 Inspector 的世界偏移定义。
    /// </summary>
    [DefaultExecutionOrder(-150)]
    [DisallowMultipleComponent, RequireComponent(typeof(MovingPlatform))]
    public sealed class MovingPlatformPathDriver : MonoBehaviour
    {
        [SerializeField] private Vector3 _endOffset = new Vector3(0, 2, 0);
        [SerializeField, Min(0.0001f)] private float _speed = 1f;
        [SerializeField, Min(0f)] private float _waitAtEnds;
        [SerializeField] private bool _playOnEnable = true;

        private MovingPlatform _platform;
        private Vector3 _start;
        private Vector3 _end;
        private bool _forward = true;
        private float _waitRemaining;
        private bool _playing;
        private bool _waitingAtEndpoint;

        public Vector3 StartWorldPosition => _start;
        public Vector3 EndWorldPosition => _end;
        public bool IsPlaying => _playing;

        private void Awake()
        {
            _platform = GetComponent<MovingPlatform>();
            _start = transform.position;
            _end = _start + _endOffset;
            _playing = _playOnEnable;
        }

        private void OnEnable()
        {
            if (_platform == null) _platform = GetComponent<MovingPlatform>();
            _playing = _playOnEnable;
        }

        private void OnDisable() => _platform?.CancelPreparedMove();

        /// <summary>运行时暂停或恢复往返；恢复从当前平台位置继续。</summary>
        public void SetPlaying(bool playing)
        {
            _playing = playing;
            if (!playing) _platform?.CancelPreparedMove();
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private void FixedUpdate()
        {
            if (!_playing || !_platform || !_platform.IsConfigurationValid() ||
                !Finite(_speed) || _speed <= 0 || !Finite(_waitAtEnds) || _waitAtEnds < 0 ||
                !Finite(_endOffset.x) || !Finite(_endOffset.y) || !Finite(_endOffset.z)) return;
            // Inspector 运行时改终点偏移也相对最初起点，不重置平台位置。
            _end = _start + _endOffset;
            float dt = Time.fixedDeltaTime;
            Vector3 target = _forward ? _end : _start;
            Vector3 current = _platform.CurrentWorldPosition;
            Vector3 toTarget = target - current;
            float distance = toTarget.magnitude;
            if (distance <= .00001f)
            {
                if (!_waitingAtEndpoint)
                {
                    _waitingAtEndpoint = true;
                    _waitRemaining = _waitAtEnds;
                }
                if (_waitRemaining > 0f)
                {
                    _waitRemaining = Mathf.Max(0f, _waitRemaining - dt);
                    return;
                }
                _waitingAtEndpoint = false;
                _forward = !_forward;
                target = _forward ? _end : _start;
                toTarget = target - current;
                distance = toTarget.magnitude;
            }
            if (distance <= .00001f) return;
            float travel = Mathf.Min(_speed * dt, distance);
            if (!_platform.TryPrepareMove(toTarget / distance * travel, dt)) return;
            // 端点等待只在请求实际到达后开始；阻挡时保持同一个目标并重试。
        }
    }
}
