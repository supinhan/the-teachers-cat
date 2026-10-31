using System.Collections;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>真实组件固定步回归：准备(-200)、平台(-100)、角色执行(0)，不手动调用生命周期。</summary>
    public sealed class PlayerPlatformSchedulingTests
    {
        private GameObject _root;
        private GameConfig _config;
        private PlayerController _player;
        private PlayerRuntimeSetup _setup;
        private PathFollower _follower;
        private PlatformPassenger _passenger;
        private MovingPlatform _platform;
        private bool _inputWasEnabled;

        [SetUp]
        public void SetUp()
        {
            _inputWasEnabled = GameServices.Input.GameplayEnabled;
            GameServices.Input.ClearGameplayState();
            DrainInput();
            _root = new GameObject("PlayerPlatformSchedulingTests");
            // 独立远处空间，避免当前打开场景的地板、路径及平台参与碰撞。
            _root.transform.position = new Vector3(8000, 800, 8000);
            var pathObject = Child("Path", Vector3.zero);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 30), TangentMode.Linear);
            container.Spline = spline;
            var path = pathObject.AddComponent<GameplayPath>();
            path.Rebuild();

            var floor = Child("Floor", new Vector3(15, -4.5f, 0));
            floor.AddComponent<BoxCollider>().size = new Vector3(50, 1, 10);
            var platformObject = Child("Platform", new Vector3(15, -.5f, 0));
            platformObject.AddComponent<BoxCollider>().size = new Vector3(24, 1, 4);
            _platform = platformObject.AddComponent<MovingPlatform>();

            var playerObject = Child("Player", new Vector3(10, 1, 0));
            var controller = playerObject.AddComponent<CharacterController>();
            controller.height = 1.5f;
            controller.radius = .25f;
            controller.center = Vector3.up * .75f;
            controller.skinWidth = .01f;
            controller.stepOffset = 0;
            controller.minMoveDistance = 0;
            _follower = playerObject.AddComponent<PathFollower>();
            _follower.Initialize(path, 10);
            _player = playerObject.AddComponent<PlayerController>();
            _config = ScriptableObject.CreateInstance<GameConfig>();
            // 在 Start 前绑定真实配置，不能依赖 legacy 参数及其警告分支。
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
            Assert.That(field, Is.Not.Null, "明确的装配字段已改变：" + type.Name + "." + name);
            return field;
        }

        private PlayerRules Rules => (PlayerRules)Field(typeof(PlayerController), "_rules").GetValue(_player);
        private CharacterControllerMotor Motor => (CharacterControllerMotor)Field(typeof(PlayerController), "_motor").GetValue(_player);

        private static void DrainInput()
        {
            while (GameServices.Input.TryDequeue(out _)) { }
        }

        private IEnumerator StartAndLand()
        {
            // 只等待真实 Start/FixedUpdate；不反射调用 Prepare/FixedUpdate，也不手动推进规则。
            yield return null;
            Assert.That(Rules, Is.Not.Null);
            GameServices.Input.ClearGameplayState();
            DrainInput();
            for (int i = 0; i < 120 && !_player.IsGrounded; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(_player.IsGrounded, Is.True, "角色应通过正常重力固定步落到平台。");
            yield return new WaitForFixedUpdate();
            Assert.That(_passenger.Support, Is.SameAs(_platform));
            Assert.That(_passenger.CarryAllowed, Is.True);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_root) Object.Destroy(_root);
            if (_config) Object.Destroy(_config);
            yield return null;
            // 共享服务属于 GameServices；仅清理状态并还原门控，绝不能 Dispose 静态输入实例。
            GameServices.Input.SetGameplayEnabled(_inputWasEnabled);
            GameServices.Input.ClearGameplayState();
            DrainInput();
        }

        [UnityTest]
        public IEnumerator IdleRulesAndOwnMovementAdvanceExactlyOncePerFixedStep()
        {
            yield return StartAndLand();
            _player.SetAbilities(new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.IdleStretch }));
            float idleBefore = Rules.IdleElapsed;
            Vector3 before = _player.transform.position;
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.IdleElapsed - idleBefore, Is.EqualTo(Time.fixedDeltaTime).Within(.00001f));
            Assert.That(_player.transform.position.y, Is.EqualTo(before.y).Within(.02f));
            Assert.That(_follower.S, Is.EqualTo(10).Within(.01f));
            Rules.AcceptMove(1);
            float previousS = _follower.S;
            yield return new WaitForFixedUpdate();
            Assert.That(_follower.S - previousS,
                Is.EqualTo(_config.CreateMotionConfig().WalkSpeed * Time.fixedDeltaTime).Within(.005f));
        }

        [UnityTest]
        public IEnumerator JumpConsumesOneDtAndNaturallyReturnsToSupport()
        {
            yield return StartAndLand();
            float floorY = _player.transform.position.y;
            Rules.AcceptMove(1);
            Rules.PressJump(101);
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.JumpStartedThisStep, Is.True);
            Assert.That(Rules.JumpElapsed, Is.EqualTo(Time.fixedDeltaTime).Within(.00001f), "拆分调度不能重复推进规则为 2dt。");
            Assert.That(_passenger.CarryAllowed, Is.False);
            Assert.That(_passenger.Support, Is.Null);
            Assert.That(_player.transform.position.y, Is.GreaterThan(floorY));
            Rules.AcceptMove(0);
            for (int i = 0; i < 120 && !_player.IsGrounded; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(_player.IsGrounded, Is.True);
            Assert.That(_player.transform.position.y, Is.EqualTo(floorY).Within(.03f));
        }

        [UnityTest]
        public IEnumerator PreparedPlatformCarriesUpAndDownOnNextFixedStepOnly()
        {
            yield return StartAndLand();
            foreach (float dy in new[] { .15f, -.15f })
            {
                Vector3 playerBefore = _player.transform.position;
                Vector3 platformBefore = _platform.transform.position;
                ulong sequence = _platform.StepSequence;
                Assert.That(_platform.TryPrepareMove(Vector3.up * dy, Time.fixedDeltaTime), Is.True);
                Assert.That(_player.transform.position, Is.EqualTo(playerBefore));
                Assert.That(_platform.transform.position, Is.EqualTo(platformBefore));
                yield return new WaitForFixedUpdate();
                Assert.That(_platform.StepSequence, Is.EqualTo(sequence + 1));
                Assert.That(_platform.ActualDelta.y, Is.EqualTo(dy).Within(.002f));
                Assert.That(_player.transform.position.y - playerBefore.y, Is.EqualTo(dy).Within(.02f));
                Assert.That(_player.IsGrounded, Is.True);
                Assert.That(_passenger.Support, Is.SameAs(_platform));
                float committedY = _player.transform.position.y;
                yield return new WaitForFixedUpdate();
                Assert.That(_platform.StepSequence, Is.EqualTo(sequence + 1));
                Assert.That(_platform.ActualDelta, Is.EqualTo(Vector3.zero));
                Assert.That(_player.transform.position.y, Is.EqualTo(committedY).Within(.02f), "请求不能在下步再次携带。");
            }
        }

        [UnityTest]
        public IEnumerator JumpStepDoesNotCarryOrInheritPlatformVerticalVelocity()
        {
            yield return StartAndLand();
            // 前一步已确立普通承载；下降请求不会作为阻挡推挤刚起跳的角色。
            Vector3 before = _player.transform.position;
            Assert.That(_platform.TryPrepareMove(Vector3.down * .15f, Time.fixedDeltaTime), Is.True);
            Rules.AcceptMove(0);
            Rules.PressJump(102);
            yield return new WaitForFixedUpdate();
            var config = _config.CreateMotionConfig();
            float dt = Time.fixedDeltaTime;
            float expectedY = config.JumpSpeed * dt - .5f * config.Gravity * dt * dt;
            Assert.That(_platform.ActualDelta.y, Is.EqualTo(-.15f).Within(.002f));
            Assert.That(_passenger.CarryAllowed, Is.False);
            Assert.That(_passenger.Support, Is.Null);
            Assert.That(Rules.JumpElapsed, Is.EqualTo(dt).Within(.00001f));
            Assert.That(Rules.VerticalSpeed, Is.EqualTo(config.JumpSpeed - config.Gravity * dt).Within(.001f));
            Assert.That(_player.transform.position.y - before.y, Is.EqualTo(expectedY).Within(.015f), "自身跳跃位移不混入平台下降或平台速度。");
        }

        [UnityTest]
        public IEnumerator DisabledControllerStopsOwnStepAndCannotBeCarried()
        {
            yield return StartAndLand();
            _player.enabled = false;
            Vector3 before = _player.transform.position;
            Assert.That(_passenger.CarryAllowed, Is.False);
            Assert.That(_passenger.Support, Is.Null);
            Assert.That(_platform.TryPrepareMove(Vector3.down * .15f, Time.fixedDeltaTime), Is.True);
            yield return new WaitForFixedUpdate();
            Assert.That(_platform.ActualDelta.y, Is.EqualTo(-.15f).Within(.002f));
            Assert.That(_player.transform.position, Is.EqualTo(before));
            yield return new WaitForFixedUpdate();
            Assert.That(_player.transform.position, Is.EqualTo(before));
            Assert.That(_passenger.CarryAllowed, Is.False);
            Assert.That(Rules.JumpElapsed, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ReapplyRebindsPassengerToNewMotorAndStillCarries()
        {
            yield return StartAndLand();
            var previous = Motor;
            Vector3 before = _player.transform.position;
            Assert.That(_setup.ReapplyRuntimeConfiguration(), Is.True);
            Assert.That(Motor, Is.Not.SameAs(previous));
            Assert.That(Field(typeof(PlatformPassenger), "_motor").GetValue(_passenger), Is.SameAs(Motor), "乘员不能保留已 Dispose 的旧 Motor。");
            Assert.That(_player.transform.position, Is.EqualTo(before));
            // Reapply 会同步并清空输入；此处再等待真实准备阶段重新建立支撑。
            yield return new WaitForFixedUpdate();
            Assert.That(_passenger.Support, Is.SameAs(_platform));
            Assert.That(_platform.TryPrepareMove(Vector3.up * .15f, Time.fixedDeltaTime), Is.True);
            yield return new WaitForFixedUpdate();
            Assert.That(_player.transform.position.y - before.y, Is.EqualTo(.15f).Within(.02f));
            Assert.That(_player.IsGrounded, Is.True);
        }

        [UnityTest]
        public IEnumerator DashExpirySplitStepStillDisallowsCarry()
        {
            yield return StartAndLand();
            // 设为 1.5dt，确保第二步同时包含短冲段与到期后的普通运动段。
            Field(typeof(GameConfig), "_dashDuration").SetValue(_config, Time.fixedDeltaTime * 1.5f);
            Assert.That(_setup.ReapplyRuntimeConfiguration(), Is.True);
            _player.SetAbilities(new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.Dash }));
            yield return new WaitForFixedUpdate();
            Rules.AcceptDash(1);
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.DashActive, Is.True);
            Assert.That(_passenger.CarryAllowed, Is.False);
            yield return new WaitForFixedUpdate();
            Assert.That(Rules.DashEndedThisStep, Is.True);
            Assert.That(Rules.HasSplitMotion, Is.True);
            Assert.That(Rules.DashActive, Is.False);
            Assert.That(_passenger.CarryAllowed, Is.False, "到期步虽然 DashActive=false，仍有短冲位移，不得恢复平台携带。");
            Assert.That(_passenger.Support, Is.Null);
            yield return new WaitForFixedUpdate();
            Assert.That(_passenger.CarryAllowed, Is.True, "下一个普通接地步才恢复携带。");
        }
    }
}
