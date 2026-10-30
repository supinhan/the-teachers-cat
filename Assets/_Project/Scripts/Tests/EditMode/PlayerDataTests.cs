using System;
using System.Collections.Generic;
using NUnit.Framework;
using TeachersCat.Gameplay;
using UnityEditor;
using UnityEngine;

namespace TeachersCat.Tests
{
    /// <summary>S01 配置不变量与当前章节权限的回归测试。</summary>
    public sealed class PlayerDataTests
    {
        [Test]
        public void DefaultMotionDerivesBallistics()
        {
            PlayerMotionConfig config = PlayerMotionConfig.Default;
            Assert.That(config.Gravity, Is.EqualTo(30f).Within(.0001f));
            Assert.That(config.JumpSpeed, Is.EqualTo(config.Gravity * config.ApexTime));
            Assert.That(config.JumpSpeed * config.ApexTime - .5f * config.Gravity * config.ApexTime * config.ApexTime,
                Is.EqualTo(config.JumpHeight).Within(.00001f));
            Assert.That(config.HorizontalJumpSpeed * 2f * config.ApexTime,
                Is.EqualTo(config.HorizontalRange).Within(.00001f));
        }

        [Test]
        public void MotionRejectsInvalidParametersAndAllowsZeroWindows()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(apexTime: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(jumpHeight: float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(walkSpeed: float.PositiveInfinity));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(maxPathStep: -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(wallNormalThreshold: 2f));
            Assert.DoesNotThrow(() => new PlayerMotionConfig(coyoteTime: 0f, jumpBufferTime: 0f, horizontalRange: 0f));
        }

        [Test]
        public void MotionSnapshotDoesNotChangeWhenAssetChanges()
        {
            var asset = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                PlayerMotionConfig before = asset.CreateMotionConfig();
                SetFloat(asset, "_walkSpeed", 7f);
                Assert.That(before.WalkSpeed, Is.EqualTo(4.5f));
                Assert.That(asset.CreateMotionConfig().WalkSpeed, Is.EqualTo(7f));
            }
            finally { UnityEngine.Object.DestroyImmediate(asset); }
        }

        [Test]
        public void InitialContainsOnlyJumpAndSetCopiesInput()
        {
            Assert.That(ChapterAbilitySet.Initial.Count, Is.EqualTo(1));
            Assert.That(ChapterAbilitySet.Initial.Contains(SkillIds.Jump), Is.True);
            Assert.That(ChapterAbilitySet.Initial.Contains(SkillIds.DoubleJump), Is.False);
            var ids = new List<string> { SkillIds.Jump };
            var abilities = new ChapterAbilitySet(ids);
            ids.Add(SkillIds.Dash);
            Assert.That(abilities.Contains(SkillIds.Dash), Is.False);
            Assert.That(abilities.Contains("jump"), Is.False);
            Assert.Throws<ArgumentException>(() => new ChapterAbilitySet(new[] { "Unknown" }));
        }

        [Test]
        public void CurrentChapterIsOnlyPermissionSourceAndEarlyReplayRevokesLaterSkills()
        {
            List<SkillRule> rules = Rules();
            Replace(rules, new SkillRule(SkillIds.Dash, 3));
            Replace(rules, new SkillRule(SkillIds.AirDash, 4, new[] { SkillIds.Jump, SkillIds.Dash }));
            Assert.That(ChapterAbilityResolver.Resolve(7, rules).Contains(SkillIds.AirDash), Is.True);
            ChapterAbilitySet early = ChapterAbilityResolver.Resolve(1, rules);
            Assert.That(early.Count, Is.EqualTo(SkillIds.All.Count - 2));
            Assert.That(early.Contains(SkillIds.Jump), Is.True);
            Assert.That(early.Contains(SkillIds.Dash), Is.False);
            Assert.That(early.Contains(SkillIds.AirDash), Is.False);
            Assert.That(ChapterAbilityResolver.Resolve(3, rules).Contains(SkillIds.Dash), Is.True);
            Assert.That(ChapterAbilityResolver.Resolve(3, rules).Contains(SkillIds.AirDash), Is.False);
        }

        [Test]
        public void ExplicitChapterOneRulesAreValidAndAllGranted()
        {
            var rules = Rules();
            Assert.That(ChapterAbilityResolver.Validate(rules), Is.Empty);
            Assert.That(ChapterAbilityResolver.Resolve(1, rules).Count, Is.EqualTo(SkillIds.All.Count));
        }

