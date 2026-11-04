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
    /// <summary>真实固定步入口、倒悬绕圈、切线释放及碰撞/生命周期回归。</summary>
    public sealed class LoopRailIntegrationTests
    {
        private GameObject _root;
        private PlayerController _player;
        private CharacterController _cc;
        private GameplayPath _path;
        private CircularLoopRail _rail;
        private Transform _visual;
        private bool _inputEnabled;
        private float _timeScale;
        private static readonly WaitForFixedUpdate Fixed = new WaitForFixedUpdate();
        private Vector3 Point(float x, float y = .03f) => _root.transform.position + new Vector3(x, y, 0);
        private GameObject Child(string name, Vector3 position)
        {
            var go = new GameObject(name); go.transform.SetParent(_root.transform, false); go.transform.localPosition = position; return go;
        }
        private void Box(string name, Vector3 center, Vector3 size)
        {
            Child(name, center).AddComponent<BoxCollider>().size = size;
        }
        [SetUp]
        public void SetUp()
        {
            _timeScale = Time.timeScale; Time.timeScale = 1;
            _inputEnabled = GameServices.Input.GameplayEnabled;
            GameServices.Input.SetGameplayEnabled(true); GameServices.Input.ClearGameplayState();
            while (GameServices.Input.TryDequeue(out _)) { }
            _root = new GameObject("LoopRailIntegrationTests"); _root.SetActive(false);
            _root.transform.position = new Vector3(5100, 200, 5100);
            var container = Child("Path", Vector3.zero).AddComponent<SplineContainer>();
            var spline = new Spline(); spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear); spline.Add(new BezierKnot(Vector3.right * 60), TangentMode.Linear);
            container.Spline = spline; _path = container.gameObject.AddComponent<GameplayPath>(); _path.Rebuild();
            Box("Approach", new Vector3(4.85f, -.5f, 0), new Vector3(9.7f, 1, 4));
            Box("Landing", new Vector3(31, -3.5f, 0), new Vector3(38, 1, 6));
            Box("Safety", new Vector3(25, -12.5f, 0), new Vector3(70, 1, 12));
            _rail = Child("Rail", new Vector3(10, .03f, 0)).AddComponent<CircularLoopRail>();
            _rail.Configure(4, 360, .5f, 2, 15);
            var entrance = Child("Acceleration", new Vector3(4, .6f, 0)); entrance.AddComponent<BoxCollider>().size = new Vector3(.2f, 2, 3);
            entrance.AddComponent<AccelerationTrigger>().Configure(new AccelerationMotionConfig(20, 100, 15), 1);
            var capture = Child("Capture", new Vector3(9.9f, .6f, 0)); capture.AddComponent<BoxCollider>().size = new Vector3(.3f, 2, 3);
            capture.AddComponent<LoopRailTrigger>().Configure(_rail);
            var player = Child("Player", new Vector3(2, .03f, 0));
            _cc = player.AddComponent<CharacterController>(); _cc.height = 1.5f; _cc.radius = .25f; _cc.center = Vector3.up * .75f;
            _cc.skinWidth = .01f; _cc.stepOffset = 0; _cc.minMoveDistance = 0; _cc.slopeLimit = 45;
            player.AddComponent<PathFollower>().Initialize(_path, 2); _player = player.AddComponent<PlayerController>();
            _visual = new GameObject("RailVisualRoot").transform; _visual.SetParent(player.transform, false); _player.ConfigureRailVisual(_visual);
        }
        private IEnumerator StartPlayer()
        {
            _root.SetActive(true); Physics.SyncTransforms();
            Assert.That(_player.TryInitialize(new PlayerMotionConfig(), ChapterAbilitySet.Initial, _path, Point(2)), Is.True);
            for (int i = 0; i < 6; i++) yield return Fixed;
            Assert.That(_player.IsGrounded, Is.True);
        }
        private static void WalkRight()
        {
            var field = typeof(InputReader).GetField("_queue", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            ((InputCommandQueue)field.GetValue(GameServices.Input)).RecordMove(1, GameServices.Input.CurrentTime);
        }
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_player) _player.Shutdown(); if (_root) Object.Destroy(_root);
            GameServices.Input.ClearGameplayState(); while (GameServices.Input.TryDequeue(out _)) { }
            GameServices.Input.SetGameplayEnabled(_inputEnabled); Time.timeScale = _timeScale; yield return null;
        }
        [UnityTest]
        public IEnumerator AutomaticEntranceLoopsUpsideDownExitsAndLands()
        {
            yield return StartPlayer(); WalkRight();
            bool entered = false, inverted = false, exited = false, landed = false;
            float maxY = _player.transform.position.y;
            for (int frame = 0; frame < 850; frame++)
            {
                yield return Fixed;
                entered |= _player.RailMotionActive;
                if (_player.RailMotionActive)
                {
                    inverted |= Vector3.Dot(_visual.up, Vector3.up) < -.8f;
                    Assert.That(_cc.enabled, Is.False, "轨道约束阶段不能同时运行普通CC地面求解。");
                }
                if (entered && !_player.RailMotionActive) exited = true;
                maxY = Mathf.Max(maxY, _player.transform.position.y);
                if (exited && _player.IsGrounded && _player.transform.position.x > Point(12).x) { landed = true; break; }
            }
            Assert.That(entered, Is.True, "真实扫掠必须接入圆环。");
            Assert.That(inverted, Is.True, "圆环顶部的视觉必须倒悬。");
            Assert.That(maxY, Is.GreaterThan(Point(0, 7).y));
            Assert.That(exited && landed, Is.True, "必须沿切线释放并落到跑道。");
            Assert.That(_cc.enabled, Is.True);
            Assert.That(Vector3.Dot(_visual.up, Vector3.up), Is.GreaterThan(.99f));
        }
        [UnityTest]
        public IEnumerator EntryRejectsNonAccelerationDistantAndWrongAxis()
        {
            yield return StartPlayer();
            Assert.That(_player.TryEnterLoopRail(_rail), Is.False);
            Assert.That(_player.TryStartAcceleration(new AccelerationMotionConfig(20, 100, 15), 1), Is.True);
            Assert.That(_player.TryEnterLoopRail(_rail), Is.False, "不能从远处吸到圆环。");
            _rail.transform.position = _player.transform.position;
            _rail.transform.rotation = Quaternion.Euler(0, 90, 0); Physics.SyncTransforms();
            Assert.That(_player.TryEnterLoopRail(_rail), Is.False, "轨道水平轴必须与路径方向一致。");
            Assert.That(_cc.enabled, Is.True);
        }
        [UnityTest]
        public IEnumerator ObstacleStopsRailBeforeCompletingWithoutTunnelling()
        {
            Box("RailObstacle", new Vector3(14, 4.03f, 0), new Vector3(.6f, 3, 4));
            yield return StartPlayer(); WalkRight();
            bool entered = false, stopped = false;
            float maxY = _player.transform.position.y;
            for (int frame = 0; frame < 450; frame++)
            {
                yield return Fixed; entered |= _player.RailMotionActive;
                maxY = Mathf.Max(maxY, _player.transform.position.y);
                if (entered && !_player.RailMotionActive) { stopped = true; break; }
            }
            Assert.That(entered && stopped, Is.True);
            Assert.That(maxY, Is.LessThan(Point(0, 6).y), "不能穿过右侧障碍完成圆环。");
            Assert.That(_cc.enabled, Is.True);
            Assert.That(Vector3.Dot(_visual.up, Vector3.up), Is.GreaterThan(.99f));
        }
        [UnityTest]
        public IEnumerator ShutdownDuringRailRestoresControllerAndUprightVisual()
        {
            yield return StartPlayer(); WalkRight();
            for (int frame = 0; frame < 300 && !_player.RailMotionActive; frame++) yield return Fixed;
            Assert.That(_player.RailMotionActive, Is.True);
            for (int i = 0; i < 8 && _player.RailMotionActive; i++) yield return Fixed;
            _player.Shutdown();
            Assert.That(_player.RailMotionActive, Is.False);
            Assert.That(_cc.enabled, Is.True);
            Assert.That(Vector3.Dot(_visual.up, Vector3.up), Is.GreaterThan(.99f));
        }
    }
}
