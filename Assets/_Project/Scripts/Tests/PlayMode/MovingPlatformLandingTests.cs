using System;
using System.Collections;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    // Prepare, commit and own movement run together inside a real FixedUpdate.
    public sealed class MovingPlatformLandingStep : MonoBehaviour
    {
        public Action Run;
        public Exception Error;
        public bool Done;
        private void FixedUpdate()
        {
            if (Done || Run == null) return;
            Done = true;
            try { Run(); } catch (Exception e) { Error = e; }
        }
    }

    public sealed class MovingPlatformLandingTests
    {
        private GameObject _root;
        private MovingPlatform _platform;
        private OneWayPlatform _marker;
        private CharacterController _cc;
        private PathFollower _follower;
        private CharacterControllerMotor _motor;
        private PlatformPassenger _passenger;
        private MovingPlatformLandingStep _step;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("MovingPlatformLandingTests");
            _root.transform.position = new Vector3(9400, 940, 9400);
            var pathObject = new GameObject("Path");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 20), TangentMode.Linear);
            container.Spline = spline;
            var path = pathObject.AddComponent<GameplayPath>();
            path.Rebuild();
            var platformObject = new GameObject("Platform");
            platformObject.transform.SetParent(_root.transform, false);
            platformObject.transform.localPosition = Vector3.right * 10;
            platformObject.AddComponent<BoxCollider>().size = new Vector3(4, 1, 2);
            _marker = platformObject.AddComponent<OneWayPlatform>();
            _platform = platformObject.AddComponent<MovingPlatform>();
            var actor = new GameObject("Actor");
            actor.transform.SetParent(_root.transform, false);
            actor.transform.position = path.Evaluate(10) + Vector3.up * 2;
            _cc = actor.AddComponent<CharacterController>();
            _cc.height = 2; _cc.radius = .3f; _cc.center = Vector3.up;
            _cc.skinWidth = .01f; _cc.stepOffset = 0; _cc.minMoveDistance = 0;
            _follower = actor.AddComponent<PathFollower>();
            _follower.Initialize(path, 10);
            _motor = new CharacterControllerMotor(_cc, _follower, PlayerMotionConfig.Default);
            _passenger = actor.AddComponent<PlatformPassenger>();
            _passenger.Bind(_motor);
            _passenger.CarryAllowed = true;
            _step = _root.AddComponent<MovingPlatformLandingStep>();
            Physics.SyncTransforms();
        }

        private bool Ignored => Physics.GetIgnoreCollision(_cc, _platform.Collider);
        private void Publish(float first = -.2f, float second = -1.8f, float ds = 0, float? time = null)
        {
            _passenger.PublishOwnStep(time ?? Time.fixedTime, _cc.transform.position, _follower.S,
                new PathMotionRequest(ds, first), new PathMotionRequest(0, second), true);
        }

        private IEnumerator Fixed(Action action)
        {
            _step.Run = action; _step.Done = false; _step.Error = null;
            yield return new WaitForFixedUpdate();
            if (_step.Error != null) throw _step.Error;
            Assert.That(_step.Done, Is.True);
            _step.Run = null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _motor?.Dispose();
            if (_root) UnityEngine.Object.Destroy(_root);
            yield return null;
        }

        [UnityTest] public IEnumerator OrdinaryRisingLanding() => Landing(false, .2f);
        [UnityTest] public IEnumerator OrdinaryDescendingLanding() => Landing(false, -.2f);
        [UnityTest] public IEnumerator OneWayRisingLanding() => Landing(true, .2f);
        [UnityTest] public IEnumerator OneWayDescendingLanding() => Landing(true, -.2f);

        private IEnumerator Landing(bool oneWay, float platformY)
        {
            // A disabled marker must retain ordinary-solid behavior.
            _marker.enabled = oneWay;
            yield return Fixed(() =>
            {
                Assert.That(Time.inFixedTimeStep, Is.True);
                Publish();
                Vector3 before = _cc.transform.position;
                Assert.That(_platform.TryPrepareMove(Vector3.up * platformY, .02f), Is.True);
                Assert.That(Ignored, Is.False, "Landing prepare cannot take pair ownership.");
                Assert.That(_platform.CommitPreparedMove(), Is.True);
                Assert.That(Ignored, Is.False, "Landing does not grant a passage lease.");
                Assert.That(_platform.ActualDelta.y, Is.EqualTo(platformY).Within(.002f));
                Assert.That(_cc.transform.position, Is.EqualTo(before));
                Assert.That(_passenger.ActualCarryDelta, Is.EqualTo(Vector3.zero));
                try
                {
                    var first = _motor.Move(new PathMotionRequest(0, -.2f), .01f);
                    var second = _motor.Move(new PathMotionRequest(0, -1.8f), .01f);
                    Assert.That(second.Grounded, Is.True);
                    Assert.That(first.ActualDeltaY + second.ActualDeltaY,
                        Is.EqualTo(_cc.transform.position.y - before.y).Within(.002f),
                        "ActualDeltaY includes own movement only, not the platform displacement.");
                    Assert.That(_cc.transform.position.y,
                        Is.EqualTo(_platform.Collider.bounds.max.y).Within(.025f));
                    Assert.That(Ignored, Is.False);
                    _passenger.RefreshSupport();
                    Assert.That(_passenger.Support, Is.SameAs(_platform), "RefreshSupport after own move.");
                }
                finally { _passenger.EndPlatformStep(); }
            });
            yield return Fixed(() =>
            {
                Vector3 before = _cc.transform.position;
                Assert.That(_platform.TryPrepareMove(Vector3.up * .1f, .02f), Is.True);
                Assert.That(_platform.CommitPreparedMove(), Is.True);
                float carry = _cc.transform.position.y - before.y;
                Assert.That(carry, Is.EqualTo(.1f).Within(.025f));
                Assert.That(_passenger.ActualCarryDelta.y, Is.EqualTo(carry).Within(.002f));
                var own = _motor.Move(new PathMotionRequest(0, -.03f), .02f);
                Assert.That(own.Grounded, Is.True);
                Assert.That(own.ActualDeltaY,
                    Is.EqualTo(_cc.transform.position.y - before.y - carry).Within(.002f));
                _passenger.RefreshSupport();
                Assert.That(_passenger.Support, Is.SameAs(_platform));
                Assert.That(Ignored, Is.False);
            });
        }

        [UnityTest]
        public IEnumerator UnsafeDirectionsDriftEdgesAndInvalidContextReject()
        {
            yield return Fixed(() =>
            {
                foreach (bool oneWay in new[] { false, true })
                {
                    _marker.enabled = oneWay;
                    Publish();
                    Assert.That(_platform.TryPrepareMove(Vector3.up * 2, .02f), Is.False,
                        "Platform cannot sweep the old capsule even when the character will fall.");
                    Assert.That(_platform.TryPrepareMove(Vector3.right * .2f, .02f), Is.False);
                    Publish(.1f, -2.1f);
                    Assert.That(_platform.TryPrepareMove(Vector3.up * .2f, .02f), Is.False);
                    Publish(-2.1f, .1f);
                    Assert.That(_platform.TryPrepareMove(Vector3.up * .2f, .02f), Is.False);
                    Publish(-.2f, -1.8f, .1f);
                    Assert.That(_platform.TryPrepareMove(Vector3.up * .2f, .02f), Is.False);
                    Publish(time: Time.fixedTime - Time.fixedDeltaTime);
                    Assert.That(_platform.TryPrepareMove(Vector3.up * 2, .02f), Is.False);
                    Publish();
                    _cc.transform.position += Vector3.up * .01f;
                    Physics.SyncTransforms();
                    Assert.That(_platform.TryPrepareMove(Vector3.up * 2, .02f), Is.False);
                    _cc.transform.position -= Vector3.up * .01f;
                    // Exact path-XZ match is required even though DeltaS is zero.
                    _cc.transform.position += Vector3.right * .05f;
                    Physics.SyncTransforms();
                    Publish();
                    Assert.That(_platform.TryPrepareMove(Vector3.up * .2f, .02f), Is.False);
                    _cc.transform.position -= Vector3.right * .05f;
                    // A start above the side edge is not a center-contained landing.
                    _cc.center = Vector3.up + Vector3.right * 1.8f;
                    Physics.SyncTransforms();
                    Publish();
                    Assert.That(_platform.TryPrepareMove(Vector3.up * .2f, .02f), Is.False);
                    _cc.center = Vector3.up;
                    Vector3 above = _cc.transform.position;
                    _cc.transform.position -= Vector3.up * 3;
                    Physics.SyncTransforms();
                    Publish();
                    Assert.That(_platform.TryPrepareMove(Vector3.down * .2f, .02f), Is.False,
                        "Falling from below is not landing from above.");
                    _cc.transform.position = above;
                    Physics.SyncTransforms();
                    Assert.That(Ignored, Is.False);
                }
            });
        }

        [UnityTest]
        public IEnumerator LateBlockerRejectsCommitWithoutPartialMovementOrPassage()
        {
            yield return Fixed(() =>
            {
                Publish();
                Vector3 actorBefore = _cc.transform.position, platformBefore = _platform.transform.position;
                Assert.That(_platform.TryPrepareMove(Vector3.up * .2f, .02f), Is.True);
                var obstacle = new GameObject("Late blocker");
                obstacle.transform.SetParent(_root.transform, false);
                obstacle.transform.position = platformBefore;
                obstacle.AddComponent<BoxCollider>().size = Vector3.one * .1f;
                Assert.That(_platform.CommitPreparedMove(), Is.False);
                Assert.That(_platform.transform.position, Is.EqualTo(platformBefore));
                Assert.That(_cc.transform.position, Is.EqualTo(actorBefore));
                Assert.That(_platform.ActualDelta, Is.EqualTo(Vector3.zero));
                Assert.That(_passenger.ActualCarryDelta, Is.EqualTo(Vector3.zero));
                Assert.That(Ignored, Is.False);
                _passenger.EndPlatformStep();
                Assert.That(Ignored, Is.False);
            });
        }
    }
}
