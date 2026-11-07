using System;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>角色运行时：固定步调用规则与 Motor，跨路径保留动作状态，LateUpdate 同步显示。</summary>
    [RequireComponent(typeof(CharacterController), typeof(PathFollower))]
    [RequireComponent(typeof(PlayerPlatformStepPreparation), typeof(PlatformPassenger))]
    public partial class PlayerController : MonoBehaviour
    {
        [SerializeField] private PlayerVisual _visual;

        private CharacterController _controller;
        private PathFollower _follower;
        private InputReader _input;
        private CharacterControllerMotor _motor;
        private PlatformPassenger _passenger;
        private PathMotionRequest _preparedMotion;
        private readonly System.Collections.Generic.List<Vector3> _triggerSegments = new System.Collections.Generic.List<Vector3>();
        private void RecordTriggerSegment(Vector3 from, Vector3 to) { _triggerSegments.Add(from); _triggerSegments.Add(to); }
        private bool _stepPrepared;
        private bool _wasGrounded;
        private PlayerRules _rules;
        private DirectionDoubleTap _doubleTap;
        private bool _ready;
        private bool _suspended;
        private bool _controlEnabled;
        private bool _cutscene;
        private bool _cutsceneChanged;
        private float _cutsceneMove;
        private int _haltFacing;
        // 演出里的跳跃键：序号从很大的数起，总比玩家真实按键的序号新（规则按序号去重、判断蹬墙资格）
        private long _cutsceneJumpSequence = 1_000_000_000_000;
        private bool _cutsceneJumpPress, _cutsceneJumpRelease;
        private bool _haltPending;
        private float _pendingStun;
        public bool IsReady => _ready;
        public bool IsStunned => _rules != null && _rules.StunActive;
        /// <summary>演出控制中：玩家按键被丢弃，水平输入由演出给定，重力与碰撞照常模拟。</summary>
        public bool IsCutsceneControlled => _cutscene;
        public bool IsControlEnabled => _controlEnabled && _ready;
        private ChapterAbilitySet _abilities = ChapterAbilitySet.Initial;
        public bool IsGrounded => _rules != null && _rules.IsGrounded;
        public bool AccelerationActive => _rules != null && _rules.AccelerationActive;
        public bool AccelerationAirborne => _rules != null && _rules.AccelerationAirborne;
        /// <summary>机关运动只在可控运行阶段进入，不消耗跳跃或冲刺能力。</summary>
        public bool TryStartAcceleration(AccelerationMotionConfig config, int direction)
        {
            if (!_ready || !_controlEnabled || _suspended || _cutscene || !isActiveAndEnabled) return false;
            if (!_rules.TryStartAcceleration(config, direction)) return false;
            _doubleTap.Reset(_input.Move);
            _passenger.CarryAllowed = false;
            _passenger.ClearSupport();
            return true;
        }
        public bool TryLaunchAcceleration(float angleDegrees)
        {
            if (!_ready || !_controlEnabled || _suspended || _cutscene || !isActiveAndEnabled) return false;
            return _rules.TryLaunchAcceleration(angleDegrees);
        }
        public int Facing => _rules != null ? _rules.Facing : 1;
        public PlayerRenderSnapshot Snapshot => _rules != null ? new PlayerRenderSnapshot(_rules) : default;
        public event Action<long> JumpStarted;
        public event Action Landed;
        public event Action WallRefreshed;
        public event Action<long> WallJumpStarted;
        public event Action<long> DashStarted;
        public event Action<long> DashEnded;
        public event Action<long> IdleStretchStarted;
        public event Action<PlayerPresentationEvent> PresentationEvent;
        private long _presentationSequence;

        private void Awake() => EnsureComponents();

        // 显式入口也可早于 Awake 调用；不依赖 Start 建立组件与输入服务。
        private void EnsureComponents()
        {
            _controller = GetComponent<CharacterController>();
            _follower = GetComponent<PathFollower>();
            _input = GameServices.Input;
            _passenger = GetComponent<PlatformPassenger>();
            // 已有场景也需要显式补齐调度入口，不能依赖重新添加 PlayerController。
            if (!_passenger) _passenger = gameObject.AddComponent<PlatformPassenger>();
            if (!GetComponent<PlayerPlatformStepPreparation>()) gameObject.AddComponent<PlayerPlatformStepPreparation>();
            // 猫按物理步移动，画面上的精灵与镜头按它插值（PlayerVisual 指定精灵、PathOrbitCamera 读位置）
            if (!GetComponent<FixedStepInterpolation>()) gameObject.AddComponent<FixedStepInterpolation>();
        }
        /// <summary>通用角色入口：预检成功后一次性重建运动状态，不解析章节或配置资产。</summary>
        public bool TryInitialize(PlayerMotionConfig config, ChapterAbilitySet abilities,
            GameplayPath path, Vector3 spawnPosition, bool controlEnabled = true)
        {
            CharacterController controller = GetComponent<CharacterController>();
            PathFollower follower = GetComponent<PathFollower>();
            float spawnS;
            Vector3 projectedSpawn;
            CharacterControllerMotor motor;
            PlayerRules rules;
            DirectionDoubleTap doubleTap;
            try
            {
                if (config == null || abilities == null || !path || !controller || !follower)
                    throw new ArgumentException("角色入口必须绑定运动配置、能力、有效路径和角色组件。");
                if (!Finite(spawnPosition)) throw new ArgumentException("出生位置必须为有限数值。");
                if (!path.IsValid) throw new ArgumentException("出生路径无效。");
                spawnS = path.Project(spawnPosition);
                projectedSpawn = path.Evaluate(spawnS);
                projectedSpawn.y = spawnPosition.y;
                if (!Finite(spawnS) || !Finite(projectedSpawn)) throw new ArgumentException("出生路径投影无效。");
                motor = new CharacterControllerMotor(controller, follower, config);
                rules = new PlayerRules(config, abilities);
                doubleTap = new DirectionDoubleTap(config.DoubleTapWindow);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                Debug.LogError("[PlayerController] 初始化失败，保留当前状态：" + exception.Message, this);
                return false;
            }

            StopLoopRail(false);
            EnsureComponents();
            SweptTriggerBox.ResetPlayer(this);
            _stepPrepared = false;
            _preparedMotion = default;
            _pendingStun = 0;
            _passenger.ClearOwnStep();
            _passenger.CarryAllowed = false;
            _passenger.ClearSupport();
            _motor?.Dispose();
            bool controllerEnabled = controller.enabled;
            try
            {
                controller.enabled = false;
                follower.Initialize(path, spawnS);
                transform.position = projectedSpawn;
            }
            finally { controller.enabled = controllerEnabled; }
            _railPlayerConfig = config;
            _motor = motor;
            _motor.MotionSegmentCompleted += RecordTriggerSegment;
            _rules = rules;
            _doubleTap = doubleTap;
            _passenger.Bind(motor);
            _abilities = abilities;
            _controlEnabled = controlEnabled;
            Physics.SyncTransforms();
            _rules.Reset(_motor.ProbeGround());
            _wasGrounded = _rules.IsGrounded;
            _ready = true;
            _suspended = true;
            ClearPendingInput();
            if (!enabled) enabled = true;
            ResumeInput();
            if (_visual) _visual.Render(new PlayerRenderSnapshot(_rules));
            return true;
        }

        /// <summary>撤销输入、支撑和临时碰撞；之后可重新初始化。</summary>
        public void Shutdown()
        {
            _controlEnabled = false;
            SweptTriggerBox.ResetPlayer(this);
            EnsureComponents();
            SuspendInput();
            _input.ClearGameplayState();
            _motor?.Dispose();
            _motor = null;
            _rules?.Reset(false);
            if (_visual && _rules != null) _visual.Render(new PlayerRenderSnapshot(_rules));
            _rules = null;
            _doubleTap = null;
            _preparedMotion = default;
            _ready = false;
        }

        public void SetControlEnabled(bool controlEnabled)
        {
            EnsureComponents();
            _controlEnabled = controlEnabled;
            if (controlEnabled) ResumeInput();
            else
            {
                SuspendInput();
                _input?.ClearGameplayState();
            }
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);

        // 配置资产与调试权限由装配层解析；这里只执行通用的接地重配置。
        internal bool TryReconfigure(PlayerMotionConfig config, ChapterAbilitySet abilities)
        {
            if (config == null || abilities == null || !_ready || !isActiveAndEnabled ||
                !_follower.HasPath || !_rules.IsGrounded || _rules.IsJumping || _rules.DashActive || _rules.AccelerationActive) return false;
            var motor = new CharacterControllerMotor(_controller, _follower, config);
            _rules.ApplyGroundedConfig(config, abilities);
            _motor?.Dispose();
            _railPlayerConfig = config;
            _motor = motor;
            _motor.MotionSegmentCompleted += RecordTriggerSegment;
            _passenger.Bind(motor);
            _motor.ProbeGround();
            _doubleTap = new DirectionDoubleTap(config.DoubleTapWindow);
            _abilities = abilities;
            ClearPendingInput();
            return true;
        }

        internal void ClearPendingInput()
        {
            _input?.ClearGameplayState();
            if (_input == null) return;
            _rules?.ClearInput(_input.Move, _input.JumpHeld);
            _doubleTap?.Reset(_input.Move);
        }

        /// <summary>
        /// 演出控制（由 Timeline 每帧设置）：active 期间丢弃玩家按键，以 move（-1…1）作为水平输入；
        /// 与暂停、失焦的输入挂起相互独立。结束时按当前按住的键重建输入状态。
        /// </summary>
        public void SetCutsceneControl(bool active, float move = 0)
        {
            float next = active ? Mathf.Clamp(move, -1, 1) : 0;
            if (active == _cutscene && next == _cutsceneMove) return;
            if (active && !_cutscene) { StopLoopRail(false); _rules?.CancelAcceleration(); }
            _cutsceneChanged |= active != _cutscene;
            _cutscene = active;
            _cutsceneMove = next;
        }

        /// <summary>演出用：下一物理步在地面上原地停住（湿地也不滑），direction 不为 0 时同时转向。</summary>
        public void HaltInPlace(int direction = 0)
        {
            _haltPending = true;
            _haltFacing = direction;
        }

        /// <summary>演出用（技能演示录制）：演出控制期间按下 / 松开跳跃键，下一物理步生效。</summary>
        public void CutsceneJump(bool pressed)
        {
            if (pressed) _cutsceneJumpPress = true;
            else _cutsceneJumpRelease = true;
        }

        /// <summary>演出用：把猫放到路径上 x 处、高度 y（技能演示录制）。</summary>
        public void PlaceAt(float x, float y)
        {
            if (!_ready || _follower == null || !_follower.HasPath) return;
            var path = _follower.Path;
            PlaceOnPath(path, path.Project(new Vector3(x, y, transform.position.z)), y);
        }

        /// <summary>演出用：把猫放到路径上 x 处（高度不变），不重置技能和输入。</summary>
        public void PlaceAtX(float x)
        {
            if (!_ready || _follower == null || !_follower.HasPath) return;
            var path = _follower.Path;
            Vector3 target = transform.position;
            target.x = x;
            float s = path.Project(target);
            PlaceOnPath(path, s, transform.position.y);
        }

        private void PlaceOnPath(GameplayPath path, float s, float y)
        {
            Vector3 position = path.Evaluate(s);
            position.y = y;
            StopLoopRail(false);
            SweptTriggerBox.ResetPlayer(this);
            _passenger.ClearSupport();
            var controller = GetComponent<CharacterController>();
            bool controllerEnabled = controller.enabled;
            controller.enabled = false;
            _follower.Initialize(path, s);
            transform.position = position;
            controller.enabled = controllerEnabled;
            Physics.SyncTransforms();
            _rules.Reset(_motor.ProbeGround());
            _wasGrounded = _rules.IsGrounded;
        }

        /// <summary>眩晕 duration 秒，在下一个模拟步生效：停止移动、清除输入，期间不能移动和跳跃，仍受重力。</summary>
        public void Stun(float duration)
        {
            if (_ready && duration > 0 && !float.IsNaN(duration) && !float.IsInfinity(duration)) _pendingStun = duration;
        }

        /// <summary>替换通用能力集合；授权策略由调用方负责。</summary>
        public void SetAbilities(ChapterAbilitySet abilities)
        {
            _abilities = abilities ?? ChapterAbilitySet.Empty;
            _rules?.SetAbilities(_abilities);
        }
        internal void PreparePlatformFixedStep()
        {
            // 上次准备若在暂停/禁用前未执行，也不能让它占用下一次自身步。
            _motor?.EndMotionStep();
            _stepPrepared = false;
            if (!_ready || _suspended || !_controlEnabled || !isActiveAndEnabled)
            {
                if (_passenger) { _passenger.ClearOwnStep(); _passenger.CarryAllowed = false; _passenger.ClearSupport(); }
                return;
            }
            _passenger.RefreshSupport();
            // 已到达的输入回调在下一个模拟步边界仅消费一次。
            // 玩法时间窗口使用模拟步长，不累计暂停期间的现实时间。
            while (_input.TryDequeue(out var command))
            {
                if (_cutscene) continue;
                // 玩法边沿即使动作尚未解锁，也必须打断装饰待机。
                _rules.NotifyActivity();
                _rules.SetCrouchHeld(command.CrouchHeld);
                switch (command.Kind)
                {
                    case GameplayInputCommandKind.MoveChanged:
                        _rules.AcceptMove(command.Move);
                        break;
                    case GameplayInputCommandKind.DirectionPressed:
                    case GameplayInputCommandKind.DirectionReleased:
                        int dashDirection = _doubleTap.ObserveDirection(command.Direction,
                            command.Kind == GameplayInputCommandKind.DirectionPressed, command.Timestamp, command.Sequence);
                        if (dashDirection != 0) _rules.AcceptDash(dashDirection);
                        break;
                    case GameplayInputCommandKind.DashPressed:
                        _rules.AcceptDash(command.Move > 0 ? 1 : command.Move < 0 ? -1 : _rules.Facing);
                        break;
                    case GameplayInputCommandKind.JumpPressed:
                        // 跳跃边沿打断旧方向手势；同批后续方向不能接地面首击变成空冲。
                        _doubleTap.Reset(command.Move);
                        _rules.PressJump(command.Sequence);
                        break;
                    case GameplayInputCommandKind.JumpReleased: _rules.ReleaseJump(); break;
                    case GameplayInputCommandKind.Reset:
                        _rules.ClearInput(command.Move, command.JumpHeld);
                        _rules.SetCrouchHeld(command.CrouchHeld);
                        _doubleTap.Reset(command.Move);
                        break;
                }
            }
            // 演出开始时松开所有按住的动作；结束时按当前真实按键恢复，不补发演出期间的边沿。
            if (_cutsceneChanged)
            {
                _cutsceneChanged = false;
                if (_cutscene) _rules.ClearInput();
                else
                {
                    _rules.ClearInput(_input.Move, _input.JumpHeld);
                    _rules.SetCrouchHeld(_input.CrouchHeld);
                    _doubleTap.Reset(_input.Move);
                }
            }
            if (_pendingStun > 0)
            {
                _rules.ApplyStun(_pendingStun);
                _doubleTap.Reset();
                _pendingStun = 0;
            }
            if (_cutscene) _rules.AcceptMove(_cutsceneMove);
            if (_cutscene && _cutsceneJumpPress) _rules.PressJump(++_cutsceneJumpSequence);
            if (_cutscene && _cutsceneJumpRelease) _rules.ReleaseJump();
            _cutsceneJumpPress = _cutsceneJumpRelease = false;
            if (_haltPending)
            {
                _haltPending = false;
                _rules.HaltInPlace(_haltFacing);
            }
            _rules.SetGroundSurface(_motor.GroundSurface);
            _wasGrounded = _rules.IsGrounded;
            if (RailMotionActive)
            {
                _passenger.ClearOwnStep(); _passenger.CarryAllowed = false; _passenger.ClearSupport();
                _stepPrepared = true;
                return;
            }
            _preparedMotion = _rules.BeginStep(Time.fixedDeltaTime);
            // 眩晕结束：按当前真实按键恢复，从下一步起生效；不补发眩晕期间的边沿。
            if (_rules.StunEndedThisStep && !_cutscene)
            {
                _rules.ClearInput(_input.Move, _input.JumpHeld);
                _rules.SetCrouchHeld(_input.CrouchHeld);
                _doubleTap.Reset(_input.Move);
            }
            _motor.BeginMotionStep(Time.fixedDeltaTime);
            _passenger.PublishOwnStep(Time.fixedTime, transform.position, _follower.S,
                _rules.HasSplitMotion ? _rules.FirstMotion : _preparedMotion,
                _rules.HasSplitMotion ? _rules.SecondMotion : default, _rules.HasSplitMotion);
            _passenger.CarryAllowed = !_rules.JumpStartedThisStep && !_rules.DashStartedThisStep && !_rules.DashEndedThisStep &&
                !_rules.IsJumping && !_rules.DashActive && !_rules.DashFall && !_rules.AccelerationActive && _rules.IsGrounded;
            if (!_passenger.CarryAllowed) _passenger.ClearSupport();
            _stepPrepared = true;
        }
        private void FixedUpdate()
        {
            if (!_stepPrepared || !_ready || _suspended || !_controlEnabled) return;
            _stepPrepared = false;
            if (RailMotionActive) { StepLoopRail(Time.fixedDeltaTime); return; }
            // 携带不计入短冲自身距离，但实际移动不能冒充整步安全静止。
            if (_passenger.ActualCarryDelta.sqrMagnitude > 1e-10f) _rules.NotifyActivity();
            var ownStartPath = _follower.Path;
            _triggerSegments.Clear();
            bool wasAcceleration = _rules.AccelerationActive;
            try
            {
                if (_rules.HasSplitMotion)
                {
                    // 到期前后的位移分别碰撞，不能把冲刺与反向普通移动相抵后漏过墙面。
                    var first = _motor.Move(_rules.FirstMotion, _rules.FirstMotionDuration);
                    var second = _motor.Move(_rules.SecondMotion, _rules.SecondMotionDuration);
                    var result = new MotorResult(first.ActualDeltaS + second.ActualDeltaS,
                        first.ActualDeltaY + second.ActualDeltaY, second.Grounded,
                        first.CeilingHit || second.CeilingHit, first.SideHit || second.SideHit,
                        second.WallNormalX, second.WallNormalZ, second.WallContactEpoch,
                        second.WallContact, second.WallAwayDirection, second.GroundSurface);
                    _rules.CompleteStep(result, first.ActualDeltaS);
                }
                else
                {
                    var result = _motor.Move(_preparedMotion, Time.fixedDeltaTime);
                    _rules.CompleteStep(result);
                }
            }
            finally
            {
                // 两段自身运动均结束后再释放批准区间，异常也不能泄漏租约。
                _passenger.EndPlatformStep();
                _motor.EndMotionStep();
                if (_follower.Path != ownStartPath)
                {
                    _passenger.ClearSupport();
                    _passenger.CarryAllowed = false;
                }
            }
            _rules.SetGroundSurface(_motor.GroundSurface);
            if (wasAcceleration && !_rules.AccelerationActive)
            {
                _rules.ClearInput(_input.Move, _input.JumpHeld);
                _rules.SetCrouchHeld(_input.CrouchHeld);
                _doubleTap.Reset(_input.Move);
            }
            if (!_cutscene && _controlEnabled)
                for (int i = 0; i + 1 < _triggerSegments.Count; i += 2)
                    SweptTriggerBox.ProcessMovement(this, _triggerSegments[i], _triggerSegments[i + 1]);
            // 起跳（含缓冲/墙A/B）、走落与落地均建立新的手势边界，保留按住但不合成首击。
            if (_rules.JumpStartedThisStep || _wasGrounded != _rules.IsGrounded)
                _doubleTap.Reset(_input.Move);
            // 立即按顺序派发，避免多个固定步覆盖一次性事件。
            if (_visual) _visual.Render(new PlayerRenderSnapshot(_rules));
            if (_rules.JumpStartedThisStep) { JumpStarted?.Invoke(_rules.ActionInstanceId); EmitPresentation(PlayerPresentationEventKind.JumpStarted, _rules.ActionInstanceId); }
            if (_rules.WallJumpStartedThisStep) { WallJumpStarted?.Invoke(_rules.ActionInstanceId); EmitPresentation(PlayerPresentationEventKind.WallJumpStarted, _rules.ActionInstanceId); }
            if (_rules.WallRefreshedThisStep) { WallRefreshed?.Invoke(); EmitPresentation(PlayerPresentationEventKind.WallRefreshed, _rules.ActionInstanceId); }
            if (_rules.DashStartedThisStep) { DashStarted?.Invoke(_rules.DashActionInstanceId); EmitPresentation(PlayerPresentationEventKind.DashStarted, _rules.DashActionInstanceId); }
            if (_rules.DashEndedThisStep) { DashEnded?.Invoke(_rules.DashActionInstanceId); EmitPresentation(PlayerPresentationEventKind.DashEnded, _rules.DashActionInstanceId); }
            if (_rules.LandedThisStep) { Landed?.Invoke(); EmitPresentation(PlayerPresentationEventKind.Landed, _rules.ActionInstanceId); }
            if (_rules.IdleStretchStartedThisStep) { IdleStretchStarted?.Invoke(_rules.IdleStretchActionId); EmitPresentation(PlayerPresentationEventKind.IdleStretchStarted, _rules.IdleStretchActionId); }
            StepVoidRecovery();
        }
        private void EmitPresentation(PlayerPresentationEventKind kind, long actionId)
        {
            var message = new PlayerPresentationEvent(++_presentationSequence, actionId, kind);
            if (_visual) _visual.ReceiveEvent(message);
            PresentationEvent?.Invoke(message);
        }
        private void LateUpdate()
        {
            if (_input != null && _input.DiagnosticPressed) LogInputDiagnostics();
            if (_ready && _visual) _visual.Render(new PlayerRenderSnapshot(_rules));
            if (_ready && Time.timeScale <= 0 && !_suspended) SuspendInput();
            else if (_ready && _controlEnabled && Time.timeScale > 0 && _suspended &&
                (Application.isBatchMode || Application.isFocused)) ResumeInput();
        }
        /// <summary>运行时通过组件菜单采集输入与角色状态，不干扰正常操作。</summary>
        [ContextMenu("输出角色输入诊断")]
        private void LogInputDiagnostics()
        {
            Debug.Log($"[PlayerController] 已初始化={_ready}，输入挂起={_suspended}，组件启用={enabled}，" +
                $"时间倍率={Time.timeScale}，接地={IsGrounded}，墙跳待命={_rules != null && _rules.WallJumpArmed}，路径有效={_follower != null && _follower.HasPath}，" +
                $"路径位置={(_follower != null ? _follower.S : 0):F3}，世界位置={transform.position}", this);
            if (_input != null) Debug.Log(_input.GetDiagnosticInfo(), this);
            else Debug.LogWarning("[PlayerController] 输入服务尚未初始化，请在运行模式中采集诊断。", this);
        }

        private void OnControllerColliderHit(ControllerColliderHit hit) => _motor?.RecordHit(hit);
        private void SuspendInput()
        {
            StopLoopRail(false);
            _suspended = true;
            _stepPrepared = false;
            _motor?.EndMotionStep();
            if (_passenger) { _passenger.ClearOwnStep(); _passenger.CarryAllowed = false; _passenger.ClearSupport(); }
            _input?.SetGameplayEnabled(false);
            _rules?.CancelAcceleration();
            _rules?.ClearInput();
            SweptTriggerBox.ResetPlayer(this);
            _doubleTap?.Reset();
        }
        private void ResumeInput()
        {
            if (!_ready || !_controlEnabled || !isActiveAndEnabled || Time.timeScale <= 0 ||
                (!Application.isBatchMode && !Application.isFocused))
            {
                SuspendInput();
                return;
            }
            _input.SetGameplayEnabled(true);
            _input.ClearGameplayState();
            _rules.ClearInput(_input.Move, _input.JumpHeld);
            _rules.SetCrouchHeld(_input.CrouchHeld);
            _doubleTap.Reset(_input.Move);
            _suspended = false;
        }
        private void OnApplicationFocus(bool focus)
        {
            if (!_ready) return;
            if (!focus) SuspendInput();
            else if (Time.timeScale > 0) ResumeInput();
        }
        private void OnDisable()
        {
            if (!_ready) return;
            SuspendInput();
            _motor?.RestoreCollisions();
            _rules.Reset(false);
        }
        private void OnDestroy() => _motor?.Dispose();
        private void OnEnable()
        {
            if (_ready) { _rules.Reset(_motor.ProbeGround()); ResumeInput(); }
        }
    }
}
