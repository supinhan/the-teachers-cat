using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Audio
{
    /// <summary>章节音效：从一组变体里随机挑一个（不连着重复），音调轻微浮动。音量跟设置里的音效。</summary>
    [DisallowMultipleComponent]
    public sealed class SfxPlayer : MonoBehaviour
    {
        private const int VoiceCount = 8;

        [SerializeField, Range(0, .3f), Tooltip("音调随机浮动的范围")] private float _pitchJitter = .06f;

        private readonly AudioSource[] _voices = new AudioSource[VoiceCount];
        private int _next;
        private AudioClip[] _lastSet;
        private int _lastIndex = -1;

        private void Awake()
        {
            for (int i = 0; i < VoiceCount; i++)
            {
                var source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0;
                _voices[i] = source;
            }
        }

        public void Play(AudioClip[] set, float volume = 1, float pitch = 1)
        {
            if (set == null || set.Length == 0) return;
            int index = Random.Range(0, set.Length);
            if (set == _lastSet && set.Length > 1 && index == _lastIndex) index = (index + 1) % set.Length;
            _lastSet = set;
            _lastIndex = index;
            Play(set[index], volume, pitch);
        }

        public void Play(AudioClip clip, float volume = 1, float pitch = 1)
        {
            if (!clip) return;
            var voice = _voices[_next];
            _next = (_next + 1) % VoiceCount;
            voice.clip = clip;
            voice.volume = volume * GameServices.Settings.Data.Sfx;
            voice.pitch = pitch * (1 + Random.Range(-_pitchJitter, _pitchJitter));
            voice.Play();
        }
    }
}
