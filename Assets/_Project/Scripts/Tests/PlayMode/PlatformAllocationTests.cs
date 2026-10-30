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
    /// <summary>
    /// 真实普通平台与乘员的预热后同步 prepare 分配回归。
    /// 只计 TryPrepareMove/cancel，不代表完整固定帧或实际 carry 提交的 profiler 零分配。
    /// </summary>
    public sealed class PlatformAllocationTests
    {
        private const int WarmupSteps = 20;
        private const int PrepareCalls = 100;
        private GameObject _root;
        private GameplayPath _path;
        private MovingPlatform _platform;
        private readonly List<CharacterControllerMotor> _motors = new List<CharacterControllerMotor>();

        private sealed class Rider
        {
            public CharacterController Controller;
            public PathFollower Follower;
            public PlatformPassenger Passenger;
        }

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("PlatformAllocationTests");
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

        private Rider CreateRider(float s)
        {
            var go = new GameObject("Rider");
            go.transform.SetParent(_root.transform, false);
            go.transform.position = _path.Evaluate(s) + Vector3.up * .52f;
            var controller = go.AddComponent<CharacterController>();
            controller.height = 2;
            controller.radius = .3f;
            controller.center = Vector3.up;
            controller.skinWidth = .01f;
            controller.stepOffset = 0;
            controller.minMoveDistance = 0;
            var follower = go.AddComponent<PathFollower>();
            follower.Initialize(_path, s);
            var motor = new CharacterControllerMotor(controller, follower, PlayerMotionConfig.Default);
            _motors.Add(motor);
            var passenger = go.AddComponent<PlatformPassenger>();
            passenger.Bind(motor);
            passenger.CarryAllowed = true;
            Physics.SyncTransforms();
            Assert.That(motor.Move(new PathMotionRequest(0, -.1f), .02f).Grounded, Is.True,
                "分配测试必须使用真实接地乘员，不能退化为空平台预检。");
            Assert.That(motor.GroundSupportCollider, Is.SameAs(_platform.Collider));
            passenger.RefreshSupport();
            Assert.That(passenger.Support, Is.SameAs(_platform));
            return new Rider { Controller = controller, Follower = follower, Passenger = passenger };
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_platform) _platform.CancelPreparedMove();
            foreach (var motor in _motors) motor.Dispose();
            _motors.Clear();
            if (_root) UnityEngine.Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator WarmedReciprocalCarry_TryPrepareMoveOnly_HasNoManagedAllocations()
        {
            // 两名真实乘员也覆盖可复用 rider 列表的排序路径。
            var riders = new[] { CreateRider(9), CreateRider(11) };
            var fixedUpdate = new WaitForFixedUpdate();
            float dt = Time.fixedDeltaTime;
            yield return fixedUpdate;

            // 初始 Dictionary/List 容量、物理绑定和正反方向路径均在采样前预热。
            // 不在协程里手动 commit；请求始终交给 MovingPlatform.FixedUpdate 提交。
            for (int step = 0; step < WarmupSteps; step++)
            {
                Vector3 delta = Vector3.right * ((step & 1) == 0 ? .01f : -.01f);
                Vector3 platformBefore = _platform.transform.position;
                var positionsBefore = new Vector3[riders.Length];
                var distancesBefore = new float[riders.Length];
                for (int i = 0; i < riders.Length; i++)
                {
                    positionsBefore[i] = riders[i].Controller.transform.position;
                    distancesBefore[i] = riders[i].Follower.S;
                }
                ulong sequenceBefore = _platform.StepSequence;
                Assert.That(_platform.TryPrepareMove(delta, dt), Is.True);
                yield return fixedUpdate;
                Assert.That(_platform.StepSequence, Is.EqualTo(sequenceBefore + 1));
                Assert.That(_platform.HasPreparedMove, Is.False);
                Assert.That(Vector3.Distance(_platform.transform.position, platformBefore + delta), Is.LessThan(.003f));
                for (int i = 0; i < riders.Length; i++)
                {
                    Assert.That(Vector3.Distance(riders[i].Controller.transform.position, positionsBefore[i] + delta),
                        Is.LessThan(.003f), "预热必须实际往复承载，而非只消耗失败请求。");
                    Assert.That(riders[i].Follower.S - distancesBefore[i], Is.EqualTo(delta.x).Within(.003f));
                    Assert.That(riders[i].Passenger.Support, Is.SameAs(_platform));
                    Assert.That(Physics.GetIgnoreCollision(riders[i].Controller, _platform.Collider), Is.False);
                }
            }

            Vector3 platformPosition = _platform.transform.position;
            Vector3 firstPosition = riders[0].Controller.transform.position;
            Vector3 secondPosition = riders[1].Controller.transform.position;
            float firstS = riders[0].Follower.S;
            float secondS = riders[1].Follower.S;
            ulong sequence = _platform.StepSequence;
            bool allPrepared = true;
            GC.GetAllocatedBytesForCurrentThread(); // 计数 API 自身也先调用一次。

            // 采样严格局限在这个同步循环：无 yield、断言、委托或实际移动。
            // 每次取消，避免任何请求泄漏至后续固定步；不把 test runner 帧分配算进来。
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int call = 0; call < PrepareCalls; call++)
            {
                Vector3 delta = Vector3.right * ((call & 1) == 0 ? .01f : -.01f);
                allPrepared &= _platform.TryPrepareMove(delta, dt);
                _platform.CancelPreparedMove();
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.That(allPrepared, Is.True, "100 次正反向预检都必须走成功的乘员路径。");
            Assert.That(allocated, Is.LessThanOrEqualTo(0L),
                "只度量预热后的同步 TryPrepareMove/cancel，不声称完整帧或 carry 提交零分配。");
            Assert.That(_platform.HasPreparedMove, Is.False);
            Assert.That(_platform.StepSequence, Is.EqualTo(sequence));
            Assert.That(_platform.transform.position, Is.EqualTo(platformPosition));
            Assert.That(riders[0].Controller.transform.position, Is.EqualTo(firstPosition));
            Assert.That(riders[1].Controller.transform.position, Is.EqualTo(secondPosition));
            Assert.That(riders[0].Follower.S, Is.EqualTo(firstS));
            Assert.That(riders[1].Follower.S, Is.EqualTo(secondS));
        }
    }
}
