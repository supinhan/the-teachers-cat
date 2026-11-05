using UnityEngine;
using UnityEngine.Playables;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 章节触发区：角色（脚底位置）进入 BoxCollider 范围时播放绑定的 Timeline。按位置判断，不依赖物理回调；
    /// 默认只触发一次。勾选"落地后触发"时，进入后等到猫踩在地面（不在空中）才播放，用于 NPC 对话。
    /// 章节重开时停止演出并重新待命，开场触发区包住出生点即可在重开后重播开场。
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
    public sealed class ChapterTrigger : MonoBehaviour
    {
        [SerializeField] private PlayableDirector _director;
        [SerializeField] private Transform _player;
        [SerializeField] private ChapterDirector _chapter;
        [SerializeField] private bool _once = true;
        [Tooltip("进入后等到猫落地才播放（NPC 对话）")]
        [SerializeField] private bool _requireGrounded;

        private BoxCollider _zone;
        private PlayerController _controller;
        private bool _fired;
        private bool _inside;
        private bool _pending;

        public bool HasFired => _fired;

        private void Awake()
        {
            _zone = GetComponent<BoxCollider>();
            _zone.isTrigger = true;
            if (_player) _controller = _player.GetComponent<PlayerController>();
        }

        private void OnEnable()
        {
            if (_chapter) _chapter.Restarted += Rearm;
        }

        private void OnDisable()
        {
            if (_chapter) _chapter.Restarted -= Rearm;
        }

        private void Update()
        {
            if (!_player || !_director) return;
            bool inside = _zone.bounds.Contains(_player.position);
            // 进入时待命；在区域内等到满足落地条件才播放，离开则取消。不只触发一次的区域需离开后再进入才重播
            if (inside && !_inside) _pending = !(_once && _fired);
            if (!inside) _pending = false;
            _inside = inside;
            if (!_pending || (_requireGrounded && !(_controller && _controller.IsGrounded))) return;
            _pending = false;
            _fired = true;
            _director.time = 0;
            _director.Play();
        }

        /// <summary>停止演出并记为已触发，演出锁定与画面淡出随之解除；角色留在区域内也不再播放。</summary>
        public void Skip()
        {
            if (_director) _director.Stop();
            _fired = true;
            _pending = false;
            _inside = _player && _zone && _zone.bounds.Contains(_player.position);
        }

        /// <summary>停止演出并重新待命；角色此刻若在区域内，下一帧即重新触发。</summary>
        public void Rearm()
        {
            if (_director) _director.Stop();
            _fired = false;
            _inside = false;
            _pending = false;
        }
    }
}
