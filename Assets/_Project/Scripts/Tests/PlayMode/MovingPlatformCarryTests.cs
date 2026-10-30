using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>真实物理承载回归；不启动输入服务，不替代 Unity PlayMode 的实际执行。</summary>
    public sealed class MovingPlatformCarryTests
    {
        private GameObject _root;
        private GameplayPath _path;
        private MovingPlatform _platform;
        private readonly List<CharacterControllerMotor> _motors = new List<CharacterControllerMotor>();
        private sealed class Rider
        {
            public CharacterController Controller;
            public PathFollower Follower;
            public CharacterControllerMotor Motor;
            public PlatformPassenger Passenger;
        }

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("MovingPlatformCarryTests");
            _root.transform.position = new Vector3(7000, 700, 7000);
            var pathObject = new GameObject("Path");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 20), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
            var platformObject = new GameObject("Platform");
            platformObject.transform.SetParent(_root.transform, false);
            platformObject.transform.localPosition = Vector3.right * 10;
            platformObject.AddComponent<BoxCollider>().size = new Vector3(6, 1, 2);
            _platform = platformObject.AddComponent<MovingPlatform>();
        }

        private Rider CreateRider(float s = 10)
        {
            var go = new GameObject("Rider");
            go.transform.SetParent(_root.transform, false);
            go.transform.position = _path.Evaluate(s) + Vector3.up * .52f;
            var cc = go.AddComponent<CharacterController>();
            cc.height = 2; cc.radius = .3f; cc.center = Vector3.up;
            cc.skinWidth = .01f; cc.stepOffset = 0; cc.minMoveDistance = 0;
            var follower = go.AddComponent<PathFollower>();
            follower.Initialize(_path, s);
            var motor = new CharacterControllerMotor(cc, follower, PlayerMotionConfig.Default);
            _motors.Add(motor);
            var passenger = go.AddComponent<PlatformPassenger>();
            passenger.Bind(motor);
            passenger.CarryAllowed = true;
            Physics.SyncTransforms();
            var landed = motor.Move(new PathMotionRequest(0, -.1f), .02f);
            Assert.That(landed.Grounded, Is.True, "测试乘员必须先真实接地。");
            Assert.That(motor.GroundSupportCollider, Is.SameAs(_platform.Collider));
            passenger.RefreshSupport();
            Assert.That(passenger.Support, Is.SameAs(_platform));
            return new Rider { Controller = cc, Follower = follower, Motor = motor, Passenger = passenger };
        }

        private BoxCollider Obstacle(Vector3 local, Vector3 size)
        {
            var go = new GameObject("Obstacle");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = local;
            var box = go.AddComponent<BoxCollider>(); box.size = size;
            return box;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var motor in _motors) motor.Dispose();
            _motors.Clear();
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator UpDownAndHorizontalCarryAreSeparateFromOwnMove()
        {
            var rider = CreateRider();
            foreach (var delta in new[] { Vector3.up * .4f, Vector3.down * .6f, Vector3.right * .7f })
            {
                Vector3 before = rider.Controller.transform.position;
                float beforeS = rider.Follower.S;
                Assert.That(_platform.TryMove(delta, .02f), Is.True);
                yield return new WaitForFixedUpdate();
                Assert.That(Vector3.Distance(rider.Controller.transform.position, before + delta), Is.LessThan(.025f));
                Assert.That(rider.Follower.S - beforeS, Is.EqualTo(delta.x).Within(.025f));
                Assert.That(Physics.GetIgnoreCollision(rider.Controller, _platform.Collider), Is.False);
                Assert.That(rider.Passenger.Support, Is.SameAs(_platform));
                var own = rider.Motor.Move(new PathMotionRequest(.12f, -.03f), .02f);
                Assert.That(own.ActualDeltaS, Is.EqualTo(.12f).Within(.025f), "自身位移不能包含承载距离。");
                Assert.That(own.WallContactEpoch, Is.Zero, "承载不得产生墙接触代次。");
            }
        }

        [UnityTest]
        public IEnumerator JumpAndDashPermissionDenialNeverCarriesCharacter()
        {
            var rider = CreateRider();
            var config = PlayerMotionConfig.Default;
            var rules = new PlayerRules(config, ChapterAbilitySet.Initial);
            rules.Reset(true);
            rules.PressJump(1);
            rules.BeginStep(.02f);
            Assert.That(rules.JumpStartedThisStep, Is.True);
            rider.Passenger.CarryAllowed = !rules.JumpStartedThisStep && !rules.DashStartedThisStep && !rules.IsJumping && !rules.DashActive;
            rider.Passenger.ClearSupport();
            Vector3 before = rider.Controller.transform.position;
            Assert.That(_platform.TryMove(Vector3.up * .3f, .02f), Is.False, "禁止乘员被按非乘员处理，上扫必须拒绝。");
            yield return new WaitForFixedUpdate();
            Assert.That(rider.Controller.transform.position, Is.EqualTo(before));
            var dashRules = new PlayerRules(config, new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.Dash }));
            dashRules.Reset(true);
            dashRules.AcceptDash(1);
            dashRules.BeginStep(.02f);
            Assert.That(dashRules.DashStartedThisStep, Is.True);
            rider.Passenger.CarryAllowed = !dashRules.JumpStartedThisStep && !dashRules.DashStartedThisStep &&
                !dashRules.IsJumping && !dashRules.DashActive;
            // 未携带不等于禁止平台运动：平台顶面在脚底下方，横移不侵入角色时可自行离开。
            Assert.That(_platform.TryMove(Vector3.right * .3f, .02f), Is.True);
            yield return new WaitForFixedUpdate();
            Assert.That(rider.Controller.transform.position, Is.EqualTo(before));
        }

        [UnityTest]
        public IEnumerator CeilingOrWallRejectsWholePlatformBeforeAnyPassengerMoves()
        {
            var rider = CreateRider();
            Vector3 p = _platform.transform.position, c = rider.Controller.transform.position;
            var ceiling = Obstacle(new Vector3(10, 2.9f, 0), new Vector3(2, .1f, 2));
            Assert.That(_platform.TryMove(Vector3.up, .02f), Is.False);
            ceiling.enabled = false;
            Obstacle(new Vector3(11, 1.5f, 0), new Vector3(.05f, 2, 2));
            Assert.That(_platform.TryMove(Vector3.right * 2, .02f), Is.False);
            yield return new WaitForFixedUpdate();
            Assert.That(_platform.transform.position, Is.EqualTo(p));
            Assert.That(rider.Controller.transform.position, Is.EqualTo(c));
        }

        [UnityTest]
        public IEnumerator OneBlockedRiderRejectsAllRegardlessOfRegistrationOrder()
        {
            var first = CreateRider(9);
            var second = CreateRider(11);
            Obstacle(new Vector3(11, 2.9f, 0), new Vector3(.7f, .1f, 1));
            Vector3 a = first.Controller.transform.position, b = second.Controller.transform.position;
            Vector3 p = _platform.transform.position;
            for (int i = 0; i < 2; i++)
            {
                Assert.That(_platform.TryMove(Vector3.up, .02f), Is.False);
                yield return new WaitForFixedUpdate();
                Assert.That(_platform.transform.position, Is.EqualTo(p));
                Assert.That(first.Controller.transform.position, Is.EqualTo(a));
                Assert.That(second.Controller.transform.position, Is.EqualTo(b));
                first.Passenger.enabled = false;
                first.Passenger.enabled = true;
                first.Motor.Move(new PathMotionRequest(0, -.03f), .02f);
                first.Passenger.CarryAllowed = true;
            }
        }

        [UnityTest]
        public IEnumerator NormalDepartureKeepsPathAndClearsSupport()
        {
            var rider = CreateRider();
            Vector3 before = rider.Controller.transform.position;
            Assert.That(_platform.TryMove(Vector3.forward * 3, .02f), Is.True);
            yield return new WaitForFixedUpdate();
            Assert.That(Vector3.Distance(rider.Controller.transform.position, before), Is.LessThan(.01f));
            Assert.That(rider.Follower.Path, Is.SameAs(_path));
            Assert.That(rider.Follower.S, Is.EqualTo(10).Within(.01f));
            Assert.That(rider.Passenger.Support, Is.Null);
            Assert.That(rider.Motor.GroundSupportCollider, Is.Null);
        }

        [UnityTest]
        public IEnumerator OriginalIgnorePairIsNeverOverwrittenAndDisableClearsSupport()
        {
            var rider = CreateRider();
            var wall = Obstacle(new Vector3(11, 1.7f, 0), new Vector3(.02f, 2, 2));
            Physics.IgnoreCollision(rider.Controller, wall, true);
            Assert.That(_platform.TryMove(Vector3.right * 2, .02f), Is.True);
            yield return new WaitForFixedUpdate();
            Assert.That(Physics.GetIgnoreCollision(rider.Controller, wall), Is.True);
            Assert.That(Physics.GetIgnoreCollision(rider.Controller, _platform.Collider), Is.False);
            Physics.IgnoreCollision(rider.Controller, _platform.Collider, true);
            rider.Passenger.RefreshSupport();
            Assert.That(rider.Passenger.Support, Is.Null);
            _platform.enabled = false;
            Assert.That(rider.Passenger.Support, Is.Null);
            Assert.That(Physics.GetIgnoreCollision(rider.Controller, _platform.Collider), Is.True);
        }

        [Test]
        public void InitialOverlapAndSaturatedPassengerQueryFailClosed()
        {
            var rider = CreateRider();
            var overlap = Obstacle(new Vector3(10, 1.5f, 0), Vector3.one * .1f);
            Assert.That(_platform.TryMove(Vector3.up * .1f, .02f), Is.False);
            overlap.enabled = false;
            for (int i = 0; i < 64; i++)
            {
                var ignored = Obstacle(new Vector3(10, 1.5f, 0), Vector3.one * .1f);
                Physics.IgnoreCollision(rider.Controller, ignored, true);
            }
            Assert.That(_platform.TryMove(Vector3.up * .1f, .02f), Is.False);
        }

        [Test]
        public void ProbeDoesNotAcquireDistantPlatformAndEndpointIntrusionRejects()
        {
            var rider = CreateRider();
            rider.Controller.transform.position += Vector3.up * .2f;
            Physics.SyncTransforms();
            Assert.That(rider.Motor.ProbeGround(), Is.False);
            Assert.That(rider.Motor.GroundSupportCollider, Is.Null);
            rider.Controller.transform.position = _path.Evaluate(19.9f) + Vector3.up * .52f;
            rider.Follower.CommitPosition(19.9f);
            _platform.transform.position = _root.transform.position + Vector3.right * 19.9f;
            Physics.SyncTransforms();
            Assert.That(rider.Motor.Move(new PathMotionRequest(0, -.1f), .02f).Grounded, Is.True);
            // 平台从端点前上斜运动，严格投影不能伪造越界弧长。
            var before = rider.Controller.transform.position;
            rider.Motor.MoveCarry(Vector3.right * 2, .02f, _platform.Collider);
            Assert.That(rider.Follower.S, Is.LessThanOrEqualTo(_path.Length));
            Assert.That(rider.Controller.transform.position.x, Is.LessThanOrEqualTo(_path.Evaluate(_path.Length).x + .01f));
        }
    }
}
