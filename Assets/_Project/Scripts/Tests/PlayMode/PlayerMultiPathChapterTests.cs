using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using TeachersCat.Rendering;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>
    /// Ch01 正式装配及三个真实连接的局部运动回归；不是整章游玩/全章几何验收。
    /// 不创建替代路径、地板或配置，不反射调用 Start/LateUpdate，不修改运行时或场景。
    /// </summary>
    public sealed class PlayerMultiPathChapterTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/Chapters/Ch01_Funeral.unity";
        private bool _inputWasEnabled;
        private float _timeScale;
        private bool _ownsScene;
        private AsyncOperation _loading;
        private AsyncOperation _unloading;
        private Scene _scene;
        private ChapterDirector _director;
        private PlayerController _player;
        private PlayerRuntimeSetup _setup;
        private PathFollower _follower;
        private GameplayPath _p1;
        private GameplayPath _p2;
        private GameConfig _config;
        private ChapterDatabase _database;
        private List<PathLink> _links;

        [SetUp]
        public void SetUp()
        {
            _inputWasEnabled = GameServices.Input.GameplayEnabled;
            _timeScale = Time.timeScale;
            Time.timeScale = 1;
            QuietInput();
        }

        private IEnumerator LoadChapter()
        {
            Assert.That(SceneManager.GetSceneByPath(ScenePath).isLoaded, Is.False,
                "不接管或卸载已有的 Ch01。");
            Assert.That(Application.CanStreamedLevelBeLoaded(ScenePath), Is.True,
                "Ch01 必须在启用的 Build Settings 中。");
            _ownsScene = true;
            _loading = SceneManager.LoadSceneAsync(ScenePath, LoadSceneMode.Additive);
            Assert.That(_loading, Is.Not.Null);
            yield return _loading;
            _loading = null;
            yield return null; // 真实 Director.Start / Player.Start；不手动 EnterChapter。
            QuietInput();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            _scene = SceneManager.GetSceneByPath(ScenePath);
            Assert.That(_scene.IsValid() && _scene.isLoaded, Is.True);
            var directors = Components<ChapterDirector>(_scene);
            var players = Components<PlayerController>(_scene);
            var setups = Components<PlayerRuntimeSetup>(_scene);
            var paths = Components<GameplayPath>(_scene);
            Assert.That(directors, Has.Count.EqualTo(1));
            Assert.That(players, Has.Count.EqualTo(1));
            Assert.That(setups, Has.Count.EqualTo(1));
            Assert.That(paths, Has.Count.EqualTo(2));
            _director = directors[0];
            _player = players[0];
            _setup = setups[0];
            _follower = _player.GetComponent<PathFollower>();
            _p1 = paths.Find(p => p.name == "P1");
            _p2 = paths.Find(p => p.name == "P2");
            Assert.That(_p1, Is.Not.Null);
            Assert.That(_p2, Is.Not.Null);
            Assert.That(_p1.IsValid && _p2.IsValid, Is.True);
            Assert.That(_director.isActiveAndEnabled, Is.True);
            Assert.That(_player.IsReady, Is.True);
            Assert.That(_setup, Is.SameAs(_player.GetComponent<PlayerRuntimeSetup>()));
            Assert.That(Read<PlayerController>(_director, "_player"), Is.SameAs(_player));
            Assert.That(Read<PlayerRuntimeSetup>(_director, "_setup"), Is.SameAs(_setup));
            Assert.That(Read<GameplayPath>(_director, "_path"), Is.SameAs(_p1));
            Assert.That(_setup.IsChapterActive, Is.True);
            Assert.That(_setup.CurrentChapterId, Is.EqualTo(1));
            Assert.That(_director.CurrentChapterId, Is.EqualTo(1));
            Assert.That(_setup.IsChapterInputEnabled, Is.True);
            _config = Read<GameConfig>(_director, "_gameConfig");
            _database = Read<ChapterDatabase>(_director, "_chapterDatabase");
            Assert.That(_config, Is.Not.Null);
            Assert.That(_database, Is.Not.Null);
            Assert.That(_config.name, Is.EqualTo("GameConfig_Player"));
            Assert.That(_database.name, Is.EqualTo("ChapterDatabase_Player"));
            Assert.That(Read<GameConfig>(_setup, "_gameConfig"), Is.SameAs(_config));
            Assert.That(Read<ChapterDatabase>(_setup, "_chapterDatabase"), Is.SameAs(_database));
            Assert.That(_database.Validate(), Is.Empty);
            _links = Components<PathLink>(_scene);
            Assert.That(_links, Has.Count.EqualTo(3));
            foreach (PathLink link in _links)
            {
                Assert.That(link.isActiveAndEnabled, Is.True, link.name);
                Assert.That(link.IsConfigurationValid(out string reason), Is.True, link.name + ": " + reason);
                Assert.That(link.From.gameObject.scene, Is.EqualTo(_scene));
                Assert.That(link.To.gameObject.scene, Is.EqualTo(_scene));
            }
            AssertChapterOneAbilities();
        }

        [UnityTest]
        public IEnumerator FormalStartAndRestartRestoreP1SpawnPermissionsAndPendingInput()
        {
            try
            {
                yield return LoadChapter();
                Transform spawn = Read<Transform>(_director, "_spawnTransform");
                Assert.That(spawn, Is.Not.Null);
                Assert.That(spawn.gameObject.scene, Is.EqualTo(_scene));
                Assert.That(spawn.name, Is.EqualTo("PlayerSpawn"));
                Vector3 originalSpawn = spawn.position;
                float spawnS = _p1.Project(originalSpawn);
                Assert.That(_follower.Path, Is.SameAs(_p1));
                Assert.That(_follower.S, Is.EqualTo(spawnS).Within(.1f));
                AssertXZ(_player.transform.position, _p1.Evaluate(spawnS));

                // 纯通用入口暂时改到 P2；仍使用正式 config/db 解析的章1能力。
                Vector3 temporarySpawn = _p2.Evaluate(2);
                temporarySpawn.y = 1.5f;
                Assert.That(_player.TryInitialize(_config.CreateMotionConfig(),
                    _database.GetSkillsFor(1), _p2, temporarySpawn), Is.True);
                Assert.That(_follower.Path, Is.SameAs(_p2));
                Assert.That(_setup.CurrentChapterId, Is.EqualTo(1));
                var queue = Read<InputCommandQueue>(GameServices.Input, "_queue");
                queue.RecordJump(true, GameServices.Input.CurrentTime);
                queue.RecordJump(false, GameServices.Input.CurrentTime);
                queue.RecordJump(true, GameServices.Input.CurrentTime);
                Assert.That(GameServices.Input.PendingCommandCount, Is.GreaterThanOrEqualTo(3));
                int jumps = 0;
                _player.JumpStarted += _ => jumps++;
                Assert.That(_director.RestartChapter(), Is.True);
                Assert.That(_follower.Path, Is.SameAs(_p1));
                Assert.That(_follower.S, Is.EqualTo(spawnS).Within(.001f));
                AssertXZ(_player.transform.position, _p1.Evaluate(spawnS));
                // 即刻读取 Y，不能让随后的重力落地掩盖错误的出生高度。
                Assert.That(_player.transform.position.y, Is.EqualTo(originalSpawn.y).Within(.001f));
                Assert.That(Read<IList>(_follower, "_traversals"), Is.Empty);
                Assert.That(Read<PathLink>(_follower, "_offeredLink"), Is.Null);
                Assert.That(_setup.IsChapterActive && _setup.IsChapterInputEnabled, Is.True);
                Assert.That(_player.IsControlEnabled, Is.True);
                AssertChapterOneAbilities();
                while (GameServices.Input.TryDequeue(out var command))
                    Assert.That(command.Kind, Is.EqualTo(GameplayInputCommandKind.Reset));
                QuietInput();
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.That(jumps, Is.Zero, "重启不能重放旧 JumpPressed 边沿。");
                Assert.That(Read<PlayerRules>(_player, "_rules").IsJumping, Is.False);
            }
            finally { BeginUnload(); }
        }

        [UnityTest]
        public IEnumerator ThreeSceneLinksUseRealMotorAndKeepCameraBoundToSameFollower()
        {
            try
            {
                yield return LoadChapter();
                var cameras = Components<PathOrbitCamera>(_scene);
                Assert.That(cameras, Has.Count.EqualTo(1));
                var camera = cameras[0];
                Assert.That(Read<PathFollower>(camera, "_follower"), Is.SameAs(_follower));
                // 每个入口独立通用初始化，避免把上一入口的防抖或整章路线冒充本次局部覆盖。
                string[] names = { "Link_P1_P2", "Link_P2_P1_Back", "Link_P2_P1" };
                for (int i = 0; i < names.Length; i++)
                {
                    PathLink link = _links.Find(l => l.name == names[i]);
                    Assert.That(link, Is.Not.Null, names[i]);
                    float direction = i == 1 ? -1 : 1;
                    float footY = i == 2 ? .3f : 1.5f;
                    Assert.That(link.From, Is.SameAs(i == 0 ? _p1 : _p2));
                    Assert.That(link.To, Is.SameAs(i == 0 ? _p2 : _p1));
                    Vector3 start = link.From.Evaluate(link.FromS - direction * .2f);
                    start.y = footY;
                    Assert.That(_player.TryInitialize(_config.CreateMotionConfig(),
                        _database.GetSkillsFor(1), link.From, start), Is.True);
                    QuietInput();
                    var motor = Read<CharacterControllerMotor>(_player, "_motor");
                    if (i == 0)
                    {
                        // 真实场景 roof 顶面 y=1.5；必须得到真实 CC 接地，绝不传伪 grounded。
                        MotorResult landing = motor.Move(new PathMotionRequest(0, -.1f), .02f);
                        Assert.That(landing.Grounded, Is.True, "首入口需要真实屋顶碰撞接地。");
                        Assert.That(motor.GroundSupportCollider, Is.Not.Null);
                        Assert.That(motor.GroundSupportCollider.gameObject.scene, Is.EqualTo(_scene));
                    }
                    // 先让普通 LateUpdate 跟随初始化后的真实角色，再比较过缝小步。
                    yield return null;
                    Vector3 cameraBefore = camera.transform.position;
                    // 与相同场景/起点/请求、但不切换路径的真实 CC 运动比较。
                    // 屋顶可能引起 depenetration/step-up，不能把合法碰撞改高误判为 spline Y 吸附。
                    Vector3 motionStart = _player.transform.position;
                    var request = new PathMotionRequest(direction * .4f, i == 0 ? -.02f : 0);
                    float collisionOnlyY;
                    link.enabled = false;
                    try
                    {
                        Assert.That(_player.TryInitialize(_config.CreateMotionConfig(),
                            _database.GetSkillsFor(1), link.From, motionStart), Is.True, link.name);
                        QuietInput();
                        var baselineMotor = Read<CharacterControllerMotor>(_player, "_motor");
                        if (i == 0)
                            baselineMotor.Move(new PathMotionRequest(0, -.1f), .02f);
                        baselineMotor.Move(request, .02f);
                        Assert.That(_follower.Path, Is.SameAs(link.From), link.name + " baseline must not switch");
                        collisionOnlyY = _player.transform.position.y;
                    }
                    finally { link.enabled = true; }
                    // 没有 yield：两次真实碰撞运动使用同一物理帧及场景几何。
                    Assert.That(_player.TryInitialize(_config.CreateMotionConfig(),
                        _database.GetSkillsFor(1), link.From, motionStart), Is.True, link.name);
                    QuietInput();
                    motor = Read<CharacterControllerMotor>(_player, "_motor");
                    if (i == 0)
                    {
                        MotorResult landing = motor.Move(new PathMotionRequest(0, -.1f), .02f);
                        Assert.That(landing.Grounded, Is.True, link.name + " restored real roof contact");
                    }
                    object rules = Read<PlayerRules>(_player, "_rules");
                    int changes = 0;
                    System.Action<GameplayPath, GameplayPath> changed = (_, __) => changes++;
                    _follower.PathChanged += changed;
                    try
                    {
                        motor.Move(request, .02f);
                        Assert.That(_follower.Path, Is.SameAs(link.To), link.name);
                        Assert.That(changes, Is.EqualTo(1), link.name);
                        Assert.That(_player.transform.position.y, Is.EqualTo(collisionOnlyY).Within(.08f),
                            link.name + ": 切换后的世界 Y 应与相同请求的真实碰撞基线一致，不能吸附目标 spline。");
                        Assert.That(Read<PlayerRules>(_player, "_rules"), Is.SameAs(rules));
                        AssertChapterOneAbilities();
                        Assert.That(Read<IList>(_follower, "_traversals").Count, Is.GreaterThan(0));
                    }
                    finally { _follower.PathChanged -= changed; }
                    yield return null;
                    Assert.That(Read<PathFollower>(camera, "_follower"), Is.SameAs(_follower));
                    AssertFinite(camera.transform.position);
                    Assert.That(Vector3.Distance(cameraBefore, camera.transform.position), Is.LessThan(5),
                        "局部过缝后镜头不能产生巨大跳变；不对 followPathDirection=false 承诺切线姿态。");
                    Assert.That(_director.RestartChapter(), Is.True);
                    Assert.That(Read<IList>(_follower, "_traversals"), Is.Empty,
                        "重启必须清理真实过缝产生的 gate/cooldown 状态。");
                    Assert.That(Read<PathLink>(_follower, "_offeredLink"), Is.Null);
                }
            }
            finally { BeginUnload(); }
        }

        private void AssertChapterOneAbilities()
        {
            var abilities = Read<ChapterAbilitySet>(_player, "_abilities");
            Assert.That(abilities.Contains(SkillIds.Jump), Is.True);
            Assert.That(abilities.Contains(SkillIds.DoubleJump), Is.False);
            Assert.That(_database.GetSkillsFor(1).Contains(SkillIds.DoubleJump), Is.False);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                if (_loading != null) yield return _loading;
                _loading = null;
                BeginUnload();
                if (_unloading != null) yield return _unloading;
            }
            finally
            {
                _loading = null;
                _unloading = null;
                _ownsScene = false;
                Time.timeScale = _timeScale;
                GameServices.Input.SetGameplayEnabled(_inputWasEnabled);
                GameServices.Input.ClearGameplayState();
                DrainInput();
            }
        }

        private void BeginUnload()
        {
            if (!_ownsScene || _unloading != null) return;
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            if (scene.IsValid() && scene.isLoaded) _unloading = SceneManager.UnloadSceneAsync(scene);
        }

        private static List<T> Components<T>(Scene scene) where T : Component
        {
            var result = new List<T>();
            foreach (GameObject root in scene.GetRootGameObjects())
                result.AddRange(root.GetComponentsInChildren<T>(true));
            return result;
        }

        private static T Read<T>(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, owner.GetType().Name + "." + name);
            return (T)field.GetValue(owner);
        }

        private static void AssertXZ(Vector3 actual, Vector3 expected) =>
            Assert.That(Vector2.Distance(new Vector2(actual.x, actual.z), new Vector2(expected.x, expected.z)),
                Is.LessThan(.1f));

        private static void AssertFinite(Vector3 value)
        {
            Assert.That(float.IsNaN(value.x) || float.IsInfinity(value.x) ||
                float.IsNaN(value.y) || float.IsInfinity(value.y) ||
                float.IsNaN(value.z) || float.IsInfinity(value.z), Is.False);
        }

        private static void QuietInput()
        {
            GameServices.Input.SetGameplayEnabled(false);
            GameServices.Input.ClearGameplayState();
            DrainInput();
        }

        private static void DrainInput()
        {
            while (GameServices.Input.TryDequeue(out _)) { }
        }
    }
}
