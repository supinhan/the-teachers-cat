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
    // Runs once in a real fixed step; exceptions are rethrown by the owning test coroutine.
    public sealed class MovingOneWayPassageStep : MonoBehaviour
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

    public sealed class MovingOneWayPassageTests
    {
        private GameObject _root;
        private MovingPlatform _platform;
        private CharacterController _cc;
        private PathFollower _follower;
        private CharacterControllerMotor _motor;
        private PlatformPassenger _passenger;
        private MovingOneWayPassageStep _step;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("MovingOneWayPassageTests");
            _root.transform.position = new Vector3(9000, 900, 9000);
            var pathObject = new GameObject("Path");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 20), TangentMode.Linear);
            container.Spline = spline;
            var path = pathObject.AddComponent<GameplayPath>();
            path.Rebuild();
            var platformObject = new GameObject("OneWay");
            platformObject.transform.SetParent(_root.transform, false);
            platformObject.transform.localPosition = Vector3.right * 10;
            platformObject.AddComponent<BoxCollider>().size = new Vector3(4, 1, 2);
            platformObject.AddComponent<OneWayPlatform>();
            _platform = platformObject.AddComponent<MovingPlatform>();
            var actor = new GameObject("Actor");
            actor.transform.SetParent(_root.transform, false);
            actor.transform.position = path.Evaluate(10) + Vector3.down;
            _cc = actor.AddComponent<CharacterController>();
            _cc.height = 2; _cc.radius = .3f; _cc.center = Vector3.up;
            _cc.skinWidth = .01f; _cc.stepOffset = 0; _cc.minMoveDistance = 0;
            _follower = actor.AddComponent<PathFollower>();
            _follower.Initialize(path, 10);
            _motor = new CharacterControllerMotor(_cc, _follower, PlayerMotionConfig.Default);
            _passenger = actor.AddComponent<PlatformPassenger>();
            _passenger.Bind(_motor);
            _step = _root.AddComponent<MovingOneWayPassageStep>();
            Physics.SyncTransforms();
        }

        private bool Ignored => Physics.GetIgnoreCollision(_cc, _platform.Collider);
        private void Publish(float first = .2f, float second = 1.8f, float ds = 0)
        {
            _passenger.PublishOwnStep(Time.fixedTime, _cc.transform.position, _follower.S,
                new PathMotionRequest(ds, first), new PathMotionRequest(0, second), true);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _motor?.Dispose();
            if (_root) UnityEngine.Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DescendingPlatformAndRisingCharacterCrossWithLeaseAcrossBothMoves()
        {
            _step.Run = () =>
            {
                Publish();
                Assert.That(Ignored, Is.False);
                Assert.That(_platform.TryPrepareMove(Vector3.down * .4f, .02f), Is.True,
                    "Initial overlap from below is in the same approved passage scope.");
                Assert.That(Ignored, Is.False, "Read-only prepare cannot take pair ownership.");
                Assert.That(_platform.CommitPreparedMove(), Is.True);
                Assert.That(_platform.ActualDelta.y, Is.EqualTo(-.4f).Within(.002f));
                Assert.That(Ignored, Is.True);
                Assert.That(_passenger.ActualCarryDelta, Is.EqualTo(Vector3.zero));
                try
                {
                    var first = _motor.Move(new PathMotionRequest(0, .2f), .01f);
                    Assert.That(first.CeilingHit, Is.False);
                    Assert.That(_cc.transform.position.y, Is.LessThan(_platform.Collider.bounds.max.y));
                    Assert.That(Ignored, Is.True, "First split segment must not release the lease.");
                    var second = _motor.Move(new PathMotionRequest(0, 1.8f), .01f);
                    Assert.That(second.CeilingHit, Is.False);
                    Assert.That(_cc.transform.position.y, Is.GreaterThan(_platform.Collider.bounds.max.y + .012f));
                }
                finally { _passenger.EndPlatformStep(); }
                _motor.Move(new PathMotionRequest(0, -.01f), .02f);
                Assert.That(Ignored, Is.False, "Next downward own move safely restores above the top.");
            };
            yield return new WaitForFixedUpdate();
            if (_step.Error != null) throw _step.Error;
            Assert.That(_step.Done, Is.True);
        }

        [UnityTest]
        public IEnumerator BelowEntryAllowsPlatformDirectionsAndHorizontalJumpWithoutTakingPairDuringPrepare()
        {
            _step.Run = () =>
            {
                Publish();
                Assert.That(_platform.TryPrepareMove(Vector3.up * .2f, .02f), Is.True);
                Assert.That(_platform.TryPrepareMove(Vector3.right * .2f, .02f), Is.True);
                Publish(-.1f, 2.1f);
                Assert.That(_platform.TryPrepareMove(Vector3.down * .4f, .02f), Is.False);
                Publish(.2f, -.1f);
                Assert.That(_platform.TryPrepareMove(Vector3.down * .4f, .02f), Is.False);
                Publish(.2f, 1.8f, .1f);
                Assert.That(_platform.TryPrepareMove(Vector3.down * .4f, .02f), Is.True);
                Assert.That(Ignored, Is.False, "预检不能授予穿越过滤。");
                Publish();
                _passenger.ClearOwnStep();
                Assert.That(_platform.TryPrepareMove(Vector3.down * .4f, .02f), Is.False);
                _cc.transform.position += Vector3.up * 1.6f;
                Physics.SyncTransforms();
                Publish(-.1f, -1);
                Assert.That(_platform.TryPrepareMove(Vector3.down * .4f, .02f), Is.True,
                    "纯竖直单调下降现可批准最终顶面落地；预检不得获得上穿租约。");
                _platform.CancelPreparedMove();
                Assert.That(Ignored, Is.False);
            };
            yield return new WaitForFixedUpdate();
            if (_step.Error != null) throw _step.Error;
            Assert.That(_step.Done, Is.True);
        }

        [UnityTest]
        public IEnumerator FailedCommitHasNoLeaseAndExternalIgnoreRetainsOriginalOwner()
        {
            _step.Run = () =>
            {
                Publish();
                Assert.That(_platform.TryPrepareMove(Vector3.down * .4f, .02f), Is.True);
                var obstacle = new GameObject("Late obstacle");
                obstacle.transform.SetParent(_root.transform, false);
                obstacle.transform.position = _platform.transform.position;
                obstacle.AddComponent<BoxCollider>().size = Vector3.one * .1f;
                Assert.That(_platform.CommitPreparedMove(), Is.False);
                Assert.That(Ignored, Is.False, "Failed commit must not grant a lease.");
                _passenger.EndPlatformStep();
                Assert.That(Ignored, Is.False);
                obstacle.SetActive(false);
                Physics.IgnoreCollision(_cc, _platform.Collider, true);
                _motor.Move(new PathMotionRequest(0, .01f), .02f);
                _passenger.EndPlatformStep();
                _motor.RestoreCollisions();
                Assert.That(Ignored, Is.True, "Original external ignore must survive cleanup.");
            };
            yield return new WaitForFixedUpdate();
            if (_step.Error != null) throw _step.Error;
            Assert.That(_step.Done, Is.True);
        }

        [UnityTest]
        public IEnumerator SuccessfulExternalIgnoreCommitPreservesOriginalOwner()
        {
            _step.Run = () =>
            {
                Physics.IgnoreCollision(_cc, _platform.Collider, true);
                Publish();
                Assert.That(_platform.TryPrepareMove(Vector3.down * .4f, .02f), Is.True);
                Assert.That(_platform.CommitPreparedMove(), Is.True);
                try { _motor.Move(new PathMotionRequest(0, 2), .02f); }
                finally { _passenger.EndPlatformStep(); }
                _motor.RestoreCollisions();
                Assert.That(Ignored, Is.True);
                _passenger.enabled = false;
                Assert.That(Ignored, Is.True);
            };
            yield return new WaitForFixedUpdate();
            if (_step.Error != null) throw _step.Error;
            Assert.That(_step.Done, Is.True);
        }

        [UnityTest]
        public IEnumerator ApprovedPassageDoesNotHideOtherUnknownCharacter()
        {
            _step.Run = () =>
            {
                Publish();
                var other = new GameObject("Unknown character");
                other.transform.SetParent(_root.transform, false);
                other.transform.position = _cc.transform.position + Vector3.right;
                var cc = other.AddComponent<CharacterController>();
                cc.height = 2; cc.radius = .3f; cc.center = Vector3.up;
                Physics.IgnoreCollision(cc, _platform.Collider, true);
                Assert.That(_platform.TryPrepareMove(Vector3.down * .4f, .02f), Is.False);
                Assert.That(Ignored, Is.False);
                Assert.That(Physics.GetIgnoreCollision(cc, _platform.Collider), Is.True);
            };
            yield return new WaitForFixedUpdate();
            if (_step.Error != null) throw _step.Error;
            Assert.That(_step.Done, Is.True);
        }

        [UnityTest]
        public IEnumerator IncompleteOwnMoveKeepsRuleOwnedIgnoreAndDisableRestoresIt()
        {
            _step.Run = () =>
            {
                Publish();
                Assert.That(_platform.TryPrepareMove(Vector3.down * .4f, .02f), Is.True);
                Assert.That(_platform.CommitPreparedMove(), Is.True);
                try { _motor.Move(new PathMotionRequest(0, .2f), .01f); }
                finally { _passenger.EndPlatformStep(); }
                Assert.That(Ignored, Is.True, "Early completion below top cannot squeeze the capsule.");
                _motor.Move(new PathMotionRequest(0, 0), .02f);
                Assert.That(Ignored, Is.True, "Next step below top retains rule-owned ignore.");
                _passenger.enabled = false;
                Assert.That(Ignored, Is.False, "Lifecycle cleanup restores rule-owned pairs.");
            };
            yield return new WaitForFixedUpdate();
            if (_step.Error != null) throw _step.Error;
            Assert.That(_step.Done, Is.True);
        }
    }
}
