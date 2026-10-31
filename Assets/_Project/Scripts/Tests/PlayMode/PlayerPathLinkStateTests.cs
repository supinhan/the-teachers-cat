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
    /// <summary>连接切换的固定步预算、真实接地时序与跳跃状态回归。</summary>
    public sealed class PlayerPathLinkStateTests
    {
        private const float Tolerance = .025f;
        private GameObject _root;
        private CharacterController _controller;
        private PathFollower _follower;
        private CharacterControllerMotor _motor;
        private int _pathChanges;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("PlayerPathLinkStateTests");
            _root.transform.position = new Vector3(1600, 300, 1600);
            _pathChanges = 0;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _motor?.Dispose();
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [Test]
        public void SplitMovesShareFourLinkBudgetAndRemainStoppedUntilStepEnds()
        {
            var paths = new GameplayPath[7];
            for (int i = 0; i < paths.Length; i++)
                paths[i] = Path("Segment" + i, Vector3.right * i, Vector3.right * (i + 1));
            for (int i = 0; i < paths.Length - 1; i++)
                Link("Endpoint" + i, paths[i], paths[i].Length, paths[i + 1]);
            Player(paths[0], .5f);

            _motor.BeginMotionStep(.02f);
            MotorResult first = _motor.Move(new PathMotionRequest(3.5f, 0), .01f);
            Assert.That(_pathChanges, Is.InRange(3, 4));
            LogAssert.Expect(LogType.Warning,
                new Regex("^\\[CharacterControllerMotor\\].*切换次数达到上限"));
            MotorResult second = _motor.Move(new PathMotionRequest(3.5f, 0), .01f);
            Vector3 stoppedPosition = _controller.transform.position;
            float stoppedS = _follower.S;
            // 同一步的后续调用也必须维持停止，不能通过再次 Move 绕过预算。
            MotorResult afterStop = _motor.Move(new PathMotionRequest(1, -.5f), .01f);
            _motor.EndMotionStep();

            Assert.That(_pathChanges, Is.EqualTo(4));
            Assert.That(_follower.Path, Is.SameAs(paths[4]));
            Assert.That(_follower.S, Is.EqualTo(stoppedS));
            Assert.That(_controller.transform.position, Is.EqualTo(stoppedPosition));
            Assert.That(afterStop.ActualDeltaS, Is.Zero);
            Assert.That(afterStop.ActualDeltaY, Is.Zero);
            float localX = stoppedPosition.x - _root.transform.position.x;
            Assert.That(localX, Is.InRange(4f - Tolerance, 5f + Tolerance));
            // 第五条缝之前的最后子步也可能被丢弃，按真实位移校验累计值。
            Assert.That(first.ActualDeltaS + second.ActualDeltaS,
                Is.EqualTo(localX - .5f).Within(Tolerance));
            Assert.That(first.ActualDeltaS + second.ActualDeltaS,
                Is.InRange(3.5f - Tolerance, 4.5f + Tolerance));
            Assert.That(stoppedPosition.y, Is.EqualTo(_root.transform.position.y + 2).Within(Tolerance));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AirborneGroundedOnlyGateDoesNotRetroactivelySwitchAfterLanding()
        {
            var source = Path("Source", Vector3.zero, Vector3.right * 10);
            var target = Path("Target", Vector3.right * 2, Vector3.right * 12);
            Link("GroundedOnlyGate", source, 2, target, true);
            var floor = Child("Floor");
            floor.transform.localPosition = new Vector3(5, -.5f, 0);
            floor.AddComponent<BoxCollider>().size = new Vector3(20, 1, 4);
            Player(source, 0);
            Assert.That(_controller.isGrounded, Is.False);

            // 到达缝时脚底仍在地面上方约半米，到达终点前才真实落地。
            MotorResult landing = _motor.Move(new PathMotionRequest(4, -3), .2f);

            Assert.That(landing.Grounded, Is.True);
            Assert.That(_controller.isGrounded, Is.True);
            Assert.That(_follower.Path, Is.SameAs(source));
            Assert.That(_pathChanges, Is.Zero);
            Assert.That(_follower.S, Is.EqualTo(4).Within(Tolerance));
            Assert.That(_controller.transform.position.y - _root.transform.position.y,
                Is.EqualTo(0).Within(.04f));
            Assert.That(landing.ActualDeltaS, Is.EqualTo(4).Within(Tolerance));

            // 下一步只有垂直接地请求，不能把刚获得的接地事实回填给已经越过的缝。
            MotorResult settled = _motor.Move(new PathMotionRequest(0, -.02f), .02f);
            Assert.That(settled.Grounded, Is.True);
            Assert.That(settled.ActualDeltaS, Is.Zero.Within(Tolerance));
            Assert.That(_follower.Path, Is.SameAs(source));
            Assert.That(_pathChanges, Is.Zero);
            Assert.That(_follower.S, Is.EqualTo(4).Within(Tolerance));
        }

        [Test]
        public void LinksPreserveJumpAAndDoNotRefreshConsumedJumpBAfterSecondSwitch()
        {
            var source = Path("Source", Vector3.zero, Vector3.right);
            var middle = Path("Middle", Vector3.right, Vector3.right * 2);
            var target = Path("Target", Vector3.right * 2, Vector3.right * 12);
            Link("FirstJumpGate", source, source.Length, middle);
            Link("SecondJumpGate", middle, middle.Length, target);
            Player(source, .5f);
            var rules = new PlayerRules(PlayerMotionConfig.Default,
                new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.DoubleJump }));
            rules.Reset(true);
            rules.AcceptMove(1);
            rules.PressJump(1);

            MotorResult jumpA = RulesStep(rules, .2f);

            Assert.That(_follower.Path, Is.SameAs(middle));
            Assert.That(_pathChanges, Is.EqualTo(1));
            Assert.That(jumpA.Grounded, Is.False);
            Assert.That(rules.IsJumping, Is.True);
            Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.A));
            Assert.That(rules.CanDoubleJump, Is.True);
            Assert.That(rules.JumpElapsed, Is.EqualTo(.2f).Within(.0001f));
            Assert.That(rules.ActionInstanceId, Is.EqualTo(1));

            rules.ReleaseJump();
            rules.PressJump(2);
            MotorResult jumpB = RulesStep(rules, .2f);

            Assert.That(_follower.Path, Is.SameAs(target));
            Assert.That(_pathChanges, Is.EqualTo(2));
            Assert.That(jumpB.Grounded, Is.False);
            Assert.That(rules.IsJumping, Is.True);
            Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.B));
            Assert.That(rules.CanDoubleJump, Is.False);
            Assert.That(rules.JumpElapsed, Is.EqualTo(.2f).Within(.0001f));
            Assert.That(rules.LastConsumedJumpSequence, Is.EqualTo(2));
            Assert.That(rules.ActionInstanceId, Is.EqualTo(2));

            rules.ReleaseJump();
            rules.PressJump(3);
            RulesStep(rules, .02f);

            Assert.That(rules.JumpStartedThisStep, Is.False);
            Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.B));
            Assert.That(rules.IsJumping, Is.True);
            Assert.That(rules.CanDoubleJump, Is.False);
            Assert.That(rules.LastConsumedJumpSequence, Is.EqualTo(2));
            Assert.That(rules.ActionInstanceId, Is.EqualTo(2));
            Assert.That(_pathChanges, Is.EqualTo(2));
        }

        [Test]
        public void AirDashCrossesLinkWithoutRenewingDurationOrDistance()
        {
            var source = Path("DashSource", Vector3.zero, Vector3.right);
            var target = Path("DashTarget", Vector3.right, Vector3.right * 12);
            Link("DashGate", source, source.Length, target);
            Player(source, .5f);
            var rules = new PlayerRules(PlayerMotionConfig.Default,
                new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.Dash, SkillIds.AirDash }));
            rules.Reset(false);
            rules.AcceptDash(1);
            var first = RulesStep(rules, .1f);
            Assert.That(_follower.Path, Is.SameAs(target));
            Assert.That(first.ActualDeltaS, Is.EqualTo(1).Within(Tolerance));
            Assert.That(rules.DashElapsed, Is.EqualTo(.1f).Within(.0001f));
            Assert.That(rules.DashBlocked, Is.False);
            var second = RulesStep(rules, .1f);
            Assert.That(second.ActualDeltaS, Is.EqualTo(1).Within(Tolerance));
            Assert.That(rules.DashActive, Is.False);
            Assert.That(rules.DashElapsed, Is.EqualTo(.2f).Within(.0001f));
            Assert.That(_controller.transform.position.x - _root.transform.position.x,
                Is.EqualTo(2.5f).Within(Tolerance));
            Assert.That(_pathChanges, Is.EqualTo(1));
        }

        private MotorResult RulesStep(PlayerRules rules, float dt)
        {
            PathMotionRequest request = rules.BeginStep(dt);
            _motor.BeginMotionStep(dt);
            try
            {
                MotorResult result = _motor.Move(request, dt);
                rules.CompleteStep(result);
                return result;
            }
            finally { _motor.EndMotionStep(); }
        }

        // 与运动测试相同的最小独立夹具，避免引用其他测试类的私有辅助方法。
        private GameObject Child(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(_root.transform, false);
            return child;
        }

        private GameplayPath Path(string name, params Vector3[] points)
        {
            var container = Child(name).AddComponent<SplineContainer>();
            var spline = new Spline();
            foreach (var point in points) spline.Add(new BezierKnot(point), TangentMode.Linear);
            container.Spline = spline;
            var path = container.gameObject.AddComponent<GameplayPath>();
            path.Rebuild();
            Assert.That(path.IsValid, Is.True, name);
            return path;
        }

        private PathLink Link(string name, GameplayPath from, float fromS, GameplayPath to,
            bool requireGrounded = false)
        {
            var gate = Child(name);
            gate.SetActive(false);
            gate.transform.position = from.Evaluate(fromS) + Vector3.up * 2;
            var link = gate.AddComponent<PathLink>();
            Field(link, "_from", from);
            Field(link, "_to", to);
            Field(link, "_fromS", fromS);
            Field(link, "_toS", 0f);
            Field(link, "_range", .5f);
            Field(link, "_size", new Vector3(.02f, 10, 2));
            Field(link, "_direction", PathTravelDirection.Forward);
            Field(link, "_requireGrounded", requireGrounded);
            gate.SetActive(true);
            Assert.That(link.IsConfigurationValid(out string reason), Is.True, reason);
            return link;
        }

        private static void Field<T>(PathLink link, string name, T value)
        {
            FieldInfo field = typeof(PathLink).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, name);
            field.SetValue(link, value);
        }

        private void Player(GameplayPath path, float s)
        {
            var player = Child("MotorOnlyPlayer");
            player.transform.position = path.Evaluate(s) + Vector3.up * 2;
            _controller = player.AddComponent<CharacterController>();
            _controller.height = 1.5f;
            _controller.radius = .2f;
            _controller.center = Vector3.up * .75f;
            _controller.skinWidth = .01f;
            _controller.stepOffset = 0;
            _controller.minMoveDistance = 0;
            _follower = player.AddComponent<PathFollower>();
            _follower.Initialize(path, s);
            _follower.PathChanged += (_, __) => _pathChanges++;
            _motor = new CharacterControllerMotor(_controller, _follower, PlayerMotionConfig.Default);
            Physics.SyncTransforms();
        }
    }
}
