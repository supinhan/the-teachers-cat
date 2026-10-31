using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    // 在 Director(-300) 与 Player(0) 的真实 Start 之间观察，不反射调用生命周期。
    [DefaultExecutionOrder(-250)]
    public sealed class ChapterInitializationProbe : MonoBehaviour
    {
        public PlayerController Player;
        public bool SawReady;
        public int SawChapter;
        private void Start()
        {
            SawReady = Player.IsReady;
            SawChapter = Player.GetComponent<PlayerRuntimeSetup>().CurrentChapterId;
        }
    }

    /// <summary>正式章入口的真实组件回归；没有 Save 依赖，尚未实现的存档不使用替身冒充覆盖。</summary>
    public sealed class PlayerChapterLifecycleTests
    {
        private GameObject _root;
        private GameConfig _config;
        private ChapterDatabase _database;
        private readonly List<SkillDefinition> _skills = new List<SkillDefinition>();
        private GameplayPath _path;
        private Transform _spawn;
        private PlayerController _player;
        private PlayerRuntimeSetup _setup;
        private PlatformPassenger _passenger;
        private MovingPlatform _platform;
        private bool _inputWasEnabled;
        private float _timeScale;

        private PlayerRules Rules => (PlayerRules)Field(typeof(PlayerController), "_rules").GetValue(_player);
        private ChapterAbilitySet Abilities => (ChapterAbilitySet)Field(typeof(PlayerController), "_abilities").GetValue(_player);
        private InputCommandQueue InputQueue => (InputCommandQueue)Field(typeof(InputReader), "_queue").GetValue(GameServices.Input);

        [SetUp]
        public void SetUp()
        {
            _timeScale = Time.timeScale;
            Time.timeScale = 1;
            _inputWasEnabled = GameServices.Input.GameplayEnabled;
            GameServices.Input.SetGameplayEnabled(true);
            GameServices.Input.ClearGameplayState();
            DrainInput();
            _root = new GameObject("PlayerChapterLifecycleTests");
            // NUnit SetUp 与 UnityTest 首次 MoveNext 之间可以经过一帧；装配完成前保持 inactive。
            _root.SetActive(false);
            _root.transform.position = new Vector3(10000, 1000, 10000);
            _config = ScriptableObject.CreateInstance<GameConfig>();
            _database = ScriptableObject.CreateInstance<ChapterDatabase>();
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
            Assert.That(_database.Validate(), Is.Empty, "fixture 必须满足完整技能目录和依赖校验。");

            var pathObject = Child("Path", Vector3.zero);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 30), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
            Child("Floor", new Vector3(15, -4.5f, 0)).AddComponent<BoxCollider>().size = new Vector3(50, 1, 10);
            var platformObject = Child("Platform", new Vector3(15, -.5f, 0));
            platformObject.AddComponent<BoxCollider>().size = new Vector3(24, 1, 4);
            _platform = platformObject.AddComponent<MovingPlatform>();
            _spawn = Child("Spawn", new Vector3(10, 1, 0)).transform;
            var playerObject = Child("Player", new Vector3(4, 1, 0));
            var controller = playerObject.AddComponent<CharacterController>();
            controller.height = 1.5f;
            controller.radius = .25f;
            controller.center = Vector3.up * .75f;
            controller.skinWidth = .01f;
            controller.stepOffset = 0;
            controller.minMoveDistance = 0;
            playerObject.AddComponent<PathFollower>().Initialize(_path, 4);
            _player = playerObject.AddComponent<PlayerController>();
            // 即使旧 Start 错误回退也不走 legacy 警告；chapter2 权限和 probe 会检测回退。
            _setup = playerObject.AddComponent<PlayerRuntimeSetup>();
            Field(typeof(PlayerRuntimeSetup), "_gameConfig").SetValue(_setup, _config);
            _passenger = playerObject.GetComponent<PlatformPassenger>();
            Physics.SyncTransforms();
        }

        private GameObject Child(string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = position;
            return go;
        }

        private static FieldInfo Field(System.Type type, string name)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "装配字段已改变：" + type.Name + "." + name);
            return field;
        }

        private ChapterDirector NewDirector(int chapterId)
        {
            var go = Child("Director", Vector3.zero);
            go.SetActive(false);
            var director = go.AddComponent<ChapterDirector>();
            Field(typeof(ChapterDirector), "_player").SetValue(director, _player);
            Field(typeof(ChapterDirector), "_gameConfig").SetValue(director, _config);
            Field(typeof(ChapterDirector), "_chapterDatabase").SetValue(director, _database);
            Field(typeof(ChapterDirector), "_chapterId").SetValue(director, chapterId);
            Field(typeof(ChapterDirector), "_path").SetValue(director, _path);
            Field(typeof(ChapterDirector), "_spawnTransform").SetValue(director, _spawn);
            go.SetActive(true);
            _root.SetActive(true);
            Physics.SyncTransforms();
            return director;
        }

        private static void DrainInput()
        {
            while (GameServices.Input.TryDequeue(out _)) { }
        }

        private void QueueJump(bool held)
        {
            InputQueue.RecordJump(held, GameServices.Input.CurrentTime);
        }

        private IEnumerator Land()
        {
            for (int i = 0; i < 120 && !_player.IsGrounded; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(_player.IsGrounded, Is.True,
                $"正常固定步应落地：ready={_player.IsReady}, input={GameServices.Input.GameplayEnabled}, " +
                $"focused={Application.isFocused}, batch={Application.isBatchMode}, position={_player.transform.position}");
            yield return new WaitForFixedUpdate();
            Assert.That(_passenger.Support, Is.SameAs(_platform));
        }

        private void AssertBlocked(int chapterId, bool ready)
        {
            Assert.That(_setup.CurrentChapterId, Is.EqualTo(chapterId));
            Assert.That(_player.IsReady, Is.EqualTo(ready));
            Assert.That(_setup.IsChapterInputEnabled, Is.False);
            Assert.That(GameServices.Input.GameplayEnabled, Is.False);
            Assert.That(_passenger.CarryAllowed, Is.False);
            Assert.That(_passenger.Support, Is.Null);
        }

        // 仅模拟发送 focus 消息，不声称真实操作系统焦点发生过变化。
        private IEnumerator ExerciseBlockedRecovery(int chapterId, bool ready)
        {
            _player.SendMessage("OnApplicationFocus", false);
            _player.SendMessage("OnApplicationFocus", true);
            AssertBlocked(chapterId, ready);
            _player.enabled = false;
            yield return null;
            _player.enabled = true;
            yield return null;
            AssertBlocked(chapterId, ready);
            Time.timeScale = 0;
            yield return null;
            AssertBlocked(chapterId, ready);
            Time.timeScale = 1;
            yield return null;
            yield return new WaitForFixedUpdate();
            AssertBlocked(chapterId, ready);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = _timeScale;
            if (_root) Object.Destroy(_root);
            if (_config) Object.Destroy(_config);
            if (_database) Object.Destroy(_database);
            foreach (var skill in _skills) if (skill) Object.Destroy(skill);
            _skills.Clear();
            yield return null;
            GameServices.Input.SetGameplayEnabled(_inputWasEnabled);
            GameServices.Input.ClearGameplayState();
            DrainInput();
        }

        [UnityTest]
        public IEnumerator DirectorEntersChapterTwoBeforePlayerStartWithoutFallback()
        {
            NewDirector(2);
            var probe = Child("StartProbe", Vector3.zero).AddComponent<ChapterInitializationProbe>();
            probe.Player = _player;
            Assert.That(_player.IsReady, Is.False, "Start 尚未执行。");
            yield return null;
            Assert.That(probe.SawReady, Is.True, "Director 必须在 Player.Start 之前完成正式初始化。");
            Assert.That(probe.SawChapter, Is.EqualTo(2));
            Assert.That(_player.IsReady, Is.True);
            Assert.That(_setup.CurrentChapterId, Is.EqualTo(2));
            Assert.That(_setup.IsChapterInputEnabled, Is.True);
            Assert.That(GameServices.Input.GameplayEnabled, Is.True);
            Assert.That(Abilities.Contains(SkillIds.Jump), Is.True);
            Assert.That(Abilities.Contains(SkillIds.DoubleJump), Is.True);
            var initializedRules = Rules;
            yield return null;
            Assert.That(Rules, Is.SameAs(initializedRules), "Player.Start 不得重建为 fallback 规则。");
        }

        [UnityTest]
        public IEnumerator RestartDuringJumpResetsPoseRulesPendingInputAndSupportWithoutPhantomJump()
        {
            var director = NewDirector(2);
            yield return null;
            yield return Land();
            GameServices.Input.ClearGameplayState();
            DrainInput();
            int jumpEvents = 0;
            _player.JumpStarted += _ => jumpEvents++;
            QueueJump(true);
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.IsJumping, Is.True);
            Assert.That(Rules.CanDoubleJump, Is.True);
            Assert.That(jumpEvents, Is.EqualTo(1));
            var previousRules = Rules;
            QueueJump(false);
            QueueJump(true);
            Assert.That(GameServices.Input.PendingCommandCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(director.RestartChapter(), Is.True);
            Assert.That(Rules, Is.Not.SameAs(previousRules));
            Assert.That(Vector3.Distance(_player.transform.position, _spawn.position), Is.LessThan(.001f));
            Assert.That(Rules.IsJumping, Is.False);
            Assert.That(Rules.JumpElapsed, Is.Zero);
            Assert.That(Rules.VerticalSpeed, Is.Zero);
            Assert.That(Rules.DashActive, Is.False);
            Assert.That(Rules.CanDoubleJump, Is.False);
            Assert.That(Rules.LastConsumedJumpSequence, Is.Zero);
            Assert.That(_passenger.Support, Is.Null);
            Assert.That(_passenger.CarryAllowed, Is.False);
            Assert.That(_setup.IsChapterInputEnabled, Is.True);
            Assert.That(GameServices.Input.GameplayEnabled, Is.True);
            // ClearGameplayState 可保留 Reset 同步命令，但旧 JumpPressed 必须全部丢弃。
            while (GameServices.Input.TryDequeue(out var command))
                Assert.That(command.Kind, Is.EqualTo(GameplayInputCommandKind.Reset));
            yield return Land();
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.IsJumping, Is.False);
            Assert.That(jumpEvents, Is.EqualTo(1), "重启不能重放旧按下边沿。");
        }

        [UnityTest]
        public IEnumerator EnteringChapterOneRevokesChapterTwoDoubleJump()
        {
            var director = NewDirector(2);
            yield return null;
            yield return Land();
            DrainInput();
            QueueJump(true);
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.CanDoubleJump, Is.True);
            Assert.That(director.EnterChapter(_config, _database, 1, _path, _spawn), Is.True);
            Assert.That(_setup.CurrentChapterId, Is.EqualTo(1));
            Assert.That(Abilities.Contains(SkillIds.Jump), Is.True);
            Assert.That(Abilities.Contains(SkillIds.DoubleJump), Is.False);
            yield return Land();
            GameServices.Input.ClearGameplayState();
            DrainInput();
            QueueJump(true);
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.IsJumping, Is.True);
            Assert.That(Rules.CanDoubleJump, Is.False);
            long action = Rules.ActionInstanceId;
            QueueJump(false);
            QueueJump(true);
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.ActionInstanceId, Is.EqualTo(action), "章节2的B跳权限不能泄漏到章节1。");
        }

        [UnityTest]
        public IEnumerator ChapterFiveInputStaysDisabledAcrossRecovery()
        {
            NewDirector(5);
            yield return null;
            yield return ExerciseBlockedRecovery(5, true);
        }

        [UnityTest]
        public IEnumerator ChapterSevenInputStaysDisabledAcrossRecovery()
        {
            NewDirector(7);
            yield return null;
            yield return ExerciseBlockedRecovery(7, true);
        }

        [UnityTest]
        public IEnumerator LeavingChapterCannotResumeThroughEnableFocusOrTimeScale()
        {
            var director = NewDirector(2);
            yield return null;
            director.LeaveChapter();
            AssertBlocked(0, false);
            Vector3 position = _player.transform.position;
            yield return ExerciseBlockedRecovery(0, false);
            Assert.That(_player.transform.position, Is.EqualTo(position));
        }

        [UnityTest]
        public IEnumerator InvalidChapterEntryReturnsFalseAndPreservesCurrentPoseIdRulesAndInput()
        {
            NewDirector(2);
            yield return null;
            yield return Land();
            DrainInput();
            QueueJump(true);
            yield return new WaitForFixedUpdate();
            QueueJump(false);
            Vector3 position = _player.transform.position;
            Quaternion rotation = _player.transform.rotation;
            var rules = Rules;
            float elapsed = rules.JumpElapsed;
            int pending = GameServices.Input.PendingCommandCount;
            LogAssert.Expect(LogType.Error, new Regex(@"\[PlayerRuntimeSetup\].*进入章节失败"));
            Assert.That(_setup.TryEnterChapter(_config, _database, 6, _path, _spawn.position + Vector3.right * 3), Is.False);
            Assert.That(_player.transform.position, Is.EqualTo(position));
            Assert.That(_player.transform.rotation, Is.EqualTo(rotation));
            Assert.That(_setup.CurrentChapterId, Is.EqualTo(2));
            Assert.That(_player.IsReady, Is.True);
            Assert.That(_setup.IsChapterInputEnabled, Is.True);
            Assert.That(GameServices.Input.GameplayEnabled, Is.True);
            Assert.That(Rules, Is.SameAs(rules));
            Assert.That(Rules.JumpElapsed, Is.EqualTo(elapsed));
            Assert.That(Rules.IsJumping, Is.True);
            Assert.That(GameServices.Input.PendingCommandCount, Is.EqualTo(pending));
            Assert.That(Abilities.Contains(SkillIds.DoubleJump), Is.True);
        }

        [UnityTest]
        public IEnumerator FailedDirectorStartDoesNotFallBackOrAutoEnablePlayer()
        {
            NewDirector(6); // 有效范围内但数据库未定义，不能回落到旧 Sandbox Start。
            LogAssert.Expect(LogType.Error, new Regex(@"\[PlayerRuntimeSetup\].*进入章节失败"));
            yield return null;
            Assert.That(_player.IsReady, Is.False);
            Assert.That(_setup.IsChapterInputEnabled, Is.False);
            Assert.That(GameServices.Input.GameplayEnabled, Is.False);
            _player.enabled = false;
            yield return null;
            _player.enabled = true;
            yield return null;
            Time.timeScale = 0;
            yield return null;
            Time.timeScale = 1;
            yield return null;
            Assert.That(_player.IsReady, Is.False);
            Assert.That(GameServices.Input.GameplayEnabled, Is.False);
        }
    }
}
