using TeachersCat.Audio;
using TeachersCat.Gameplay;
using TeachersCat.Narrative;
using UnityEngine;

namespace TeachersCat.Bootstrap
{
    /// <summary>把本章的背景钢琴曲和音符旋律接到演出与音符：Audio、Narrative、Gameplay 互不引用，由这里连接。</summary>
    public sealed class ChapterAudioBinder : MonoBehaviour
    {
        [SerializeField] private ChapterDirector _director;
        [SerializeField] private ChapterNoteField _notes;
        [SerializeField] private DialogueOverlay _overlay;
        [SerializeField] private ChapterMusic _music;
        [SerializeField] private MelodyPlayer _melody;

        private int _last;
        private bool _restarted;

        private void OnEnable()
        {
            if (_director) _director.Restarted += OnRestarted;
        }

        private void OnDisable()
        {
            if (_director) _director.Restarted -= OnRestarted;
        }

        private void Start()
        {
            if (_notes) _last = _notes.Held;
        }

        private void OnRestarted()
        {
            _restarted = true;
            if (_music) _music.Restart();
        }

        // Timeline 在 Update 之后才提交本帧的 CG，所以在 LateUpdate 里读；音符数也每帧比一次，重开时归零不出声
        private void LateUpdate()
        {
            if (_music && _overlay) _music.Cg = _overlay.ShowsCg;
            if (!_notes || !_melody) return;
            int held = _notes.Held;
            if (_restarted)
            {
                _restarted = false;
                _last = held;
                return;
            }
            if (held > _last)
            {
                // 一次多个（开发者模式捡满）不弹单段，只弹完整乐句
                if (held == _last + 1) _melody.PlayStep(held - 1);
                if (held == _notes.Total)
                {
                    float seconds = _melody.PlayPhrase();
                    if (_music) _music.Duck(seconds);
                }
            }
            else if (held < _last) _melody.PlayDrop();
            _last = held;
        }
    }
}
