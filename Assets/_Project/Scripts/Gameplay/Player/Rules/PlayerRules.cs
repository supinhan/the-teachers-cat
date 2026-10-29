using System;

namespace TeachersCat.Gameplay
{
    /// <summary>初始行走与固定 A 跳的纯规则；输入、碰撞和显示均由外层注入。</summary>
    public sealed class PlayerRules
    {
        private PlayerMotionConfig _config;
        private ChapterAbilitySet _abilities;
        private float _move;
        private int _lockedDirection;
        private float _coyoteRemaining;
        private float _bufferRemaining;
        private long _pendingJump;
        private int _pendingJumpDirection;
        private long _lastSeenJump;
        private bool _hasBufferedJump;
        private bool _coyoteAvailable;
        private bool _jumping;
        private float _stepDt;
        public int Facing { get; private set; } = 1;
        public bool IsGrounded { get; private set; }
        public bool IsJumping => _jumping;
        public float VerticalSpeed { get; private set; }
        public long LastConsumedJumpSequence { get; private set; }
        public long ActionInstanceId { get; private set; }
        public bool JumpStartedThisStep { get; private set; }
        public bool LandedThisStep { get; private set; }

        public PlayerRules(PlayerMotionConfig config, ChapterAbilitySet abilities)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config), "[PlayerRules] 运动配置不能为空。");
            _abilities = abilities ?? ChapterAbilitySet.Initial;
        }
        /// <summary>仅在接地且未执行跳跃时替换配置，保留朝向、动作编号和输入去重历史。</summary>
        public void ApplyGroundedConfig(PlayerMotionConfig config, ChapterAbilitySet abilities)
        {
            if (config == null) throw new ArgumentNullException(nameof(config), "[PlayerRules] 运动配置不能为空。");
            if (!IsGrounded || IsJumping) throw new InvalidOperationException("[PlayerRules] 只能在接地且未执行跳跃时重新应用配置。");
            _config = config;
            SetAbilities(abilities);
            Reset(true);
        }

        public void SetAbilities(ChapterAbilitySet abilities) => _abilities = abilities ?? ChapterAbilitySet.Empty;
        public void AcceptMove(float move) => _move = move > .01f ? 1 : move < -.01f ? -1 : 0;
        public void PressJump(long sequence)
        {
            if (sequence <= _lastSeenJump) return;
            _lastSeenJump = sequence;
            _pendingJump = sequence;
            _pendingJumpDirection = (int)_move;
            _bufferRemaining = _config.JumpBufferTime;
            _hasBufferedJump = true;
        }
        public void ClearInput(float move = 0)
        {
            AcceptMove(move);
            _hasBufferedJump = false;
            _bufferRemaining = 0;
        }
        public void Reset(bool grounded)
        {
            ClearInput();
            IsGrounded = grounded; VerticalSpeed = 0; _jumping = false;
            _lockedDirection = 0; _coyoteAvailable = grounded;
            _coyoteRemaining = grounded ? _config.CoyoteTime : 0;
            JumpStartedThisStep = LandedThisStep = false;
        }
        public PathMotionRequest BeginStep(float dt)
        {
            if (dt <= 0 || float.IsNaN(dt) || float.IsInfinity(dt)) throw new ArgumentOutOfRangeException(nameof(dt), "[PlayerRules] 时间步长必须为大于零的有限数值。");
            _stepDt = dt;
            JumpStartedThisStep = LandedThisStep = false;
            bool canJump = IsGrounded || (_coyoteAvailable && _coyoteRemaining > 0);
            if (_hasBufferedJump && _bufferRemaining >= 0 && canJump && _abilities.Contains(SkillIds.Jump))
            {
                _hasBufferedJump = false;
                LastConsumedJumpSequence = _pendingJump;
                _coyoteAvailable = false; _coyoteRemaining = 0;
                _jumping = true; IsGrounded = false;
                _lockedDirection = _pendingJumpDirection;
                if (_lockedDirection != 0) Facing = _lockedDirection;
                VerticalSpeed = _config.JumpSpeed;
                ActionInstanceId++;
                JumpStartedThisStep = true;
            }
            float horizontal;
            if (IsGrounded)
            {
                horizontal = _move * _config.WalkSpeed;
                if (_move != 0) Facing = (int)_move;
                VerticalSpeed = 0;
            }
            else horizontal = _jumping ? _lockedDirection * _config.HorizontalJumpSpeed : _lockedDirection * _config.WalkSpeed;
            float dy = IsGrounded ? -.5f * _config.Gravity * dt * dt : VerticalSpeed * dt - .5f * _config.Gravity * dt * dt;
            if (!IsGrounded) VerticalSpeed -= _config.Gravity * dt;
            return new PathMotionRequest(horizontal * dt, dy);
        }
        public void CompleteStep(in MotorResult result)
        {
            bool wasGrounded = IsGrounded;
            if (result.CeilingHit && VerticalSpeed > 0) VerticalSpeed = 0;
            bool grounded = result.Grounded && VerticalSpeed <= 0;
            if (grounded)
            {
                LandedThisStep = !wasGrounded;
                _jumping = false; VerticalSpeed = 0;
                _coyoteAvailable = true;
                _coyoteRemaining = _config.CoyoteTime;
            }
            else if (wasGrounded)
            {
                VerticalSpeed = -_config.Gravity * _stepDt;
                _lockedDirection = (int)_move;
                _coyoteAvailable = true;
                _coyoteRemaining = _config.CoyoteTime;
            }
            else if (_coyoteAvailable)
            {
                _coyoteRemaining -= _stepDt;
                if (_coyoteRemaining <= 0) _coyoteAvailable = false;
            }
            IsGrounded = grounded;
            if (_hasBufferedJump)
            {
                _bufferRemaining -= _stepDt;
                if (_bufferRemaining < 0) _hasBufferedJump = false;
            }
        }
    }
}
