using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>
    /// 小规模真实支撑场景的预检 ONLY 采样，不度量完整固定帧或 carry commit。
    /// 这些公开测试规模不是实际生产平台/乘员上限（not actual production limit）。
    /// </summary>
    public sealed class MovingPlatformScaleTests
    {
        private const int WarmupSteps = 10;
        private const int SampleIterations = 100;
        private GameObject _root;
        private PlatformFixture[] _platforms;
        private readonly List<CharacterControllerMotor> _motors = new List<CharacterControllerMotor>();

        private sealed class Rider
        {
            public CharacterController Controller;
            public PathFollower Follower;
            public PlatformPassenger Passenger;
            public Vector3 PositionBefore;
            public float DistanceBefore;
        }

        private sealed class PlatformFixture
        {
            public MovingPlatform Platform;
            public Rider[] Riders;
            public Vector3 PositionBefore;
            public ulong SequenceBefore;
        }

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("MovingPlatformScaleTests");
            _root.transform.position = new Vector3(7000, 700, 7000);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_platforms != null)
                foreach (var fixture in _platforms)
                    if (fixture != null && fixture.Platform) fixture.Platform.CancelPreparedMove();
            foreach (var motor in _motors) motor.Dispose();
            _motors.Clear();
            _platforms = null;
            if (_root) UnityEngine.Object.Destroy(_root);
            yield return null;
        }

        private PlatformFixture CreatePlatform(int index, int ridersPerPlatform)
        {
            // 每个平台拥有独立的 30m 水平路径；相邻场景横向隔离 20m。
            var group = new GameObject("PlatformGroup_" + index);
            group.transform.SetParent(_root.transform, false);
            group.transform.localPosition = Vector3.forward * (index * 20f);
            var pathObject = new GameObject("Path");
            pathObject.transform.SetParent(group.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 30), TangentMode.Linear);
            container.Spline = spline;
            var path = pathObject.AddComponent<GameplayPath>();
            path.Rebuild();

            var platformObject = new GameObject("Platform");
            platformObject.transform.SetParent(group.transform, false);
            platformObject.transform.localPosition = Vector3.right * 1.5f;
            platformObject.AddComponent<BoxCollider>().size = new Vector3(6, 1, 2);
            var fixture = new PlatformFixture
            {
                Platform = platformObject.AddComponent<MovingPlatform>(),
                Riders = new Rider[ridersPerPlatform]
            };
            // 在构造乘员断言失败时也让 TearDown 能取消这个平台的请求。
            _platforms[index] = fixture;
            for (int i = 0; i < ridersPerPlatform; i++)
            {
                float s = i + 1;
                var go = new GameObject("Rider_" + i);
                go.transform.SetParent(group.transform, false);
                go.transform.position = path.Evaluate(s) + Vector3.up * .52f;
                var controller = go.AddComponent<CharacterController>();
                controller.height = 2;
                controller.radius = .3f;
                controller.center = Vector3.up;
                controller.skinWidth = .01f;
                controller.stepOffset = 0;
                controller.minMoveDistance = 0;
                var follower = go.AddComponent<PathFollower>();
                follower.Initialize(path, s);
                var motor = new CharacterControllerMotor(controller, follower, PlayerMotionConfig.Default);
                _motors.Add(motor);
                var passenger = go.AddComponent<PlatformPassenger>();
                passenger.Bind(motor);
                passenger.CarryAllowed = true;
                Physics.SyncTransforms();
                Assert.That(motor.Move(new PathMotionRequest(0, -.1f), .02f).Grounded, Is.True,
                    "规模测试必须使用真实接触支撑，不能退化为无乘员预检。");
                Assert.That(motor.GroundSupportCollider, Is.SameAs(fixture.Platform.Collider));
                passenger.RefreshSupport();
                Assert.That(passenger.Support, Is.SameAs(fixture.Platform));
                fixture.Riders[i] = new Rider
                {
                    Controller = controller, Follower = follower, Passenger = passenger
                };
            }
            return fixture;
        }

        private void CapturePositions()
        {
            foreach (var fixture in _platforms)
            {
                fixture.PositionBefore = fixture.Platform.transform.position;
                fixture.SequenceBefore = fixture.Platform.StepSequence;
                foreach (var rider in fixture.Riders)
                {
                    rider.PositionBefore = rider.Controller.transform.position;
                    rider.DistanceBefore = rider.Follower.S;
                }
            }
        }

        [UnityTest]
        public IEnumerator OnePlatformOneRider_PreflightOnlyScaleSample()
        {
            return Sample(1, 1);
        }

        [UnityTest]
        public IEnumerator FourPlatformsTwoRidersEach_PreflightOnlyScaleSample()
        {
            return Sample(4, 2);
        }

        [UnityTest]
        public IEnumerator SixteenPlatformsTwoRidersEach_PreflightOnlyScaleSample()
        {
            return Sample(16, 2);
        }

        private IEnumerator Sample(int platformCount, int ridersPerPlatform)
        {
            _platforms = new PlatformFixture[platformCount];
            for (int i = 0; i < platformCount; i++) CreatePlatform(i, ridersPerPlatform);
            var fixedUpdate = new WaitForFixedUpdate();
            float dt = Time.fixedDeltaTime;
            yield return fixedUpdate;

            // 每次先给全部平台排队，再等待真实 Unity 固定步，不手动调用 commit。
            // 正反向均预热，验证实际 carry 后才允许进入同步采样。
            for (int step = 0; step < WarmupSteps; step++)
            {
                Vector3 delta = Vector3.right * ((step & 1) == 0 ? .01f : -.01f);
                CapturePositions();
                foreach (var fixture in _platforms)
                    Assert.That(fixture.Platform.TryPrepareMove(delta, dt), Is.True);
                yield return fixedUpdate;
                foreach (var fixture in _platforms)
                {
                    Assert.That(fixture.Platform.StepSequence, Is.EqualTo(fixture.SequenceBefore + 1));
                    Assert.That(fixture.Platform.HasPreparedMove, Is.False);
                    Assert.That(Vector3.Distance(fixture.Platform.transform.position, fixture.PositionBefore + delta),
                        Is.LessThan(.003f));
                    foreach (var rider in fixture.Riders)
                    {
                        Assert.That(Vector3.Distance(rider.Controller.transform.position, rider.PositionBefore + delta),
                            Is.LessThan(.003f), "预热必须真实往复承载全部乘员。");
                        Assert.That(rider.Follower.S - rider.DistanceBefore, Is.EqualTo(delta.x).Within(.003f));
                        Assert.That(rider.Passenger.Support, Is.SameAs(fixture.Platform));
                        Assert.That(Physics.GetIgnoreCollision(rider.Controller, fixture.Platform.Collider), Is.False);
                    }
                }
            }

            CapturePositions();
            bool allPrepared = true;
            var stopwatch = new Stopwatch();
            stopwatch.Start();
            stopwatch.Stop();
            stopwatch.Reset();
            GC.GetAllocatedBytesForCurrentThread();

            // 仅同步 TryPrepareMove + Cancel：100 轮，每轮访问全部平台。
            // 这里无 yield、断言、日志、对象构造或实际提交；排除 runner 的帧分配。
            stopwatch.Start();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int iteration = 0; iteration < SampleIterations; iteration++)
            {
                Vector3 delta = Vector3.right * ((iteration & 1) == 0 ? .01f : -.01f);
                for (int i = 0; i < _platforms.Length; i++)
                {
                    var platform = _platforms[i].Platform;
                    allPrepared &= platform.TryPrepareMove(delta, dt);
                    platform.CancelPreparedMove();
                }
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            stopwatch.Stop();

            double elapsedMs = stopwatch.Elapsed.TotalMilliseconds;
            TestContext.WriteLine(
                "Preflight ONLY (TryPrepareMove + Cancel; NOT full frame/commit; not actual production limit): " +
                "platforms={0}, riders/platform={1}, warmupFixedTicks={2}, iterations={3}, requests={4}, " +
                "elapsedMs={5:F3}, ms/iteration(all platforms)={6:F6}, allocationBytes={7}, paircount={8}",
                platformCount, ridersPerPlatform, WarmupSteps, SampleIterations,
                platformCount * SampleIterations, elapsedMs, elapsedMs / SampleIterations, allocated,
                platformCount * ridersPerPlatform);
            Assert.That(allPrepared, Is.True, "采样中的每个平台、每次正反向预检均须成功。");
            Assert.That(allocated, Is.EqualTo(0L), "仅预热后同步预检零分配，不声称完整帧/commit 零分配。");
            Assert.That(elapsedMs, Is.LessThanOrEqualTo(5000d),
                "每个同步 sample 的 5 秒宽阈值只防爆炸，不是硬性能 budget 或生产规模上限。");
            foreach (var fixture in _platforms)
            {
                Assert.That(fixture.Platform.HasPreparedMove, Is.False);
                Assert.That(fixture.Platform.StepSequence, Is.EqualTo(fixture.SequenceBefore));
                Assert.That(fixture.Platform.transform.position, Is.EqualTo(fixture.PositionBefore));
                foreach (var rider in fixture.Riders)
                {
                    Assert.That(rider.Controller.transform.position, Is.EqualTo(rider.PositionBefore));
                    Assert.That(rider.Follower.S, Is.EqualTo(rider.DistanceBefore));
                    Assert.That(rider.Passenger.Support, Is.SameAs(fixture.Platform));
                }
            }
        }
    }
}
