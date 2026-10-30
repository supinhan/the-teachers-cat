using System;
using System.Collections.Generic;

namespace TeachersCat.Gameplay
{
    /// <summary>不依赖引擎的不可变技能定义；章节零表示尚未配置，不能用于禁用技能。</summary>
    public sealed class SkillRule
    {
        public SkillRule(string id, int unlockChapter = 0, IEnumerable<string> deps = null)
        {
            Id = id;
            UnlockChapter = unlockChapter;
            Dependencies = Array.AsReadOnly(deps == null ? Array.Empty<string>() : new List<string>(deps).ToArray());
        }

        public string Id { get; }
        public int UnlockChapter { get; }
        public IReadOnlyList<string> Dependencies { get; }
    }
}
