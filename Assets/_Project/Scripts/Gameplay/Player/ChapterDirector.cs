using System;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>最小章节装配入口；新游戏、重开与加载章入口共用相同的正式校验，不读取或写入存档。</summary>
    [DefaultExecutionOrder(-300), DisallowMultipleComponent]
    public sealed class ChapterDirector : MonoBehaviour
    {
        [SerializeField] private PlayerRuntimeSetup _setup;
        // 保留已有场景角色引用，仅用于找到或补齐装配组件。
        [SerializeField] private PlayerController _player;
        [SerializeField] private GameConfig _gameConfig;
        [SerializeField] private ChapterDatabase _chapterDatabase;
        [SerializeField, Range(1, 5)] private int _chapterId = 1;
        [SerializeField] private GameplayPath _path;
        [SerializeField] private Transform _spawnTransform;
        [Tooltip("开场演出的触发区；跳到开始游玩（M）时重开本章并跳过它")]
        [SerializeField] private ChapterTrigger _opening;

        private bool _entryAttempted;
        private bool _hasChapter;
        private GameConfig _activeConfig;
        private ChapterDatabase _activeDatabase;
        private int _activeChapterId;
        private GameplayPath _activePath;
        private Vector3 _activeSpawnPosition;

        public int CurrentChapterId => _hasChapter && _setup ? _setup.CurrentChapterId : 0;
        /// <summary>开场演出的触发区；没有开场的章节为空。</summary>
        public ChapterTrigger Opening => _opening;
        /// <summary>重开成功后触发；章节触发器据此停止演出并重新待命。</summary>
        public event Action Restarted;

        // Awake 只锁定装配来源；不能清理已经运行的角色。
        private void Awake() => ResolveSetup();

        private PlayerRuntimeSetup ResolveSetup()
        {
            if (!_setup && _player)
            {
                _setup = _player.GetComponent<PlayerRuntimeSetup>();
                if (!_setup) _setup = _player.gameObject.AddComponent<PlayerRuntimeSetup>();
            }
            // AddComponent 不同步执行 Start；必须在返回前锁住 Sandbox 初始化。
            if (_setup) _setup.MarkExternallyManaged();
            return _setup;
        }

        // 所有场景 Awake 已结束，先于 Setup.Start 完成正式注入。
        private void Start()
        {
            if (!_entryAttempted) EnterChapter();
        }

        // 重开键：按上次进入时的出生点重开本章，不读写存档；M 重开后跳过开场演出。
        private void Update()
        {
            if (!_hasChapter) return;
            if (GameServices.Input.SkipToPlayPressed) SkipToPlay();
            else if (GameServices.Input.RestartPressed) RestartChapter();
        }

        /// <summary>重开本章并跳过开场演出，回到开始游玩时：猫在出生点，可以操作。</summary>
        public bool SkipToPlay()
        {
            if (!RestartChapter()) return false;
            if (_opening) _opening.Skip();
            return true;
        }

        public bool EnterChapter() => EnterChapter(_gameConfig, _chapterDatabase, _chapterId, _path, _spawnTransform);

        /// <summary>显式章入口，失败保留当前章节与角色状态；出生 Transform 仅在进入时采样。</summary>
        public bool EnterChapter(GameConfig gameConfig, ChapterDatabase database, int chapterId,
            GameplayPath path, Transform spawnTransform)
        {
            _entryAttempted = true;
            var setup = ResolveSetup();
            if (!setup || !spawnTransform)
            {
                Debug.LogError("[ChapterDirector] 进入章节失败：必须绑定角色装配和出生 Transform。", this);
                return false;
            }
            Vector3 spawnPosition = spawnTransform.position;
            if (!setup.TryEnterChapter(gameConfig, database, chapterId, path, spawnPosition)) return false;
            _activeConfig = gameConfig;
            _activeDatabase = database;
            _activeChapterId = chapterId;
            _activePath = path;
            _activeSpawnPosition = spawnPosition;
            _hasChapter = true;
            return true;
        }

        /// <summary>按上次成功进入时记录的出生点重开；不会将移动后的角色位置当成出生点。</summary>
        public bool RestartChapter()
        {
            _entryAttempted = true;
            if (!_hasChapter || !ResolveSetup())
            {
                Debug.LogError("[ChapterDirector] 重开章节失败：尚无成功进入的章节或角色未绑定。", this);
                return false;
            }
            if (!_setup.TryEnterChapter(_activeConfig, _activeDatabase, _activeChapterId, _activePath, _activeSpawnPosition)) return false;
            Restarted?.Invoke();
            return true;
        }

        /// <summary>回到标题等外部流程前撤销角色输入；场景和存档由调用方管理。</summary>
        public void LeaveChapter()
        {
            _entryAttempted = true;
            var setup = ResolveSetup();
            if (setup) setup.Shutdown();
            _hasChapter = false;
            _activeConfig = null;
            _activeDatabase = null;
            _activePath = null;
            _activeChapterId = 0;
        }
    }
}
