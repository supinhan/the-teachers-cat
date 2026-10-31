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
    /// <summary>真实 CC.Move 的路径连接回归；不依赖场景、输入或 PlayerController。</summary>
    public sealed class PlayerPathLinkMotionTests
    {
        private const float FootHeight = 2f;
        private const float Tolerance = .025f;
        private GameObject _root;
        private CharacterController _controller;
        private PathFollower _follower;
        private CharacterControllerMotor _motor;
        private int _pathChanges;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("PlayerPathLinkMotionTests");
            _root.transform.position = new Vector3(1400, 300, 1400);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _motor?.Dispose();
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [Test]
        public void HighSpeedMotionSweepsNarrowInteriorGate()
        {
            var source = Path("Source", Vector3.zero, Vector3.right * 10);
            const float seam = 2.037f; // 避开常规运动子步边界，确保必须扫掠检测。
            var target = Path("Target", Vector3.right * seam, Vector3.right * 12);
            Link("NarrowGate", source, seam, target, 0);
            Player(source, 1);

            MotorResult result = _motor.Move(new PathMotionRequest(6, 0), .02f);

            Assert.That(_follower.Path, Is.SameAs(target));
            Assert.That(_pathChanges, Is.EqualTo(1));
            Assert.That(_follower.S, Is.EqualTo(7 - seam).Within(Tolerance));
            AssertPosition(7);
            Assert.That(result.ActualDeltaS, Is.EqualTo(6).Within(Tolerance));
            Assert.That(result.ActualDeltaY, Is.EqualTo(0).Within(Tolerance));
        }

        [TestCase(1f)]
        [TestCase(1.13f)]
        [TestCase(2f)]
        public void EndpointTransitionSpendsRemainingDistanceOnTarget(float startS)
        {
            var source = Path("Source", Vector3.zero, Vector3.right * 2);
            var target = Path("Target", Vector3.right * 2, Vector3.right * 10);
            Link("EndpointGate", source, source.Length, target, 0);
            Player(source, startS);

            MotorResult result = _motor.Move(new PathMotionRequest(4, 0), .02f);

            Assert.That(_follower.Path, Is.SameAs(target));
            Assert.That(_pathChanges, Is.EqualTo(1));
            Assert.That(_follower.S, Is.EqualTo(startS + 4 - source.Length).Within(Tolerance));
            AssertPosition(startS + 4);
            // 目标 S 减来源 S 只有 2；跨连接的真实累计运动距离应为 4。
            Assert.That(result.ActualDeltaS, Is.EqualTo(4).Within(Tolerance));
        }

        [Test]
        public void SingleMotionRequestTraversesTwoLinksAndAccumulatesDistance()
        {
            var source = Path("Source", Vector3.zero, Vector3.right * 2);
            var middle = Path("Middle", Vector3.right * 2, Vector3.right * 4);
            var target = Path("Target", Vector3.right * 4, Vector3.right * 12);
            Link("FirstGate", source, source.Length, middle, 0);
            Link("SecondGate", middle, middle.Length, target, 0);
            Player(source, 1);

            MotorResult result = _motor.Move(new PathMotionRequest(6, 0), .02f);

            Assert.That(_follower.Path, Is.SameAs(target));
            Assert.That(_pathChanges, Is.EqualTo(2));
            Assert.That(_follower.S, Is.EqualTo(3).Within(Tolerance));
            AssertPosition(7);
            Assert.That(result.ActualDeltaS, Is.EqualTo(6).Within(Tolerance));
        }

        [Test]
        public void WallBeforeGatePreventsPathCommit()
        {
            var source = Path("Source", Vector3.zero, Vector3.right * 2);
            var target = Path("Target", Vector3.right * 2, Vector3.right * 10);
            Link("BlockedGate", source, source.Length, target, 0);
            var wallObject = Child("WallBeforeGate");
            wallObject.transform.localPosition = new Vector3(1.8f, 3, 0);
            var wall = wallObject.AddComponent<BoxCollider>();
            wall.size = new Vector3(.08f, 6, 4);
            Player(source, 1);

            MotorResult result = _motor.Move(new PathMotionRequest(4, 0), .02f);

            Assert.That(_follower.Path, Is.SameAs(source));
            Assert.That(_pathChanges, Is.Zero);
            Assert.That(_follower.S, Is.InRange(1.1f, 1.7f));
            Assert.That(_controller.transform.position.x + _controller.radius,
                Is.LessThanOrEqualTo(wall.bounds.min.x + .025f));
            Assert.That(result.ActualDeltaS, Is.EqualTo(_follower.S - 1).Within(Tolerance));
            Assert.That(result.SideHit, Is.True);
            Assert.That(result.WallContact, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OverlappingValidBranchesStopRegardlessOfRegistrationOrder(bool reverseOrder)
        {
            var source = Path("Source", Vector3.zero, Vector3.right * 2);
            // 两个分支的首米及连接处切线相同，随后分开；两条出口都合法。
            var upper = Path("UpperBranch", Vector3.right * 2, Vector3.right * 3, new Vector3(10, 0, 2));
            var lower = Path("LowerBranch", Vector3.right * 2, Vector3.right * 3, new Vector3(10, 0, -2));
            var first = reverseOrder ? lower : upper;
            var second = reverseOrder ? upper : lower;
            Link("FirstRegisteredGate", source, source.Length, first, 0);
            Link("SecondRegisteredGate", source, source.Length, second, 0);
            Player(source, 1);
            LogAssert.Expect(LogType.Warning, new Regex("\\[PathFollower\\].*多个合法连接"));

            MotorResult result = _motor.Move(new PathMotionRequest(4, 0), .02f);

            Assert.That(_follower.Path, Is.SameAs(source));
            Assert.That(_pathChanges, Is.Zero);
            Assert.That(_follower.S, Is.InRange(1f, source.Length));
            Assert.That(result.ActualDeltaS, Is.EqualTo(_follower.S - 1).Within(Tolerance));
            Assert.That(result.ActualDeltaS, Is.LessThanOrEqualTo(1 + Tolerance));
            Assert.That(_controller.transform.position.z, Is.EqualTo(_root.transform.position.z).Within(Tolerance));
        }

        private GameObject Child(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(_root.transform, false);
            return child;
        }

        private GameplayPath Path(string name, params Vector3[] points)
        {
            var pathObject = Child(name);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            foreach (var point in points) spline.Add(new BezierKnot(point), TangentMode.Linear);
            container.Spline = spline;
            var path = pathObject.AddComponent<GameplayPath>();
            path.Rebuild();
            Assert.That(path.IsValid, Is.True, name);
            return path;
        }

        private PathLink Link(string name, GameplayPath from, float fromS, GameplayPath to, float toS)
        {
            var gateObject = Child(name);
            gateObject.SetActive(false);
            gateObject.transform.position = from.Evaluate(fromS) + Vector3.up * (FootHeight + .5f);
            var link = gateObject.AddComponent<PathLink>();
            Field(link, "_from", from);
            Field(link, "_to", to);
            Field(link, "_fromS", fromS);
            Field(link, "_toS", toS);
            Field(link, "_range", .5f);
            Field(link, "_size", new Vector3(.02f, 2, 2));
            Field(link, "_direction", PathTravelDirection.Forward);
            Field(link, "_requireGrounded", false);
            gateObject.SetActive(true);
            Assert.That(link.IsConfigurationValid(out string reason), Is.True, reason);
            return link;
        }

        private static void Field<T>(PathLink link, string name, T value)
        {
            // 从声明类型查找字段，序列化字段缺失或改名时给出明确失败。
            FieldInfo field = typeof(PathLink).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, name);
            field.SetValue(link, value);
        }

        private void Player(GameplayPath path, float s)
        {
            var player = Child("MotorOnlyPlayer");
            player.transform.position = path.Evaluate(s) + Vector3.up * FootHeight;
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
            _pathChanges = 0;
            _motor = new CharacterControllerMotor(_controller, _follower, PlayerMotionConfig.Default);
            Physics.SyncTransforms();
        }

        private void AssertPosition(float localX)
        {
            var position = _controller.transform.position - _root.transform.position;
            Assert.That(position.x, Is.EqualTo(localX).Within(Tolerance));
            Assert.That(position.y, Is.EqualTo(FootHeight).Within(Tolerance));
            Assert.That(position.z, Is.EqualTo(0).Within(Tolerance));
        }
    }
}
