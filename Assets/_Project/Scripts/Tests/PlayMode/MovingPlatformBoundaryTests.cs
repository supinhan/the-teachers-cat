using System;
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
    // 每个动作在真实固定步内完成准备和提交；异常交还测试协程，不吞断言。
    public sealed class MovingPlatformBoundaryFixedStep : MonoBehaviour
    {
        public Action Run;
        public Exception Error;
        public bool Done;
        private void FixedUpdate()
        {
            if (Done || Run == null) return;
            Done = true;
            try { Run(); } catch (Exception error) { Error = error; }
        }
    }

    /// <summary>承载物理边界回归；仅约束现有毫米容差，不承诺任意微曲线事务安全。</summary>
    public sealed class MovingPlatformBoundaryTests
    {
        private const float Tolerance = .001f;
        private GameObject _root;
        private GameplayPath _path;
        private MovingPlatform _platform;
        private MovingPlatformBoundaryFixedStep _step;
        private readonly List<Rider> _riders = new List<Rider>();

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
            _root = new GameObject("MovingPlatformBoundaryTests");
            _root.transform.position = new Vector3(7000, 700, 7000);
            SetPath(0);
            var go = Child("Platform", Vector3.right * 10);
            go.AddComponent<BoxCollider>().size = new Vector3(6, 1, 2);
            _platform = go.AddComponent<MovingPlatform>();
            _step = _root.AddComponent<MovingPlatformBoundaryFixedStep>();
        }

        private GameObject Child(string name, Vector3 local)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = local;
            return go;
        }

        private void SetPath(float finalZ)
        {
            var go = Child("Path", Vector3.zero);
            var container = go.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 10), TangentMode.Linear);
            spline.Add(new BezierKnot(new Vector3(20, 0, finalZ)), TangentMode.Linear);
            container.Spline = spline;
            _path = go.AddComponent<GameplayPath>();
            _path.Rebuild();
        }

        private Rider CreateRider(float s = 10)
        {
            var go = Child("Rider", Vector3.zero);
            go.transform.position = _path.Evaluate(s) + Vector3.up * .52f;
            var cc = go.AddComponent<CharacterController>();
            cc.height = 2; cc.radius = .3f; cc.center = Vector3.up;
            cc.skinWidth = .01f; cc.stepOffset = 0; cc.minMoveDistance = 0;
            var follower = go.AddComponent<PathFollower>();
            follower.Initialize(_path, s);
            var motor = new CharacterControllerMotor(cc, follower, PlayerMotionConfig.Default);
            var passenger = go.AddComponent<PlatformPassenger>();
            passenger.Bind(motor);
            passenger.CarryAllowed = true;
            var rider = new Rider { Controller = cc, Follower = follower, Motor = motor, Passenger = passenger };
            _riders.Add(rider);
            Physics.SyncTransforms();
            Assert.That(motor.Move(new PathMotionRequest(0, -.1f), .02f).Grounded, Is.True);
            passenger.RefreshSupport();
            Assert.That(passenger.Support, Is.SameAs(_platform), "必须真实接地，不能伪造乘员身份。");
            return rider;
        }

        private BoxCollider Obstacle(Vector3 local, Vector3 size)
        {
            var box = Child("Obstacle", local).AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        private static void Near(Vector3 actual, Vector3 expected, string context = "位置")
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThanOrEqualTo(Tolerance),
                context + "：实际 " + actual.ToString("F6") + "，期望 " + expected.ToString("F6"));
        }

        private void AssertStationary(Vector3 platformBefore, Rider rider, Vector3 riderBefore, float sBefore)
        {
            Near(_platform.transform.position, platformBefore);
            Near(rider.Controller.transform.position, riderBefore);
            Assert.That(rider.Follower.S, Is.EqualTo(sBefore).Within(Tolerance));
            Near(rider.Passenger.ActualCarryDelta, Vector3.zero);
            Assert.That(Physics.GetIgnoreCollision(rider.Controller, _platform.Collider), Is.False);
        }

        private IEnumerator Fixed(Action action)
        {
            _step.Done = false;
            _step.Error = null;
            _step.Run = action;
            yield return new WaitForFixedUpdate();
            if (_step.Error != null) throw _step.Error;
            Assert.That(_step.Done, Is.True);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var rider in _riders) rider.Motor.Dispose();
            _riders.Clear();
            if (_root) UnityEngine.Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BentPathCrossingRejectsWholeStepWithoutConsumingRequest()
        {
            SetPath(4);
            var rider = CreateRider(9);
            yield return Fixed(() =>
            {
                Vector3 delta = Vector3.right * 2;
                float from = rider.Follower.S;
                float to = _path.Table.ProjectIntervalXZ(rider.Controller.transform.position + delta, from - 2, from + 2);
                float deficit = Mathf.Abs(to - from) - Vector3.Distance(_path.Evaluate(from), _path.Evaluate(to));
                Assert.That(deficit, Is.GreaterThan(Tolerance), "夹具必须真正跨越超出容差的折弯。");
                Vector3 p = _platform.transform.position, c = rider.Controller.transform.position;
                ulong sequence = _platform.StepSequence;
                Assert.That(_platform.TryPrepareMove(delta, .02f), Is.False);
                Assert.That(_platform.CommitPreparedMove(), Is.False);
                Assert.That(_platform.HasPreparedMove, Is.False);
                Assert.That(_platform.StepSequence, Is.EqualTo(sequence));
                AssertStationary(p, rider, c, from);
            });
        }

        [UnityTest]
        public IEnumerator NearlyStraightFixtureWithinArcChordToleranceCanCarry()
        {
            SetPath(.2f);
            var rider = CreateRider(9);
            yield return Fixed(() =>
            {
                Vector3 delta = Vector3.right * 2;
                float from = rider.Follower.S;
                float to = _path.Table.ProjectIntervalXZ(rider.Controller.transform.position + delta, from - 2, from + 2);
                float difference = Mathf.Abs(Vector3.Distance(_path.Evaluate(from), _path.Evaluate(to)) - Mathf.Abs(to - from));
                Assert.That(difference, Is.LessThanOrEqualTo(Tolerance));
                // 只验证这一夹具落在现有 .001 弧弦容差内，不扩大为所有微曲线安全的保证。
                float beforeY = rider.Controller.transform.position.y;
                Vector3 p = _platform.transform.position;
                Assert.That(_platform.TryPrepareMove(delta, .02f), Is.True);
                Assert.That(_platform.CommitPreparedMove(), Is.True);
                // 刚体提交快照立即有效；Transform 在本固定步物理同步后再验证。
                Near(_platform.CurrentWorldPosition, p + delta);
                Near(_platform.ActualDelta, delta);
                // 远坐标子步会累计投影舍入；不把弧弦容差误写成理想请求终点的精确位移保证。
                Assert.That(rider.Follower.S, Is.GreaterThan(from + Tolerance), "应产生真实向前承载。");
                Assert.That(rider.Follower.S, Is.LessThanOrEqualTo(to + Tolerance), "承载不得越出严格投影区间。");
                Vector3 actual = rider.Controller.transform.position;
                Vector3 onPath = _path.Evaluate(rider.Follower.S);
                onPath.y = actual.y;
                // Motor 先执行离散子步再严格归约S，不承诺将胶囊瞬移回理想曲线；
                // 水平残差受现有路径修正预算约束，而不是弧长区间的毫米容差。
                Assert.That(Vector3.Distance(actual, onPath), Is.LessThanOrEqualTo(.005f),
                    "近直线远坐标离散承载残差不得超过5毫米。");
                Assert.That(actual.y, Is.EqualTo(beforeY).Within(Tolerance), "水平承载不得产生竖直位移。");
                Assert.That(Physics.GetIgnoreCollision(rider.Controller, _platform.Collider), Is.False);
            });
            Near(_platform.transform.position, _platform.CurrentWorldPosition, "近直线物理同步后平台位置");
        }

        [UnityTest]
        public IEnumerator LateCeilingAboveOneRiderRejectsAscentForEveryRider()
        {
            var first = CreateRider(9);
            var second = CreateRider(11);
            yield return Fixed(() =>
            {
                Vector3 p = _platform.transform.position;
                Vector3 a = first.Controller.transform.position, b = second.Controller.transform.position;
                float sa = first.Follower.S, sb = second.Follower.S;
                Assert.That(_platform.TryPrepareMove(Vector3.up * .6f, .02f), Is.True);
                // 准备后才在第二位乘员头顶增添顶板，第一位不能提前执行。
                Obstacle(new Vector3(11, 2.9f, 0), new Vector3(.8f, .1f, 1));
                ulong sequence = _platform.StepSequence;
                Assert.That(_platform.CommitPreparedMove(), Is.False);
                Assert.That(_platform.StepSequence, Is.EqualTo(sequence + 1));
                Assert.That(_platform.HasPreparedMove, Is.False);
                AssertStationary(p, first, a, sa);
                AssertStationary(p, second, b, sb);
                Near(_platform.ActualDelta, Vector3.zero);
                Near(_platform.Velocity, Vector3.zero);
            });
        }

        [UnityTest]
        public IEnumerator DescendingRiderRejectsBottomSolidAndDiagonalSideWall()
        {
            var rider = CreateRider();
            yield return Fixed(() =>
            {
                Vector3 p = _platform.transform.position, c = rider.Controller.transform.position;
                float s = rider.Follower.S;
                var bottom = Obstacle(new Vector3(10, .1f, 0), new Vector3(1, .1f, 1));
                // 只忽略平台与底部实体，确保拒绝来自乘员胶囊下扫，而非平台自身 BoxCast。
                Physics.IgnoreCollision(_platform.Collider, bottom, true);
                Assert.That(Physics.GetIgnoreCollision(rider.Controller, bottom), Is.False);
                Assert.That(_platform.TryPrepareMove(Vector3.down * .6f, .02f), Is.False);
                Assert.That(_platform.CommitPreparedMove(), Is.False);
                AssertStationary(p, rider, c, s);
                bottom.enabled = false;
                // 墙底高于平台顶面，只有下降兼横移的乘员会碰到墙。
                Obstacle(new Vector3(11, 1.8f, 0), new Vector3(.1f, 2, 1));
                Assert.That(_platform.TryPrepareMove(new Vector3(.9f, -.4f, 0), .02f), Is.False);
                Assert.That(_platform.CommitPreparedMove(), Is.False);
                Assert.That(_platform.HasPreparedMove, Is.False);
                AssertStationary(p, rider, c, s);
            });
        }

        [UnityTest]
        public IEnumerator EndpointTangentialDepartureClampsRiderAndSafelyClearsSupport()
        {
            _platform.transform.position = _path.Evaluate(_path.Length);
            _platform.Collider.size = new Vector3(1, 1, 2);
            Physics.SyncTransforms();
            var rider = CreateRider(_path.Length);
            yield return Fixed(() =>
            {
                Vector3 p = _platform.transform.position, c = rider.Controller.transform.position;
                float s = rider.Follower.S;
                // 水平移出顶面不侵入胶囊，现有合同是允许平台离开并安全解除，而不是硬拒绝。
                Assert.That(_platform.TryPrepareMove(Vector3.right * 2, .02f), Is.True);
                Near(_platform.transform.position, p);
                Near(rider.Controller.transform.position, c);
                Assert.That(_platform.CommitPreparedMove(), Is.True);
                Near(_platform.CurrentWorldPosition, p + Vector3.right * 2, "端点提交快照");
                Near(_platform.ActualDelta, Vector3.right * 2, "端点实际位移");
                Near(rider.Controller.transform.position, c);
                Assert.That(rider.Follower.S, Is.EqualTo(s).Within(Tolerance));
                Assert.That(rider.Follower.Path, Is.SameAs(_path));
                Assert.That(rider.Passenger.Support, Is.Null);
                Assert.That(rider.Motor.GroundSupportCollider, Is.Null);
                // 即时解除仍是提交合同，不能等同步后补一次 Probe 来掩盖陈旧支撑。
                Assert.That(Physics.GetIgnoreCollision(rider.Controller, _platform.Collider), Is.False);
            });
            Near(_platform.transform.position, _platform.CurrentWorldPosition, "端点物理同步后平台位置");
            Assert.That(_platform.Collider.bounds.Intersects(rider.Controller.bounds), Is.False);
            Assert.That(rider.Passenger.Support, Is.Null);
            Assert.That(rider.Motor.GroundSupportCollider, Is.Null);
        }

        [UnityTest]
        public IEnumerator LatePlatformObstacleConsumesOnceAndNeverLeavesQueuedCarry()
        {
            var rider = CreateRider();
            Vector3 p = _platform.transform.position, c = rider.Controller.transform.position;
            float s = rider.Follower.S;
            ulong sequence = _platform.StepSequence;
            BoxCollider late = null;
            yield return Fixed(() =>
            {
                Assert.That(_platform.TryPrepareMove(Vector3.right * .6f, .02f), Is.True);
                // 障碍位于平台前缘，只阻挡平台；提交必须重查真实物理世界。
                late = Obstacle(new Vector3(13.3f, 0, 0), new Vector3(.1f, .5f, 1));
                Assert.That(_platform.CommitPreparedMove(), Is.False);
                Assert.That(_platform.StepSequence, Is.EqualTo(sequence + 1));
                Assert.That(_platform.HasPreparedMove, Is.False);
                Assert.That(_platform.CommitPreparedMove(), Is.False);
                Assert.That(_platform.StepSequence, Is.EqualTo(sequence + 1));
                AssertStationary(p, rider, c, s);
                Near(_platform.ActualDelta, Vector3.zero);
                Near(_platform.Velocity, Vector3.zero);
                late.enabled = false;
            });
            yield return Fixed(() =>
            {
                // 下一固定步移除障碍也不能复活已消耗的请求。
                Assert.That(_platform.CommitPreparedMove(), Is.False);
                Assert.That(_platform.StepSequence, Is.EqualTo(sequence + 1));
                Assert.That(_platform.HasPreparedMove, Is.False);
                AssertStationary(p, rider, c, s);
                Near(_platform.ActualDelta, Vector3.zero);
                Near(_platform.Velocity, Vector3.zero);
                Assert.That(_platform.TryPrepareMove(Vector3.right * .25f, .02f), Is.True);
                Assert.That(_platform.CommitPreparedMove(), Is.True);
                Assert.That(_platform.StepSequence, Is.EqualTo(sequence + 2));
                Near(_platform.CurrentWorldPosition, p + Vector3.right * .25f, "恢复提交快照");
                Near(_platform.ActualDelta, Vector3.right * .25f, "恢复实际位移");
                Near(rider.Controller.transform.position, c + Vector3.right * .25f);
                Assert.That(_platform.HasPreparedMove, Is.False);
            });
            Near(_platform.transform.position, p + Vector3.right * .25f, "恢复物理同步后平台位置");
        }
    }
}
