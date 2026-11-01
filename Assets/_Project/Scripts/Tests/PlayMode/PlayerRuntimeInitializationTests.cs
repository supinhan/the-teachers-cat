using System.Collections;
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
    /// <summary>通用角色入口的真实固定步回归，不装配配置资产、章节数据库或 RuntimeSetup。</summary>
    public sealed class PlayerRuntimeInitializationTests
    {
        private GameObject _root;
        private GameplayPath _path;
        private PlayerController _player;
        private PathFollower _follower;
        private PlatformPassenger _passenger;
        private MovingPlatform _floor;
        private bool _inputWasEnabled;
        private float _timeScale;

        private PlayerRules Rules => (PlayerRules)PrivateField(typeof(PlayerController), "_rules").GetValue(_player);
        private InputCommandQueue InputQueue => (InputCommandQueue)PrivateField(typeof(InputReader), "_queue").GetValue(GameServices.Input);
        private Vector3 Spawn => _root.transform.position + new Vector3(10, 2, 0);

        [SetUp]
        public void SetUp()
        {
            _timeScale = Time.timeScale;
            Time.timeScale = 1;
            _inputWasEnabled = GameServices.Input.GameplayEnabled;
            GameServices.Input.ClearGameplayState();
            DrainInput();
            _root = new GameObject("PlayerRuntimeInitializationTests");
            _root.SetActive(false);
            _root.transform.position = new Vector3(12000, 1000, 12000);

            var pathObject = Child("StraightPath", Vector3.zero);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 30), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
            Assert.That(_path.IsValid, Is.True);

            var floorObject = Child("Floor", new Vector3(15, -.5f, 0));
            floorObject.AddComponent<BoxCollider>().size = new Vector3(40, 1, 8);
            _floor = floorObject.AddComponent<MovingPlatform>();
            var playerObject = Child("StandalonePlayer", new Vector3(4, 3, 0));
            var controller = playerObject.AddComponent<CharacterController>();
            controller.height = 2;
            controller.radius = .25f;
            controller.center = Vector3.up;
            controller.skinWidth = .01f;
            controller.stepOffset = 0;
            controller.minMoveDistance = 0;
            _follower = playerObject.AddComponent<PathFollower>();
            _player = playerObject.AddComponent<PlayerController>();
            _passenger = playerObject.GetComponent<PlatformPassenger>();
            Assert.That(playerObject.GetComponent<PlayerRuntimeSetup>(), Is.Null);
            Physics.SyncTransforms();
        }

        private GameObject Child(string name, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = position;
            return go;
        }

        private static FieldInfo PrivateField(System.Type type, string name)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, type.Name + "." + name);
            return field;
        }

        private static void DrainInput()
        {
            while (GameServices.Input.TryDequeue(out _)) { }
        }

        private void QueueJump(bool held) => InputQueue.RecordJump(held, GameServices.Input.CurrentTime);

        private void Initialize(Vector3 spawn)
        {
            Assert.That(_player.TryInitialize(PlayerMotionConfig.Default, ChapterAbilitySet.Initial, _path, spawn), Is.True);
            Assert.That(_player.IsReady, Is.True);
            Assert.That(_player.IsControlEnabled, Is.True);
            Assert.That(_follower.Path, Is.SameAs(_path));
            Assert.That(Vector3.Distance(_player.transform.position, spawn), Is.LessThan(.002f));
            Assert.That(_player.Snapshot.Jumping, Is.False);
            Assert.That(_player.Snapshot.DashActive, Is.False);
            Assert.That(_player.Snapshot.VerticalSpeed, Is.Zero);
        }

        private IEnumerator Land()
        {
            for (int i = 0; i < 150 && !_player.IsGrounded; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(_player.IsGrounded, Is.True,
                $"真实固定步必须落地：ready={_player.IsReady}, input={GameServices.Input.GameplayEnabled}, position={_player.transform.position}");
            yield return new WaitForFixedUpdate();
            Assert.That(_player.Snapshot.Grounded, Is.True);
            Assert.That(_passenger.Support, Is.SameAs(_floor));
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = _timeScale;
            if (_root) Object.Destroy(_root);
            yield return null;
            GameServices.Input.SetGameplayEnabled(_inputWasEnabled);
            GameServices.Input.ClearGameplayState();
            DrainInput();
        }

        [UnityTest]
        public IEnumerator AirSteeringReversesAndKeepsSpeedWhenInputReleased()
        {
            Assert.That(_player.TryInitialize(PlayerMotionConfig.Default,
                new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.Dash, SkillIds.AirDash }), _path, Spawn), Is.True);
            _root.SetActive(true);
            Physics.SyncTransforms();
            yield return null;
            yield return Land();
            float startS = _follower.S;
            QueueJump(true);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(_player.Snapshot.Jumping, Is.True);
            Assert.That(_follower.S, Is.EqualTo(startS).Within(.002f));
            long action = Rules.ActionInstanceId;
            double now = GameServices.Input.CurrentTime;
            InputQueue.RecordMove(1, now);
            InputQueue.RecordDirection(1, true, now);
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.AirHorizontalSpeed, Is.GreaterThan(0));
            Assert.That(Rules.ActionInstanceId, Is.EqualTo(action));
            // 单次反向只是空中操控，不触发冲刺；松键后保持刚获得的负方向速度。
            InputQueue.RecordMove(-1, now + .01);
            InputQueue.RecordDirection(1, false, now + .01);
            InputQueue.RecordDirection(-1, true, now + .01);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(_player.Snapshot.DashActive, Is.False);
            Assert.That(Rules.ActionInstanceId, Is.EqualTo(action));
            Assert.That(Rules.AirHorizontalSpeed, Is.LessThan(0));
            float beforeReleaseS = _follower.S;
            float speed = Rules.AirHorizontalSpeed;
            InputQueue.RecordMove(0, now + .02);
            InputQueue.RecordDirection(-1, false, now + .02);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.AirHorizontalSpeed, Is.EqualTo(speed));
            Assert.That(_follower.S, Is.LessThan(beforeReleaseS));
        }

        [UnityTest]
        public IEnumerator OppositeOverlapDirectionEdgesStartDashInControllerFixedStep()
        {
            Assert.That(_player.TryInitialize(PlayerMotionConfig.Default,
                new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.Dash }), _path, Spawn), Is.True);
            _root.SetActive(true);
            Physics.SyncTransforms();
            yield return null;
            yield return Land();
            float startS = _follower.S;
            double now = GameServices.Input.CurrentTime;
            // A -> A+D -> A -> 松A -> D；合成轴从未看到首次 +D，手势边沿仍须保留。
            InputQueue.RecordMove(-1, now);
            InputQueue.RecordDirection(-1, true, now);
            InputQueue.RecordMove(0, now + .01);
            InputQueue.RecordDirection(1, true, now + .01);
            InputQueue.RecordMove(-1, now + .02);
            InputQueue.RecordDirection(1, false, now + .02);
            InputQueue.RecordMove(0, now + .03);
            InputQueue.RecordDirection(-1, false, now + .03);
            InputQueue.RecordMove(1, now + .04);
            InputQueue.RecordDirection(1, true, now + .04);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(_player.Snapshot.DashActive, Is.True);
            Assert.That(_follower.S, Is.GreaterThan(startS + PlayerMotionConfig.Default.WalkSpeed * Time.fixedDeltaTime));
        }

        [UnityTest]
        public IEnumerator StandaloneInitializesBeforeAwakeAndConsumesRealJumpInputAfterLanding()
        {
            Assert.That(_player.IsReady, Is.False);
            Initialize(Spawn); // 故意在 inactive、Awake/Start 之前调用。
            var initialRules = Rules;
            Assert.That(_player.Snapshot.Grounded, Is.False);
            _root.SetActive(true);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(Rules, Is.SameAs(initialRules), "Start 不得覆盖显式运行时配置。");
            Assert.That(_player.GetComponent<PlayerRuntimeSetup>(), Is.Null);
            yield return Land();
            float floorY = _player.transform.position.y;
            Assert.That(floorY, Is.LessThan(Spawn.y - 1), "必须真实受重力下降，而非只设置 ready。");
            Assert.That(floorY, Is.EqualTo(_root.transform.position.y).Within(.06f));

            GameServices.Input.ClearGameplayState();
            DrainInput();
            int jumps = 0;
            _player.JumpStarted += _ => jumps++;
            QueueJump(true);
            Assert.That(GameServices.Input.PendingCommandCount, Is.GreaterThan(0));
            yield return new WaitForFixedUpdate();
            Assert.That(jumps, Is.EqualTo(1));
            Assert.That(_player.Snapshot.Jumping, Is.True);
            Assert.That(_player.Snapshot.VerticalSpeed, Is.GreaterThan(0));
            Assert.That(_player.transform.position.y, Is.GreaterThan(floorY));
            Assert.That(Rules.LastConsumedJumpSequence, Is.GreaterThan(0));
            Assert.That(GameServices.Input.PendingCommandCount, Is.Zero);
            yield return new WaitForFixedUpdate();
            Assert.That(jumps, Is.EqualTo(1), "一个按下边沿只消费一次。");
        }

        [UnityTest]
        public IEnumerator ShutdownClearsRulesInputAndSupportStopsSimulationAndAllowsReinitialization()
        {
            _root.SetActive(true);
            yield return null; // 无 Setup 的 Start 不主动 fallback。
            Assert.That(_player.IsReady, Is.False);
            Initialize(Spawn);
            yield return Land();
            var previousRules = Rules;
            QueueJump(true);
            Assert.That(GameServices.Input.PendingCommandCount, Is.GreaterThan(0));
            _player.Shutdown();
            Assert.That(_player.IsReady, Is.False);
            Assert.That(_player.IsControlEnabled, Is.False);
            Assert.That(Rules, Is.Null);
            Assert.That(_passenger.Support, Is.Null);
            Assert.That(_passenger.CarryAllowed, Is.False);
            Assert.That(GameServices.Input.GameplayEnabled, Is.False);
            while (GameServices.Input.TryDequeue(out var command))
                Assert.That(command.Kind, Is.EqualTo(GameplayInputCommandKind.Reset), "关闭必须丢弃旧跳跃边沿。");

            // 将停机角色置于空中，检测停机后是否仍在执行重力。
            _player.transform.position = Spawn + Vector3.up;
            Physics.SyncTransforms();
            Vector3 stoppedPose = _player.transform.position;
            for (int i = 0; i < 4; i++) yield return new WaitForFixedUpdate();
            Assert.That(_player.transform.position, Is.EqualTo(stoppedPose));
            Assert.That(Rules, Is.Null);
            Initialize(Spawn);
            Assert.That(Rules, Is.Not.SameAs(previousRules));
            Assert.That(Rules.LastConsumedJumpSequence, Is.Zero);
            int jumps = 0;
            _player.JumpStarted += _ => jumps++;
            yield return Land();
            Assert.That(jumps, Is.Zero, "重新初始化不能重放停机前的跳跃。");
            DrainInput();
            QueueJump(true);
            yield return new WaitForFixedUpdate();
            Assert.That(jumps, Is.EqualTo(1), "重新初始化后必须恢复真实输入消费。");
        }

        [UnityTest]
        public IEnumerator InvalidPathAndNonFiniteSpawnPreservePoseRulesAndPendingJump()
        {
            _root.SetActive(true);
            yield return null;
            Initialize(Spawn);
            yield return Land();
            GameServices.Input.ClearGameplayState();
            DrainInput();
            QueueJump(true);
            var rules = Rules;
            Vector3 position = _player.transform.position;
            Quaternion rotation = _player.transform.rotation;
            float pathS = _follower.S;
            var snapshot = _player.Snapshot;
            int pending = GameServices.Input.PendingCommandCount;
            Assert.That(pending, Is.GreaterThan(0));
            var invalidObject = Child("InvalidPath", Vector3.zero);
            invalidObject.AddComponent<SplineContainer>().Spline = new Spline();
            var invalidPath = invalidObject.AddComponent<GameplayPath>();
            invalidPath.Rebuild();
            Assert.That(invalidPath.IsValid, Is.False);

            foreach (var path in new[] { null, invalidPath })
            {
                LogAssert.Expect(LogType.Error, new Regex(@"\[PlayerController\].*初始化失败"));
                Assert.That(_player.TryInitialize(PlayerMotionConfig.Default, ChapterAbilitySet.Initial,
                    path, Spawn + Vector3.right * 3, false), Is.False);
                AssertPreserved(rules, position, rotation, pathS, snapshot, pending);
            }
            LogAssert.Expect(LogType.Error, new Regex(@"\[PlayerController\].*初始化失败"));
            Assert.That(_player.TryInitialize(PlayerMotionConfig.Default, ChapterAbilitySet.Initial,
                _path, new Vector3(float.NaN, Spawn.y, Spawn.z), false), Is.False);
            AssertPreserved(rules, position, rotation, pathS, snapshot, pending);

            int jumps = 0;
            _player.JumpStarted += _ => jumps++;
            yield return new WaitForFixedUpdate();
            Assert.That(jumps, Is.EqualTo(1), "失败预检必须保留仍可消费的原输入。");
            Assert.That(Rules, Is.SameAs(rules));
            Assert.That(_player.Snapshot.Jumping, Is.True);
            Assert.That(GameServices.Input.PendingCommandCount, Is.Zero);
        }

        private void AssertPreserved(PlayerRules rules, Vector3 position, Quaternion rotation,
            float pathS, PlayerRenderSnapshot snapshot, int pending)
        {
            Assert.That(_player.IsReady, Is.True);
            Assert.That(_player.IsControlEnabled, Is.True);
            Assert.That(GameServices.Input.GameplayEnabled, Is.True);
            Assert.That(_player.transform.position, Is.EqualTo(position));
            Assert.That(_player.transform.rotation, Is.EqualTo(rotation));
            Assert.That(_follower.Path, Is.SameAs(_path));
            Assert.That(_follower.S, Is.EqualTo(pathS));
            Assert.That(Rules, Is.SameAs(rules));
            Assert.That(_player.Snapshot, Is.EqualTo(snapshot));
            Assert.That(_passenger.Support, Is.SameAs(_floor));
            Assert.That(GameServices.Input.PendingCommandCount, Is.EqualTo(pending));
        }
    }
}
