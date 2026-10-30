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
    /// <summary>自身运动包络预检；测试请求不替代真实 Unity PlayMode 执行结果。</summary>
    public sealed class PlatformMotionEnvelopeTests
    {
        private GameObject _root;
        private GameplayPath _path;
        private MovingPlatform _platform;
        private readonly List<CharacterControllerMotor> _motors = new List<CharacterControllerMotor>();
        private sealed class Actor
        {
            public CharacterController Controller;
            public PathFollower Follower;
            public PlatformPassenger Passenger;
        }

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("PlatformMotionEnvelopeTests");
            _root.transform.position = new Vector3(9000, 900, 9000);
            _path = CreatePath("Path");
            var go = Child("Platform", new Vector3(10, 1, 0));
            go.AddComponent<BoxCollider>().size = Vector3.one;
            _platform = go.AddComponent<MovingPlatform>();
        }

        private GameObject Child(string name, Vector3 local)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = local;
            return go;
        }

        private GameplayPath CreatePath(string name)
        {
            var go = Child(name, Vector3.zero);
            var container = go.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 30), TangentMode.Linear);
            container.Spline = spline;
            var path = go.AddComponent<GameplayPath>();
            path.Rebuild();
            return path;
        }

        private Actor CreateActor(float s)
        {
            var go = Child("Actor", Vector3.zero);
            go.transform.position = _path.Evaluate(s);
            var cc = go.AddComponent<CharacterController>();
            cc.height = 2; cc.radius = .3f; cc.center = Vector3.up;
            cc.skinWidth = .01f; cc.stepOffset = 0; cc.minMoveDistance = 0;
            var follower = go.AddComponent<PathFollower>();
            follower.Initialize(_path, s);
            var motor = new CharacterControllerMotor(cc, follower, PlayerMotionConfig.Default);
            _motors.Add(motor);
            var passenger = go.AddComponent<PlatformPassenger>();
            passenger.Bind(motor);
            Physics.SyncTransforms();
            return new Actor { Controller = cc, Follower = follower, Passenger = passenger };
        }

        private static void Publish(Actor actor, float ds, float dy = 0, bool split = false, float secondS = 0, float secondY = 0)
        {
            actor.Passenger.PublishOwnStep(Time.fixedTime, actor.Controller.transform.position, actor.Follower.S,
                new PathMotionRequest(ds, dy), new PathMotionRequest(secondS, secondY), split);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var motor in _motors) motor.Dispose();
            _motors.Clear();
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [Test]
        public void SplitNetZeroStillIncludesIntermediateEncounterAndFullCapsule()
        {
            var actor = CreateActor(14);
            Publish(actor, -4, 1, true, 4, -1);
            Assert.That(actor.Passenger.TryGetOwnMotionEnvelope(out var envelope), Is.True);
            Assert.That(envelope.min.x, Is.LessThanOrEqualTo(_root.transform.position.x + 10 - .329f));
            Assert.That(envelope.max.y, Is.GreaterThanOrEqualTo(_root.transform.position.y + 3.009f));
            Assert.That(envelope.min.z, Is.LessThanOrEqualTo(_root.transform.position.z - .329f));
            Vector3 before = actor.Controller.transform.position;
            Assert.That(_platform.TryPrepareMove(Vector3.right * .1f, .02f), Is.False,
                "净位移为零仍会中途相遇，必须整步拒绝。");
            Assert.That(actor.Controller.transform.position, Is.EqualTo(before));
            Assert.That(_platform.HasPreparedMove, Is.False);
        }

        [Test]
        public void OpposingMotionRejectsDespiteSeparatedStartAndEnd()
        {
            var actor = CreateActor(14);
            Publish(actor, -6);
            var start = _platform.Collider.bounds;
            Assert.That(start.Intersects(actor.Controller.bounds), Is.False);
            var end = start; end.center += Vector3.right * 2;
            var actorEnd = actor.Controller.bounds; actorEnd.center += Vector3.left * 6;
            Assert.That(end.Intersects(actorEnd), Is.False);
            Assert.That(_platform.TryPrepareMove(Vector3.right * 2, .02f), Is.False);
            Assert.That(_platform.ActualDelta, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void DistantMissingContextAndMovingAwayDoNotBlock()
        {
            CreateActor(28);
            var actor = CreateActor(14);
            Publish(actor, 4);
            Assert.That(_platform.TryPrepareMove(Vector3.left, .02f), Is.True,
                "远处缺失快照与离开平台的角色均不应导致全局拒绝。");
        }

        [Test]
        public void MissingContextStillRejectsStaticCrossing()
        {
            CreateActor(12);
            Assert.That(_platform.TryPrepareMove(Vector3.right * 4, .02f), Is.False,
                "未发布快照只能沿用静态 BoxCast 安全检查，不能关闭角色碰撞。");
        }

        [UnityTest]
        public IEnumerator ExpiredContextCannotBeReused()
        {
            var actor = CreateActor(14);
            Publish(actor, -4);
            Assert.That(actor.Passenger.TryGetOwnMotionEnvelope(out _), Is.True);
            yield return new WaitForFixedUpdate();
            Assert.That(actor.Passenger.TryGetOwnMotionEnvelope(out _), Is.False);
            Assert.That(_platform.TryPrepareMove(Vector3.left, .02f), Is.True,
                "过期远处快照不能冒充当前步未来运动。");
        }

        [Test]
        public void PoseArcLengthPathAndShapeChangesInvalidateSnapshot()
        {
            var actor = CreateActor(14);
            Publish(actor, -4);
            actor.Controller.transform.position += Vector3.forward * .1f;
            Assert.That(actor.Passenger.TryGetOwnMotionEnvelope(out _), Is.False);
            Publish(actor, -4);
            actor.Follower.CommitPosition(15);
            Assert.That(actor.Passenger.TryGetOwnMotionEnvelope(out _), Is.False);
            Publish(actor, -4);
            actor.Follower.Initialize(CreatePath("OtherPath"), 15);
            Assert.That(actor.Passenger.TryGetOwnMotionEnvelope(out _), Is.False);
            Publish(actor, -4);
            actor.Controller.radius += .1f;
            Assert.That(actor.Passenger.TryGetOwnMotionEnvelope(out _), Is.False);
            Publish(actor, -4);
            actor.Follower.Path.Rebuild();
            Assert.That(actor.Passenger.TryGetOwnMotionEnvelope(out _), Is.False);
        }

        [Test]
        public void DisableClearsContextAndDescendingPlatformCanSeparateFromJump()
        {
            var actor = CreateActor(10);
            // 胶囊脚底位于顶面皮肤间距；膨胀不能阻挡向相反方向安全分离。
            actor.Controller.transform.position += Vector3.up * 1.51f;
            Physics.SyncTransforms();
            Publish(actor, 0, .2f);
            Assert.That(_platform.TryPrepareMove(Vector3.down * .15f, .02f), Is.True);
            actor.Passenger.enabled = false;
            actor.Passenger.enabled = true;
            Assert.That(actor.Passenger.TryGetOwnMotionEnvelope(out _), Is.False);
        }

        [Test]
        public void FutureEncounterPreventsAnyRiderFromBeingCarried()
        {
            var rider = CreateActor(10);
            rider.Controller.transform.position += Vector3.up * 1.52f;
            Physics.SyncTransforms();
            var motor = _motors[0];
            Assert.That(motor.Move(new PathMotionRequest(0, -.1f), .02f).Grounded, Is.True);
            rider.Passenger.CarryAllowed = true;
            rider.Passenger.RefreshSupport();
            Assert.That(rider.Passenger.Support, Is.SameAs(_platform));
            var other = CreateActor(14);
            Publish(other, -4);
            Vector3 before = rider.Controller.transform.position;
            Vector3 platformBefore = _platform.transform.position;
            Assert.That(_platform.TryPrepareMove(Vector3.right * .2f, .02f), Is.False);
            Assert.That(rider.Controller.transform.position, Is.EqualTo(before));
            Assert.That(_platform.transform.position, Is.EqualTo(platformBefore));
            Assert.That(_platform.HasPreparedMove, Is.False);
        }
    }
}
