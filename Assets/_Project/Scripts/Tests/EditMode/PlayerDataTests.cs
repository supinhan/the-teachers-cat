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
            Replace(rules, new SkillRule(SkillIds.Dash, true, 3));
            Replace(rules, new SkillRule(SkillIds.AirDash, true, 4, new[] { SkillIds.Jump, SkillIds.Dash }));
            Assert.That(ChapterAbilityResolver.Resolve(7, rules).Contains(SkillIds.AirDash), Is.True);
            Assert.That(ChapterAbilityResolver.Resolve(1, rules).Count, Is.EqualTo(1));
            Assert.That(ChapterAbilityResolver.Resolve(3, rules).Contains(SkillIds.Dash), Is.True);
            Assert.That(ChapterAbilityResolver.Resolve(3, rules).Contains(SkillIds.AirDash), Is.False);
        }

        [Test]
        public void DisabledUnconfiguredAdvancedRulesAreValidAndNeverGranted()
        {
            var rules = Rules();
            Assert.That(ChapterAbilityResolver.Validate(rules), Is.Empty);
            Assert.That(ChapterAbilityResolver.Resolve(7, rules).Count, Is.EqualTo(1));
        }

        [TestCase(false, 1)]
        [TestCase(true, 2)]
        public void FormalJumpMustBeEnabledInChapterOne(bool enabled, int chapter)
        {
            var rules = Rules();
            Replace(rules, new SkillRule(SkillIds.Jump, enabled, chapter));
            AssertInvalid(rules, "Jump 必须启用");
        }

        [Test]
        public void MissingUnknownDuplicateAndInvalidChapterAreReported()
        {
            var rules = Rules();
            rules.RemoveAt(1);
            rules.Add(new SkillRule("Unknown"));
            rules.Add(new SkillRule(SkillIds.Jump, true, 1));
            Replace(rules, new SkillRule(SkillIds.Dash, true, 8));
            AssertInvalid(rules, "缺少技能 ID：DoubleJump", "未知或空的技能 ID", "重复的技能 ID", "1–7");
            Assert.That(ChapterAbilityResolver.TryResolve(0, Rules(), out var abilities, out _), Is.False);
            Assert.That(abilities.Count, Is.Zero);
        }

        [Test]
        public void DependencyErrorsFailClosedAndDoNotAutoGrantDependencies()
        {
            var rules = Rules();
            Replace(rules, new SkillRule(SkillIds.AirDash, true, 2, new[] { SkillIds.Dash, "Missing" }));
            AssertInvalid(rules, "已禁用", "未知或缺失的依赖");
            Replace(rules, new SkillRule(SkillIds.Dash, true, 3));
            AssertInvalid(rules, "解锁章节晚于");
        }

        [Test]
        public void CyclesAreRejectedEvenInDisabledRulesAndDependenciesAreCopied()
        {
            var rules = Rules();
            var deps = new[] { SkillIds.Roll };
            var dash = new SkillRule(SkillIds.Dash, deps: deps);
            deps[0] = SkillIds.Jump;
            Assert.That(dash.Dependencies[0], Is.EqualTo(SkillIds.Roll));
            Replace(rules, dash);
            Replace(rules, new SkillRule(SkillIds.Roll, deps: new[] { SkillIds.Dash }));
            AssertInvalid(rules, "依赖循环");
        }

        [Test]
        public void DatabaseUsesChapterIdentityAndRejectsDuplicateOrUnknownChapters()
        {
            var database = ScriptableObject.CreateInstance<ChapterDatabase>();
            var chapter = ScriptableObject.CreateInstance<ChapterDefinition>();
            var skills = new List<SkillDefinition>();
            try
            {
                foreach (string id in SkillIds.All)
                {
                    var skill = ScriptableObject.CreateInstance<SkillDefinition>();
                    var serialized = new SerializedObject(skill);
                    serialized.FindProperty("_id").stringValue = id;
                    serialized.FindProperty("_enabled").boolValue = id == SkillIds.Jump;
                    serialized.FindProperty("_unlockChapter").intValue = id == SkillIds.Jump ? 1 : 0;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    skills.Add(skill);
                }
                SetObjects(database, "_skills", skills.ToArray());
                SetObjects(database, "_chapters", new[] { chapter });
                Assert.That(database.Validate(), Is.Empty);
                Assert.That(database.GetSkillsFor(1).Contains(SkillIds.Jump), Is.True);
                Assert.That(database.TryGetSkillsFor(2, out var empty, out _), Is.False);
                Assert.That(empty.Count, Is.Zero);
                SetObjects(database, "_chapters", new[] { chapter, chapter });
                Assert.That(database.TryGetSkillsFor(1, out _, out _), Is.False);
                Assert.Throws<InvalidOperationException>(() => database.GetSkillsFor(1));
            }
            finally
            {
                foreach (SkillDefinition skill in skills) UnityEngine.Object.DestroyImmediate(skill);
                UnityEngine.Object.DestroyImmediate(chapter);
                UnityEngine.Object.DestroyImmediate(database);
            }
        }

        private static List<SkillRule> Rules()
        {
            var rules = new List<SkillRule>();
            foreach (string id in SkillIds.All) rules.Add(new SkillRule(id, id == SkillIds.Jump, id == SkillIds.Jump ? 1 : 0));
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
