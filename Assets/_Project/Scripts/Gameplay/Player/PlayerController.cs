using System;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>单路径角色装配入口：固定步调用规则与 Motor，LateUpdate 同步显示；暂不切换路径。</summary>
    [RequireComponent(typeof(CharacterController), typeof(PathFollower))]
    [RequireComponent(typeof(PlayerPlatformStepPreparation), typeof(PlatformPassenger))]
    public class PlayerController : MonoBehaviour
    {
        [SerializeField] private PlayerVisual _visual;
        [SerializeField] private GameConfig _gameConfig;
        [SerializeField] private ChapterDatabase _chapterDatabase;
        [SerializeField, Range(1, 7)] private int _chapterId = 1;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [SerializeField, HideInInspector] private PlayerDebugAbilities _debugAbilities = new PlayerDebugAbilities();
#endif

        // 仅保留用于迁移已有场景；已移除的短跳和空中转向字段不再参与计算。
        [SerializeField, HideInInspector] private float _runSpeed = 4.5f;
        [SerializeField, HideInInspector] private float _jumpHeight = 2f;
        [SerializeField, HideInInspector] private float _gravity = 30f;
        [SerializeField, HideInInspector] private float _coyoteTime = .1f;
        [SerializeField, HideInInspector] private float _jumpBufferTime = .12f;

        private CharacterController _controller;
        private PathFollower _follower;
        private InputReader _input;
        private CharacterControllerMotor _motor;
        private PlatformPassenger _passenger;
        private PathMotionRequest _preparedMotion;
        private bool _stepPrepared;
        private bool _wasGrounded;
        private PlayerRules _rules;
        private DirectionDoubleTap _doubleTap;
        private bool _ready;
        private bool _suspended;
        private bool _chapterManaged;
        private bool _chapterInputEnabled = true;
        public bool IsChapterActive => _chapterManaged && _ready;
        public int CurrentChapterId => _ready ? _chapterId : 0;
        public bool IsReady => _ready;
        public bool IsChapterInputEnabled => _chapterInputEnabled && _ready;
        private ChapterAbilitySet _abilities = ChapterAbilitySet.Initial;
        public bool IsGrounded => _rules != null && _rules.IsGrounded;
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
        }
        private void Start()
        {
            if (_chapterManaged || _ready) return;
            EnsureComponents();
            if (!_follower.HasPath)
            {
                Debug.LogError("[PlayerController] 必须为角色指定有效的 GameplayPath。", this);
                enabled = false; return;
            }
            PlayerMotionConfig config;
            if (_gameConfig) config = _gameConfig.CreateMotionConfig();
            else
            {
                // 保留已配置的高度、重力和参考距离，不保留旧版可变跳高行为。
                float apex = Mathf.Sqrt(2 * Mathf.Max(.01f, _jumpHeight) / Mathf.Max(.01f, _gravity));
                config = new PlayerMotionConfig(walkSpeed: _runSpeed, jumpHeight: _jumpHeight,
                    apexTime: apex, horizontalRange: _runSpeed * 2 * apex,
                    coyoteTime: _coyoteTime, jumpBufferTime: _jumpBufferTime);
                Debug.LogWarning("[PlayerController] 当前使用仅含初始能力的旧版兼容配置；正式集成前请指定 GameConfig 和 ChapterDatabase。", this);
            }
            // 调试只覆盖技能，不开放演出章节输入。
            if (_chapterDatabase && _chapterDatabase.TryGetChapter(_chapterId, out var inputChapter) && !inputChapter.PlayerInputEnabled)
            {
                enabled = false; return;
            }
            if (_chapterDatabase && (_chapterManaged || !DebugOverrideActive))
            {
                if (!_chapterDatabase.TryGetSkillsFor(_chapterId, out _abilities, out var errors))
                {
                    Debug.LogError("[PlayerController] 章节能力数据无效：" + string.Join("; ", errors), this);
                    enabled = false; return;
                }
                if (_chapterDatabase.TryGetChapter(_chapterId, out var chapter) && !chapter.PlayerInputEnabled)
                {
                    enabled = false; return;
                }
            }
            if (DebugOverrideActive) _abilities = CreateDebugAbilities();
            _motor = new CharacterControllerMotor(_controller, _follower, config);
            _passenger.Bind(_motor);
            _rules = new PlayerRules(config, _abilities);
            _doubleTap = new DirectionDoubleTap(config.DoubleTapWindow);
            _rules.Reset(_motor.ProbeGround());
            _input.SetGameplayEnabled(true);
            _input.ClearGameplayState();
            _ready = true;
        }
        /// <summary>正式章节入口：先完整校验，再重建运动状态；历史存档和调试覆盖不参与授权。</summary>
        public bool TryEnterChapter(GameConfig gameConfig, ChapterDatabase database, int chapterId,
            GameplayPath path, Vector3 spawnPosition)
        {
            PlayerMotionConfig config;
            ChapterAbilitySet abilities;
            ChapterDefinition chapter;
            float spawnS;
            Vector3 projectedSpawn;
            CharacterController controller = GetComponent<CharacterController>();
            PathFollower follower = GetComponent<PathFollower>();
            try
            {
                if (!gameConfig || !database || !path || !controller || !follower)
                    throw new ArgumentException("章节入口必须绑定 GameConfig、ChapterDatabase、有效路径和角色组件。");
                if (!Finite(spawnPosition)) throw new ArgumentException("出生位置必须为有限数值。");
                config = gameConfig.CreateMotionConfig();
                if (!database.TryGetSkillsFor(chapterId, out abilities, out var errors))
                    throw new ArgumentException("正式章节权限校验失败：" + string.Join("；", errors));
                if (!database.TryGetChapter(chapterId, out chapter))
                    throw new ArgumentException("章节标识未知或重复：" + chapterId);
                if (!path.IsValid) throw new ArgumentException("出生路径无效。");
                spawnS = path.Project(spawnPosition);
                projectedSpawn = path.Evaluate(spawnS);
                projectedSpawn.y = spawnPosition.y;
                if (!Finite(spawnS) || !Finite(projectedSpawn)) throw new ArgumentException("出生路径投影无效。");
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                Debug.LogError("[PlayerController] 进入章节失败，保留当前状态：" + exception.Message, this);
                return false;
            }

            // 预检完成前不清理输入、支撑、碰撞或运行中规则。
            EnsureComponents();
            var motor = new CharacterControllerMotor(controller, follower, config);
            var rules = new PlayerRules(config, abilities);
            var doubleTap = new DirectionDoubleTap(config.DoubleTapWindow);
            _stepPrepared = false;
            _preparedMotion = default;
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
            _motor = motor;
            _rules = rules;
            _doubleTap = doubleTap;
            _passenger.Bind(motor);
            _gameConfig = gameConfig;
            _chapterDatabase = database;
            _chapterId = chapterId;
            _abilities = abilities;
            _chapterManaged = true;
            _chapterInputEnabled = chapter.PlayerInputEnabled;
            Physics.SyncTransforms();
            _rules.Reset(_motor.ProbeGround());
            _wasGrounded = _rules.IsGrounded;
            _ready = true;
            _suspended = true;
            _input.ClearGameplayState();
            _rules.ClearInput(_input.Move, _input.JumpHeld);
            _doubleTap.Reset(_input.Move);
            // 曾由旧初始化失败禁用的组件仍可被正式入口重新启用。
            if (!enabled) enabled = true;
            ResumeInput();
            if (_visual) _visual.Render(new PlayerRenderSnapshot(_rules));
            return true;
        }

        /// <summary>离开游玩入口，撤销输入与临时碰撞；之后仍可通过 TryEnterChapter 重新进入。</summary>
        public void LeaveChapter()
        {
            _chapterManaged = true; // 阻止尚未执行的旧 Sandbox Start 自动重新初始化。
            _chapterInputEnabled = false;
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

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);

        /// <summary>运行中手动重新读取配置；失败时不替换当前配置，不改变角色位置。</summary>
        public bool ReapplyRuntimeConfiguration()
        {
            if (!Application.isPlaying || !_ready || !isActiveAndEnabled)
            {
                Debug.LogWarning("[PlayerController] 请在运行模式中等待角色初始化完成并启用后，再重新应用配置。", this);
                return false;
            }
            if (!_rules.IsGrounded || _rules.IsJumping || _rules.DashActive)
            {
                Debug.LogWarning("[PlayerController] 请等待角色落地且短冲结束后再重新应用配置。", this);
                return false;
            }
            if (!_gameConfig)
            {
                Debug.LogWarning("[PlayerController] 未绑定 GameConfig，请先在组件中指定要重新应用的配置资产。", this);
                return false;
            }
            if (!_follower.HasPath)
            {
                Debug.LogError("[PlayerController] 当前路径无效，未重新应用配置。", this);
                return false;
            }
            try
            {
                var config = _gameConfig.CreateMotionConfig();
                var abilities = !_chapterManaged && DebugOverrideActive ? CreateDebugAbilities() : ChapterAbilitySet.Initial;
                if (_chapterDatabase && (_chapterManaged || !DebugOverrideActive))
                {
                    if (!_chapterDatabase.TryGetSkillsFor(_chapterId, out abilities, out var errors))
                    {
                        Debug.LogError("[PlayerController] 配置未应用，章节能力校验失败：" + string.Join("；", errors), this);
                        return false;
                    }
                    if (!_chapterDatabase.TryGetChapter(_chapterId, out var chapter) || !chapter.PlayerInputEnabled)
                    {
                        Debug.LogWarning("[PlayerController] 当前章节不允许玩家输入，调参按钮不用于切换演出章节，未应用配置。", this);
                        return false;
                    }
                }
                // 所有配置先校验，再替换规则和运动适配器；不传送角色，也不重新派发生命周期事件。
                var motor = new CharacterControllerMotor(_controller, _follower, config);
                _rules.ApplyGroundedConfig(config, abilities);
                _motor?.Dispose();
                _motor = motor;
                _passenger.Bind(_motor);
                _motor.ProbeGround();
                _doubleTap = new DirectionDoubleTap(config.DoubleTapWindow);
                _abilities = abilities;
                _input.ClearGameplayState();
                _rules.ClearInput(_input.Move, _input.JumpHeld);
                Debug.Log("[PlayerController] 已重新应用运动配置和当前章节权限；已清空跳跃缓冲，角色位置保持不变。", this);
                return true;
            }
            catch (ArgumentException exception)
            {
                Debug.LogError("[PlayerController] 配置校验失败，继续使用旧配置：" + exception.Message, this);
                return false;
            }
        }

        private bool DebugOverrideActive
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return _debugAbilities != null && _debugAbilities.OverrideChapter;
#else
                return false;
