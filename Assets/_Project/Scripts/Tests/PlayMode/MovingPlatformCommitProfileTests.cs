using System;
using System.Collections;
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
    /// 真实FixedUpdate同步CPU范围：全部准备、全部提交（含承载）、全部自身运动与支撑清理。
    /// 不包含渲染或整帧物理解算；测试规模不代表生产上限。
    /// </summary>
    public sealed class MovingPlatformCommitProfileTests
    {
        private GameObject _root;
        private MovingPlatformCommitProfileFixedStep _driver;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("MovingPlatformCommitProfileTests");
            _root.transform.position = new Vector3(7000, 700, 7000);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_driver)
            {
                _driver.enabled = false;
                if (_driver.Platforms != null)
                    for (int i = 0; i < _driver.Platforms.Length; i++)
                        if (_driver.Platforms[i]) _driver.Platforms[i].CancelPreparedMove();
                if (_driver.Riders != null)
                    for (int i = 0; i < _driver.Riders.Length; i++)
                        if (_driver.Riders[i] != null)
                        {
                            _driver.Riders[i].Passenger.EndPlatformStep();
                            _driver.Riders[i].Motor.Dispose();
                        }
            }
            if (_root) UnityEngine.Object.Destroy(_root);
            yield return null;
        }

        private void Build(int platformCount, int ridersPerPlatform)
        {
            _driver = _root.AddComponent<MovingPlatformCommitProfileFixedStep>();
            _driver.enabled = false;
            _driver.Initialize(platformCount, ridersPerPlatform);
            for (int p = 0; p < platformCount; p++)
            {
                var group = new GameObject("PlatformGroup_" + p);
                group.transform.SetParent(_root.transform, false);
                group.transform.localPosition = Vector3.forward * (p * 20f);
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
                platformObject.transform.localPosition = Vector3.right * 10;
                platformObject.AddComponent<BoxCollider>().size = new Vector3(6, 1, 2);
                var platform = platformObject.AddComponent<MovingPlatform>();
                _driver.Platforms[p] = platform;
                for (int r = 0; r < ridersPerPlatform; r++)
                {
                    // 两乘员间距2米，严格大于胶囊0.6米直径。
                    float s = ridersPerPlatform == 1 ? 10f : 9f + r * 2f;
                    var go = new GameObject("Rider_" + r);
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
                    var passenger = go.AddComponent<PlatformPassenger>();
                    _driver.Riders[p * ridersPerPlatform + r] = new MovingPlatformCommitProfileFixedStep.Rider
                    {
                        Controller = controller, Follower = follower, Motor = motor, Passenger = passenger,
                        Platform = platform
                    };
                    passenger.Bind(motor);
                    passenger.CarryAllowed = true;
                    Physics.SyncTransforms();
                    Assert.That(motor.Move(new PathMotionRequest(0, -.1f), Time.fixedDeltaTime).Grounded, Is.True);
                    Assert.That(motor.GroundSupportCollider, Is.SameAs(platform.Collider));
                    passenger.RefreshSupport();
                    passenger.EndPlatformStep();
                    Assert.That(passenger.Support, Is.SameAs(platform));
                }
            }
            // 测量接口先预热；首次回调仍可能含JIT/运行时首次开销，不能归因于组件。
            Stopwatch.GetTimestamp();
            GC.GetAllocatedBytesForCurrentThread();
            _driver.enabled = true;
        }

        [UnityTest]
        public IEnumerator OnePlatformOneRider_SynchronousCommitCpuAndAllocation()
        {
            return Sample(1, 1);
        }

        [UnityTest]
        public IEnumerator FourPlatformsTwoRidersEach_SynchronousCommitCpuAndAllocation()
        {
            return Sample(4, 2);
        }

        [UnityTest]
        public IEnumerator SixteenPlatformsTwoRidersEach_SynchronousCommitCpuAndAllocation()
        {
            return Sample(16, 2);
        }

        private IEnumerator Sample(int platformCount, int ridersPerPlatform)
        {
            Build(platformCount, ridersPerPlatform);
            var wait = new WaitForFixedUpdate();
            while (_driver.CompletedTicks < MovingPlatformCommitProfileFixedStep.TotalTicks)
                yield return wait;

            // 断言、格式化、排序和位置/序号验证全部位于采样外，包括十步实际预热验证。
            for (int tick = 0; tick < MovingPlatformCommitProfileFixedStep.TotalTicks; tick++)
            {
                Assert.That(_driver.InFixedStep[tick], Is.True);
                for (int p = 0; p < platformCount; p++)
                {
                    int index = tick * platformCount + p;
                    var record = _driver.PlatformRecords[index];
                    Assert.That(record.PreparedBefore, Is.False, "The -100 automatic callback must have no queued request.");
                    Assert.That(record.Prepared, Is.True, "Every platform must prepare successfully.");
                    Assert.That(record.Committed, Is.True, "Every platform must really commit.");
                    Assert.That(record.PreparedAfter, Is.False);
                    Assert.That(record.SequenceAfter, Is.EqualTo(record.SequenceBefore + 1));
                    Assert.That(Vector3.Distance(record.After - record.Before, _driver.Deltas[tick]), Is.LessThan(.003f));
                    Assert.That(Vector3.Distance(record.ActualDelta, _driver.Deltas[tick]), Is.LessThan(.003f));
                }
                for (int r = 0; r < _driver.Riders.Length; r++)
                {
                    var record = _driver.RiderRecords[tick * _driver.Riders.Length + r];
                    Assert.That(record.Grounded, Is.True, "Own Move must renew actual grounding every tick.");
                    Assert.That(record.Supported, Is.True);
                    Assert.That(record.IgnoredSupport, Is.False);
                    Assert.That(Vector3.Distance(record.CarryDelta, _driver.Deltas[tick]), Is.LessThan(.003f),
                        "Actual carry, not merely a consumed request, is required for every rider every tick.");
                    Assert.That(Vector3.Distance(record.After - record.Before, _driver.Deltas[tick]), Is.LessThan(.003f));
                    Assert.That(record.DistanceAfter - record.DistanceBefore,
                        Is.EqualTo(_driver.Deltas[tick].x).Within(.003f));
                }
            }

            // 返回固定步协程后额外验证同步后的Transform；步内优先读取刚体位置快照。
            for (int p = 0; p < platformCount; p++)
            {
                int last = (MovingPlatformCommitProfileFixedStep.TotalTicks - 1) * platformCount + p;
                Assert.That(Vector3.Distance(_driver.Platforms[p].transform.position,
                    _driver.PlatformRecords[last].After), Is.LessThan(.003f));
            }

            var milliseconds = new double[MovingPlatformCommitProfileFixedStep.SampleTicks];
            long totalAllocated = 0;
            double totalMs = 0;
            for (int sample = 0; sample < milliseconds.Length; sample++)
            {
                int tick = MovingPlatformCommitProfileFixedStep.WarmupTicks + sample;
                double ms = _driver.ElapsedTicks[tick] * 1000d / Stopwatch.Frequency;
                milliseconds[sample] = ms;
                totalMs += ms;
                totalAllocated += _driver.AllocatedBytes[tick];
            }
            Array.Sort(milliseconds);
            double p95 = milliseconds[(int)Math.Ceiling(milliseconds.Length * .95d) - 1];
            double max = milliseconds[milliseconds.Length - 1];
            TestContext.WriteLine(
                "Synchronous fixed-step CPU complete CALL SCOPE ONLY (NOT rendering/physics solver/whole frame; " +
                "NOT production budget/limit): platforms={0}, riders/platform={1}, CC={2}, " +
                "prewarmTicks={3}, sampleTicks={4}, avgMs={5:F6}, p95Ms={6:F6}, maxMs={7:F6}, " +
                "allocatedSampleTotalBytes={8}, allocatedBytesPerStep={9:F3}. " +
                "Includes all prepare + all commit/revalidation/rider carry + all own Move(ds=0,dy=-.01) " +
                "+ RefreshSupport/EndPlatformStep, including registry scans and synchronous physics queries/SyncTransforms.",
                platformCount, ridersPerPlatform, _driver.Riders.Length,
                MovingPlatformCommitProfileFixedStep.WarmupTicks, milliseconds.Length,
                totalMs / milliseconds.Length, p95, max, totalAllocated, (double)totalAllocated / milliseconds.Length);
            TestContext.WriteLine(
                "First prewarm callback observation (separate, not component first-allocation attribution; " +
                "may include JIT/runtime/instrumentation first-use): ms={0:F6}, threadAllocatedBytes={1}. " +
                "Fixture construction/registrations are outside this observation.",
                _driver.ElapsedTicks[0] * 1000d / Stopwatch.Frequency, _driver.AllocatedBytes[0]);
            for (int sample = 0; sample < milliseconds.Length; sample++)
            {
                int tick = MovingPlatformCommitProfileFixedStep.WarmupTicks + sample;
                Assert.That(_driver.AllocatedBytes[tick], Is.EqualTo(0L),
                    "Investigate measured warmed core allocations; do not relax this assertion.");
                Assert.That(milliseconds[sample], Is.LessThanOrEqualTo(5000d),
                    "5 seconds per synchronous sample is only an explosion guard, NOT a production performance budget.");
            }
            Assert.That(totalAllocated, Is.EqualTo(0L));
        }
    }

    /// <summary>
    /// 唯一测试辅助组件：平台-100时尚无请求，随后-50在同一真实固定步准备并提交。
    /// 核心范围不手动调用生命周期、不创建委托、不yield、不执行断言或日志。
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class MovingPlatformCommitProfileFixedStep : MonoBehaviour
    {
        public const int WarmupTicks = 10;
        public const int SampleTicks = 30;
        public const int TotalTicks = WarmupTicks + SampleTicks;

        public sealed class Rider
        {
            public CharacterController Controller;
            public PathFollower Follower;
            public PlatformPassenger Passenger;
            public CharacterControllerMotor Motor;
            public MovingPlatform Platform;
        }

        public struct PlatformRecord
        {
            public Vector3 Before, After, ActualDelta;
            public ulong SequenceBefore, SequenceAfter;
            public bool PreparedBefore, Prepared, Committed, PreparedAfter;
        }

        public struct RiderRecord
        {
            public Vector3 Before, After, CarryDelta;
            public float DistanceBefore, DistanceAfter;
            public bool Grounded, Supported, IgnoredSupport;
        }

        public MovingPlatform[] Platforms;
        public Rider[] Riders;
        public PlatformRecord[] PlatformRecords;
        public RiderRecord[] RiderRecords;
        public Vector3[] Deltas;
        public long[] ElapsedTicks;
        public long[] AllocatedBytes;
        public bool[] InFixedStep;
        public int CompletedTicks { get; private set; }
        private PathMotionRequest _ownMotion;

        public void Initialize(int platforms, int ridersPerPlatform)
        {
            Platforms = new MovingPlatform[platforms];
            Riders = new Rider[platforms * ridersPerPlatform];
            PlatformRecords = new PlatformRecord[TotalTicks * Platforms.Length];
            RiderRecords = new RiderRecord[TotalTicks * Riders.Length];
            Deltas = new Vector3[TotalTicks];
            ElapsedTicks = new long[TotalTicks];
            AllocatedBytes = new long[TotalTicks];
            InFixedStep = new bool[TotalTicks];
            _ownMotion = new PathMotionRequest(0, -.01f);
            for (int tick = 0; tick < TotalTicks; tick++)
                Deltas[tick] = Vector3.right * ((tick & 1) == 0 ? .01f : -.01f);
        }

        private void FixedUpdate()
        {
            if (Platforms == null || CompletedTicks >= TotalTicks) return;
            int tick = CompletedTicks;
            int platformOffset = tick * Platforms.Length;
            int riderOffset = tick * Riders.Length;
            InFixedStep[tick] = Time.inFixedTimeStep;
            for (int p = 0; p < Platforms.Length; p++)
            {
                PlatformRecords[platformOffset + p].Before = Platforms[p].transform.position;
                PlatformRecords[platformOffset + p].SequenceBefore = Platforms[p].StepSequence;
                PlatformRecords[platformOffset + p].PreparedBefore = Platforms[p].HasPreparedMove;
            }
            for (int r = 0; r < Riders.Length; r++)
            {
                RiderRecords[riderOffset + r].Before = Riders[r].Controller.transform.position;
                RiderRecords[riderOffset + r].DistanceBefore = Riders[r].Follower.S;
            }
            Vector3 delta = Deltas[tick];
            float dt = Time.fixedDeltaTime;

            // 仅同步核心计入采样：缓存值类型请求及预分配数组，无闭包、装箱或观察快照。
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            for (int p = 0; p < Platforms.Length; p++)
                PlatformRecords[platformOffset + p].Prepared = Platforms[p].TryPrepareMove(delta, dt);
            for (int p = 0; p < Platforms.Length; p++)
                PlatformRecords[platformOffset + p].Committed = Platforms[p].CommitPreparedMove();
            for (int r = 0; r < Riders.Length; r++)
            {
                RiderRecords[riderOffset + r].Grounded = Riders[r].Motor.Move(_ownMotion, dt).Grounded;
                Riders[r].Passenger.RefreshSupport();
                Riders[r].Passenger.EndPlatformStep();
            }
            long end = Stopwatch.GetTimestamp();
            long bytesAfter = GC.GetAllocatedBytesForCurrentThread();

            ElapsedTicks[tick] = end - start;
            AllocatedBytes[tick] = bytesAfter - bytesBefore;
            for (int p = 0; p < Platforms.Length; p++)
            {
                PlatformRecords[platformOffset + p].After = Platforms[p].CurrentWorldPosition;
                PlatformRecords[platformOffset + p].SequenceAfter = Platforms[p].StepSequence;
                PlatformRecords[platformOffset + p].ActualDelta = Platforms[p].ActualDelta;
                PlatformRecords[platformOffset + p].PreparedAfter = Platforms[p].HasPreparedMove;
            }
            for (int r = 0; r < Riders.Length; r++)
            {
                RiderRecords[riderOffset + r].After = Riders[r].Controller.transform.position;
                RiderRecords[riderOffset + r].DistanceAfter = Riders[r].Follower.S;
                RiderRecords[riderOffset + r].CarryDelta = Riders[r].Passenger.ActualCarryDelta;
                RiderRecords[riderOffset + r].Supported = Riders[r].Passenger.Support == Riders[r].Platform;
                RiderRecords[riderOffset + r].IgnoredSupport = Physics.GetIgnoreCollision(
                    Riders[r].Controller, Riders[r].Platform.Collider);
            }
            CompletedTicks++;
            if (CompletedTicks == TotalTicks) enabled = false;
        }
    }
}
