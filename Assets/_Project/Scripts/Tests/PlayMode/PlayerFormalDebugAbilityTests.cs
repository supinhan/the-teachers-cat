#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>正式入口的调试技能回归；使用真实第一章场景，但绝不修改共享配置资产。</summary>
    public sealed class PlayerFormalDebugAbilityTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private readonly List<SkillDefinition> _skills = new List<SkillDefinition>();
        private GameConfig _config;
        private ChapterDatabase _database;
        private PlayerController _player;
        private PlayerRuntimeSetup _setup;
        private ChapterDirector _director;
        private GameplayPath _path;
        private Transform _spawn;
        private AsyncOperation _loading;
        private bool _ownsScene;
        private bool _inputWasEnabled;
        private float _timeScale;

        private PlayerRules Rules => Read<PlayerRules>(_player, "_rules");
        private ChapterAbilitySet Abilities => Read<ChapterAbilitySet>(_player, "_abilities");
        private ChapterAbilitySet RuleAbilities => Read<ChapterAbilitySet>(Rules, "_abilities");

        [SetUp]
        public void SetUp()
        {
            _inputWasEnabled = GameServices.Input.GameplayEnabled;
            _timeScale = Time.timeScale;
            Time.timeScale = 1;
            ClearInput();
            _config = ScriptableObject.CreateInstance<GameConfig>();
            _database = ScriptableObject.CreateInstance<ChapterDatabase>();
            // 数据结构与正式入口生命周期测试一致，所有修改都局限于本测试创建的实例。
            foreach (string id in SkillIds.All)
            {
                var skill = ScriptableObject.CreateInstance<SkillDefinition>();
                Field(typeof(SkillDefinition), "_id").SetValue(skill, id);
                Field(typeof(SkillDefinition), "_unlockChapter").SetValue(skill,
                    id == SkillIds.Jump ? 1 : id == SkillIds.DoubleJump ? 2 : 7);
                Field(typeof(SkillDefinition), "_dependencies").SetValue(skill,
                    id == SkillIds.DoubleJump ? new[] { SkillIds.Jump } : new string[0]);
                _skills.Add(skill);
            }
            Field(typeof(ChapterDatabase), "_skills").SetValue(_database, _skills.ToArray());
            Field(typeof(ChapterDatabase), "_chapters").SetValue(_database, new[]
            {
                new ChapterDefinition(1, true), new ChapterDefinition(2, true),
                new ChapterDefinition(5, false), new ChapterDefinition(7, false)
            });
            Assert.That(_database.Validate(), Is.Empty);
        }

        private IEnumerator LoadFormalChapter()
        {
            Assert.That(SceneManager.GetSceneByPath(ScenePath).isLoaded, Is.False,
                "第一章已经加载，测试不能接管并卸载他人场景。");
            Assert.That(Application.CanStreamedLevelBeLoaded(ScenePath), Is.True,
                "第一章必须加入启用的 Build Settings。");
            _loading = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Additive);
            Assert.That(_loading, Is.Not.Null);
            _ownsScene = true;
            yield return _loading;
            _loading = null;
            yield return null; // 真实 Director.Start / Setup.Start，不反射调用生命周期。
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            var directors = Components<ChapterDirector>(scene);
            var players = Components<PlayerController>(scene);
            Assert.That(directors, Has.Count.EqualTo(1));
            Assert.That(players, Has.Count.EqualTo(1));
            _director = directors[0];
            _player = players[0];
            _setup = _player.GetComponent<PlayerRuntimeSetup>();
            Assert.That(_setup, Is.Not.Null);
            Assert.That(_player.IsReady, Is.True, "先验证实际场景的正式 Start 成功。");
            Assert.That(_setup.IsChapterActive, Is.True);
            Assert.That(_setup.CurrentChapterId, Is.EqualTo(1));
            _path = Read<GameplayPath>(_director, "_path");
            _spawn = Read<Transform>(_director, "_spawnTransform");
            SetDebug(false);
            // 显式正式入口绑定私有 fixture，后续重开和重读不触碰项目资产。
            Assert.That(_director.EnterChapter(_config, _database, 1, _path, _spawn), Is.True);
            Assert.That(Read<GameConfig>(_setup, "_gameConfig"), Is.SameAs(_config));
            Assert.That(Read<ChapterDatabase>(_setup, "_chapterDatabase"), Is.SameAs(_database));
            ClearInput();
        }

        [UnityTest]
        public IEnumerator RunningFormalChapterCanToggleDebugAndRestoreDatabaseWithoutResettingState()
        {
            yield return LoadFormalChapter();
            AssertDoubleJump(false);
            var rules = Rules;
            Vector3 position = _player.transform.position;
            Quaternion rotation = _player.transform.rotation;
            long action = rules.ActionInstanceId;

            SetDebug(true);
            Assert.That(_setup.ApplyDebugAbilityOverride(), Is.True);
            AssertDoubleJump(true);
            AssertPreserved(rules, position, rotation, action);
            Assert.That(_player.IsControlEnabled, Is.True);

            SetDebug(false);
            Assert.That(_setup.ApplyDebugAbilityOverride(), Is.True);
            AssertDoubleJump(false);
            Assert.That(Abilities.Contains(SkillIds.Jump), Is.True);
            AssertPreserved(rules, position, rotation, action);
            Assert.That(_setup.CurrentChapterId, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator FormalRestartRetainsSerializedDebugButChapterFiveStillBlocksControl()
        {
            yield return LoadFormalChapter();
            // 场景已经 Start；重开走同一 TryEnterChapter 路径，覆盖预先序列化的调试开关。
            SetDebug(true);
            Assert.That(_director.RestartChapter(), Is.True);
            Assert.That(_setup.IsChapterActive, Is.True);
            AssertDoubleJump(true);
            Assert.That(_player.IsControlEnabled, Is.True);

            Assert.That(_director.EnterChapter(_config, _database, 5, _path, _spawn), Is.True);
            Assert.That(_setup.CurrentChapterId, Is.EqualTo(5));
            AssertDoubleJump(true);
            Assert.That(_player.IsControlEnabled, Is.False, "技能覆盖不能打开章节演出输入门禁。");
            Assert.That(_setup.ApplyDebugAbilityOverride(), Is.True);
            Assert.That(_player.IsControlEnabled, Is.False);
            Assert.That(_setup.IsChapterInputEnabled, Is.False);
            Assert.That(GameServices.Input.GameplayEnabled, Is.False);

            Assert.That(_director.EnterChapter(_config, _database, 1, _path, _spawn), Is.True);
            Assert.That(_director.RestartChapter(), Is.True);
            Assert.That(_setup.CurrentChapterId, Is.EqualTo(1));
            Assert.That(_setup.IsChapterActive, Is.True);
            Assert.That(_player.IsControlEnabled, Is.True);
            AssertDoubleJump(true);
            SetDebug(false);
            Assert.That(_setup.ApplyDebugAbilityOverride(), Is.True);
            AssertDoubleJump(false);
        }

        [UnityTest]
        public IEnumerator GroundedFormalConfigurationReapplyDoesNotEraseActiveDebugAbilities()
        {
            yield return LoadFormalChapter();
            SetDebug(true);
            Assert.That(_setup.ApplyDebugAbilityOverride(), Is.True);
            // 让真实出生点上的角色通过固定步落地；不 Sleep，不伪造接地字段。
            float elapsed = 0;
            while ((!_player.IsGrounded || !Rules.IsGrounded) && elapsed < 2f)
            {
                ClearInput();
                yield return new WaitForFixedUpdate();
                elapsed += Time.fixedDeltaTime;
            }
            Assert.That(_player.IsGrounded && Rules.IsGrounded, Is.True,
                "第一章出生点应在两秒固定步内安全落地；位置：" + _player.transform.position);
            Assert.That(_player.Snapshot.Jumping || _player.Snapshot.DashActive, Is.False);
            var rules = Rules;
            Vector3 position = _player.transform.position;
            Quaternion rotation = _player.transform.rotation;
            long action = rules.ActionInstanceId;
            Assert.That(_setup.ReapplyRuntimeConfiguration(), Is.True);
            AssertDoubleJump(true);
            AssertPreserved(rules, position, rotation, action);
            Assert.That(_player.IsControlEnabled, Is.True);
            Assert.That(Read<PlayerDebugAbilities>(_setup, "_debugAbilities").OverrideChapter, Is.True);
        }

        private void SetDebug(bool enabled)
        {
            Field(typeof(PlayerRuntimeSetup), "_debugAbilities").SetValue(_setup,
                new PlayerDebugAbilities { OverrideChapter = enabled, Jump = true, DoubleJump = true });
        }

        private void AssertDoubleJump(bool enabled)
        {
            Assert.That(Abilities.Contains(SkillIds.DoubleJump), Is.EqualTo(enabled));
            Assert.That(RuleAbilities.Contains(SkillIds.DoubleJump), Is.EqualTo(enabled),
                "Controller 与已运行规则必须使用一致的权限。");
        }

        private void AssertPreserved(PlayerRules rules, Vector3 position, Quaternion rotation, long action)
        {
            Assert.That(Rules, Is.SameAs(rules));
            Assert.That(_player.transform.position, Is.EqualTo(position));
            Assert.That(_player.transform.rotation, Is.EqualTo(rotation));
            Assert.That(Rules.ActionInstanceId, Is.EqualTo(action));
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            // 只卸载本类实际发起加载的场景，失败路径也等待异步加载结束后再清理。
            if (_loading != null) yield return _loading;
            _loading = null;
            if (_ownsScene)
            {
                Scene scene = SceneManager.GetSceneByPath(ScenePath);
                if (scene.IsValid() && scene.isLoaded)
                {
                    AsyncOperation unloading = SceneManager.UnloadSceneAsync(scene);
                    if (unloading != null) yield return unloading;
                }
            }
            _ownsScene = false;
            if (_config) Object.Destroy(_config);
            if (_database) Object.Destroy(_database);
            foreach (SkillDefinition skill in _skills) if (skill) Object.Destroy(skill);
            _skills.Clear();
            yield return null;
            Time.timeScale = _timeScale;
            GameServices.Input.SetGameplayEnabled(_inputWasEnabled);
            ClearInput();
        }

        private static List<T> Components<T>(Scene scene) where T : Component
        {
            var result = new List<T>();
            foreach (GameObject root in scene.GetRootGameObjects())
                result.AddRange(root.GetComponentsInChildren<T>(true));
            return result;
        }

        private static FieldInfo Field(System.Type type, string name)
        {
            FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "装配字段已改变：" + type.Name + "." + name);
            return field;
        }

        private static T Read<T>(object owner, string name) => (T)Field(owner.GetType(), name).GetValue(owner);

        private static void ClearInput()
        {
            GameServices.Input.ClearGameplayState();
            while (GameServices.Input.TryDequeue(out _)) { }
        }
    }
}
#endif
