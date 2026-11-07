using System;

namespace TeachersCat.Gameplay
{
    /// <summary>行走、独立配置弹道 A/B 跳、墙刷新与限时短冲纯规则；输入、碰撞和显示均由外层注入。</summary>
    public sealed class PlayerRules
    {
        private PlayerMotionConfig _config;
        private JumpMotionConfig ActiveJumpConfig => JumpPhase == JumpPhase.B ? _config.BJump : _config;
        private ChapterAbilitySet _abilities;
        private AccelerationMotionConfig _accelerationConfig;
        private int _accelerationDirection;
        private float _accelerationRequestedS;
        private bool _accelerationDepartureThisStep;
        public bool AccelerationActive { get; private set; }
        public bool AccelerationAirborne { get; private set; }
        /// <summary>轨道驱动持有运动权；外层必须暂停普通 BeginStep/CompleteStep。</summary>
        public bool RailMotionActive { get; private set; }

        public bool TryBeginRailMotion()
        {
            if (!AccelerationActive || RailMotionActive ||
                (AccelerationAirborne && !_accelerationDepartureThisStep)) return false;
            ClearInput(); ClearApex();
            RailMotionActive = true;
            _accelerationDepartureThisStep = false;
            IsGrounded = false; _jumping = true; GroundSpeed = 0;
            _coyoteAvailable = false; _coyoteRemaining = 0; _bAvailable = false;
            return true;
        }

        private static void ValidateRailVelocity(float horizontalSpeed, float verticalSpeed)
        {
            if (float.IsNaN(horizontalSpeed) || float.IsInfinity(horizontalSpeed))
                throw new ArgumentOutOfRangeException(nameof(horizontalSpeed));
            if (float.IsNaN(verticalSpeed) || float.IsInfinity(verticalSpeed))
                throw new ArgumentOutOfRangeException(nameof(verticalSpeed));
            // 使用 double 防止有限 float 分量的平方溢出；合速度仍须可表示。
            double speed = Math.Sqrt((double)horizontalSpeed * horizontalSpeed + (double)verticalSpeed * verticalSpeed);
            if (speed > float.MaxValue) throw new ArgumentOutOfRangeException(nameof(horizontalSpeed), "[PlayerRules] 轨道合速度超出可表示范围。");
        }

        public bool TryReleaseRailMotion(float horizontalSpeed, float verticalSpeed)
        {
            ValidateRailVelocity(horizontalSpeed, verticalSpeed);
            if (!RailMotionActive || _accelerationConfig == null) return false;
            UpdateRailPresentation(horizontalSpeed, verticalSpeed);
            RailMotionActive = false;
            AccelerationAirborne = true; AccelerationElapsed = 0;
            _accelerationDepartureThisStep = false;
            IsGrounded = false; _jumping = true; GroundSpeed = 0;
            _lockedDirection = _accelerationDirection;
            ClearApex();
            return true;
        }

        /// <summary>仅同步外部轨道速度用于显示，不积分轨道位置或消耗机关计时。</summary>
        public void UpdateRailPresentation(float horizontalSpeed, float verticalSpeed)
        {
            ValidateRailVelocity(horizontalSpeed, verticalSpeed);
            if (!RailMotionActive) throw new InvalidOperationException("[PlayerRules] 非轨道状态不能注入轨道显示速度。");
            AirHorizontalSpeed = horizontalSpeed; VerticalSpeed = verticalSpeed;
            AccelerationSpeed = (float)Math.Sqrt((double)horizontalSpeed * horizontalSpeed + (double)verticalSpeed * verticalSpeed);
            if (horizontalSpeed != 0) _accelerationDirection = Math.Sign(horizontalSpeed);
            _lockedDirection = _accelerationDirection; Facing = _accelerationDirection;
        }
        public float AccelerationElapsed { get; private set; }
        public float AccelerationSpeed { get; private set; }

        public bool TryStartAcceleration(AccelerationMotionConfig config, int direction)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if ((direction != -1 && direction != 1) || !IsGrounded || _jumping ||
                DashActive || DashFall || AccelerationActive) return false;
            float initial = Math.Abs(GroundSpeed);
            ClearInput(); ClearApex();
            _accelerationConfig = config; _accelerationDirection = direction;
            AccelerationActive = true; AccelerationAirborne = false; AccelerationElapsed = 0;
            _accelerationDepartureThisStep = false;
            AccelerationSpeed = Math.Max(initial, 0);
            GroundSpeed = direction * AccelerationSpeed; AirHorizontalSpeed = GroundSpeed;
            Facing = direction; VerticalSpeed = 0; _lockedDirection = direction;
            _coyoteAvailable = false; _coyoteRemaining = 0; _bAvailable = false;
            JumpPhase = JumpPhase.None; JumpElapsed = 0;
            return true;
        }

