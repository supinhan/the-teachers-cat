using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace TeachersCat.Tests
{
    // 准备和提交断言在真实运行时固定步中执行。
    public sealed class MovingPlatformScaleGeometryStep : MonoBehaviour
    {
        public Action Run;
        public Exception Error;
        public bool Done;

        private void FixedUpdate()
        {
            if (Done || Run == null) return;
            Done = true;
            try { Run(); }
            catch (Exception error) { Error = error; }
        }
    }

    /// <summary>
    /// 固定正缩放作为配置；本次启用首次有效校验捕获几何，仅禁用再启用允许重建。
    /// TryMove只准备请求，真实固定步提交并更新承载快照。
    /// </summary>
    public sealed class MovingPlatformScaleGeometryTests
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
            _root = new GameObject("MovingPlatformScaleGeometryTests");
            _root.transform.position = new Vector3(9500, 950, 9500);
            // 路径和角色保持单位根缩放，只有平台专用父级可以缩放。
            var pathObject = new GameObject("UnitScalePath");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 20), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
        }

        private MovingPlatform CreatePlatform(Vector3 scale, Vector3 size, Vector3 center,
            bool oneWay = false, Transform parent = null, bool activate = true)
        {
            var go = new GameObject("ConfiguredWhileInactive");
            go.SetActive(false);
            go.transform.SetParent(parent ? parent : _root.transform, false);
            go.transform.position = _path.Evaluate(10);
            go.transform.localScale = scale;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            box.center = center;
            if (oneWay) go.AddComponent<OneWayPlatform>();
            _platform = go.AddComponent<MovingPlatform>();
            if (activate) go.SetActive(true);
            Physics.SyncTransforms();
            return _platform;
        }

        private Transform PlatformParent(Vector3 scale)
        {
            var go = new GameObject("PlatformOnlyScaledParent");
            go.transform.SetParent(_root.transform, false);
            go.transform.localScale = scale;
            return go.transform;
        }

        private BoxCollider Obstacle(Vector3 local, Vector3 size)
        {
            var go = new GameObject("Obstacle");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = local;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            Physics.SyncTransforms();
            return box;
        }

        private Rider CreateRider()
        {
            Assert.That(_platform.IsConfigurationValid(), Is.True);
            Physics.SyncTransforms();
            var go = new GameObject("UnitScaleRider");
            go.transform.SetParent(_root.transform, false);
            go.transform.position = _path.Evaluate(10);
            go.transform.position = new Vector3(go.transform.position.x,
                _platform.Collider.bounds.max.y + .02f, go.transform.position.z);
            Assert.That(go.transform.lossyScale, Is.EqualTo(Vector3.one));
            var cc = go.AddComponent<CharacterController>();
            cc.height = 2; cc.radius = .3f; cc.center = Vector3.up;
            cc.skinWidth = .01f; cc.stepOffset = 0; cc.minMoveDistance = 0;
            var follower = go.AddComponent<PathFollower>();
            follower.Initialize(_path, 10);
            var motor = new CharacterControllerMotor(cc, follower, PlayerMotionConfig.Default);
            _motors.Add(motor);
            var passenger = go.AddComponent<PlatformPassenger>();
            passenger.Bind(motor);
            passenger.CarryAllowed = true;
            Physics.SyncTransforms();
            Assert.That(motor.Move(new PathMotionRequest(0, -.1f), .02f).Grounded, Is.True);
            Assert.That(motor.GroundSupportCollider, Is.SameAs(_platform.Collider));
            passenger.RefreshSupport();
            Assert.That(passenger.Support, Is.SameAs(_platform));
            return new Rider { Controller = cc, Follower = follower, Motor = motor, Passenger = passenger };
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var motor in _motors) motor.Dispose();
            _motors.Clear();
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [TestCase(2f, 2f, 2f)]
        [TestCase(2f, .5f, 3f)]
        [TestCase(.25f, .5f, .75f)]
        public void FixedPositiveScaleIsValid(float x, float y, float z)
        {
            CreatePlatform(new Vector3(x, y, z), new Vector3(4, 1, 2), Vector3.zero);
            Assert.That(_platform.IsConfigurationValid(), Is.True);
            Assert.That(_platform.TryMove(Vector3.right * .2f, .02f), Is.True);
            _platform.CancelPreparedMove();
        }

        [Test]
        public void PositiveParentAndLocalScaleComposeIntoValidWorldGeometry()
        {
            CreatePlatform(new Vector3(.5f, 2, 1.5f), new Vector3(4, 1, 2), Vector3.zero,
                true, PlatformParent(new Vector3(3, .5f, 2)));
            Assert.That(_platform.IsConfigurationValid(), Is.True);
            Assert.That(_platform.GetComponent<OneWayPlatform>().TryGetTop(out _), Is.True);
            Assert.That(_platform.TryMove(Vector3.up * .2f, .02f), Is.True);
            _platform.CancelPreparedMove();
        }

        [TestCase(-1f, 1f, 1f)]
        [TestCase(1f, -1f, 1f)]
        [TestCase(1f, 1f, -1f)]
        [TestCase(0f, 1f, 1f)]
        [TestCase(1f, 0f, 1f)]
        [TestCase(1f, 1f, 0f)]
        public void NonPositiveWorldScaleIsRejected(float x, float y, float z)
        {
            CreatePlatform(new Vector3(x, y, z), new Vector3(4, 1, 2), Vector3.zero);
            Assert.That(_platform.IsConfigurationValid(), Is.False);
            Assert.That(_platform.TryMove(Vector3.right * .2f, .02f), Is.False);
        }

        [Test]
        public void WorldRotationAndParentInducedShearAreRejected()
        {
            var parent = PlatformParent(new Vector3(2, 1, 1));
            CreatePlatform(Vector3.one, new Vector3(4, 1, 2), Vector3.zero,
                parent: parent, activate: false);
            _platform.transform.localRotation = Quaternion.Euler(0, 15, 0);
            _platform.gameObject.SetActive(true);
            Assert.That(_platform.IsConfigurationValid(), Is.False, "World rotation is unsupported.");
            parent.rotation = Quaternion.Euler(0, 30, 0);
            _platform.transform.localRotation = Quaternion.Euler(0, -30, 0);
            Assert.That(Quaternion.Angle(_platform.transform.rotation, Quaternion.identity), Is.LessThan(.01f));
            Assert.That(_platform.IsConfigurationValid(), Is.False,
                "Cancelling rotation does not remove shear from a nonuniformly scaled parent.");
            Assert.That(_platform.TryMove(Vector3.up * .2f, .02f), Is.False);
        }

        [Test]
        public void InvalidConfigurationDoesNotCaptureBaselineBeforeFirstValidCheck()
        {
            CreatePlatform(new Vector3(2, 1, 3), new Vector3(4, 1, 2), Vector3.zero);
            _platform.Collider.isTrigger = true;
            Assert.That(_platform.IsConfigurationValid(), Is.False);
            _platform.transform.localScale = new Vector3(3, .5f, 2);
            _platform.Collider.center = new Vector3(.2f, .1f, 0);
            _platform.Collider.size = new Vector3(5, 2, 3);
            _platform.Collider.isTrigger = false;
            Assert.That(_platform.IsConfigurationValid(), Is.True,
                "First valid check, not AddComponent/OnEnable, captures the geometry baseline.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EnlargedWorldBoxAndScaledCenterFindEdgeSweepObstacle(bool offsetCenter)
        {
            var center = offsetCenter ? new Vector3(1, .25f, 0) : Vector3.zero;
            CreatePlatform(new Vector3(3, 2, 2), new Vector3(2, 1, 2), center);
            Assert.That(_platform.IsConfigurationValid(), Is.True);
            var worldCenter = _platform.transform.TransformPoint(center) - _root.transform.position;
            // 障碍X超出局部半宽1但位于世界半宽3内；初始Y分离，只能由向上扫掠发现。
            Obstacle(worldCenter + new Vector3(2.5f, 1.8f, 0), new Vector3(.2f, .2f, .2f));
            Vector3 before = _platform.transform.position;
            Assert.That(_platform.TryMove(Vector3.up, .02f), Is.False);
            Assert.That(_platform.transform.position, Is.EqualTo(before));
            Assert.That(_platform.HasPreparedMove, Is.False);
        }

        [Test]
        public void ShrunkWorldBoxDoesNotBlockOnObstacleOutsideWorldExtents()
        {
            CreatePlatform(new Vector3(.25f, .5f, .5f), new Vector3(4, 2, 4), new Vector3(1, 0, 0));
            Assert.That(_platform.IsConfigurationValid(), Is.True);
            var center = _platform.transform.TransformPoint(_platform.Collider.center) - _root.transform.position;
            // X=1.2在局部半宽2内，却在缩放后的世界半宽0.5外。
            Obstacle(center + new Vector3(1.2f, .8f, 0), new Vector3(.2f, .2f, .2f));
            Assert.That(_platform.TryMove(Vector3.up, .02f), Is.True,
                "An unscaled query would falsely report a collision outside the actual platform.");
            _platform.CancelPreparedMove();
        }

        [UnityTest]
        public IEnumerator OrdinaryScaledPlatformCarriesInRealFixedSteps() { return ScaledCarry(false); }

        [UnityTest]
        public IEnumerator OneWayScaledPlatformCarriesInRealFixedSteps() { return ScaledCarry(true); }

        private IEnumerator ScaledCarry(bool oneWay)
        {
            CreatePlatform(new Vector3(2, 1.5f, .75f), new Vector3(4, 1, 2),
                new Vector3(.25f, .2f, 0), oneWay, PlatformParent(new Vector3(1.5f, 1, 2)));
            var rider = CreateRider();
            foreach (var delta in new[] { Vector3.up * .4f, Vector3.down * .6f, Vector3.right * .7f })
            {
                Vector3 before = rider.Controller.transform.position;
                Vector3 platformBefore = _platform.transform.position;
                float beforeS = rider.Follower.S;
                ulong sequence = _platform.StepSequence;
                Assert.That(_platform.TryMove(delta, .02f), Is.True);
                Assert.That(_platform.transform.position, Is.EqualTo(platformBefore), "TryMove only prepares.");
                Assert.That(rider.Controller.transform.position, Is.EqualTo(before));
                yield return new WaitForFixedUpdate();
                Assert.That(_platform.StepSequence, Is.EqualTo(sequence + 1));
                Assert.That(Vector3.Distance(_platform.transform.position, platformBefore + delta), Is.LessThan(.003f));
                Assert.That(Vector3.Distance(rider.Controller.transform.position, before + delta), Is.LessThan(.025f));
                Assert.That(rider.Follower.S - beforeS, Is.EqualTo(delta.x).Within(.025f));
                Assert.That(rider.Passenger.Support, Is.SameAs(_platform));
                Assert.That(Physics.GetIgnoreCollision(rider.Controller, _platform.Collider), Is.False);
                Assert.That(rider.Motor.Move(new PathMotionRequest(0, -.03f), .02f).Grounded, Is.True);
            }
        }

        [UnityTest]
        public IEnumerator PreparedScaleMutationRejectsCommitUntilReenabled() { return RejectChangedGeometry(0); }

        [UnityTest]
        public IEnumerator PreparedCenterMutationRejectsCommitUntilReenabled() { return RejectChangedGeometry(1); }

        [UnityTest]
        public IEnumerator PreparedSizeMutationRejectsCommitUntilReenabled() { return RejectChangedGeometry(2); }

        private IEnumerator RejectChangedGeometry(int geometry)
        {
            CreatePlatform(new Vector3(2, 1.5f, 1), new Vector3(4, 1, 2), Vector3.zero);
            var rider = CreateRider();
            var step = _root.AddComponent<MovingPlatformScaleGeometryStep>();
            step.Run = () =>
            {
                Vector3 before = _platform.transform.position;
                Vector3 riderBefore = rider.Controller.transform.position;
                float beforeS = rider.Follower.S;
                Assert.That(_platform.TryPrepareMove(Vector3.right * .4f, .02f), Is.True, "初始承载准备应成功。");
                if (geometry == 0) _platform.transform.localScale += new Vector3(.25f, 0, 0);
                else if (geometry == 1) _platform.Collider.center += Vector3.right * .1f;
                else _platform.Collider.size += Vector3.right * .2f;
                Assert.That(_platform.CommitPreparedMove(), Is.False,
                    "Geometry changes between prepare and commit invalidate the whole transaction.");
                Assert.That(_platform.HasPreparedMove, Is.False);
                Assert.That(_platform.ActualDelta, Is.EqualTo(Vector3.zero));
                Assert.That(_platform.Velocity, Is.EqualTo(Vector3.zero));
                Assert.That(_platform.transform.position, Is.EqualTo(before));
                Assert.That(rider.Controller.transform.position, Is.EqualTo(riderBefore));
                Assert.That(rider.Follower.S, Is.EqualTo(beforeS));
                Assert.That(rider.Passenger.ActualCarryDelta, Is.EqualTo(Vector3.zero));
                Assert.That(Physics.GetIgnoreCollision(rider.Controller, _platform.Collider), Is.False);
                Assert.That(_platform.IsConfigurationValid(), Is.False);
                Assert.That(_platform.TryMove(Vector3.right * .2f, .02f), Is.False,
                    "A failed commit must not silently replace the enable-lifetime geometry baseline.");
                _platform.enabled = false;
                _platform.enabled = true;
                Assert.That(_platform.IsConfigurationValid(), Is.True,
                    "Explicit disable/enable allows the new fixed geometry baseline.");
                // 禁用明确清除乘员旧支撑，重新探地后才可恢复承载身份。
                rider.Motor.Move(new PathMotionRequest(0, -.01f), .02f);
                rider.Passenger.RefreshSupport();
                Assert.That(_platform.TryMove(Vector3.right * .2f, .02f), Is.True, "重建支撑后新几何可准备。");
                _platform.CancelPreparedMove();
                Assert.That(_platform.transform.position, Is.EqualTo(before));
                Assert.That(rider.Controller.transform.position, Is.EqualTo(riderBefore));
            };
            yield return new WaitForFixedUpdate();
            if (step.Error != null) throw step.Error;
            Assert.That(step.Done, Is.True);
        }
    }
}
