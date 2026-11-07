using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 把 LightningSchedule 接到场景：预警与落雷的占位显示、命中时眩晕猫并掉落音符。
    /// 演出中和猫不可操作时暂停并取消当前预警；章节重开时重新开始。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LightningStrikes : MonoBehaviour
    {
        /// <summary>预警出现（位置为预警柱）。</summary>
        public event System.Action<Vector3> Warned;
        /// <summary>劈下（位置为落雷；第二个参数为是否劈中猫）。</summary>
        public event System.Action<Vector3, bool> Struck;

        [SerializeField] private PlayerController _player;
        [SerializeField] private PathFollower _follower;
        [SerializeField] private ChapterNoteField _notes;
        [SerializeField] private ChapterDirector _chapter;
        [SerializeField, Tooltip("预警：一列宽的半透明柱")] private GameObject _warning;
        [SerializeField, Tooltip("落雷：劈下时短暂显示")] private GameObject _bolt;
        [SerializeField, Tooltip("落雷时闪光，照亮雨和场景；可为空")] private TeachersCat.Rendering.StormController _storm;
        [SerializeField, Min(0)] private int _minColumn;
        [SerializeField, Min(0)] private int _maxColumn = 236;
        [SerializeField, Min(0), Tooltip("命中后的眩晕时长（秒）")] private float _stunTime = 1f;
        [SerializeField, Min(0), Tooltip("落雷显示时长（秒）")] private float _boltTime = .12f;

        private LightningSchedule _schedule;
        private readonly System.Random _random = new();
        private float _boltLeft;
        private bool _paused;

        private void Awake()
        {
            _schedule = new LightningSchedule(_random.NextDouble, _minColumn, _maxColumn);
            Show(_warning, false);
            Show(_bolt, false);
        }

        private void OnEnable()
        {
            if (_chapter) _chapter.Restarted += Restart;
        }

        private void OnDisable()
        {
            if (_chapter) _chapter.Restarted -= Restart;
        }

        private void Restart()
        {
            _schedule.Restart();
            _boltLeft = 0;
            Show(_warning, false);
            Show(_bolt, false);
        }

        private void Update()
        {
            if (!_player || !_follower || !_follower.HasPath) return;
            if (_boltLeft > 0)
            {
                _boltLeft -= Time.deltaTime;
                if (_boltLeft <= 0) Show(_bolt, false);
            }
            bool paused = !_player.IsControlEnabled || _player.IsCutsceneControlled;
            if (paused)
            {
                if (!_paused)
                {
                    _schedule.Restart();
                    Show(_warning, false);
                }
                _paused = true;
                return;
            }
            _paused = false;

            var e = _schedule.Advance(Time.deltaTime, Mathf.FloorToInt(_player.transform.position.x));
            if (e.Warned)
            {
                Place(_warning, e.Column);
                Show(_warning, true);
                Warned?.Invoke(_warning ? _warning.transform.position : _player.transform.position);
            }
            if (!e.Struck) return;
            Show(_warning, false);
            Place(_bolt, e.Column);
            Show(_bolt, true);
            _boltLeft = _boltTime;
            if (_storm && _bolt) _storm.Strike(_bolt.transform.position);
            Struck?.Invoke(_bolt ? _bolt.transform.position : _player.transform.position, e.Hit);
            if (!e.Hit) return;
            _player.Stun(_stunTime);
            if (_notes) _notes.DropHeld(_random.NextDouble());
        }

        /// <summary>演示用（技能演示录制）：untilStrike 秒后在猫所在列加 offset 的那一列落雷。</summary>
        public void DemoStrike(float untilStrike, int offset) => _schedule?.ScheduleNext(untilStrike, offset);

        // 摆到这一列的路径上；高度由物体本身决定
        private void Place(GameObject visual, int column)
        {
            if (!visual) return;
            var path = _follower.Path;
            float x = column + .5f;
            Vector3 onPath = path.Evaluate(path.Project(new Vector3(x, 0, _player.transform.position.z)));
            visual.transform.position = new Vector3(x, visual.transform.position.y, onPath.z);
        }

        private static void Show(GameObject visual, bool active)
        {
            if (visual && visual.activeSelf != active) visual.SetActive(active);
        }
    }
}
