using System;
using System.Collections.Generic;

namespace TeachersCat.Gameplay
{
    /// <summary>不可变的章节权限集合，也支持显式注入试验场权限。</summary>
    public sealed class ChapterAbilitySet
    {
        private readonly HashSet<string> _ids;
        public static ChapterAbilitySet Empty { get; } = new ChapterAbilitySet(Array.Empty<string>());
        public static ChapterAbilitySet Initial { get; } = new ChapterAbilitySet(new[] { SkillIds.Jump });

        public ChapterAbilitySet(IEnumerable<string> ids)
        {
            if (ids == null) throw new ArgumentNullException(nameof(ids), "[ChapterAbilitySet] 技能标识集合不能为空。");
            _ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in ids)
            {
                if (!SkillIds.IsKnown(id)) throw new ArgumentException("[ChapterAbilitySet] 未知技能标识：" + id, nameof(ids));
                _ids.Add(id);
            }
        }

        public int Count => _ids.Count;
        public bool Contains(string id) => id != null && _ids.Contains(id);
    }
}
