using System;
using System.Collections.Generic;

namespace TeachersCat.Gameplay
{
    /// <summary>校验正式技能规则，仅计算当前游玩章节的权限，不读取历史进度。</summary>
    public static class ChapterAbilityResolver
    {
        public const int FirstChapter = 1;
        public const int LastChapter = 7;

        public static IReadOnlyList<string> Validate(IEnumerable<SkillRule> rules)
        {
            var errors = new List<string>();
            var map = BuildMap(rules, errors);
            foreach (string id in SkillIds.All)
                if (!map.ContainsKey(id)) errors.Add("[ChapterAbilityResolver] 缺少技能 ID：" + id + ".");
            if (map.TryGetValue(SkillIds.Jump, out SkillRule jump) && (!jump.Enabled || jump.UnlockChapter != FirstChapter))
                errors.Add("[ChapterAbilityResolver] 正式配置中 Jump 必须启用，并设为第1章解锁。");
            foreach (SkillRule rule in map.Values)
            {
                if (rule.UnlockChapter < (rule.Enabled ? FirstChapter : 0) || rule.UnlockChapter > LastChapter)
                    errors.Add("[ChapterAbilityResolver] " + rule.Id + "：启用时解锁章节必须为1–7，禁用时必须为0–7。");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string dep in rule.Dependencies)
                {
                    if (string.IsNullOrWhiteSpace(dep) || !map.TryGetValue(dep, out SkillRule dependency))
                    {
                        errors.Add("[ChapterAbilityResolver] " + rule.Id + "：未知或缺失的依赖技能 ID：" + dep + "。");
                        continue;
                    }
                    if (!seen.Add(dep)) errors.Add("[ChapterAbilityResolver] " + rule.Id + "：重复的依赖技能 ID：" + dep + "。");
                    if (rule.Enabled && !dependency.Enabled)
                        errors.Add("[ChapterAbilityResolver] " + rule.Id + "：依赖技能" + dep + "已禁用。");
                    if (rule.Enabled && dependency.UnlockChapter > rule.UnlockChapter)
                        errors.Add("[ChapterAbilityResolver] " + rule.Id + "：依赖技能" + dep + "的解锁章节晚于当前技能。");
                }
            }
            var marks = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string id in map.Keys) Visit(id, map, marks, errors);
            return errors.AsReadOnly();
        }

        public static ChapterAbilitySet Resolve(int chapterId, IEnumerable<SkillRule> rules)
        {
            if (!TryResolve(chapterId, rules, out ChapterAbilitySet abilities, out IReadOnlyList<string> errors))
                throw new InvalidOperationException("[ChapterAbilityResolver] 章节能力解析失败：\n" + string.Join("\n", errors));
            return abilities;
        }

        public static bool TryResolve(int chapterId, IEnumerable<SkillRule> rules,
            out ChapterAbilitySet abilities, out IReadOnlyList<string> errors)
        {
            // 只生成一次快照，确保可枚举规则的校验与权限计算使用同一份数据。
            var snapshot = rules == null ? null : new List<SkillRule>(rules);
            var messages = new List<string>(Validate(snapshot));
            if (chapterId < FirstChapter || chapterId > LastChapter)
                messages.Add("[ChapterAbilityResolver] 当前章节标识必须为1–7：" + chapterId + ".");
            errors = messages.AsReadOnly();
            abilities = ChapterAbilitySet.Empty;
            if (messages.Count != 0) return false;
            var map = BuildMap(snapshot, new List<string>());
            var available = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in map.Keys) AddAvailable(id, chapterId, map, available);
            abilities = new ChapterAbilitySet(available);
            return true;
        }

        private static Dictionary<string, SkillRule> BuildMap(IEnumerable<SkillRule> rules, List<string> errors)
        {
            var map = new Dictionary<string, SkillRule>(StringComparer.Ordinal);
            if (rules == null) { errors.Add("[ChapterAbilityResolver] 缺少技能规则。"); return map; }
            foreach (SkillRule rule in rules)
            {
                if (rule == null) { errors.Add("[ChapterAbilityResolver] 技能定义不能为空。"); continue; }
                if (!SkillIds.IsKnown(rule.Id)) { errors.Add("[ChapterAbilityResolver] 未知或空的技能 ID：" + rule.Id + "."); continue; }
                if (map.ContainsKey(rule.Id)) errors.Add("[ChapterAbilityResolver] 重复的技能 ID：" + rule.Id + ".");
                else map.Add(rule.Id, rule);
            }
            return map;
        }

        private static void Visit(string id, Dictionary<string, SkillRule> map,
            Dictionary<string, int> marks, List<string> errors)
        {
            if (marks.TryGetValue(id, out int mark))
            {
                if (mark == 1) errors.Add("[ChapterAbilityResolver] 技能存在依赖循环，涉及技能 ID：" + id + ".");
                return;
            }
            marks[id] = 1;
            foreach (string dep in map[id].Dependencies)
                if (dep != null && map.ContainsKey(dep)) Visit(dep, map, marks, errors);
            marks[id] = 2;
        }

        private static bool AddAvailable(string id, int chapterId,
            Dictionary<string, SkillRule> map, HashSet<string> available)
        {
            if (available.Contains(id)) return true;
            SkillRule rule = map[id];
            if (!rule.Enabled || chapterId < rule.UnlockChapter) return false;
            foreach (string dep in rule.Dependencies)
                if (!AddAvailable(dep, chapterId, map, available)) return false;
            available.Add(id);
            return true;
        }
    }
}
