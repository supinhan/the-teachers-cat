using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>最小章节装配入口；新游戏、重开与加载章入口共用相同的正式校验，不读取或写入存档。</summary>
    [DefaultExecutionOrder(-300), DisallowMultipleComponent]
    public sealed class ChapterDirector : MonoBehaviour
    {
        [SerializeField] private PlayerController _player;
        [SerializeField] private GameConfig _gameConfig;
        [SerializeField] private ChapterDatabase _chapterDatabase;
        [SerializeField, Range(1, 7)] private int _chapterId = 1;
        [SerializeField] private GameplayPath _path;
        [SerializeField] private Transform _spawnTransform;

        private bool _entryAttempted;
        private bool _hasChapter;
        private GameConfig _activeConfig;
        private ChapterDatabase _activeDatabase;
        private int _activeChapterId;
        private GameplayPath _activePath;
        private Vector3 _activeSpawnPosition;

        public int CurrentChapterId => _hasChapter ? _activeChapterId : 0;

        // 先锁定正式章入口，避免运行中激活对象时 Player.Start 早于 Director.Start 而回退。
        private void Awake()
        {
            if (_player && !_player.IsReady) _player.LeaveChapter();
        }

        // 所有场景 Awake 已结束，先于 PlayerController.Start 完成注入，避免初始化两次。
        private void Start()
        {
            if (!_entryAttempted && !EnterChapter() && _player && !_player.IsReady)
                _player.LeaveChapter();
        }

        public bool EnterChapter() => EnterChapter(_gameConfig, _chapterDatabase, _chapterId, _path, _spawnTransform);

        /// <summary>显式章入口，失败保留当前章节与角色状态；出生 Transform 仅在进入时采样。</summary>
        public bool EnterChapter(GameConfig gameConfig, ChapterDatabase database, int chapterId,
            GameplayPath path, Transform spawnTransform)
        {
            _entryAttempted = true;
            if (!_player || !spawnTransform)
            {
                Debug.LogError("[ChapterDirector] 进入章节失败：必须绑定角色和出生 Transform。", this);
                if (_player && !_player.IsReady) _player.LeaveChapter();
                return false;
            }
            if (!_player.TryEnterChapter(gameConfig, database, chapterId, path, spawnTransform.position))
            {
                if (!_player.IsReady) _player.LeaveChapter();
                return false;
            }
            _activeConfig = gameConfig;
            _activeDatabase = database;
            _activeChapterId = chapterId;
            _activePath = path;
            _activeSpawnPosition = spawnTransform.position;
            _hasChapter = true;
            return true;
        }

        /// <summary>按上次成功进入时记录的出生点重开；不会将移动后的角色位置当成出生点。</summary>
        public bool RestartChapter()
        {
            _entryAttempted = true;
            if (!_hasChapter || !_player)
            {
                Debug.LogError("[ChapterDirector] 重开章节失败：尚无成功进入的章节或角色未绑定。", this);
                return false;
            }
            return _player.TryEnterChapter(_activeConfig, _activeDatabase, _activeChapterId, _activePath, _activeSpawnPosition);
        }

        /// <summary>回到标题等外部流程前撤销角色输入；场景和存档由调用方管理。</summary>
        public void LeaveChapter()
        {
            _entryAttempted = true;
            if (_player) _player.LeaveChapter();
            _hasChapter = false;
            _activeConfig = null;
            _activeDatabase = null;
            _activePath = null;
            _activeChapterId = 0;
        }
    }
}