        public bool TryLaunchAcceleration(float angleDegrees)
        {
            if (float.IsNaN(angleDegrees) || float.IsInfinity(angleDegrees) || angleDegrees < 0 || angleDegrees > 89)
                throw new ArgumentOutOfRangeException(nameof(angleDegrees));
            if (!AccelerationActive || RailMotionActive || (AccelerationAirborne && !_accelerationDepartureThisStep)) return false;
            _accelerationDepartureThisStep = false;
            double angle = angleDegrees * Math.PI / 180;
            AirHorizontalSpeed = _accelerationDirection * AccelerationSpeed * (float)Math.Cos(angle);
            VerticalSpeed = AccelerationSpeed * (float)Math.Sin(angle);
            GroundSpeed = 0; IsGrounded = false; _jumping = true;
            AccelerationAirborne = true; ClearApex();
            return true;
        }

        /// <summary>退出机关运动并清除待执行动作；空中保留已有速度，交还普通重力。</summary>
        public void CancelAcceleration()
        {
            RailMotionActive = false;
            if (!AccelerationActive) return;
            AccelerationActive = AccelerationAirborne = false;
            _accelerationDepartureThisStep = false;
            _accelerationConfig = null; AccelerationElapsed = 0; AccelerationSpeed = 0;
            ClearInput(); ClearApex();
            if (IsGrounded) { GroundSpeed = 0; AirHorizontalSpeed = 0; VerticalSpeed = 0; _jumping = false; }
            else { _jumping = true; _lockedDirection = Math.Sign(AirHorizontalSpeed); }
        }

        private PathMotionRequest BuildAccelerationMotion(float dt)
        {
            AccelerationElapsed += dt;
            float ds, dy;
            if (AccelerationAirborne)
            {
                ds = AirHorizontalSpeed * dt;
                dy = VerticalSpeed * dt - .5f * _config.Gravity * dt * dt;
                VerticalSpeed -= _config.Gravity * dt;
            }
            else
            {
                // 在到达目标速度的时刻分段，避免末速度欧拉积分随帧率改变距离。
                float target = Math.Max(AccelerationSpeed, _accelerationConfig.TargetSpeed);
                float accelerating = Math.Min(dt, (target - AccelerationSpeed) / _accelerationConfig.Acceleration);
                ds = _accelerationDirection * (AccelerationSpeed * accelerating +
                    .5f * _accelerationConfig.Acceleration * accelerating * accelerating + target * (dt - accelerating));
                AccelerationSpeed = Math.Min(target, AccelerationSpeed + _accelerationConfig.Acceleration * dt);
                GroundSpeed = _accelerationDirection * AccelerationSpeed;
                AirHorizontalSpeed = GroundSpeed; VerticalSpeed = 0;
                dy = -.002f;
            }
            Facing = _accelerationDirection; _accelerationRequestedS = ds;
            return new PathMotionRequest(ds, dy);
        }