#endif
            }
        }
        private ChapterAbilitySet CreateDebugAbilities()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return _debugAbilities.CreateAbilities();
#else
            return ChapterAbilitySet.Empty;
#endif
        }

        /// <summary>开发调试权限立即应用；关闭覆盖则重读章节，不更改运动状态与动作预算。</summary>
        public bool ApplyDebugAbilityOverride()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!_ready || _chapterManaged) return false;
            ChapterAbilitySet abilities;
            if (DebugOverrideActive) abilities = CreateDebugAbilities();
            else if (_chapterDatabase)
            {
                if (!_chapterDatabase.TryGetSkillsFor(_chapterId, out abilities, out var errors))
                {
                    SetAbilities(ChapterAbilitySet.Empty);
                    _input.ClearGameplayState();
                    _rules.ClearInput(_input.Move, _input.JumpHeld); _doubleTap.Reset(_input.Move);
                    Debug.LogError("[PlayerController] 已关闭调试覆盖，但正式章节配置无效，安全撤销全部技能：" + string.Join("；", errors), this);
                    return false;
                }
            }
            else abilities = ChapterAbilitySet.Initial;
            SetAbilities(abilities);
            _input.ClearGameplayState();
            _rules.ClearInput(_input.Move, _input.JumpHeld);
            _doubleTap.Reset(_input.Move);
            return true;
