using System;
using System.Collections.Generic;
using TeachersCat.Core;
using TeachersCat.Save;

namespace TeachersCat.Progress
{
    /// <summary>
    /// 音符累计和章节解锁。只有通关才把本局手里的音符并进累计并写存档，中途退出或重开的不算。
    /// 关卡里的音符每局全部归位，与这里的累计无关。开发者模式时改一份内存里的副本，不写存档，退出后回到真实进度。
    /// </summary>
    public sealed class ProgressService
    {
        private readonly ISaveStore _store;
        private readonly int _chapterCount;
        private SaveData _saved;
        private bool _hasSave;
        private SaveData _overlay;

        public ProgressService(ISaveStore store, int chapterCount = 5)
        {
            _store = store;
            _chapterCount = chapterCount;
            _saved = store.Load();
            _hasSave = _saved != null;
            _saved ??= new SaveData();
        }

        /// <summary>进度变了（通关、新游戏、开发者模式改动或开关）。</summary>
        public event Action Changed;

        private SaveData Active => _overlay ?? _saved;

        public bool IsDeveloperOverlay => _overlay != null;
        public bool HasSave => _overlay != null ? _overlay.CompletedChapters.Count > 0 : _hasSave;
        public int CurrentChapter => Active.CurrentChapter;

        public bool IsUnlocked(int chapter) => chapter == 1 || Active.UnlockedChapters.Contains(chapter);
        public bool IsCompleted(int chapter) => Active.CompletedChapters.Contains(chapter);

        /// <summary>这一章累计捡到的音符数。音符挪位置后旧 ID 还留在存档里，显示时要按本章总数封顶。</summary>
        public int CollectedCount(int chapter)
        {
            string prefix = NoteIds.Prefix(chapter);
            int count = 0;
            foreach (string id in Active.CollectedNotes)
                if (id.StartsWith(prefix, StringComparison.Ordinal)) count++;
            return count;
        }

        /// <summary>开始新游戏：清掉全部进度。开发者模式只清内存里的副本。</summary>
        public void NewGame()
        {
            if (_overlay != null)
            {
                _overlay = new SaveData();
                Changed?.Invoke();
            }
            else ClearSave();
        }

        /// <summary>通关：本局手里的音符并进累计（取并集），解锁下一章；重玩时当前章节不回退。</summary>
        /// <summary>刚通关、还没回到菜单的那一章（不存档）；主菜单据此直接打开章节选择。</summary>
        public int JustCompleted { get; private set; }

        /// <summary>取走“刚通关”的记号：有就返回 true 并清掉。</summary>
        public bool TakeJustCompleted()
        {
            bool any = JustCompleted > 0;
            JustCompleted = 0;
            return any;
        }

        public void CompleteChapter(int chapter, IEnumerable<string> runNotes)
        {
            JustCompleted = chapter;
            var data = Active;
            foreach (string id in runNotes)
                if (!data.CollectedNotes.Contains(id)) data.CollectedNotes.Add(id);
            if (!data.CompletedChapters.Contains(chapter)) data.CompletedChapters.Add(chapter);
            int next = Math.Min(chapter + 1, _chapterCount);
            if (!data.UnlockedChapters.Contains(next)) data.UnlockedChapters.Add(next);
            data.CurrentChapter = Math.Max(data.CurrentChapter, next);
            if (_overlay == null)
            {
                _store.Write(data);
                _hasSave = true;
            }
            Changed?.Invoke();
        }

        /// <summary>开发者模式的开关：打开时复制一份真实进度来改，关掉时丢弃。</summary>
        public void SetDeveloperOverlay(bool active)
        {
            if (active == IsDeveloperOverlay) return;
            _overlay = active ? _saved.Clone() : null;
            Changed?.Invoke();
        }

        /// <summary>开发者模式：把这一章的累计直接改成 count，只动内存里的副本；没开时什么都不做。</summary>
        public void SetCollectedCount(int chapter, int count)
        {
            if (_overlay == null) return;
            string prefix = NoteIds.Prefix(chapter);
            _overlay.CollectedNotes.RemoveAll(id => id.StartsWith(prefix, StringComparison.Ordinal));
            for (int i = 0; i < count; i++) _overlay.CollectedNotes.Add(NoteIds.Make(chapter, $"dev_{i}"));
            Changed?.Invoke();
        }

        /// <summary>删掉存档文件，内存里的进度（包括开发者模式的副本）一起清空。</summary>
        public void ClearSave()
        {
            _store.Delete();
            _saved = new SaveData();
            _hasSave = false;
            if (_overlay != null) _overlay = new SaveData();
            Changed?.Invoke();
        }
    }
}