        [Test]
        public void DefaultZeroChapterIsUnconfiguredAndFailsClosedWithoutAssigningChapter()
        {
            var rules = Rules();
            var unconfigured = new SkillRule(SkillIds.Dash);
            Replace(rules, unconfigured);
            AssertInvalid(rules, "Dash", "尚未配置", "0不表示禁用");
            Assert.That(unconfigured.UnlockChapter, Is.Zero);
            Assert.Throws<InvalidOperationException>(() => ChapterAbilityResolver.Resolve(1, rules));
        }

        [TestCase(0)]
        [TestCase(2)]
        [TestCase(7)]
        public void FormalJumpMustUnlockInChapterOne(int chapter)
        {
            var rules = Rules();
            Replace(rules, new SkillRule(SkillIds.Jump, chapter));
            AssertInvalid(rules, "Jump 必须设为第1章解锁");
        }

        [Test]
        public void MissingUnknownDuplicateAndInvalidChapterAreReported()
        {
            var rules = Rules();
            rules.RemoveAt(1);
            rules.Add(new SkillRule("Unknown"));
            rules.Add(new SkillRule(SkillIds.Jump, 1));
            Replace(rules, new SkillRule(SkillIds.Dash, 8));
            AssertInvalid(rules, "缺少技能 ID：DoubleJump", "未知或空的技能 ID", "重复的技能 ID", "1–7");
            Assert.That(ChapterAbilityResolver.TryResolve(0, Rules(), out var abilities, out _), Is.False);
            Assert.That(abilities.Count, Is.Zero);
        }

        [Test]
        public void DependencyErrorsFailClosedAndDoNotAutoGrantDependencies()
        {
            var rules = Rules();
            Replace(rules, new SkillRule(SkillIds.AirDash, 2, new[] { SkillIds.Dash, SkillIds.Dash, "Missing" }));
            AssertInvalid(rules, "重复的依赖", "未知或缺失的依赖");
            Replace(rules, new SkillRule(SkillIds.Dash, 3));
            AssertInvalid(rules, "解锁章节晚于");
        }

        [Test]
        public void CyclesAreRejectedAndDependenciesAreCopied()
        {
            var rules = Rules();
            var deps = new[] { SkillIds.Roll };
            var dash = new SkillRule(SkillIds.Dash, 1, deps);
            deps[0] = SkillIds.Jump;
            Assert.That(dash.Dependencies[0], Is.EqualTo(SkillIds.Roll));
            Replace(rules, dash);
            Replace(rules, new SkillRule(SkillIds.Roll, 1, new[] { SkillIds.Dash }));
            AssertInvalid(rules, "依赖循环");
        }