#else
            return false;
#endif
        }

        /// <summary>章入口注入当前游玩章权限，历史存档不能参与动作鉴权。</summary>
        public void SetAbilities(ChapterAbilitySet abilities)
        {
            if (_chapterManaged) return; // 正式章节权限仅由已校验的章节入口替换。
            _abilities = abilities ?? ChapterAbilitySet.Empty;
            _rules?.SetAbilities(_abilities);
        }
        internal void PreparePlatformFixedStep()
        {
            _stepPrepared = false;
            if (!_ready || _suspended || !_chapterInputEnabled || !isActiveAndEnabled)
            {
                if (_passenger) { _passenger.ClearOwnStep(); _passenger.CarryAllowed = false; _passenger.ClearSupport(); }
                return;
            }
            _passenger.RefreshSupport();
            // 已到达的输入回调在下一个模拟步边界仅消费一次。
            // 玩法时间窗口使用模拟步长，不累计暂停期间的现实时间。
            while (_input.TryDequeue(out var command))
            {
                // 玩法边沿即使动作尚未解锁，也必须打断装饰待机。
                _rules.NotifyActivity();
                _rules.SetCrouchHeld(command.CrouchHeld);
                switch (command.Kind)
                {
                    case GameplayInputCommandKind.MoveChanged:
                        _rules.AcceptMove(command.Move);
                        int dashDirection = _doubleTap.Observe(command.Move, command.Timestamp, command.Sequence);
                        if (dashDirection != 0) _rules.AcceptDash(dashDirection);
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
            _rules.SetGroundSurface(_motor.GroundSurface);
            _wasGrounded = _rules.IsGrounded;
            _preparedMotion = _rules.BeginStep(Time.fixedDeltaTime);
            _passenger.PublishOwnStep(Time.fixedTime, transform.position, _follower.S,
                _rules.HasSplitMotion ? _rules.FirstMotion : _preparedMotion,
                _rules.HasSplitMotion ? _rules.SecondMotion : default, _rules.HasSplitMotion);
            _passenger.CarryAllowed = !_rules.JumpStartedThisStep && !_rules.DashStartedThisStep && !_rules.DashEndedThisStep &&
                !_rules.IsJumping && !_rules.DashActive && !_rules.DashFall && _rules.IsGrounded;
            if (!_passenger.CarryAllowed) _passenger.ClearSupport();
            _stepPrepared = true;
        }
        private void FixedUpdate()
        {
            if (!_stepPrepared || !_ready || _suspended || !_chapterInputEnabled) return;
            _stepPrepared = false;
            // 携带不计入短冲自身距离，但实际移动不能冒充整步安全静止。
            if (_passenger.ActualCarryDelta.sqrMagnitude > 1e-10f) _rules.NotifyActivity();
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
            }
            _rules.SetGroundSurface(_motor.GroundSurface);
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
            else if (_ready && _chapterInputEnabled && Time.timeScale > 0 && _suspended &&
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
            _suspended = true;
            _stepPrepared = false;
            if (_passenger) { _passenger.ClearOwnStep(); _passenger.CarryAllowed = false; _passenger.ClearSupport(); }
            _input?.SetGameplayEnabled(false);
            _rules?.ClearInput();
            _doubleTap?.Reset();
        }
        private void ResumeInput()
        {
            if (!_ready || !_chapterInputEnabled || !isActiveAndEnabled || Time.timeScale <= 0 ||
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