        private void CompleteAcceleration(in MotorResult result)
        {
            if (result.CeilingHit && VerticalSpeed > 0) VerticalSpeed = 0;
            bool landed = AccelerationAirborne && result.Grounded && VerticalSpeed <= 0;
            // 上坡会投影请求位移并报告Sides，只要仍向前就不能当作墙阻挡。
            // 真正墙接触的截断立即退出；无墙时仅在端点等处几乎无法前进才退出。
            float requested = Math.Abs(_accelerationRequestedS);
            float forward = result.ActualDeltaS * _accelerationDirection;
            float blockTolerance = Math.Max(.001f, requested * .00001f);
            bool shortfall = forward + blockTolerance < requested;
            bool blocked = shortfall && (result.WallContact || forward <= blockTolerance);
            if (!AccelerationAirborne && !result.Grounded)
            {
                // 未遇出口就离开支撑时自然飞出，不能冻结在空中。
                AccelerationAirborne = true; _accelerationDepartureThisStep = true;
                _jumping = true; IsGrounded = false;
                VerticalSpeed = -_config.Gravity * _stepDt; GroundSpeed = 0;
            }
            else IsGrounded = result.Grounded && VerticalSpeed <= 0;
            if (landed)
            {
                LandedThisStep = true; _jumping = false; VerticalSpeed = 0;
                AirHorizontalSpeed = 0; _airDashAvailable = true; _lastUsedWallSide = 0;
                _coyoteAvailable = true; _coyoteRemaining = _config.CoyoteTime;
            }
            if (blocked) { AirHorizontalSpeed = 0; GroundSpeed = 0; }
            if (landed || blocked || AccelerationElapsed >= _accelerationConfig.MaxDuration) CancelAcceleration();
        }
        private float _move;
        private GroundSurfaceMotion _groundSurface;
        public float GroundSpeed { get; private set; }
        public SurfaceType SurfaceType => _groundSurface.Type;
        /// <summary>由外层每步注入真实脚下表面；只影响接地行走，不修改空中固定弹道或短冲。</summary>
        public void SetGroundSurface(GroundSurfaceMotion surface) => _groundSurface = surface;
        private int _lockedDirection;
        /// <summary>跳跃的当前水平速度；松开方向时保持，不含冲刺速度。</summary>
        public float AirHorizontalSpeed { get; private set; }
        private float _coyoteRemaining;
        private float _bufferRemaining;
        private long _pendingJump;
        private int _pendingJumpDirection;
        private long _lastSeenJump;
        private bool _hasBufferedJump;
        private bool _coyoteAvailable;
        private bool _jumping;
        private bool _apexEligible, _apexActive;
        private double _apexHangRemaining;
        /// <summary>本 A/B/墙跳段剩余顶点减重预算；进入速度带后只消耗、不续期。</summary>
        public float ApexHangRemaining => (float)_apexHangRemaining;
        private bool _jumpHeld;
        private bool _bAvailable;
        private bool _pendingBEligible;
        private int _pendingDash, _dashDirection;
        private bool _airDashAvailable = true;
        private bool _stepHadDash;
        private float _stepDashDeltaS, _stepOrdinaryDeltaS;
        public bool DashActive { get; private set; }
        public bool DashAirborne { get; private set; }
        public bool DashFall { get; private set; }
        /// <summary>本步短冲部分受水平位移阻挡；端点也算阻挡，但不提前结束短冲。</summary>
        public bool DashBlocked { get; private set; }
        public float DashElapsed { get; private set; }
        public float DashRemaining => DashActive ? Math.Max(0, _config.DashDuration - DashElapsed) : 0;
        public bool DashStartedThisStep { get; private set; }
        public bool DashEndedThisStep { get; private set; }
        public long DashActionInstanceId { get; private set; }
        // 跨到期点时外层应逐段求碰撞；合计请求仅供无分段调用方兼容。
        public bool HasSplitMotion { get; private set; }
        public PathMotionRequest FirstMotion { get; private set; }
        public PathMotionRequest SecondMotion { get; private set; }
        public float FirstMotionDuration { get; private set; }
        public float SecondMotionDuration { get; private set; }
        public JumpPhase JumpPhase { get; private set; }
        public float JumpElapsed { get; private set; }
        /// <summary>中性重力的参考往返时长；启用顶点减重/加速下落后不代表真实滞空时间。</summary>
        public float JumpDuration => 2 * ActiveJumpConfig.ApexTime;
        public bool CanDoubleJump => !AccelerationActive && !DashActive && !DashFall && _bAvailable && _jumping &&
            _abilities.Contains(SkillIds.Jump) && _abilities.Contains(SkillIds.DoubleJump);
        private bool _wallJumpArmed, _pendingWallEligible;
        private int _wallAwayDirection, _lastWallEpoch;
        // 按路径相对墙侧锁定，不依赖碰撞体编号；仅成功蹬墙跳后记录。
        private int _lastUsedWallSide;
        private long _wallRefreshSequence;
        public bool WallJumpArmed => !AccelerationActive && !DashActive && !DashFall && _wallJumpArmed && _abilities.Contains(SkillIds.WallReset) && _abilities.Contains(SkillIds.Jump);
        public bool WallRefreshedThisStep { get; private set; }
        public bool WallJumpStartedThisStep { get; private set; }
        private float _stepDt;
        private const double IdleStretchDelay = 5;
        private double _idleElapsed;
        private bool _crouchHeld, _idleSafeAtStepStart, _idleStretchConsumed;
        /// <summary>伸懒腰是持续显示事实，不限制运动；只由输入、安全条件或权限撤销中断。</summary>
        public bool IdleStretchActive { get; private set; }
        public float IdleElapsed => (float)_idleElapsed;
        /// <summary>仅在 CompleteStep 启动时置位，下次 BeginStep 清除；即时输入不会抹掉启动事件。</summary>
        public bool IdleStretchStartedThisStep { get; private set; }
        public long IdleStretchActionId { get; private set; }
        public int Facing { get; private set; } = 1;
        public bool IsGrounded { get; private set; }
        public bool IsJumping => _jumping;
        public float VerticalSpeed { get; private set; }
        private float _stunRemaining;
        /// <summary>眩晕中：不能移动和跳跃，仍受重力。</summary>
        public bool StunActive => _stunRemaining > 0;
        public float StunRemaining => _stunRemaining;
        /// <summary>眩晕在本步结束；外层据此按当前真实按键重建输入。</summary>
        public bool StunEndedThisStep { get; private set; }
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
            if (!IsGrounded || IsJumping || DashActive || AccelerationActive) throw new InvalidOperationException("[PlayerRules] 只能在接地且未执行跳跃或短冲时重新应用配置。");
            _config = config;
            SetAbilities(abilities);
            Reset(true);
        }

        public void SetAbilities(ChapterAbilitySet abilities)
        {
            _abilities = abilities ?? ChapterAbilitySet.Empty;
            if (!_abilities.Contains(SkillIds.IdleStretch)) InterruptIdleStretch();
        }
        /// <summary>任何有效玩法操作（包括未授权操作）重开无操作周期；不清除本步启动事件。</summary>
        public void NotifyActivity()
        {
            InterruptIdleStretch();
            _idleStretchConsumed = false;
            _idleSafeAtStepStart = false;
        }
        public void SetCrouchHeld(bool held)
        {
            if (_crouchHeld != held) NotifyActivity();
            _crouchHeld = held;
        }
        /// <summary>
        /// 眩晕：立刻停止水平移动并清除输入；持续期间方向、跳跃、短冲一律丢弃，重力照常（上升中的速度归零）。
        /// 结束时不恢复任何输入，由外层按当前真实按键重建。
        /// </summary>
        public void ApplyStun(float duration)
        {
            if (float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0) return;
            _stunRemaining = 0;
            ClearInput();
            GroundSpeed = 0; AirHorizontalSpeed = 0; _lockedDirection = 0;
            if (VerticalSpeed > 0) VerticalSpeed = 0;
            ClearApex();
            DashActive = DashFall = DashBlocked = false;
            _bAvailable = false;
            _stunRemaining = duration;
        }
        /// <summary>演出用：在地面上原地停住（不滑），direction 不为 0 时同时转向。</summary>
        public void HaltInPlace(int direction)
        {
            if (direction != 0) Facing = Math.Sign(direction);
            if (!IsGrounded) return;
            GroundSpeed = 0; AirHorizontalSpeed = 0; _move = 0;
        }
        public void AcceptMove(float move)
        {
            if (StunActive) return;
            if (float.IsNaN(move) || float.IsInfinity(move)) return;
            float next = move > .01f ? 1 : move < -.01f ? -1 : 0;
            if (next != 0 || next != _move) NotifyActivity();
            _move = next;
        }
        /// <summary>只缓存合法方向的动作意图；能力与空冲次数一律在 BeginStep 鉴权。</summary>
        public void AcceptDash(int direction)
        {
            if (direction != -1 && direction != 1 || StunActive) return;
            NotifyActivity();
            if (!AccelerationActive) _pendingDash = direction;
        }
        public void PressJump(long sequence)
        {
            if (sequence <= _lastSeenJump) return;
            _lastSeenJump = sequence;
            if (StunActive || _jumpHeld) return;
            NotifyActivity();
            _jumpHeld = true;
            // 短冲及专用下落期间只更新按住/去重历史，不能形成落地缓冲。
            if (DashActive || DashFall || AccelerationActive) return;
            // B 资格必须在新按下发生时就成立，不能把起跳前同批输入带到 A 段变成 B。
            _pendingWallEligible = WallJumpArmed && sequence > _wallRefreshSequence;
            _pendingBEligible = CanDoubleJump;
            if (!IsGrounded && !(_coyoteAvailable && _coyoteRemaining > 0) &&
                !_pendingWallEligible && !_pendingBEligible && !_config.BufferUnavailableAirJump) return;
            _pendingJump = sequence;
            _pendingJumpDirection = (int)_move;
            _bufferRemaining = _config.JumpBufferTime;
            _hasBufferedJump = true;
        }
        public void ReleaseJump()
        {
            if (_jumpHeld) NotifyActivity();
            _jumpHeld = false;
        }

        public void ClearInput(float move = 0, bool jumpHeld = false)
        {
            NotifyActivity();
            AcceptMove(move);
            _crouchHeld = false;
            _jumpHeld = jumpHeld;
            _pendingDash = 0;
            _pendingBEligible = false;
            _pendingWallEligible = false;
            _wallJumpArmed = false;
            _hasBufferedJump = false;
            _bufferRemaining = 0;
        }
        public void Reset(bool grounded)
        {
            _stunRemaining = 0; StunEndedThisStep = false;
            CancelAcceleration();
            AccelerationElapsed = 0; AccelerationSpeed = 0;
            ClearInput();
            GroundSpeed = 0; AirHorizontalSpeed = 0; _groundSurface = GroundSurfaceMotion.Normal;
            IdleStretchStartedThisStep = false; IdleStretchActionId = 0;
            IsGrounded = grounded; VerticalSpeed = 0; _jumping = false;
            ClearApex();
            JumpPhase = JumpPhase.None; JumpElapsed = 0; _bAvailable = false;
            _lockedDirection = 0; _coyoteAvailable = grounded;
            _coyoteRemaining = grounded ? _config.CoyoteTime : 0;
            JumpStartedThisStep = LandedThisStep = false;
            WallRefreshedThisStep = WallJumpStartedThisStep = false;
            _lastWallEpoch = 0; _wallRefreshSequence = _lastSeenJump;
            _wallAwayDirection = 0; _lastUsedWallSide = 0;
            DashActive = DashAirborne = DashFall = DashBlocked = false;
            DashStartedThisStep = DashEndedThisStep = false;
            DashElapsed = 0; DashActionInstanceId = 0; _dashDirection = 0;
            _airDashAvailable = true; _stepHadDash = false;
            _stepDashDeltaS = _stepOrdinaryDeltaS = 0;
            HasSplitMotion = false;
            FirstMotion = SecondMotion = default;
            FirstMotionDuration = SecondMotionDuration = 0;
        }
        public PathMotionRequest BeginStep(float dt)
        {
            if (RailMotionActive) throw new InvalidOperationException("[PlayerRules] 轨道驱动期间不能推进普通运动。");
            if (dt <= 0 || float.IsNaN(dt) || float.IsInfinity(dt)) throw new ArgumentOutOfRangeException(nameof(dt), "[PlayerRules] 时间步长必须为大于零的有限数值。");
            _stepDt = dt;
            _accelerationDepartureThisStep = false;
            IdleStretchStartedThisStep = false;
            StunEndedThisStep = false;
            if (StunActive)
            {
                _stunRemaining -= dt;
                if (_stunRemaining <= .000001f)
                {
                    _stunRemaining = 0;
                    StunEndedThisStep = true;
                }
            }
            // 即时减速表面在本步起点已经停止，保持旧 Normal 松键即开始 idle 计时。
            // 有限减速（冰面）仍须保留非零速度，不能把刹停步整段算作静止。
            if (IsGrounded && !AccelerationActive && !DashActive && !DashFall && _move == 0 && _groundSurface.Deceleration == 0)
                GroundSpeed = 0;
            _idleSafeAtStepStart = IsIdleSafe();
            if (!_idleSafeAtStepStart) InterruptIdleStretch();
            DashStartedThisStep = DashEndedThisStep = false; DashBlocked = false;
            HasSplitMotion = false; FirstMotion = SecondMotion = default;
            FirstMotionDuration = SecondMotionDuration = 0;
            _stepHadDash = false; _stepDashDeltaS = _stepOrdinaryDeltaS = 0;
            JumpStartedThisStep = LandedThisStep = false;
            bool canJump = IsGrounded || (_coyoteAvailable && _coyoteRemaining > 0);
            WallRefreshedThisStep = WallJumpStartedThisStep = false;
            if (AccelerationActive) return BuildAccelerationMotion(dt);
            bool startWall = _pendingWallEligible && WallJumpArmed && _pendingJump > _wallRefreshSequence;
            bool startB = !startWall && _pendingBEligible && CanDoubleJump;
            if (!DashActive && !DashFall && _hasBufferedJump && _bufferRemaining >= 0 && (canJump || startWall || startB) && _abilities.Contains(SkillIds.Jump))
            {
                _hasBufferedJump = false;
                LastConsumedJumpSequence = _pendingJump;
                _coyoteAvailable = false; _coyoteRemaining = 0;
                _jumping = true; IsGrounded = false; GroundSpeed = 0;
                if (startWall) _lockedDirection = _wallAwayDirection;
                else if (!startB || _pendingJumpDirection != 0) _lockedDirection = _pendingJumpDirection;
                WallJumpStartedThisStep = startWall;
                if (startWall) _lastUsedWallSide = _wallAwayDirection;
                _wallJumpArmed = false; _pendingWallEligible = false;
                JumpPhase = startB ? JumpPhase.B : JumpPhase.A;
                _bAvailable = !startB && _abilities.Contains(SkillIds.DoubleJump);
                _pendingBEligible = false;
                JumpElapsed = 0;
                // 中立 B 继承当前空中速度；新 A/墙跳按初始方向建立速度，随后按各段配置空中操控。
                var jumpConfig = ActiveJumpConfig;
                if (!startB || _pendingJumpDirection != 0)
                    AirHorizontalSpeed = _lockedDirection * jumpConfig.HorizontalJumpSpeed;
                if (_lockedDirection != 0) Facing = _lockedDirection;
                VerticalSpeed = jumpConfig.JumpSpeed;
                _apexHangRemaining = jumpConfig.ApexHangTime;
                _apexActive = false;
                _apexEligible = jumpConfig.ApexHangTime > 0 && jumpConfig.ApexSpeedThreshold > 0;
                ActionInstanceId++;
                JumpStartedThisStep = true;
            }
            // 合法跳跃优先，同批短冲意图不能带到下一步。
            int dashIntent = _pendingDash; _pendingDash = 0;
            if (!JumpStartedThisStep && !DashActive && !DashFall && dashIntent != 0 &&
                _abilities.Contains(SkillIds.Dash) &&
                (IsGrounded || (_airDashAvailable && _abilities.Contains(SkillIds.AirDash))))
                StartDash(dashIntent);
            if (DashActive) return BuildDashMotion(dt);
            if (DashFall)
            {
                float fallY = VerticalSpeed * dt - .5f * _config.Gravity * dt * dt;
                VerticalSpeed -= _config.Gravity * dt;
                return new PathMotionRequest(0, fallY);
            }
            return BuildOrdinaryMotion(dt);
        }

        private PathMotionRequest BuildOrdinaryMotion(float dt)
        {
            float horizontal;
            if (IsGrounded)
            {
                // 与 MoveTowards 等价的纯数值速度推进；本步采用末速度积分位移（非解析摩擦轨迹）。
                horizontal = AdvanceGroundSpeed(dt);
                if (_move != 0) Facing = (int)_move;
                VerticalSpeed = 0;
            }
            else if (_jumping)
            {
                if (_move != 0)
                {
                    var jumpConfig = ActiveJumpConfig;
                    float target = _move * jumpConfig.HorizontalJumpSpeed;
                    if (jumpConfig.InstantAirControl) AirHorizontalSpeed = target;
                    else if (jumpConfig.AirControlAcceleration > 0)
                        AirHorizontalSpeed = MoveTowards(AirHorizontalSpeed, target, jumpConfig.AirControlAcceleration, dt);
                }
                // 中立输入保持速度，不引入空中摩擦。
                horizontal = AirHorizontalSpeed;
                if (horizontal != 0) Facing = Math.Sign(horizontal);
            }
            else horizontal = _lockedDirection * _config.WalkSpeed;
            float dy = IsGrounded ? -.5f * _config.Gravity * dt * dt : IntegrateOrdinaryGravity(dt);
            return new PathMotionRequest(horizontal * dt, dy);
        }

        private void ClearApex()
        {
            _apexEligible = _apexActive = false;
            _apexHangRemaining = 0;
        }

        private float IntegrateOrdinaryGravity(float dt)
        {
            var jumpConfig = ActiveJumpConfig;
            double velocity = VerticalSpeed, remaining = dt, displacement = 0;
            double threshold = jumpConfig.ApexSpeedThreshold;
            // 竖直速度单调递减，最多跨过 +阈值、零、-阈值及一次预算到期；
            // 八次迭代提供明确上界，不以 dt 大小增加循环次数。
            for (int i = 0; i < 8 && remaining > 0; i++)
            {
                if (_apexActive && (velocity <= -threshold || _apexHangRemaining <= 0)) ClearApex();
                if (_apexEligible && velocity <= threshold)
                {
                    _apexEligible = false;
                    if (velocity > -threshold && _apexHangRemaining > 0) _apexActive = true;
                    else ClearApex();
                }
                double gravity = (double)jumpConfig.Gravity * (_apexActive ? jumpConfig.ApexGravityMultiplier :
                    velocity > 0 ? 1d : jumpConfig.FallGravityMultiplier);
                double slice = remaining;
                double boundary = velocity > threshold ? threshold : velocity > 0 ? 0 :
                    velocity > -threshold ? -threshold : double.NegativeInfinity;
                double boundaryTime = (velocity - boundary) / gravity;
                if (boundaryTime < slice) slice = boundaryTime;
                if (_apexActive && _apexHangRemaining < slice) slice = _apexHangRemaining;
                displacement += velocity * slice - .5d * gravity * slice * slice;
                velocity -= gravity * slice;
                if (slice == boundaryTime) velocity = boundary;
                if (_apexActive) _apexHangRemaining = Math.Max(0, _apexHangRemaining - slice);
                remaining -= slice;
            }
            // 边界恰好落在步末时也立即清理已耗尽/已离开速度带的预算。
            if (_apexActive && (velocity <= -threshold || _apexHangRemaining <= 0)) ClearApex();
            VerticalSpeed = (float)velocity;
            return (float)displacement;
        }
        private float AdvanceGroundSpeed(float dt)
        {
            float target = _move * _config.WalkSpeed * _groundSurface.SpeedMultiplier;
            // 湿滑：打滑时按反方向键立刻转身，不经过刹停。
            if (GroundSpeed * target < 0 && _groundSurface.InstantReverse) GroundSpeed = 0;
            // 反向先用减速度刹停；同一步剩余时间再按加速度反向启动。
            if (GroundSpeed * target < 0)
            {
                float brakingTime = _groundSurface.Deceleration == 0 ? 0 : Math.Abs(GroundSpeed) / _groundSurface.Deceleration;
                if (brakingTime >= dt)
                {
                    GroundSpeed = MoveTowards(GroundSpeed, 0, _groundSurface.Deceleration, dt);
                    return GroundSpeed;
                }
                GroundSpeed = 0;
                dt -= brakingTime;
            }
            float rate = Math.Abs(target) > Math.Abs(GroundSpeed) ? _groundSurface.Acceleration : _groundSurface.Deceleration;
            GroundSpeed = MoveTowards(GroundSpeed, target, rate, dt);
            return GroundSpeed;
        }

        private static float MoveTowards(float current, float target, float rate, float dt)
        {
            float delta = target - current;
            float maxDelta = rate * dt;
            if (rate == 0 || Math.Abs(delta) <= maxDelta) return target;
            return current + Math.Sign(delta) * maxDelta;
        }

        private void StartDash(int direction)
        {
            GroundSpeed = 0;
            AirHorizontalSpeed = 0;
            DashActive = true; DashAirborne = !IsGrounded; DashFall = false;
            DashBlocked = false; DashElapsed = 0; _dashDirection = direction;
            Facing = direction; _lockedDirection = direction;
            if (DashAirborne) { _airDashAvailable = false; VerticalSpeed = 0; }
            _jumping = false; JumpPhase = JumpPhase.None; JumpElapsed = 0;
            ClearApex();
            _bAvailable = _pendingBEligible = false;
            _wallJumpArmed = _pendingWallEligible = false;
            _coyoteAvailable = false; _coyoteRemaining = 0;
            _hasBufferedJump = false; _bufferRemaining = 0;
            ActionInstanceId++; DashActionInstanceId = ActionInstanceId;
            DashStartedThisStep = true;
        }

        private PathMotionRequest BuildDashMotion(float dt)
        {
            _stepHadDash = true;
            float duration = _config.DashDuration;
            float left = Math.Max(0, duration - DashElapsed);
            float dashDt = Math.Min(dt, left);
            float rest = Math.Max(0, dt - dashDt);
            _stepDashDeltaS = _dashDirection * _config.DashSpeed * dashDt;
            float dashY = 0;
            if (!DashAirborne)
            {
                if (IsGrounded) VerticalSpeed = 0;
                dashY = VerticalSpeed * dashDt - .5f * _config.Gravity * dashDt * dashDt;
                VerticalSpeed -= _config.Gravity * dashDt;
            }
            else VerticalSpeed = 0;
            DashElapsed = Math.Min(duration, DashElapsed + dashDt);
            // 累计浮点误差不应多拖一帧；不把容差当额外可运动的时间。
            float tolerance = Math.Min(0.000001f, duration * 0.00001f);
            if (duration - DashElapsed <= tolerance)
            {
                DashElapsed = duration; DashActive = false; DashEndedThisStep = true;
                DashFall = DashAirborne;
                _lockedDirection = DashAirborne ? 0 : (int)_move;
                if (DashAirborne) VerticalSpeed = 0;
            }
            FirstMotion = new PathMotionRequest(_stepDashDeltaS, dashY);
            FirstMotionDuration = dashDt;
            if (rest > 0)
            {
                // 空冲到期从 vy=0 重新落下；地冲保留真实重力且余时采用实时方向。
                float horizontal = DashAirborne ? 0 : IsGrounded ? AdvanceGroundSpeed(rest) : _move * _config.WalkSpeed;
                float dy = VerticalSpeed * rest - .5f * _config.Gravity * rest * rest;
                VerticalSpeed -= _config.Gravity * rest;
                _stepOrdinaryDeltaS = horizontal * rest;
                SecondMotion = new PathMotionRequest(_stepOrdinaryDeltaS, dy);
                SecondMotionDuration = rest; HasSplitMotion = true;
            }
            return new PathMotionRequest(FirstMotion.DeltaS + SecondMotion.DeltaS,
                FirstMotion.DeltaY + SecondMotion.DeltaY);
        }

        /// <param name="actualDashDeltaS">分段执行时传第一段真实位移，避免反向余时净抵消导致误判。</param>
        public void CompleteStep(in MotorResult result, float? actualDashDeltaS = null)
        {
            if (RailMotionActive) throw new InvalidOperationException("[PlayerRules] 轨道驱动期间不能回填普通碰撞。");
            bool wasGrounded = IsGrounded;
            if (AccelerationActive) { CompleteAcceleration(result); return; }
            if (_stepHadDash)
            {
                // 单合计结果无法还原各段碰撞 TOI；兼容调用只做位移归因近似。
                // Controller 应逐段执行并传第一段真实值，端点截断无需 SideHit 也会被识别。
                float actual = actualDashDeltaS ?? (result.ActualDeltaS - _stepOrdinaryDeltaS);
                float tolerance = Math.Max(0.00001f, Math.Abs(_stepDashDeltaS) * 0.00001f);
                if (actual * _dashDirection + tolerance < Math.Abs(_stepDashDeltaS)) DashBlocked = true;
            }
            if (_jumping) JumpElapsed += _stepDt;
            if (result.CeilingHit)
            {
                if (VerticalSpeed > 0) VerticalSpeed = 0;
                ClearApex();
            }
            bool grounded = result.Grounded && VerticalSpeed <= 0;
            if (grounded)
            {
                LandedThisStep = !wasGrounded;
                _jumping = false; VerticalSpeed = 0; AirHorizontalSpeed = 0;
                ClearApex();
                JumpPhase = JumpPhase.None; JumpElapsed = 0; _bAvailable = false;
                _pendingBEligible = false;
                _wallJumpArmed = false; _pendingWallEligible = false;
                _lastUsedWallSide = 0;
                _airDashAvailable = true;
                DashFall = false;
                if (!DashActive) DashAirborne = false;
                _coyoteAvailable = !DashActive;
                _coyoteRemaining = DashActive ? 0 : _config.CoyoteTime;
            }
            else if (wasGrounded)
            {
                if (!DashAirborne) VerticalSpeed = -_config.Gravity * _stepDt;
                // 地面短冲离地不转为空冲，仍锁冲刺方向且不能借土狼时间跳跃取消。
                if (!DashActive) _lockedDirection = (int)_move;
                _coyoteAvailable = !DashActive && !DashFall;
                _coyoteRemaining = _coyoteAvailable ? _config.CoyoteTime : 0;
            }
            else if (_coyoteAvailable)
            {
                _coyoteRemaining -= _stepDt;
                if (_coyoteRemaining <= 0) _coyoteAvailable = false;
            }
            IsGrounded = grounded;
            if (!grounded) GroundSpeed = 0;
            ReduceWallContact(result);
            if (_hasBufferedJump)
            {
                _bufferRemaining -= _stepDt;
                if (_bufferRemaining < 0) _hasBufferedJump = false;
            }
            CompleteIdleStretch(result);
        }

        private bool IsIdleSafe() => !StunActive && _abilities.Contains(SkillIds.IdleStretch) && IsGrounded &&
            !_jumping && !AccelerationActive && !DashActive && !DashFall && !_jumpHeld && !_crouchHeld &&
            _move == 0 && GroundSpeed == 0 && VerticalSpeed == 0 && !_hasBufferedJump && _pendingDash == 0;

        private void InterruptIdleStretch()
        {
            IdleStretchActive = false;
            _idleElapsed = 0;
            _idleSafeAtStepStart = false;
        }

        private void CompleteIdleStretch(in MotorResult result)
        {
            // 仅累计整个时间步都安全的真实静止接地；落地步不能把空中时间算入。
            // 允许 CharacterController 的 1e-5 米接触浮点抖动，不把明确位移算作静止。
            const float stationaryTolerance = .00001f;
            if (!_idleSafeAtStepStart || !IsIdleSafe() || !result.Grounded ||
                result.SideHit || result.CeilingHit ||
                !(Math.Abs(result.ActualDeltaS) <= stationaryTolerance) ||
                !(Math.Abs(result.ActualDeltaY) <= stationaryTolerance) ||
                LandedThisStep || JumpStartedThisStep || _stepHadDash)
            {
                InterruptIdleStretch();
                return;
            }
            if (_idleStretchConsumed) return;
            // double 累加避免常见固定 dt 的浮点漂移；微秒容差不应把明显不足 5s 的步提前触发。
            _idleElapsed = Math.Min(IdleStretchDelay, _idleElapsed + _stepDt);
            if (IdleStretchDelay - _idleElapsed > .000001) return;
            _idleElapsed = IdleStretchDelay;
            _idleStretchConsumed = true;
            IdleStretchActive = true;
            IdleStretchStartedThisStep = true;
            ActionInstanceId++;
            IdleStretchActionId = ActionInstanceId;
        }

        private void ReduceWallContact(in MotorResult result)
        {
            if (!result.WallContact)
            {
                // 工作策略：失墙立即清令牌，不提供额外贴墙宽限或悬停。
                _wallJumpArmed = false; _pendingWallEligible = false;
                return;
            }
            // 同侧接触不能保留另一面墙的旧令牌，也不能刷新二段跳次数。
            if (result.WallAwayDirection == _lastUsedWallSide && _lastUsedWallSide != 0)
            {
                _lastWallEpoch = result.WallContactEpoch;
                _wallJumpArmed = false; _pendingWallEligible = false;
                return;
            }
            if (result.WallContactEpoch <= 0 || result.WallContactEpoch == _lastWallEpoch) return;
            // 接触周期先消耗；不能通过贴墙后临时开权限或从地面起跳重复刷新。
            _lastWallEpoch = result.WallContactEpoch;
            if (_stepHadDash || DashActive || DashFall || IsGrounded || !_jumping || !_abilities.Contains(SkillIds.Jump) ||
                !_abilities.Contains(SkillIds.WallReset) ||
                (result.WallAwayDirection != -1 && result.WallAwayDirection != 1)) return;
            _wallJumpArmed = true;
            _wallAwayDirection = result.WallAwayDirection;
            _wallRefreshSequence = _lastSeenJump;
            _bAvailable = _abilities.Contains(SkillIds.DoubleJump);
            // 刷新前的命令不能在刷新后变成墙跳或刚补回的 B。
            _pendingWallEligible = _pendingBEligible = false;
            _hasBufferedJump = false; _bufferRemaining = 0;
            WallRefreshedThisStep = true;
        }
    }
}
