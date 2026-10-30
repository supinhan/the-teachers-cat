using System;
using System.Collections.Generic;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>正式章节与技能的唯一配置源；数据无效时拒绝授权并提供可定位的诊断。</summary>
    [CreateAssetMenu(fileName = "ChapterDatabase", menuName = "TeachersCat/Chapter Database")]
    public sealed class ChapterDatabase : ScriptableObject
    {
        [SerializeField, Tooltip("直接在此编辑章节条目，无需创建独立章节资产；章节标识必须唯一。")] private ChapterDefinition[] _chapters = Array.Empty<ChapterDefinition>();
        [SerializeField, Tooltip("完整技能定义列表；正式权限只按解锁章节和依赖计算，技能启用调试在角色组件上进行。")] private SkillDefinition[] _skills = Array.Empty<SkillDefinition>();

        public ChapterAbilitySet GetSkillsFor(int chapterId)
        {
            if (!TryGetSkillsFor(chapterId, out ChapterAbilitySet abilities, out IReadOnlyList<string> errors))
                throw new InvalidOperationException("[ChapterDatabase] 章节技能权限校验失败：\n" + string.Join("\n", errors));
            return abilities;
        }

        public bool TryGetChapter(int chapterId, out ChapterDefinition chapter)
        {
            chapter = null;
            if (_chapters == null) return false;
            foreach (ChapterDefinition entry in _chapters)
            {
                if (entry == null || entry.ChapterId != chapterId) continue;
                if (chapter != null) { chapter = null; return false; }
                chapter = entry;
            }
            return chapter != null;
        }

        public bool TryGetSkillsFor(int chapterId, out ChapterAbilitySet abilities, out IReadOnlyList<string> errors)
        {
            var messages = new List<string>(Validate());
            if (!TryGetChapter(chapterId, out _)) messages.Add("[ChapterDatabase] 当前章节标识未知或重复：" + chapterId + ".");
            abilities = ChapterAbilitySet.Empty;
            if (messages.Count == 0)
            {
                if (ChapterAbilityResolver.TryResolve(chapterId, CreateRules(), out abilities, out errors)) return true;
                messages.AddRange(errors);
            }
            errors = messages.AsReadOnly();
            return false;
        }

        public IReadOnlyList<string> Validate()
        {
            var messages = new List<string>(ChapterAbilityResolver.Validate(CreateRules()));
            var ids = new HashSet<int>();
            if (_chapters == null || _chapters.Length == 0) messages.Add("[ChapterDatabase] 缺少章节定义。");
            else foreach (ChapterDefinition chapter in _chapters)
            {
                if (chapter == null) { messages.Add("[ChapterDatabase] 章节定义不能为空。"); continue; }
                if (chapter.ChapterId < ChapterAbilityResolver.FirstChapter || chapter.ChapterId > ChapterAbilityResolver.LastChapter)
                    messages.Add("[ChapterDatabase] 章节标识超出限定范围：" + chapter.ChapterId + ".");
                if (!ids.Add(chapter.ChapterId)) messages.Add("[ChapterDatabase] 章节标识重复：" + chapter.ChapterId + ".");
            }
            return messages.AsReadOnly();
        }

        private IEnumerable<SkillRule> CreateRules()
        {
            if (_skills == null) yield break;
            foreach (SkillDefinition skill in _skills) yield return skill == null ? null : skill.CreateRule();
        }
    }
}
