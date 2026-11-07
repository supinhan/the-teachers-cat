using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Audio
{
    /// <summary>
    /// 章节背景钢琴曲：按顺序循环播放，曲与曲之间交叉淡入淡出。CG 时正常音量，其余时候压低，弹完整乐句时再压低一点。
    /// 音量跟设置里的音乐；不随暂停停下。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChapterMusic : MonoBehaviour
    {
        [SerializeField] private AudioClip[] _tracks = new AudioClip[0];
        [SerializeField, Range(0, 1)] private float _cgVolume = 1;
        [SerializeField, Range(0, 1), Tooltip("CG 以外（游玩、对话）的音量")] private float _playVolume = .3f;
        [SerializeField, Range(0, 1), Tooltip("弹完整乐句时的音量")] private float _duckVolume = .12f;
        [SerializeField, Min(.01f), Tooltip("CG 进出时音量变化用多久（秒）")] private float _fadeSeconds = 1.5f;
        [SerializeField, Min(.01f), Tooltip("曲与曲之间交叉淡入淡出用多久（秒）")] private float _crossfadeSeconds = 3;

        private AudioSource _current, _previous;
        private float _currentWeight, _previousWeight;
        private int _track;
        private float _level;
        private float _duckUntil;

        /// <summary>现在是不是 CG（由 Bootstrap 每帧写入）。</summary>
        public bool Cg { get; set; }
        /// <summary>先停着（第 1 章开场钢琴 CG 只要脚步和吱呀声）；放开后从停下的地方接着放、渐入。由 Bootstrap 每帧写入。</summary>
        public bool Hold { get; set; }

        private bool _held;

        /// <summary>重开本章：从第一首的开头重新放。</summary>
        public void Restart()
        {
            if (_tracks.Length == 0) return;
            _previous.Stop();
            _current.Stop();
            _duckUntil = 0;
            _level = Target;
            _currentWeight = 1;
            Begin(0);
            _previousWeight = 0;
            _currentWeight = 1;
        }

        public void Duck(float seconds) => _duckUntil = Mathf.Max(_duckUntil, Time.unscaledTime + seconds);

        private void Awake()
        {
            _current = NewSource();
            _previous = NewSource();
        }

        private AudioSource NewSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            return source;
        }

        private void Start()
        {
            if (_tracks.Length == 0) return;
            _level = Target;
            Begin(0);
            _currentWeight = 1;
        }

        private float Target => Time.unscaledTime < _duckUntil ? _duckVolume : Cg ? _cgVolume : _playVolume;

        private void Begin(int track)
        {
            (_previous, _current) = (_current, _previous);
            _previousWeight = _currentWeight;
            _currentWeight = 0;
            _track = track;
            _current.clip = _tracks[track];
            _current.time = 0;
            _current.Play();
        }

        private void Update()
        {
            if (_tracks.Length == 0 || !_current.clip) return;
            if (Hold)
            {
                if (!_held)
                {
                    _held = true;
                    _current.Pause();
                    _previous.Pause();
                }
                _level = 0;
                return;
            }
            if (_held)
            {
                _held = false;
                _current.UnPause();
                if (_previousWeight > 0) _previous.UnPause();
            }
            float dt = Time.unscaledDeltaTime;
            _level = Mathf.MoveTowards(_level, Target, dt / _fadeSeconds);
            var clip = _current.clip;
            if (!_current.isPlaying || _current.time >= clip.length - _crossfadeSeconds)
                Begin((_track + 1) % _tracks.Length);
            _currentWeight = Mathf.MoveTowards(_currentWeight, 1, dt / _crossfadeSeconds);
            _previousWeight = Mathf.MoveTowards(_previousWeight, 0, dt / _crossfadeSeconds);
            if (_previousWeight <= 0 && _previous.isPlaying) _previous.Stop();
            float music = GameServices.Settings.Data.Music * _level;
            _current.volume = _currentWeight * music;
            _previous.volume = _previousWeight * music;
        }
    }
}
