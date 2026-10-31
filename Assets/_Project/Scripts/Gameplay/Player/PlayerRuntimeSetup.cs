using System;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>解析角色配置与章节权限；Sandbox 与正式章节共享 Controller 的通用运行时入口。</summary>
    [DefaultExecutionOrder(-250), DisallowMultipleComponent, RequireComponent(typeof(PlayerController))]
    public sealed class PlayerRuntimeSetup : MonoBehaviour
    {
        [SerializeField] private GameConfig _gameConfig;
        [SerializeField] private ChapterDatabase _chapterDatabase;
        [SerializeField, Range(1, 7)] private int _chapterId = 1;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [SerializeField, HideInInspector] private PlayerDebugAbilities _debugAbilities = new PlayerDebugAbilities();
#endif
        // 仅用于未指定配置资产的旧 Sandbox；场景迁移保持原值。
        [SerializeField, HideInInspector] private float _runSpeed = 4.5f;
        [SerializeField, HideInInspector] private float _jumpHeight = 2f;
        [SerializeField, HideInInspector] private float _gravity = 30f;
        [SerializeField, HideInInspector] private float _coyoteTime = .1f;
        [SerializeField, HideInInspector] private float _jumpBufferTime = .12f;

        private PlayerController _player;
        private bool _externallyManaged;
        private bool _chapterActive;
        private int _currentChapterId;

        public int CurrentChapterId => Player.IsReady ? _currentChapterId : 0;
        public bool IsChapterInputEnabled => Player.IsControlEnabled;
        public bool IsChapterActive => _chapterActive && Player.IsReady;
        private PlayerController Player => _player ? _player : (_player = GetComponent<PlayerController>());

        private void Start() => InitializeIfNeeded();

        /// <summary>只锁定初始化来源；接管已运行角色时不重置角色或输入。</summary>
        public void MarkExternallyManaged()
        {
            _externallyManaged = true;
            if (!Player.IsReady) Player.SetControlEnabled(false);
        }

        /// <summary>未被正式流程接管时装配 Sandbox；重复调用不重建已运行角色。</summary>
        public bool InitializeIfNeeded()
        {
            if (Player.IsReady) return true;
            if (_externallyManaged) return false;
            var follower = GetComponent<PathFollower>();
            try
            {
                if (!follower || !follower.HasPath)
                    throw new ArgumentException("必须为角色指定有效的 GameplayPath。");
                var config = CreateSandboxMotionConfig();
                var abilities = ChapterAbilitySet.Initial;
                bool controlEnabled = true;
                if (_chapterDatabase)
                {
                    if (_chapterDatabase.TryGetChapter(_chapterId, out var chapter))
                        controlEnabled = chapter.PlayerInputEnabled;
                    if (!DebugOverrideActive && !_chapterDatabase.TryGetSkillsFor(_chapterId, out abilities, out var errors))
                        throw new ArgumentException("章节能力数据无效：" + string.Join("；", errors));
                }
                if (DebugOverrideActive) abilities = CreateDebugAbilities();
                if (!Player.TryInitialize(config, abilities, follower.Path, transform.position, controlEnabled)) return false;
                _currentChapterId = _chapterId;
                return true;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                Debug.LogError("[PlayerRuntimeSetup] Sandbox 初始化失败：" + exception.Message, this);
                Player.SetControlEnabled(false);
                return false;
            }
        }

        /// <summary>正式章节入口先验证配置和权限；失败保留正在运行的章节与角色状态。</summary>
        public bool TryEnterChapter(GameConfig gameConfig, ChapterDatabase database, int chapterId,
            GameplayPath path, Vector3 spawnPosition)
        {
            // 首次正式进入失败也不能自动回退；已有运行状态则在成功提交后接管。
            if (!Player.IsReady) MarkExternallyManaged();
            PlayerMotionConfig config;
            ChapterAbilitySet abilities;
            ChapterDefinition chapter;
            try
            {
                if (!gameConfig || !database)
                    throw new ArgumentException("章节入口必须绑定 GameConfig 和 ChapterDatabase。");
                config = gameConfig.CreateMotionConfig();
                if (!database.TryGetSkillsFor(chapterId, out abilities, out var errors))
                    throw new ArgumentException("正式章节权限校验失败：" + string.Join("；", errors));
                if (!database.TryGetChapter(chapterId, out chapter))
                    throw new ArgumentException("章节标识未知或重复：" + chapterId);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                Debug.LogError("[PlayerRuntimeSetup] 进入章节失败，保留当前状态：" + exception.Message, this);
                return false;
            }
            // 调试只替换技能集合，正式数据校验和章节输入门禁仍然生效。
            if (DebugOverrideActive) abilities = CreateDebugAbilities();
            if (!Player.TryInitialize(config, abilities, path, spawnPosition, chapter.PlayerInputEnabled)) return false;
            _externallyManaged = true;
            _gameConfig = gameConfig;
            _chapterDatabase = database;
            _chapterId = chapterId;
            _currentChapterId = chapterId;
            _chapterActive = true;
            return true;
        }

        /// <summary>离开游玩并保持外部管理锁，后续 Start 不得回退 Sandbox。</summary>
        public void Shutdown()
        {
            _externallyManaged = true;
            _chapterActive = false;
            _currentChapterId = 0;
            Player.Shutdown();
        }

        private PlayerMotionConfig CreateSandboxMotionConfig()
        {
            if (_gameConfig) return _gameConfig.CreateMotionConfig();
            float apex = Mathf.Sqrt(2 * Mathf.Max(.01f, _jumpHeight) / Mathf.Max(.01f, _gravity));
            var config = new PlayerMotionConfig(walkSpeed: _runSpeed, jumpHeight: _jumpHeight,
                apexTime: apex, horizontalRange: _runSpeed * 2 * apex,
                coyoteTime: _coyoteTime, jumpBufferTime: _jumpBufferTime);
            Debug.LogWarning("[PlayerRuntimeSetup] 当前使用仅含初始能力的旧版兼容配置；正式集成前请指定 GameConfig 和 ChapterDatabase。", this);
            return config;
        }

        /// <summary>运行中手动重读配置；仅接地安全状态可应用，不改变角色位置和动作编号。</summary>
        public bool ReapplyRuntimeConfiguration()
        {
            if (!Application.isPlaying || !Player.IsReady || !Player.isActiveAndEnabled)
            {
                Debug.LogWarning("[PlayerRuntimeSetup] 请在运行模式中等待角色初始化完成并启用后，再重新应用配置。", this);
                return false;
            }
            var snapshot = Player.Snapshot;
            if (!Player.IsGrounded || snapshot.Jumping || snapshot.DashActive)
            {
                Debug.LogWarning("[PlayerRuntimeSetup] 请等待角色落地且短冲结束后再重新应用配置。", this);
                return false;
            }
            if (!_gameConfig)
            {
                Debug.LogWarning("[PlayerRuntimeSetup] 未绑定 GameConfig，请先指定要重新应用的配置资产。", this);
                return false;
            }
            try
            {
                var config = _gameConfig.CreateMotionConfig();
                var abilities = ChapterAbilitySet.Initial;
                if (_chapterDatabase)
                {
                    if (!_chapterDatabase.TryGetSkillsFor(_chapterId, out abilities, out var errors))
                        throw new ArgumentException("章节能力校验失败：" + string.Join("；", errors));
                    if (!_chapterDatabase.TryGetChapter(_chapterId, out var chapter) || !chapter.PlayerInputEnabled)
                    {
                        Debug.LogWarning("[PlayerRuntimeSetup] 当前章节不允许玩家输入，调参按钮不用于切换演出章节，未应用配置。", this);
                        return false;
                    }
                }
                if (DebugOverrideActive) abilities = CreateDebugAbilities();
                if (!Player.TryReconfigure(config, abilities)) return false;
                Debug.Log("[PlayerRuntimeSetup] 已重新应用运动配置和当前章节权限；已清空跳跃缓冲，角色位置保持不变。", this);
                return true;
            }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException)
            {
                Debug.LogError("[PlayerRuntimeSetup] 配置校验失败，继续使用旧配置：" + exception.Message, this);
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

        /// <summary>开发环境可临时覆盖任意已初始化角色的技能；不会绕过章节输入门禁。</summary>
        public bool ApplyDebugAbilityOverride()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Application.isPlaying || !Player.IsReady || !isActiveAndEnabled || !Player.isActiveAndEnabled)
            {
                Debug.LogWarning("[PlayerRuntimeSetup] 技能调试未应用：请在运行模式等待角色初始化完成并启用。", this);
                return false;
            }
            ChapterAbilitySet abilities;
            if (DebugOverrideActive) abilities = CreateDebugAbilities();
            else if (_chapterDatabase)
            {
                if (!_chapterDatabase.TryGetSkillsFor(_chapterId, out abilities, out var errors))
                {
                    Player.SetAbilities(ChapterAbilitySet.Empty);
                    Player.ClearPendingInput();
                    Debug.LogError("[PlayerRuntimeSetup] 已关闭调试覆盖，但正式章节配置无效，安全撤销全部技能：" + string.Join("；", errors), this);
                    return false;
                }
            }
            else abilities = ChapterAbilitySet.Initial;
            Player.SetAbilities(abilities);
            Player.ClearPendingInput();
            return true;
#else
            return false;
#endif
        }
    }
}
