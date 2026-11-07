using UnityEngine;

namespace TeachersCat.Core
{
    /// <summary>
    /// 按物理步移动的物体在画面上的平滑：记录最近两步的位置，渲染时按本帧在两步之间的进度插值（晚一步，约 8 毫秒）。
    /// 物体本身（碰撞）位置不变，只把显示用的子物体（SetTarget）挪到插值位置；物理步之前挪回去。
    /// 帧率与物理步对不齐时（编辑器、掉帧）画面才不会一顿一顿。镜头用 Position 跟随同一个插值位置。
    /// </summary>
    [DefaultExecutionOrder(1000), DisallowMultipleComponent]
    public sealed class FixedStepInterpolation : MonoBehaviour
    {
        // 一步之内超过这个距离视为瞬移（重开、出生），不插值
        private const float TeleportDistance = 1f;

        private Transform _target;
        private Vector3 _previous, _current, _applied, _position;
        private bool _ready;
        private int _frame = -1;

        /// <summary>本帧画面上的位置（物理步之间插值）；镜头的 LateUpdate 先于本组件时也取到本帧的值。</summary>
        public Vector3 Position
        {
            get
            {
                if (_frame == Time.frameCount) return _position;
                _frame = Time.frameCount;
                Restore();
                var now = transform.position;
                // 物理步之外被挪动（重开、演出）时直接跳过去
                if (!_ready || (now - _current).sqrMagnitude > 1e-8f) { _previous = _current = now; _ready = true; }
                float t = Time.fixedDeltaTime > 0 ? Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime) : 1;
                _position = Vector3.LerpUnclamped(_previous, _current, t);
                return _position;
            }
        }

        /// <summary>指定显示用的子物体（如猫的精灵面片），不得是带碰撞的物体。</summary>
        public void SetTarget(Transform target)
        {
            Restore();
            _target = target && target != transform && target.IsChildOf(transform) ? target : null;
        }

        private void OnEnable()
        {
            _ready = false;
            _frame = -1;
        }

        private void OnDisable() => Restore();

        // 执行顺序最后：其他组件本步移动完之后记录
        private void FixedUpdate()
        {
            Restore();
            Record(transform.position);
        }

        private void LateUpdate()
        {
            var position = Position;
            if (!_target) return;
            Restore();
            _applied = position - transform.position;
            _target.position += _applied;
        }

        private void Record(Vector3 position)
        {
            _previous = _ready && (position - _current).sqrMagnitude < TeleportDistance * TeleportDistance ? _current : position;
            _current = position;
            _ready = true;
        }

        private void Restore()
        {
            if (_target && _applied != Vector3.zero) _target.position -= _applied;
            _applied = Vector3.zero;
        }
    }
}
