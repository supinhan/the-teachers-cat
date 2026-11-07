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
        [SerializeField] private AmbiencePlayer _ambience;
        [SerializeField, Min(0), Tooltip("开场演出前这么多秒不放背景音乐和环境音（第 1 章开场钢琴 CG 只要脚步和吱呀声）；0 为不停")]
        private float _openingQuiet;

        private const int ManyAtOnce = 4;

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
            var opening = _director ? _director.Opening : null;
            // 开场还没开始（技能页还在）时同样不放，免得音乐先响一下又被开场停住
            bool quiet = _openingQuiet > 0 && opening && (!opening.HasFired || (opening.IsPlaying && opening.PlayTime < _openingQuiet));
            if (_music) _music.Hold = quiet;
            if (_ambience) _ambience.Hold = quiet;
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
                // 同一帧捡到几个（散落的音符挤在一起）依次弹；一下太多（开发者模式捡满）不弹。捡齐不再弹完整乐句（策划 11-07）
                if (held - _last <= ManyAtOnce)
                    for (int i = _last; i < held; i++) _melody.PlayStep(i);
            }
            else if (held < _last) _melody.PlayDrop();
            _last = held;
        }
    }
}
