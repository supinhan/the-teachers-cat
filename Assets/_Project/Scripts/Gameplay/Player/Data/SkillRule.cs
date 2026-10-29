using System;
using System.Collections.Generic;

namespace TeachersCat.Gameplay
{
    /// <summary>不依赖引擎的不可变技能定义；已禁用的高级动作可使用章节零表示尚未配置。</summary>
    public sealed class SkillRule
    {
        public SkillRule(string id, bool enabled = false, int unlockChapter = 0, IEnumerable<string> deps = null)
        {
            Id = id;
            Enabled = enabled;
            UnlockChapter = unlockChapter;
            Dependencies = Array.AsReadOnly(deps == null ? Array.Empty<string>() : new List<string>(deps).ToArray());
        }

        public string Id { get; }
        public bool Enabled { get; }
        public int UnlockChapter { get; }
        public IReadOnlyList<string> Dependencies { get; }
    }
}
