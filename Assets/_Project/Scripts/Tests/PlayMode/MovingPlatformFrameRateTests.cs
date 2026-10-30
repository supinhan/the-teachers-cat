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
    // 自身步上下文必须在请求预检前发布，而不只是提交前。
    [DefaultExecutionOrder(-200)]
    public sealed class MovingPlatformFrameRatePreparer : MonoBehaviour
    {
        public MovingPlatformFrameRateActor Actor;

        private void FixedUpdate()
        {
            try { Prepare(); }
            catch (Exception error) { Actor.Fail(error); }
        }

        private void Prepare()
        {
            Actor.Passenger.CarryAllowed = true;
            Actor.Passenger.RefreshSupport();
            Actor.Passenger.PublishOwnStep(Time.fixedTime, Actor.transform.position,
                Actor.Follower.S, MovingPlatformFrameRateActor.OwnRequest, default, false);
            Assert.That(Actor.Passenger.TryGetOwnMotionEnvelope(out _), Is.True);
        }
    }

    [DefaultExecutionOrder(-150)]
    public sealed class MovingPlatformFrameRateDriver : MonoBehaviour
    {
        public MovingPlatform Platform;
        public MovingPlatformFrameRateActor Actor;
        public int Requests;

        private void FixedUpdate()
        {
            try { PrepareMove(); }
            catch (Exception error) { Actor.Fail(error); }
        }

        private void PrepareMove()
        {
            Assert.That(Platform.HasPreparedMove, Is.False, "Previous fixed tick must consume its request.");
            Assert.That(Platform.TryPrepareMove(Vector3.right * .01f, Time.fixedDeltaTime), Is.True);
            Requests++;
        }
    }

    // 平台在 -100 提交；这里由 Unity 真实回调，测试不手动调用。
    [DefaultExecutionOrder(0)]
    public sealed class MovingPlatformFrameRateActor : MonoBehaviour
    {
        public static readonly PathMotionRequest OwnRequest = new PathMotionRequest(.005f, -.03f);
        public CharacterControllerMotor Motor;
        public PathFollower Follower;
        public PlatformPassenger Passenger;
        public MovingPlatform Platform;
        public MovingPlatformFrameRatePreparer Preparer;
        public MovingPlatformFrameRateDriver Driver;
        public int Budget;
        public int Ticks;
        public int CarryCount;
        public Vector3 CarryTotal;
        public Vector3 OwnTotal;
        public float OwnDeltaS;
        public readonly Dictionary<int, int> FixedCallbacksByRenderFrame = new Dictionary<int, int>();
        public event Action<MotorResult> OwnStepCompleted;
        public Exception Error;

        public void Fail(Exception error)
        {
            if (Error == null) Error = error;
            Driver.enabled = false;
            Preparer.enabled = false;
            Platform.CancelPreparedMove();
            Passenger.EndPlatformStep();
            enabled = false;
        }

        private void FixedUpdate()
        {
            try { ExecuteOwnStep(); }
            catch (Exception error) { Fail(error); }
        }

        private void ExecuteOwnStep()
        {
            Assert.That(Ticks, Is.LessThan(Budget));
            int frame = Time.frameCount;
            FixedCallbacksByRenderFrame.TryGetValue(frame, out int count);
            FixedCallbacksByRenderFrame[frame] = count + 1;
            Assert.That(Platform.StepSequence, Is.EqualTo((ulong)(Ticks + 1)),
                "Exactly one request must be consumed before each own move.");
            Assert.That(Platform.HasPreparedMove, Is.False);
            Vector3 carry = Passenger.ActualCarryDelta;
            Assert.That(carry.x, Is.EqualTo(.01f).Within(.003f));
            CarryTotal += carry;
            if (Passenger.MovedThisFixedStep) CarryCount++;
            Vector3 before = transform.position;
            try
            {
                MotorResult own = Motor.Move(OwnRequest, Time.fixedDeltaTime);
                OwnTotal += transform.position - before;
                OwnDeltaS += own.ActualDeltaS;
                Assert.That(own.ActualDeltaS, Is.EqualTo(.005f).Within(.003f),
                    "Own movement result must not include platform carry.");
                Assert.That(own.Grounded, Is.True);
                Assert.That(own.WallContactEpoch, Is.Zero);
                Passenger.RefreshSupport();
                Assert.That(Passenger.Support, Is.SameAs(Platform));
                OwnStepCompleted?.Invoke(own);
            }
            finally { Passenger.EndPlatformStep(); }
            Ticks++;
            if (Ticks == Budget)
            {
                // 在第 N 个固定步内停止，不能等渲染协程恢复：低帧率下
                // 同一渲染帧可能仍排有后续固定步。
                Driver.enabled = false;
                Preparer.enabled = false;
                enabled = false;
            }
        }
    }

    public sealed class MovingPlatformFrameRateTests
    {
        private const int TickBudget = 64;
        private const float Tolerance = .003f;
        private GameObject _root;
        private CharacterControllerMotor _motor;
        private float _captureDeltaTime;
        private float _fixedDeltaTime;
        private float _maximumDeltaTime;
        private int _vSync;
        private int _targetFrameRate;

        private sealed class Result
        {
            public Vector3 PlatformDelta, RiderDelta, CarryTotal, OwnTotal;
            public float DeltaS, OwnDeltaS;
            public ulong Sequence;
            public int Ticks, Requests, CarryCount, EventCount, ZeroStepFrames, MultiStepFrames;
        }

        [SetUp]
        public void SetUp()
        {
            _captureDeltaTime = Time.captureDeltaTime;
            _fixedDeltaTime = Time.fixedDeltaTime;
            _maximumDeltaTime = Time.maximumDeltaTime;
            _vSync = QualitySettings.vSyncCount;
            _targetFrameRate = Application.targetFrameRate;
        }

        private void RestoreTime()
        {
            Time.captureDeltaTime = _captureDeltaTime;
            Time.fixedDeltaTime = _fixedDeltaTime;
            Time.maximumDeltaTime = _maximumDeltaTime;
            QualitySettings.vSyncCount = _vSync;
            Application.targetFrameRate = _targetFrameRate;
        }

        private void CleanupRig()
        {
            if (_root) _root.SetActive(false);
            _motor?.Dispose();
            _motor = null;
            if (_root) UnityEngine.Object.Destroy(_root);
            _root = null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            // 初始化、断言或协程释放中断场景时也恢复全局状态。
            try { CleanupRig(); }
            finally { RestoreTime(); }
            yield return null;
        }

        private GameObject Child(string name, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = localPosition;
            return go;
        }

        private MovingPlatformFrameRateActor CreateRig()
        {
            _root = new GameObject("MovingPlatformFrameRateTests");
            // 远离已加载场景，同时控制 X 坐标大小以支持毫米级断言。
            _root.transform.position = new Vector3(1000, 400, 15000);
            var pathObject = Child("Path", Vector3.zero);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 30), TangentMode.Linear);
            container.Spline = spline;
            var path = pathObject.AddComponent<GameplayPath>();
            path.Rebuild();

            var platformObject = Child("Platform", Vector3.right * 10);
            platformObject.AddComponent<BoxCollider>().size = new Vector3(8, 1, 4);
            var platform = platformObject.AddComponent<MovingPlatform>();
            var riderObject = Child("Rider", new Vector3(10, .52f, 0));
            var cc = riderObject.AddComponent<CharacterController>();
            cc.height = 2; cc.radius = .3f; cc.center = Vector3.up;
            cc.skinWidth = .01f; cc.stepOffset = 0; cc.minMoveDistance = 0;
            var follower = riderObject.AddComponent<PathFollower>();
            follower.Initialize(path, 10);
            _motor = new CharacterControllerMotor(cc, follower, PlayerMotionConfig.Default);
            var passenger = riderObject.AddComponent<PlatformPassenger>();
            passenger.Bind(_motor);
            passenger.CarryAllowed = true;
            Physics.SyncTransforms();
            // 初始接地属于夹具装配，不计入测量的固定步。
            Assert.That(_motor.Move(new PathMotionRequest(0, -.1f), .02f).Grounded, Is.True);
            passenger.RefreshSupport();
            Assert.That(passenger.Support, Is.SameAs(platform));

            var actor = riderObject.AddComponent<MovingPlatformFrameRateActor>();
            var preparer = riderObject.AddComponent<MovingPlatformFrameRatePreparer>();
            var driver = platformObject.AddComponent<MovingPlatformFrameRateDriver>();
            actor.enabled = preparer.enabled = driver.enabled = false;
            actor.Motor = _motor;
            actor.Follower = follower;
            actor.Passenger = passenger;
            actor.Platform = platform;
            actor.Preparer = preparer;
            actor.Driver = driver;
            actor.Budget = TickBudget;
            preparer.Actor = actor;
            driver.Platform = platform;
            driver.Actor = actor;
            return actor;
        }

        private IEnumerator RunSchedule(float renderDelta, Result result)
        {
            try
            {
                // 修改全局时间前先进入测试运行器的正常渲染循环。
                yield return null;
                Time.captureDeltaTime = renderDelta;
                Time.fixedDeltaTime = .02f;
                Time.maximumDeltaTime = .32f; // 避免截断 .08 渲染帧中的四个固定步。
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1; // 明确不依靠此设置制造被测调度。
                // 启用测量前等待捕获时间设置生效。
                yield return null;
                yield return null;
                var actor = CreateRig();
                Vector3 platformStart = actor.Platform.transform.position;
                Vector3 riderStart = actor.transform.position;
                float startS = actor.Follower.S;
                actor.OwnStepCompleted += own =>
                {
                    result.EventCount++;
                    Assert.That(own.Grounded, Is.True);
                    Assert.That(own.SideHit || own.CeilingHit || own.WallContact, Is.False);
                };
                actor.Preparer.enabled = actor.Driver.enabled = actor.enabled = true;
                int frames = 0;
                while (actor.Ticks < TickBudget && actor.Error == null && frames < 512)
                {
                    int previousTicks = actor.Ticks;
                    int previousFrame = Time.frameCount;
                    // 真实渲染帧驱动：由 Unity 自行安排零个、一个或多个固定回调。
                    yield return null;
                    frames++;
                    Assert.That(Time.frameCount, Is.GreaterThan(previousFrame));
                    int callbacks = actor.Ticks - previousTicks;
                    // 零步证据排除首个和末个区间：
                    // 不能把尚未启动或已经禁用的辅助组件伪作高帧率零步证据。
                    if (previousTicks > 0 && actor.Ticks < TickBudget && callbacks == 0)
                        result.ZeroStepFrames++;
                }
                if (actor.Error != null) throw actor.Error;
                Assert.That(actor.Ticks, Is.EqualTo(TickBudget),
                    "Unity did not schedule the required fixed ticks under captureDeltaTime=" + renderDelta);
                int histogramTotal = 0;
                foreach (int callbacks in actor.FixedCallbacksByRenderFrame.Values)
                {
                    histogramTotal += callbacks;
                    if (callbacks > 1) result.MultiStepFrames++;
                }
                Assert.That(histogramTotal, Is.EqualTo(TickBudget));
                Assert.That(actor.enabled || actor.Driver.enabled || actor.Preparer.enabled, Is.False);
                result.PlatformDelta = actor.Platform.transform.position - platformStart;
                result.RiderDelta = actor.transform.position - riderStart;
                result.DeltaS = actor.Follower.S - startS;
                result.OwnDeltaS = actor.OwnDeltaS;
                result.CarryTotal = actor.CarryTotal;
                result.OwnTotal = actor.OwnTotal;
                result.Sequence = actor.Platform.StepSequence;
                result.Ticks = actor.Ticks;
                result.Requests = actor.Driver.Requests;
                result.CarryCount = actor.CarryCount;
                Assert.That(actor.Platform.HasPreparedMove, Is.False);
                // 后续排队的固定步和渲染帧不能扩大 N 步预算。
                yield return null;
                yield return null;
                Assert.That(actor.Ticks, Is.EqualTo(TickBudget));
                Assert.That(actor.Driver.Requests, Is.EqualTo(TickBudget));
                Assert.That(actor.Platform.StepSequence, Is.EqualTo(result.Sequence));
                AssertVector(actor.Platform.transform.position - platformStart, result.PlatformDelta);
                AssertVector(actor.transform.position - riderStart, result.RiderDelta);
                Assert.That(result.EventCount, Is.EqualTo(TickBudget));
            }
            finally
            {
                try { CleanupRig(); }
                finally { RestoreTime(); }
            }
        }

        private static void AssertVector(Vector3 actual, Vector3 expected)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThanOrEqualTo(Tolerance));
        }

        private static void AssertBudget(Result result)
        {
            Assert.That(result.Ticks, Is.EqualTo(TickBudget));
            Assert.That(result.Requests, Is.EqualTo(TickBudget));
            Assert.That(result.Sequence, Is.EqualTo((ulong)TickBudget));
            Assert.That(result.CarryCount, Is.EqualTo(TickBudget));
            Assert.That(result.EventCount, Is.EqualTo(TickBudget));
            AssertVector(result.PlatformDelta, Vector3.right * (TickBudget * .01f));
            AssertVector(result.CarryTotal, result.PlatformDelta);
            Assert.That(result.OwnDeltaS, Is.EqualTo(TickBudget * .005f).Within(Tolerance));
            Assert.That(result.OwnTotal.x, Is.EqualTo(TickBudget * .005f).Within(Tolerance));
            Assert.That(result.DeltaS, Is.EqualTo(TickBudget * .015f).Within(Tolerance));
            AssertVector(result.RiderDelta, result.CarryTotal + result.OwnTotal);
        }

        [UnityTest]
        public IEnumerator SameFixedTickBudgetIsInvariantAcrossRealRenderSchedules()
        {
            var high = new Result();
            var low = new Result();
            try
            {
                yield return RunSchedule(.01f, high);
                yield return RunSchedule(.08f, low);
                Assert.That(high.ZeroStepFrames, Is.GreaterThan(0),
                    "captureDeltaTime=.01 did not produce active render frames with zero fixed callbacks; " +
                    "this runner/batch environment has not demonstrated the requested high-rate schedule.");
                Assert.That(low.MultiStepFrames, Is.GreaterThan(0),
                    "captureDeltaTime=.08 did not produce multiple fixed callbacks in a single render frame; " +
                    "this runner/batch environment has not demonstrated the requested low-rate schedule.");
                AssertBudget(high);
                AssertBudget(low);
                AssertVector(low.PlatformDelta, high.PlatformDelta);
                AssertVector(low.RiderDelta, high.RiderDelta);
                AssertVector(low.CarryTotal, high.CarryTotal);
                AssertVector(low.OwnTotal, high.OwnTotal);
                Assert.That(low.DeltaS, Is.EqualTo(high.DeltaS).Within(Tolerance));
                Assert.That(low.OwnDeltaS, Is.EqualTo(high.OwnDeltaS).Within(Tolerance));
                Assert.That(low.Sequence, Is.EqualTo(high.Sequence));
                Assert.That(low.EventCount, Is.EqualTo(high.EventCount));
            }
            finally { RestoreTime(); }
        }
    }
}
