using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Audio
{
    /// <summary>弹音符旋律：捡到一个弹一段，捡齐连弹完整乐句，被雷劈掉音符时一个短促的下滑音。音量跟设置里的音效。</summary>
    [DisallowMultipleComponent]
    public sealed class MelodyPlayer : MonoBehaviour
    {
        private const int VoiceCount = 4;

        [SerializeField] private ChapterMelody _melody;
        [SerializeField] private AudioClip _drop;
        [SerializeField, Range(0, 1)] private float _volume = .9f;
        [SerializeField, Min(0), Tooltip("最后一段开始后多久连弹完整乐句（秒），让最后一段先响完")]
        private float _phraseDelay = 1.2f;
        [SerializeField, Min(.02f), Tooltip("一下捡到好几个音符时，相邻两段之间隔多久（秒）")] private float _stepGap = .14f;
        [SerializeField, Min(1), Tooltip("最多排几段；更多的丢掉最早的，免得一串音拖得太长")] private int _maxQueued = 3;

        private readonly System.Collections.Generic.Queue<int> _queue = new();
        private float _nextStepAt;

        private readonly AudioSource[] _voices = new AudioSource[VoiceCount];
        private AudioSource _phrase;
        private int _next;

        private void Awake()
        {
            for (int i = 0; i < VoiceCount; i++) _voices[i] = NewSource();
            _phrase = NewSource();
        }

        private AudioSource NewSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            return source;
        }

        private static float Sfx => GameServices.Settings.Data.Sfx;

        /// <summary>排队弹第 index 段：前一段刚弹过时隔 _stepGap 再弹，排满时丢掉最早的。</summary>
        public void PlayStep(int index)
        {
            if (!_melody) return;
            while (_queue.Count >= _maxQueued) _queue.Dequeue();
            _queue.Enqueue(index);
        }

        /// <summary>排着的几段还要多久弹完开头（秒）。</summary>
        public float QueueDelay => Mathf.Max(0, _nextStepAt - Time.unscaledTime) + Mathf.Max(0, _queue.Count - 1) * _stepGap;

        private void Update()
        {
            if (_queue.Count == 0 || Time.unscaledTime < _nextStepAt) return;
            Play(_melody.Step(_queue.Dequeue()));
            _nextStepAt = Time.unscaledTime + _stepGap;
        }

        public void PlayDrop() => Play(_drop);

        /// <summary>延后连弹完整乐句，返回到它弹完还有多久（秒），没有乐句返回 0。</summary>
        public float PlayPhrase()
        {
            var clip = _melody ? _melody.Phrase : null;
            if (!clip) return 0;
            _phrase.clip = clip;
            _phrase.volume = _volume * Sfx;
            float delay = _phraseDelay + QueueDelay;
            _phrase.PlayDelayed(delay);
            return delay + clip.length;
        }

        // 轮流用几个声部，前一段的余音不被下一段切掉
        private void Play(AudioClip clip)
        {
            if (!clip) return;
            var voice = _voices[_next];
            _next = (_next + 1) % VoiceCount;
            voice.clip = clip;
            voice.volume = _volume * Sfx;
            voice.Play();
        }
    }
}
