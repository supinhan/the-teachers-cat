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

        public void PlayStep(int index)
        {
            if (_melody) Play(_melody.Step(index));
        }

        public void PlayDrop() => Play(_drop);

        /// <summary>延后连弹完整乐句，返回到它弹完还有多久（秒），没有乐句返回 0。</summary>
        public float PlayPhrase()
        {
            var clip = _melody ? _melody.Phrase : null;
            if (!clip) return 0;
            _phrase.clip = clip;
            _phrase.volume = _volume * Sfx;
            _phrase.PlayDelayed(_phraseDelay);
            return _phraseDelay + clip.length;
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
