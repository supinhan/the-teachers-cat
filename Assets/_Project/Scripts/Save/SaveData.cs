using System;
using System.Collections.Generic;

namespace TeachersCat.Save
{
    /// <summary>存档内容（save.json）：纯数据，规则判断在 ProgressService。结构变更时递增版本，并在 SaveService 里升级旧存档。</summary>
    [Serializable]
    public sealed class SaveData
    {
        public const int LatestVersion = 1;

        public int Version = LatestVersion;
        public int CurrentChapter = 1;
        public List<int> UnlockedChapters = new() { 1 };
        public List<int> CompletedChapters = new();
        public List<string> CollectedNotes = new();
        public List<string> UnlockedSkills = new();
        public float TotalPlayTime;

        public SaveData Clone() => new()
        {
            Version = Version,
            CurrentChapter = CurrentChapter,
            UnlockedChapters = new List<int>(UnlockedChapters),
            CompletedChapters = new List<int>(CompletedChapters),
            CollectedNotes = new List<string>(CollectedNotes),
            UnlockedSkills = new List<string>(UnlockedSkills),
            TotalPlayTime = TotalPlayTime,
        };
    }
}
