using System.Collections;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    public sealed class OneWayPlatformMotorTests
    {
        private GameObject _root;
        private GameplayPath _path;
        private CharacterController _controller;
        private CharacterControllerMotor _motor;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("OneWayPlatformMotorTests");
            _root.transform.position = new Vector3(2000, 200, 2000);
            var pathObject = new GameObject("Path");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(new Vector3(20, 0, 0)), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
            _motor = CreateMotor(out _controller);
        }

        private CharacterControllerMotor CreateMotor(out CharacterController controller)
        {
            var player = new GameObject("Player");
            player.transform.SetParent(_root.transform, false);
            player.transform.position = _path.Evaluate(2) + Vector3.up * 2;
            controller = player.AddComponent<CharacterController>();
            controller.height = 1.5f;
            controller.radius = .25f;
            controller.center = Vector3.up * .75f;
            controller.skinWidth = .01f;
            controller.minMoveDistance = 0;
            controller.stepOffset = 0;
            var follower = player.AddComponent<PathFollower>();
            follower.Initialize(_path, 2);
            return new CharacterControllerMotor(controller, follower, PlayerMotionConfig.Default);
        }

        private BoxCollider Platform(bool oneWay = true, float top = 1)
        {
            var go = new GameObject("Platform");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = new Vector3(5, top - .1f, 0);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(20, .2f, 4);
            if (oneWay) go.AddComponent<OneWayPlatform>();
            return box;
        }

        private void SetFoot(float y)
        {
            _controller.enabled = false;
            _controller.transform.position = _path.Evaluate(2) + Vector3.up * y;
            _controller.enabled = true;
            Physics.SyncTransforms();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _motor?.Dispose();
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FallsOntoTopButPassesUpThroughUndersideWithoutFalseGround()
        {
            var box = Platform();
            SetFoot(-1);
            yield return null;
            MotorResult rise = _motor.Move(new PathMotionRequest(0, 2.4f), .02f);
            Assert.That(rise.ActualDeltaY, Is.EqualTo(2.4f).Within(.04f));
            Assert.That(rise.CeilingHit, Is.False);
            Assert.That(rise.Grounded, Is.False);
            Assert.That(_motor.ProbeGround(), Is.False);
            var fall = _motor.Move(new PathMotionRequest(0, -2), .02f);
            Assert.That(fall.Grounded, Is.True);
            Assert.That(_controller.transform.position.y, Is.EqualTo(_root.transform.position.y + 1).Within(.04f));
            Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.False);
        }

        [UnityTest]
        public IEnumerator HighSpeedDescentCannotSkipThinPlatform()
        {
            Platform();
            SetFoot(12);
            yield return null;
            var fall = _motor.Move(new PathMotionRequest(0, -20), .02f);
            Assert.That(fall.Grounded, Is.True);
            Assert.That(_controller.transform.position.y, Is.EqualTo(_root.transform.position.y + 1).Within(.04f));
        }

        [UnityTest]
        public IEnumerator DescendingFromBelowTopPassesThroughIncludingDeepInitialOverlap()
        {
            var box = Platform();
            SetFoot(.5f);
            yield return null;
            var result = _motor.Move(new PathMotionRequest(0, -2), .02f);
            Assert.That(result.ActualDeltaY, Is.EqualTo(-2).Within(.04f));
            Assert.That(result.Grounded, Is.False);
            Assert.That(_motor.ProbeGround(), Is.False);
            Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.True);
        }

        [UnityTest]
        public IEnumerator SlightInitialSkinOverlapCanLand()
        {
            Platform();
            SetFoot(.995f);
            yield return null;
            var result = _motor.Move(new PathMotionRequest(0, -.1f), .02f);
            Assert.That(result.Grounded, Is.True);
            Assert.That(_controller.transform.position.y, Is.EqualTo(_root.transform.position.y + 1).Within(.04f));
        }

        [UnityTest]
        public IEnumerator PairOwnershipRestoresAndDoesNotChangeOtherPlayerOrOriginalIgnore()
        {
            var box = Platform();
            var otherMotor = CreateMotor(out var other);
            try
            {
                SetFoot(-1);
                yield return null;
                _motor.Move(new PathMotionRequest(0, .2f), .02f);
                Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.True);
                Assert.That(Physics.GetIgnoreCollision(other, box), Is.False);
                _motor.RestoreCollisions();
                Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.False);
                Physics.IgnoreCollision(_controller, box, true);
                _motor.Move(new PathMotionRequest(0, -.1f), .02f);
                _motor.Dispose();
                Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.True);
                Physics.IgnoreCollision(_controller, box, false);
            }
            finally { otherMotor.Dispose(); }
        }

        [UnityTest]
        public IEnumerator MarkerDisableAndDisposeRestoreOwnedPairs()
        {
            var box = Platform();
            SetFoot(-1);
            yield return null;
            _motor.Move(new PathMotionRequest(0, .1f), .02f);
            box.GetComponent<OneWayPlatform>().enabled = false;
            Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.False);
            box.GetComponent<OneWayPlatform>().enabled = true;
            _motor.Move(new PathMotionRequest(0, .1f), .02f);
            _motor.Dispose();
            Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.False);
        }

        [UnityTest]
        public IEnumerator ProbeIgnoresTriggersLayersAndPairs()
        {
            var box = Platform(false, 0);
            SetFoot(.025f);
            yield return null;
            Assert.That(_motor.ProbeGround(), Is.True);
            box.isTrigger = true;
            Assert.That(_motor.ProbeGround(), Is.False);
            box.isTrigger = false;
            Physics.IgnoreCollision(_controller, box, true);
            Assert.That(_motor.ProbeGround(), Is.False);
            Physics.IgnoreCollision(_controller, box, false);
            int layer = 30;
            box.gameObject.layer = layer;
            bool original = Physics.GetIgnoreLayerCollision(_controller.gameObject.layer, layer);
            try
            {
                Physics.IgnoreLayerCollision(_controller.gameObject.layer, layer, true);
                Assert.That(_motor.ProbeGround(), Is.False);
            }
            finally { Physics.IgnoreLayerCollision(_controller.gameObject.layer, layer, original); }
        }

        [UnityTest]
        public IEnumerator ProbeRejectsSaturatedCandidateSet()
        {
            for (int i = 0; i < 20; i++) Platform(false, 0);
            SetFoot(.025f);
            yield return null;
            Assert.That(_motor.ProbeGround(), Is.False);
        }

        [UnityTest]
        public IEnumerator InvalidMarkerRejectsTriggerRotationAndSlope()
        {
            var box = Platform();
            var marker = box.GetComponent<OneWayPlatform>();
            yield return null;
            Assert.That(marker.TryGetTop(out _), Is.True);
            box.isTrigger = true;
            Assert.That(marker.TryGetTop(out _), Is.False);
            box.isTrigger = false;
            box.transform.localRotation = Quaternion.Euler(0, 20, 0);
            Assert.That(marker.TryGetTop(out _), Is.False);
            box.transform.localRotation = Quaternion.Euler(20, 0, 0);
            Assert.That(marker.TryGetTop(out _), Is.False);
        }

        [UnityTest]
        public IEnumerator LandingSamplesWorldSurfaceOnlyAfterActualContact()
        {
            var box = Platform(false, 0);
            var surface = box.gameObject.AddComponent<WorldSurface>();
            surface.Type = SurfaceType.Ice;
            surface.SpeedMultiplier = .5f;
            surface.Acceleration = 2;
            surface.Deceleration = 1;
            SetFoot(.2f);
            yield return null;
            var nearby = _motor.Move(new PathMotionRequest(0, -.1f), .02f);
            Assert.That(nearby.Grounded, Is.False);
            Assert.That(nearby.GroundSurface.Type, Is.EqualTo(SurfaceType.Normal));
            var landed = _motor.Move(new PathMotionRequest(0, -.3f), .02f);
            Assert.That(landed.Grounded, Is.True);
            Assert.That(_motor.GroundSurface.Type, Is.EqualTo(SurfaceType.Ice));
            Assert.That(landed.GroundSurface.SpeedMultiplier, Is.EqualTo(.5f));
            Assert.That(landed.GroundSurface.Acceleration, Is.EqualTo(2));
            Assert.That(landed.GroundSurface.Deceleration, Is.EqualTo(1));
            var rules = new PlayerRules(PlayerMotionConfig.Default, ChapterAbilitySet.Initial);
            rules.Reset(true);
            rules.SetGroundSurface(landed.GroundSurface);
            rules.AcceptMove(1);
            var request = rules.BeginStep(.1f);
            Assert.That(request.DeltaS, Is.EqualTo(.02f).Within(.0001f));
        }
    }
}
