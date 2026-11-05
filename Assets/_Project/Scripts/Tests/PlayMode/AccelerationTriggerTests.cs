using System.Collections;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>使用真实Controller物理步验证扫掠入口、出口和生命周期，不依赖物理Trigger回调。</summary>
    public sealed class AccelerationTriggerTests
    {
        private GameObject _root;
        private PlayerController _player;
        private GameplayPath _path;
        private bool _inputEnabled;
        private float _timeScale;
        private static readonly WaitForFixedUpdate Fixed = new WaitForFixedUpdate();
        private Vector3 Point(float x, float y = .02f) => _root.transform.position + new Vector3(x, y, 0);

        [SetUp]
        public void SetUp()
        {
            _timeScale = Time.timeScale; Time.timeScale = 1;
            _inputEnabled = GameServices.Input.GameplayEnabled;
            GameServices.Input.SetGameplayEnabled(true);
            GameServices.Input.ClearGameplayState();
            while (GameServices.Input.TryDequeue(out _)) { }
            _root = new GameObject("AccelerationTriggerTests");
            _root.SetActive(false);
            _root.transform.position = new Vector3(4100, 100, 4100);
            var pathObject = Child("Path", Vector3.zero);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 80), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>(); _path.Rebuild();
            var floor = Child("Floor", new Vector3(35, -.5f, 0));
            floor.AddComponent<BoxCollider>().size = new Vector3(90, 1, 8);
            var playerObject = Child("Player", new Vector3(2, .02f, 0));
            var cc = playerObject.AddComponent<CharacterController>();
            cc.height = 1.5f; cc.radius = .25f; cc.center = Vector3.up * .75f;
            cc.skinWidth = .01f; cc.stepOffset = 0; cc.minMoveDistance = 0; cc.slopeLimit = 45;
            playerObject.AddComponent<PathFollower>().Initialize(_path, 2);
            _player = playerObject.AddComponent<PlayerController>();
        }
        private GameObject Child(string name, Vector3 position)
        {
            var go = new GameObject(name); go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = position; return go;
        }
        private AccelerationTrigger Entrance(float x, float targetSpeed = 20, float acceleration = 30, float duration = 5)
        {
            var go = Child("AccelerationEntrance", new Vector3(x, .5f, 0));
            go.AddComponent<BoxCollider>().size = new Vector3(.04f, 2, 3);
            var trigger = go.AddComponent<AccelerationTrigger>();
            trigger.Configure(new AccelerationMotionConfig(targetSpeed, acceleration, duration), 1);
            return trigger;
        }
        private LaunchRampTrigger Outlet(float x)
        {
            var go = Child("LaunchOutlet", new Vector3(x, .5f, 0));
            go.AddComponent<BoxCollider>().size = new Vector3(.04f, 2, 3);
            var trigger = go.AddComponent<LaunchRampTrigger>(); trigger.Configure(45);
            return trigger;
        }
        private IEnumerator StartPlayer()
        {
            _root.SetActive(true); Physics.SyncTransforms();
            Assert.That(_player.TryInitialize(new PlayerMotionConfig(), ChapterAbilitySet.Initial, _path, Point(2)), Is.True);
            for (int i = 0; i < 6; i++) yield return Fixed;
            Assert.That(_player.IsGrounded, Is.True);
        }
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_player) _player.Shutdown();
            if (_root) Object.Destroy(_root);
            GameServices.Input.ClearGameplayState();
            while (GameServices.Input.TryDequeue(out _)) { }
            GameServices.Input.SetGameplayEnabled(_inputEnabled);
            Time.timeScale = _timeScale;
            yield return null;
        }

        private static void WalkRight()
        {
            var queue = (InputCommandQueue)typeof(InputReader).GetField("_queue", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(GameServices.Input);
            queue.RecordMove(1, GameServices.Input.CurrentTime);
        }

        [UnityTest]
        public IEnumerator RealFixedStepCrossesThinEntranceLaunchesAndExitsOnLanding()
        {
            Entrance(2.3f, 20, 100, 5);
            Outlet(4.2f);
            yield return StartPlayer();
            // 经输入队列正常行走接近入口；只有真实扫掠命中才能进入加速状态。
            WalkRight();
            bool airborne = false;
            float maxY = _player.transform.position.y;
            for (int i = 0; i < 200; i++)
            {
                yield return Fixed;
                maxY = Mathf.Max(maxY, _player.transform.position.y);
                airborne |= _player.AccelerationAirborne;
                if (airborne && !_player.AccelerationActive && _player.IsGrounded) break;
            }
            Assert.That(airborne, Is.True, "实际扫掠必须同时命中入口与出口并弹射。");
            Assert.That(maxY, Is.GreaterThan(Point(0).y + .8f));
            Assert.That(_player.AccelerationActive, Is.False);
            Assert.That(_player.IsGrounded, Is.True);
            Assert.That(_player.transform.position.x, Is.GreaterThan(Point(8).x));
        }

        private void Box(string name, Vector3 center, Vector3 size)
        {
            Child(name, center).AddComponent<BoxCollider>().size = size;
        }
        private void Ramp(string name, Vector2 from, Vector2 to)
        {
            Vector2 tangent = (to - from).normalized;
            Vector2 normal = new Vector2(-tangent.y, tangent.x);
            Vector2 center = (from + to) * .5f - normal * .1f;
            var go = Child(name, new Vector3(center.x, center.y, 0));
            go.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg);
            go.AddComponent<BoxCollider>().size = new Vector3(Vector2.Distance(from, to), .2f, 4);
        }

        [UnityTest]
        public IEnumerator RealSandboxChainFollowsDownhillUphillAndLaunchesToRunout()
        {
            Object.DestroyImmediate(_root.transform.Find("Floor").gameObject);
            Box("Runway", new Vector3(5, 3.5f, 0), new Vector3(10, 1, 4));
            Ramp("Down45", new Vector2(10, 4), new Vector2(14, 0));
            Box("Valley", new Vector3(19, -.5f, 0), new Vector3(10, 1, 4));
            Ramp("Up45", new Vector2(24, 0), new Vector2(28, 4));
            Box("Runout", new Vector3(56.5f, -.5f, 0), new Vector3(37, 1, 8));
            var entrance = Entrance(5, 20, 30, 5);
            entrance.transform.localPosition = new Vector3(5, 5, 0);
            var outlet = Outlet(27.85f);
            outlet.transform.localPosition = new Vector3(27.85f, 4.6f, 0);
            _root.SetActive(true); Physics.SyncTransforms();
            Assert.That(_player.TryInitialize(new PlayerMotionConfig(), ChapterAbilitySet.Initial, _path, Point(2, 4.03f)), Is.True);
            for (int i = 0; i < 6; i++) yield return Fixed;
            Assert.That(_player.IsGrounded, Is.True);
            WalkRight();
            bool entered = false, sawDownhill = false, sawUphill = false, sawLaunch = false, landed = false;
            float maxLaunchY = float.NegativeInfinity;
            for (int frame = 0; frame < 400; frame++)
            {
                yield return Fixed;
                float x = _player.transform.position.x - _root.transform.position.x;
                float y = _player.transform.position.y - _root.transform.position.y;
                string context = $"frame={frame}, x={x}, y={y}, active={_player.AccelerationActive}, grounded={_player.IsGrounded}";
                entered |= _player.AccelerationActive;
                if (!sawLaunch && x > 10.6f && x < 13.3f)
                {
                    sawDownhill = true;
                    Assert.That(_player.IsGrounded, Is.True, context);
                    Assert.That(_player.AccelerationActive, Is.True, context);
                }
                if (!sawLaunch && x > 24.5f && x < 27)
                {
                    sawUphill = true;
                    Assert.That(_player.AccelerationActive, Is.True, context);
                    Assert.That(y, Is.GreaterThan(.3f), context);
                }
                sawLaunch |= _player.AccelerationAirborne;
                if (sawLaunch) maxLaunchY = Mathf.Max(maxLaunchY, y);
                if (sawLaunch && !_player.AccelerationActive && _player.IsGrounded)
                {
                    landed = true;
                    Assert.That(x, Is.GreaterThan(38), context);
                    break;
                }
                if (entered && !_player.AccelerationActive && !sawLaunch)
                    Assert.Fail("加速在出口前被中断：" + context);
            }
            Assert.That(sawDownhill, Is.True);
            Assert.That(sawUphill, Is.True);
            Assert.That(sawLaunch, Is.True, "出口必须沿45度发射。");
            Assert.That(maxLaunchY, Is.GreaterThan(5));
            Assert.That(landed, Is.True);
        }

        [UnityTest]
        public IEnumerator ThinRotatedEntranceUsesSweepAndDoesNotRestartWhileInside()
        {
            var entry = Entrance(5, 20, 100, .25f);
            entry.transform.rotation = Quaternion.Euler(0, 35, 0);
            yield return StartPlayer();
            SweptTriggerBox.ProcessMovement(_player, Point(4), Point(6));
            Assert.That(_player.AccelerationActive, Is.True, "两端均在盒外的完整穿越不能漏触发。");
            // 扩大入口，让真实移动保持在区内；超时证明停留不会每帧刷新计时。
            entry.GetComponent<BoxCollider>().size = new Vector3(40, 2, 30);
            SweptTriggerBox.ResetPlayer(_player);
            SweptTriggerBox.ProcessMovement(_player, _player.transform.position, _player.transform.position);
            for (int i = 0; i < 25; i++) yield return Fixed;
            Assert.That(_player.AccelerationActive, Is.False);
            SweptTriggerBox.ResetPlayer(_player);
            SweptTriggerBox.ProcessMovement(_player, _player.transform.position, _player.transform.position);
            Assert.That(_player.AccelerationActive, Is.True, "重置后同一入口必须可重新触发。");
        }

        [UnityTest]
        public IEnumerator OutletRequiresAccelerationAndControlLockCancelsAndRejectsEntries()
        {
            Outlet(5); Entrance(7);
            yield return StartPlayer();
            SweptTriggerBox.ProcessMovement(_player, Point(4), Point(6));
            Assert.That(_player.AccelerationAirborne, Is.False);
            Assert.That(_player.TryStartAcceleration(new AccelerationMotionConfig(), 1), Is.True);
            _player.SetControlEnabled(false);
            Assert.That(_player.AccelerationActive, Is.False);
            SweptTriggerBox.ProcessMovement(_player, Point(6), Point(8));
            Assert.That(_player.AccelerationActive, Is.False);
            Assert.That(_player.TryLaunchAcceleration(45), Is.False);
        }

        [UnityTest]
        public IEnumerator ReinitializeClearsAccelerationAndRearmsEntrance()
        {
            Entrance(5);
            yield return StartPlayer();
            SweptTriggerBox.ProcessMovement(_player, Point(4), Point(5));
            Assert.That(_player.AccelerationActive, Is.True);
            Assert.That(_player.TryInitialize(new PlayerMotionConfig(), ChapterAbilitySet.Initial, _path, Point(2)), Is.True);
            Assert.That(_player.AccelerationActive, Is.False);
            for (int i = 0; i < 6; i++) yield return Fixed;
            SweptTriggerBox.ProcessMovement(_player, Point(4), Point(5));
            Assert.That(_player.AccelerationActive, Is.True);
        }
    }
}
