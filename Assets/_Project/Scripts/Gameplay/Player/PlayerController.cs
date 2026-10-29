using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 玩家控制器：水平位置沿当前玩法路径移动（弧长 s），竖直方向由跳跃与重力决定；
    /// 所在路径与自动切换由 PathFollower 负责。
    /// 当前版本以 CharacterController 处理碰撞，仅包含移动与基础跳跃（含土狼时间、跳跃缓冲、松键短跳）。
    /// </summary>
    [RequireComponent(typeof(CharacterController), typeof(PathFollower))]
    public class PlayerController : MonoBehaviour
    {
        [SerializeField] private PlayerVisual _visual;

        [Header("移动")]
        [Tooltip("最高水平速度（米/秒）")]
        [SerializeField, Min(0)] private float _runSpeed = 4.5f;
        [SerializeField, Min(0)] private float _groundAcceleration = 40f;
        [SerializeField, Min(0)] private float _airAcceleration = 25f;
        [Tooltip("偏离路径时横向回到路径的最大速度（米/秒），使切换路径时平滑滑入而非瞬移")]
        [SerializeField, Min(.1f)] private float _pathSnapSpeed = 5f;

        [Header("跳跃")]
        [Tooltip("按住跳跃键时的最大跳跃高度（米）")]
        [SerializeField, Min(0)] private float _jumpHeight = 2f;
        [Tooltip("上升阶段的重力加速度（米/秒²）")]
        [SerializeField, Min(.1f)] private float _gravity = 30f;
        [Tooltip("下落阶段的重力倍率，使下落比上升更快")]
        [SerializeField, Min(1)] private float _fallGravityMultiplier = 1.6f;
        [Tooltip("上升中松开跳跃键时的重力倍率，实现短按小跳")]
        [SerializeField, Min(1)] private float _jumpReleaseGravityMultiplier = 2.5f;
        [SerializeField, Min(0)] private float _maxFallSpeed = 20f;
        [Tooltip("离开地面后仍可起跳的时间（秒）")]
        [SerializeField, Min(0)] private float _coyoteTime = .1f;
        [Tooltip("落地前提前按下跳跃键仍然有效的时间（秒）")]
        [SerializeField, Min(0)] private float _jumpBufferTime = .12f;

        private const float GroundStickSpeed = -2f;
        private const float ProjectSearchRadius = 2f;

        private CharacterController _controller;
        private PathFollower _follower;
        private InputReader _input;
        private float _horizontalSpeed;
        private float _verticalSpeed;
        private float _coyoteTimer;
        private float _jumpBufferTimer;

        public bool IsGrounded => _controller.isGrounded;

        /// <summary>朝向：1 为路径正方向（屏幕右），-1 为反方向。</summary>
        public int Facing { get; private set; } = 1;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _follower = GetComponent<PathFollower>();
            _input = GameServices.Input;
        }

        private void Start()
        {
            if (!_follower.HasPath)
            {
                Debug.LogError("PathFollower 未指定有效的初始路径", this);
                enabled = false;
                return;
            }
            SnapToPath();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float moveInput = _input.Move;

            // 水平速度（沿路径）
            float acceleration = _controller.isGrounded ? _groundAcceleration : _airAcceleration;
            _horizontalSpeed = Mathf.MoveTowards(_horizontalSpeed, moveInput * _runSpeed, acceleration * dt);
            if (moveInput != 0) Facing = moveInput > 0 ? 1 : -1;

            // 跳跃：土狼时间与跳跃缓冲
            _jumpBufferTimer = _input.JumpPressed ? _jumpBufferTime : _jumpBufferTimer - dt;
            _coyoteTimer = _controller.isGrounded ? _coyoteTime : _coyoteTimer - dt;
            if (_jumpBufferTimer > 0 && _coyoteTimer > 0)
            {
                _verticalSpeed = Mathf.Sqrt(2 * _gravity * _jumpHeight);
                _jumpBufferTimer = 0;
                _coyoteTimer = 0;
            }

            // 重力
            float gravity = _gravity;
            if (_verticalSpeed < 0) gravity *= _fallGravityMultiplier;
            else if (!_input.JumpHeld) gravity *= _jumpReleaseGravityMultiplier;
            _verticalSpeed = Mathf.Max(_verticalSpeed - gravity * dt, -_maxFallSpeed);
            if (_controller.isGrounded && _verticalSpeed < 0) _verticalSpeed = GroundStickSpeed;

            // 沿路径的位移，加上把横向偏差拉回路径的修正（限速，切换路径时平滑滑入）
            var path = _follower.Path;
            float s = _follower.S;
            float targetS = path.Table.Clamp(s + _horizontalSpeed * dt);
            var delta = path.Evaluate(targetS) - path.Evaluate(s);
            var onPath = path.Evaluate(s);
            var correction = Vector3.ClampMagnitude(new Vector3(onPath.x - transform.position.x, 0, onPath.z - transform.position.z), _pathSnapSpeed * dt);
            delta += correction;
            delta.y = _verticalSpeed * dt;

            var flags = _controller.Move(delta);
            if ((flags & CollisionFlags.Above) != 0 && _verticalSpeed > 0) _verticalSpeed = 0;

            _follower.Resync(ProjectSearchRadius);
            if (Mathf.Abs(_follower.S - targetS) > .01f && (flags & CollisionFlags.Sides) != 0) _horizontalSpeed = 0;

            // 进入连接点时自动切换路径；新路径方向相反时换算速度符号
            if (_follower.TryTraverseLinks(_horizontalSpeed, _controller.isGrounded, out float directionScale))
                _horizontalSpeed *= directionScale;

            if (_visual) _visual.SetFacing(Facing);
        }

        private void SnapToPath()
        {
            var p = _follower.Path.Evaluate(_follower.S);
            p.y = transform.position.y;
            _controller.enabled = false;
            transform.position = p;
            _controller.enabled = true;
        }
    }
}
