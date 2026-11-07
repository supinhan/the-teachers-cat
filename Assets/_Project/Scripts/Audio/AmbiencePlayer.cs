using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Audio
{
    /// <summary>环境音循环：室外一段，躲在屋檐下或屋里时换成另一段（没有就压低室外那段）。音量跟设置里的环境音。</summary>
    [DisallowMultipleComponent]
    public sealed class AmbiencePlayer : MonoBehaviour
    {
        [SerializeField] private AudioClip _open;
        [SerializeField, Tooltip("躲雨时听到的声音，可为空")] private AudioClip _sheltered;
        [SerializeField, Range(0, 1)] private float _volume = .7f;
        [SerializeField, Range(0, 1), Tooltip("没有躲雨那段时，躲雨时室外那段压到多少")] private float _shelteredDip = .45f;
        [SerializeField, Min(.01f), Tooltip("进出屋檐时换声音用多久（秒）")] private float _fadeSeconds = .8f;

        private AudioSource _openSource, _shelteredSource;
        private float _blend;

        /// <summary>强弱，0 到 1（第 2 章跟着雨量）。</summary>
        public float Level { get; set; } = 1;
        public bool Sheltered { get; set; }
        /// <summary>先不响（第 1 章开场钢琴 CG）；开局从无声渐入。</summary>
        public bool Hold { get; set; }

        private float _holdLevel;

        private void Awake()
        {
            _openSource = Loop(_open);
            _shelteredSource = Loop(_sheltered);
        }

        private AudioSource Loop(AudioClip clip)
        {
            if (!clip) return null;
            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0;
            source.volume = 0;
            // 两段从随机位置开始，重开本章不总是同一处
            source.time = Random.Range(0, clip.length * .9f);
            source.Play();
            return source;
        }

        private void Update()
        {
            _blend = Mathf.MoveTowards(_blend, Sheltered ? 1 : 0, Time.unscaledDeltaTime / _fadeSeconds);
            _holdLevel = Mathf.MoveTowards(_holdLevel, Hold ? 0 : 1, Time.unscaledDeltaTime / 2);
            float volume = _volume * Level * _holdLevel * GameServices.Settings.Data.Ambience;
            if (_shelteredSource)
            {
                if (_openSource) _openSource.volume = volume * (1 - _blend);
                _shelteredSource.volume = volume * _blend;
            }
            else if (_openSource) _openSource.volume = volume * Mathf.Lerp(1, _shelteredDip, _blend);
        }
    }
}
