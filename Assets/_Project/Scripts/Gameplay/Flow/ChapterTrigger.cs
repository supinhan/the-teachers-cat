using TeachersCat.Core;
using UnityEngine;
using UnityEngine.Playables;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 章节触发区：角色（脚底位置）进入 BoxCollider 范围时播放绑定的 Timeline。按位置判断，不依赖物理回调；
    /// 默认只触发一次。勾选"落地后触发"时，进入后等到猫踩在地面（不在空中）才播放，用于 NPC 对话；
    /// 指定"须在画面内"的物体时，还须等它出现在镜头画面内（如窗后的人声：看得见窗户才开口）。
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
        [Tooltip("指定后，进入区域还须等到该物体（如说话的窗户）出现在镜头画面内才播放")]
        [SerializeField] private Transform _requireInShot;
        [SerializeField] private Camera _camera;
        [Tooltip("指定后，触发时猫先走到这个位置再开始演出，每次演出的站位相同；猫不在这一层（高度差超过 0.3 米）时走不过去，原地开始")]
        [SerializeField] private Transform _walkTo;
        [SerializeField, Min(.1f), Tooltip("走不到时最多等多久就开始演出（秒）")] private float _walkTimeout = 3f;
        [Tooltip("画面四边向内收的比例：物体须在这圈以内才算出现在画面里")]
        [SerializeField, Range(0, .3f)] private float _shotMargin = .05f;

        private BoxCollider _zone;
        private PlayerController _controller;
        private bool _fired;
        private bool _inside;
        private bool _pending;
        private bool _walking;
        private float _walkTime;

        public bool HasFired => _fired;
        public bool IsPlaying => _walking || (_director && _director.state == PlayState.Playing);
        /// <summary>演出播到第几秒。</summary>
        public double PlayTime => _director ? _director.time : 0;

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
            // 暂停时（进关前的技能页、ESC 菜单）不触发：开场的 CG 和音效等技能页结束才开始
            if (GameServices.Time != null && GameServices.Time.IsPaused) return;
            if (_walking)
            {
                StepWalk();
                return;
            }
            bool inside = _zone.bounds.Contains(_player.position);
            // 进入时待命；在区域内等到满足落地条件才播放，离开则取消。不只触发一次的区域需离开后再进入才重播
            if (inside && !_inside) _pending = !(_once && _fired);
            if (!inside) _pending = false;
            _inside = inside;
            if (!_pending || (_requireGrounded && !(_controller && _controller.IsGrounded)) || !InShot()) return;
            _pending = false;
            _fired = true;
            if (_walkTo && _controller && Mathf.Abs(_walkTo.position.y - _player.position.y) <= .3f)
            {
                _walking = true;
                _walkTime = 0;
                return;
            }
            if (_walkTo && _controller) _controller.SetCutsceneControl(true, 0);
            Play();
        }

        private void Play()
        {
            _director.time = 0;
            _director.Play();
        }

        // 接管输入走到位，到位后保持锁定交给 Timeline 的演出控制轨道
        private void StepWalk()
        {
            _walkTime += Time.deltaTime;
            float dx = _walkTo.position.x - _player.position.x;
            bool arrived = Mathf.Abs(dx) <= .08f;
            if ((arrived && _controller.IsGrounded) || _walkTime >= _walkTimeout)
            {
                _walking = false;
                _controller.SetCutsceneControl(true, 0);
                Play();
                return;
            }
            float speed = Mathf.Clamp(Mathf.Abs(dx) * 1.5f, .2f, .7f);
            _controller.SetCutsceneControl(true, arrived ? 0 : Mathf.Sign(dx) * speed);
        }

        private void StopWalk()
        {
            if (!_walking) return;
            _walking = false;
            if (_controller) _controller.SetCutsceneControl(false);
        }

        private bool InShot()
        {
            if (!_requireInShot || !_camera) return true;
            var p = _camera.WorldToViewportPoint(_requireInShot.position);
            return p.z > 0 && p.x >= _shotMargin && p.x <= 1 - _shotMargin && p.y >= _shotMargin && p.y <= 1 - _shotMargin;
        }

        /// <summary>停止演出并记为已触发，演出锁定与画面淡出随之解除；角色留在区域内也不再播放。</summary>
        public void Skip()
        {
            StopWalk();
            if (_director) _director.Stop();
            _fired = true;
            _pending = false;
            _inside = _player && _zone && _zone.bounds.Contains(_player.position);
        }

        /// <summary>停止演出并重新待命；角色此刻若在区域内，下一帧即重新触发。</summary>
        public void Rearm()
        {
            StopWalk();
            if (_director) _director.Stop();
            _fired = false;
            _inside = false;
            _pending = false;
        }
    }
}
