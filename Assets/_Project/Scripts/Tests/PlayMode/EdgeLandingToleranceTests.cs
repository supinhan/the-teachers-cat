using System.Collections;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>真实 CC 的圆底会漏掉的脚平面极小覆盖；不允许超半径、补高或提前接地。</summary>
    public sealed class EdgeLandingToleranceTests
    {
        private GameObject _root;
        private GameplayPath _path;
        private CharacterController _controller;
        private CharacterControllerMotor _motor;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("EdgeLandingToleranceTests");
            _root.transform.position = new Vector3(600, 80, 600);
            var pathObject = new GameObject("Path");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(new Vector3(10, 0, 0)), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
            var player = new GameObject("Player");
            player.transform.SetParent(_root.transform, false);
            _controller = player.AddComponent<CharacterController>();
            _controller.height = 1.5f;
            _controller.radius = .25f;
            _controller.center = Vector3.up * .75f;
            _controller.skinWidth = .01f;
            _controller.stepOffset = 0;
            _controller.minMoveDistance = 0;
            var follower = player.AddComponent<PathFollower>();
            follower.Initialize(_path, 2);
            _motor = new CharacterControllerMotor(_controller, follower, PlayerMotionConfig.Default);
            SetFoot(.03f);
        }

        private void SetFoot(float height)
        {
            _controller.enabled = false;
            _controller.transform.position = _path.Evaluate(2) + Vector3.up * height;
            _controller.enabled = true;
            _controller.GetComponent<PathFollower>().CommitPosition(2);
            Physics.SyncTransforms();
        }

        private BoxCollider Edge(bool oneWay, float nearestZ = .245f)
        {
            var obj = new GameObject(oneWay ? "OneWayEdge" : "SolidEdge");
            obj.transform.SetParent(_root.transform, false);
            obj.transform.localPosition = new Vector3(2, -.1f, nearestZ + .5f);
            var box = obj.AddComponent<BoxCollider>();
            box.size = new Vector3(1, .2f, 1);
            if (oneWay) obj.AddComponent<OneWayPlatform>();
            Physics.SyncTransforms();
            return box;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _motor?.Dispose();
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator TinyOrdinaryOverlapLandsStaysAndRetainsSurfaceAndSupport()
        {
            var box = Edge(false);
            box.gameObject.AddComponent<WorldSurface>().Type = SurfaceType.Ice;
            yield return null;
            float before = _controller.transform.position.y;
            var landing = _motor.Move(new PathMotionRequest(0, -.05f), .02f);
            Assert.That(landing.Grounded, Is.True);
            Assert.That(landing.ActualDeltaY, Is.InRange(-.031f, 0));
            Assert.That(_controller.transform.position.y, Is.LessThanOrEqualTo(before));
            Assert.That(_motor.GroundSupportCollider, Is.SameAs(box));
            Assert.That(landing.GroundSurface.Type, Is.EqualTo(SurfaceType.Ice));
            float landedY = _controller.transform.position.y;
            for (int i = 0; i < 8; i++)
            {
                Assert.That(_motor.Move(new PathMotionRequest(0, -.02f), .02f).Grounded, Is.True);
                Assert.That(_controller.transform.position.y, Is.EqualTo(landedY).Within(.001f));
                Assert.That(_motor.GroundSupportCollider, Is.SameAs(box));
            }
            var leave = _motor.Move(new PathMotionRequest(1, -.1f), .02f);
            Assert.That(leave.Grounded, Is.False);
            Assert.That(_motor.GroundSupportCollider, Is.Null);
            Assert.That(_controller.transform.position.y, Is.LessThan(landedY - .01f));
        }

        [UnityTest]
        public IEnumerator TinyOneWayOverlapLandsWithoutChangingPairOwnership()
        {
            var box = Edge(true);
            yield return null;
            var landing = _motor.Move(new PathMotionRequest(0, -.05f), .02f);
            Assert.That(landing.Grounded, Is.True);
            Assert.That(_motor.GroundSupportCollider, Is.SameAs(box));
            Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.False);
            Assert.That(_motor.Move(new PathMotionRequest(0, -.02f), .02f).Grounded, Is.True);
        }

        [UnityTest]
        public IEnumerator DisabledAssistPreservesRoundedCapsuleBaseline()
        {
            Edge(false);
            _motor.Dispose();
            _motor = new CharacterControllerMotor(_controller, _controller.GetComponent<PathFollower>(),
                new PlayerMotionConfig(edgeLandingTolerance: false));
            yield return null;
            var move = _motor.Move(new PathMotionRequest(0, -.05f), .02f);
            Assert.That(move.Grounded, Is.False);
            Assert.That(move.ActualDeltaY, Is.EqualTo(-.05f).Within(.002f));
        }

        [UnityTest]
        public IEnumerator ActualRadiusGapAndNearbyAirDoNotGround()
        {
            var box = Edge(false, .255f);
            yield return null;
            Assert.That(_motor.Move(new PathMotionRequest(0, -.05f), .02f).Grounded, Is.False);
            Assert.That(_motor.GroundSupportCollider, Is.Null);
            box.transform.localPosition = new Vector3(2, -.1f, .745f);
            SetFoot(.05f);
            var near = _motor.Move(new PathMotionRequest(0, -.01f), .02f);
            Assert.That(near.Grounded, Is.False, "旧近地查询距离不能刷新空中跳跃。");
            Assert.That(_motor.GroundSupportCollider, Is.Null);
        }

        [UnityTest]
        public IEnumerator BelowTopAndRisingNeverBecomeEdgeGrounded()
        {
            var box = Edge(true);
            SetFoot(-.03f);
            yield return null;
            var below = _motor.Move(new PathMotionRequest(0, -.02f), .02f);
            Assert.That(below.Grounded, Is.False);
            Assert.That(below.ActualDeltaY, Is.EqualTo(-.02f).Within(.002f));
            Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.True);
            SetFoot(.001f);
            var rise = _motor.Move(new PathMotionRequest(0, .03f), .02f);
            Assert.That(rise.Grounded, Is.False);
            Assert.That(_motor.ProbeGround(), Is.False);
            Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.True);
        }

        [UnityTest]
        public IEnumerator OriginalIgnoreTriggerAndLayerAreNeverSupport()
        {
            var box = Edge(true);
            Physics.IgnoreCollision(_controller, box, true);
            yield return null;
            Assert.That(_motor.Move(new PathMotionRequest(0, -.05f), .02f).Grounded, Is.False);
            Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.True);
            _motor.Dispose();
            Physics.IgnoreCollision(_controller, box, false);
            _motor = new CharacterControllerMotor(_controller, _controller.GetComponent<PathFollower>(), PlayerMotionConfig.Default);
            SetFoot(.03f);
            box.isTrigger = true;
            Assert.That(_motor.Move(new PathMotionRequest(0, -.05f), .02f).Grounded, Is.False);
            box.isTrigger = false;
            box.gameObject.layer = 30;
            bool original = Physics.GetIgnoreLayerCollision(_controller.gameObject.layer, 30);
            try
            {
                Physics.IgnoreLayerCollision(_controller.gameObject.layer, 30, true);
                SetFoot(.03f);
                Assert.That(_motor.Move(new PathMotionRequest(0, -.05f), .02f).Grounded, Is.False);
            }
            finally { Physics.IgnoreLayerCollision(_controller.gameObject.layer, 30, original); }
        }

        [UnityTest]
        public IEnumerator CeilingDoesNotCauseLiftAndSaturatedFootprintFailsClosed()
        {
            Edge(false);
            var ceiling = new GameObject("Ceiling");
            ceiling.transform.SetParent(_root.transform, false);
            ceiling.transform.localPosition = new Vector3(2, 1.61f, 0);
            ceiling.AddComponent<BoxCollider>().size = new Vector3(2, .2f, 2);
            Physics.SyncTransforms();
            yield return null;
            float before = _controller.transform.position.y;
            Assert.That(_motor.Move(new PathMotionRequest(0, -.05f), .02f).Grounded, Is.True);
            Assert.That(_controller.transform.position.y, Is.LessThanOrEqualTo(before));
            for (int i = 0; i < 40; i++) Edge(false);
            SetFoot(.03f);
            Assert.That(_motor.Move(new PathMotionRequest(0, -.05f), .02f).Grounded, Is.False);
            Assert.That(_motor.GroundSupportCollider, Is.Null);
        }
    }
}