        [Test]
        public void DatabaseUsesChapterIdentityAndRejectsDuplicateOrUnknownChapters()
        {
            var database = ScriptableObject.CreateInstance<ChapterDatabase>();
            var chapter = new ChapterDefinition();
            var skills = new List<SkillDefinition>();
            try
            {
                foreach (string id in SkillIds.All)
                {
                    var skill = ScriptableObject.CreateInstance<SkillDefinition>();
                    var serialized = new SerializedObject(skill);
                    serialized.FindProperty("_id").stringValue = id;
                    serialized.FindProperty("_unlockChapter").intValue = 1;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    skills.Add(skill);
                }
                SetObjects(database, "_skills", skills.ToArray());
                typeof(ChapterDatabase).GetField("_chapters", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(database, new[] { chapter });
                // 重新序列化读取，确认条目是内嵌数据而非 UnityEngine.Object 引用。
                var chapterList = new SerializedObject(database).FindProperty("_chapters");
                Assert.That(chapterList.GetArrayElementAtIndex(0).propertyType, Is.EqualTo(SerializedPropertyType.Generic));
                Assert.That(chapterList.GetArrayElementAtIndex(0).FindPropertyRelative("_chapterId").intValue, Is.EqualTo(1));
                Assert.That(database.Validate(), Is.Empty);
                Assert.That(database.GetSkillsFor(1).Contains(SkillIds.Jump), Is.True);
                Assert.That(database.TryGetSkillsFor(2, out var empty, out _), Is.False);
                Assert.That(empty.Count, Is.Zero);
                typeof(ChapterDatabase).GetField("_chapters", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .SetValue(database, new[] { chapter, new ChapterDefinition(1) });
                Assert.That(database.TryGetSkillsFor(1, out _, out _), Is.False);
                Assert.Throws<InvalidOperationException>(() => database.GetSkillsFor(1));
            }
            finally
            {
                foreach (SkillDefinition skill in skills) UnityEngine.Object.DestroyImmediate(skill);
                UnityEngine.Object.DestroyImmediate(database);
            }
        }

        [Test]
        public void MigratedSandboxPreservesEntriesAndUnconfiguredSkillsFailClosed()
        {
            var database = AssetDatabase.LoadAssetAtPath<ChapterDatabase>(
                "Assets/_Project/Scenes/Sandbox/PlayerMotion/Data/ChapterDatabase_PlayerMotion.asset");
            Assert.That(database, Is.Not.Null);
            var serialized = new SerializedObject(database);
            SerializedProperty skills = serialized.FindProperty("_skills");
            Assert.That(skills.arraySize, Is.EqualTo(SkillIds.All.Count));
            var ids = new HashSet<string>();
            for (int i = 0; i < skills.arraySize; i++)
            {
                var skill = skills.GetArrayElementAtIndex(i).objectReferenceValue as SkillDefinition;
                Assert.That(skill, Is.Not.Null);
                Assert.That(ids.Add(skill.Id), Is.True, "技能条目不得重复或丢失");
                int expectedChapter = skill.Id == SkillIds.Jump ? 1 : skill.Id == SkillIds.DoubleJump ? 2 : 0;
                Assert.That(skill.UnlockChapter, Is.EqualTo(expectedChapter), "迁移不得自动指定解锁章节");
            }
            Assert.That(ids, Is.EquivalentTo(SkillIds.All));
            StringAssert.Contains("尚未配置", string.Join(";", database.Validate()));
            Assert.That(serialized.FindProperty("_chapters").arraySize, Is.GreaterThanOrEqualTo(4));
            for (int id = 1; id <= 4; id++)
            {
                Assert.That(database.TryGetChapter(id, out var chapter), Is.True);
                Assert.That(chapter.PlayerInputEnabled, Is.True);
                Assert.That(database.TryGetSkillsFor(id, out var abilities, out var errors), Is.False);
                Assert.That(abilities.Count, Is.Zero);
                StringAssert.Contains("尚未配置", string.Join(";", errors));
            }
            Assert.Throws<InvalidOperationException>(() => database.GetSkillsFor(1));
            Assert.That(database.TryGetChapter(0, out _), Is.False);
        }

        [Test]
        public void InlineChapterInputFlagCanBeConfiguredForAnyChapter()
        {
            var database = ScriptableObject.CreateInstance<ChapterDatabase>();
            try
            {
                var serialized = new SerializedObject(database);
                var chapters = serialized.FindProperty("_chapters");
                chapters.arraySize = 1;
                chapters.GetArrayElementAtIndex(0).FindPropertyRelative("_chapterId").intValue = 5;
                chapters.GetArrayElementAtIndex(0).FindPropertyRelative("_playerInputEnabled").boolValue = false;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(database.TryGetChapter(5, out var chapter), Is.True);
                Assert.That(chapter.PlayerInputEnabled, Is.False);
                chapters.GetArrayElementAtIndex(0).FindPropertyRelative("_playerInputEnabled").boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(database.TryGetChapter(5, out chapter), Is.True);
                Assert.That(chapter.PlayerInputEnabled, Is.True);
            }
            finally { UnityEngine.Object.DestroyImmediate(database); }
        }

        private static List<SkillRule> Rules()
        {
            var rules = new List<SkillRule>();
            foreach (string id in SkillIds.All) rules.Add(new SkillRule(id, 1));
            return rules;
        }

        private static void Replace(List<SkillRule> rules, SkillRule replacement)
        {
            int index = rules.FindIndex(rule => rule.Id == replacement.Id);
            rules[index] = replacement;
        }

        private static void AssertInvalid(List<SkillRule> rules, params string[] expected)
        {
            string message = string.Join("\n", ChapterAbilityResolver.Validate(rules));
            foreach (string fragment in expected) StringAssert.Contains(fragment, message);
            Assert.That(ChapterAbilityResolver.TryResolve(7, rules, out var abilities, out _), Is.False);
            Assert.That(abilities.Count, Is.Zero);
        }

        private static void SetFloat(UnityEngine.Object target, string field, float value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(field).floatValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetObjects(UnityEngine.Object target, string field, UnityEngine.Object[] values)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
