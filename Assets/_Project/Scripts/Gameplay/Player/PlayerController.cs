using System;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>单路径角色装配入口：固定步调用规则与 Motor，LateUpdate 同步显示；暂不切换路径。</summary>
    [RequireComponent(typeof(CharacterController), typeof(PathFollower))]
    public class PlayerController : MonoBehaviour
    {
        [SerializeField] private PlayerVisual _visual;
        [SerializeField] private GameConfig _gameConfig;
        [SerializeField] private ChapterDatabase _chapterDatabase;
        [SerializeField, Range(1, 7)] private int _chapterId = 1;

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
        private PlayerRules _rules;
        private bool _ready;
        private bool _suspended;
        private ChapterAbilitySet _abilities = ChapterAbilitySet.Initial;
        public bool IsGrounded => _rules != null && _rules.IsGrounded;
        public int Facing => _rules != null ? _rules.Facing : 1;
        public PlayerRenderSnapshot Snapshot => _rules != null ? new PlayerRenderSnapshot(_rules) : default;
        public event Action<long> JumpStarted;
        public event Action Landed;
        public event Action WallRefreshed;
        public event Action<long> WallJumpStarted;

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
            if (_chapterDatabase)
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
            _motor = new CharacterControllerMotor(_controller, _follower, config);
            _rules = new PlayerRules(config, _abilities);
            _rules.Reset(_motor.ProbeGround());
            _input.SetGameplayEnabled(true);
            _input.ClearGameplayState();
            _ready = true;
        }
        /// <summary>运行中手动重新读取配置；失败时不替换当前配置，不改变角色位置。</summary>
        public bool ReapplyRuntimeConfiguration()
        {
            if (!Application.isPlaying || !_ready || !isActiveAndEnabled)
            {
                Debug.LogWarning("[PlayerController] 请在运行模式中等待角色初始化完成并启用后，再重新应用配置。", this);
                return false;
            }
            if (!_rules.IsGrounded || _rules.IsJumping)
            {
                Debug.LogWarning("[PlayerController] 角色正在空中，请落地后再重新应用配置。", this);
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
                var abilities = _abilities;
                if (_chapterDatabase)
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
                _motor = motor;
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

        /// <summary>章入口注入当前游玩章权限，历史存档不能参与动作鉴权。</summary>
        public void SetAbilities(ChapterAbilitySet abilities)
        {
            _abilities = abilities ?? ChapterAbilitySet.Empty;
            _rules?.SetAbilities(_abilities);
        }
        private void FixedUpdate()
        {
            if (!_ready || _suspended) return;
            // 已到达的输入回调在下一个模拟步边界仅消费一次。
            // 玩法时间窗口使用模拟步长，不累计暂停期间的现实时间。
            while (_input.TryDequeue(out var command))
            {
                switch (command.Kind)
                {
                    case GameplayInputCommandKind.MoveChanged: _rules.AcceptMove(command.Move); break;
                    case GameplayInputCommandKind.JumpPressed: _rules.PressJump(command.Sequence); break;
                    case GameplayInputCommandKind.JumpReleased: _rules.ReleaseJump(); break;
                    case GameplayInputCommandKind.Reset: _rules.ClearInput(command.Move, command.JumpHeld); break;
                }
            }
            var request = _rules.BeginStep(Time.fixedDeltaTime);
            var result = _motor.Move(request, Time.fixedDeltaTime);
            _rules.CompleteStep(result);
            // 立即按顺序派发，避免多个固定步覆盖一次性事件。
            if (_rules.JumpStartedThisStep) JumpStarted?.Invoke(_rules.ActionInstanceId);
            if (_rules.WallJumpStartedThisStep) WallJumpStarted?.Invoke(_rules.ActionInstanceId);
            if (_rules.WallRefreshedThisStep) WallRefreshed?.Invoke();
            if (_rules.LandedThisStep) Landed?.Invoke();
        }
        private void LateUpdate()
        {
            if (_input != null && _input.DiagnosticPressed) LogInputDiagnostics();
            if (_ready && _visual) _visual.Render(new PlayerRenderSnapshot(_rules));
            if (_ready && Time.timeScale <= 0 && !_suspended) SuspendInput();
            else if (_ready && Time.timeScale > 0 && _suspended && Application.isFocused) ResumeInput();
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
            _input?.SetGameplayEnabled(false);
            _rules?.ClearInput();
        }
        private void ResumeInput()
        {
            _input?.SetGameplayEnabled(true);
            _rules?.ClearInput(_input.Move, _input.JumpHeld);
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
            _rules.Reset(false);
        }
        private void OnEnable()
        {
            if (_ready) { _rules.Reset(_motor.ProbeGround()); ResumeInput(); }
        }
    }
}
