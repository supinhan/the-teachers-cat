using System.Collections.Generic;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Progress;
using TeachersCat.UI;
using UnityEngine;

namespace TeachersCat.Bootstrap
{
    /// <summary>把本章的音符接到进度条和存档：UI 和 Gameplay 互不引用，由这里连接。通关时把本局手里的音符并进累计。</summary>
    [RequireComponent(typeof(NoteHud))]
    public sealed class ChapterProgressBinder : MonoBehaviour
    {
        [SerializeField] private ChapterDirector _director;
        [SerializeField] private ChapterNoteField _notes;
        [SerializeField] private ChapterCompletion _completion;
        [SerializeField] private PlayerController _player;
        [SerializeField] private DeveloperPanel _developerPanel;

        private readonly List<string> _heldIds = new();
        private NoteHud _hud;
        private bool _awaitingOpening = true;

        private void Awake() => _hud = GetComponent<NoteHud>();

        private void OnEnable()
        {
            _notes.Changed += ShowProgress;
            _director.Restarted += OnRestarted;
            if (_completion) _completion.Completing += SettleChapter;
            if (!_developerPanel) return;
            _developerPanel.CollectAllRequested += _notes.CollectAll;
            if (_completion) _developerPanel.CompleteRequested += _completion.Finish;
        }

        private void OnDisable()
        {
            _notes.Changed -= ShowProgress;
            _director.Restarted -= OnRestarted;
            if (_completion) _completion.Completing -= SettleChapter;
            if (!_developerPanel) return;
            _developerPanel.CollectAllRequested -= _notes.CollectAll;
            if (_completion) _developerPanel.CompleteRequested -= _completion.Finish;
        }

        private void Start() => ShowProgress();

        // 演出时不显示：画面要留给演出
        private void Update()
        {
            bool visible = _player && !_player.IsCutsceneControlled;
            _hud.SetVisible(visible);
            if (!_awaitingOpening || !visible) return;
            var opening = _director.Opening;
            if (opening && (!opening.HasFired || opening.IsPlaying)) return;
            // 进度没变也要亮一下，但只在开局能动时；NPC 对话等演出结束后不亮
            _awaitingOpening = false;
            _hud.Reveal();
        }

        private void OnRestarted()
        {
            _hud.ResetProgress();
            _awaitingOpening = true;
        }

        private void ShowProgress() => _hud.SetProgress(_notes.Held, _notes.Total);

        private void SettleChapter()
        {
            _notes.CopyHeldIds(_heldIds);
            GameServices.Get<ProgressService>()?.CompleteChapter(_director.CurrentChapterId, _heldIds);
        }
    }
}
