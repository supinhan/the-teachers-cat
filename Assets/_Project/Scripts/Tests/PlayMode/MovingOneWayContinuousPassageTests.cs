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
    public sealed class MovingOneWayContinuousPassageStep : MonoBehaviour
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

    public sealed class MovingOneWayContinuousPassageTests
    {
        private GameObject _root;
        private GameplayPath _path;
        private MovingPlatform _platform;
        private MovingOneWayContinuousPassageStep _step;
        private readonly List<CharacterControllerMotor> _motors = new List<CharacterControllerMotor>();
        private Actor _actor;
        private sealed class Actor
        {
            public CharacterController CC;
            public PathFollower Follower;
            public CharacterControllerMotor Motor;
            public PlatformPassenger Passenger;
        }

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("MovingOneWayContinuousPassageTests");
            _root.transform.position = new Vector3(1200, 100, 1200);
            var pathObject = new GameObject("Path");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(Vector3.right * 20), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
            var platformObject = new GameObject("MovingOneWay");
            platformObject.transform.SetParent(_root.transform, false);
            platformObject.transform.localPosition = Vector3.right * 10;
            platformObject.AddComponent<BoxCollider>().size = new Vector3(6, 1, 2);
            platformObject.AddComponent<OneWayPlatform>();
            _platform = platformObject.AddComponent<MovingPlatform>();
            _actor = CreateActor(-1, 10);
            _step = _root.AddComponent<MovingOneWayContinuousPassageStep>();
            Physics.SyncTransforms();
        }

        private Actor CreateActor(float foot, float s)
        {
            var go = new GameObject("Actor");
            go.transform.SetParent(_root.transform, false);
            go.transform.position = _path.Evaluate(s) + Vector3.up * foot;
            var cc = go.AddComponent<CharacterController>();
            cc.height = 2; cc.radius = .3f; cc.center = Vector3.up;
            cc.skinWidth = .01f; cc.stepOffset = 0; cc.minMoveDistance = 0;
            var follower = go.AddComponent<PathFollower>();
            follower.Initialize(_path, s);
            var motor = new CharacterControllerMotor(cc, follower, PlayerMotionConfig.Default);
            _motors.Add(motor);
            var passenger = go.AddComponent<PlatformPassenger>();
            passenger.Bind(motor);
            return new Actor { CC = cc, Follower = follower, Motor = motor, Passenger = passenger };
        }

        private void Publish(Actor actor, float dy)
        {
            actor.Passenger.PublishOwnStep(Time.fixedTime, actor.CC.transform.position,
                actor.Follower.S, new PathMotionRequest(0, dy), default, false);
        }

        private void CommitAndMove(float dy)
        {
            Publish(_actor, dy);
            Assert.That(_platform.TryPrepareMove(Vector3.down * .01f, .02f), Is.True);
            Assert.That(_platform.CommitPreparedMove(), Is.True);
            Assert.That(Physics.GetIgnoreCollision(_actor.CC, _platform.Collider), Is.True);
            try
            {
                var result = _actor.Motor.Move(new PathMotionRequest(0, dy), .02f);
                Assert.That(result.CeilingHit, Is.False);
                Assert.That(result.ActualDeltaY, Is.EqualTo(dy).Within(.003f));
            }
            finally { _actor.Passenger.EndPlatformStep(); }
        }

        private IEnumerator FixedStep(Action action)
        {
            _step.Run = action;
            _step.Done = false;
            _step.Error = null;
            yield return new WaitForFixedUpdate();
            if (_step.Error != null) throw _step.Error;
            Assert.That(_step.Done, Is.True);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var motor in _motors) motor.Dispose();
            _motors.Clear();
            if (_root) UnityEngine.Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SmallRisesCommitEveryTickThenRealFallGroundsOnTop()
        {
            for (int i = 0; i < 18; i++)
            {
                int tick = i;
                yield return FixedStep(() =>
                {
                    CommitAndMove(.1f);
                    Assert.That(_platform.StepSequence, Is.EqualTo((ulong)(tick + 1)));
                    Assert.That(_platform.ActualDelta.y, Is.EqualTo(-.01f).Within(.001f));
                });
            }
            Assert.That(_actor.CC.transform.position.y, Is.GreaterThan(_root.transform.position.y + .5f));
            yield return FixedStep(() =>
            {
                var fall = _actor.Motor.Move(new PathMotionRequest(0, -1), .02f);
                Assert.That(fall.Grounded, Is.True, "Actual Move must collide again on descent.");
                Assert.That(_actor.Motor.GroundSupportCollider, Is.SameAs(_platform.Collider));
                Assert.That(Physics.GetIgnoreCollision(_actor.CC, _platform.Collider), Is.False);
            });
        }

        [UnityTest]
        public IEnumerator HorizontalJumpContinuesThroughHorizontallyRisingPlatformThenLands()
        {
            for (int i = 0; i < 18; i++)
            {
                int tick = i;
                yield return FixedStep(() =>
                {
                    _actor.Passenger.PublishOwnStep(Time.fixedTime, _actor.CC.transform.position,
                        _actor.Follower.S, new PathMotionRequest(.02f, .1f), default, false);
                    var delta = new Vector3(.01f, .01f, 0);
                    Assert.That(_platform.TryPrepareMove(delta, .02f), Is.True);
                    Assert.That(_platform.CommitPreparedMove(), Is.True);
                    Assert.That(_platform.StepSequence, Is.EqualTo((ulong)(tick + 1)));
                    try
                    {
                        var result = _actor.Motor.Move(new PathMotionRequest(.02f, .1f), .02f);
                        Assert.That(result.CeilingHit, Is.False);
                        Assert.That(result.ActualDeltaY, Is.EqualTo(.1f).Within(.003f));
                    }
                    finally { _actor.Passenger.EndPlatformStep(); }
                });
            }
            Assert.That(_actor.CC.transform.position.y, Is.GreaterThan(_platform.Collider.bounds.max.y + .012f));
            yield return FixedStep(() =>
            {
                var fall = _actor.Motor.Move(new PathMotionRequest(0, -.5f), .02f);
                Assert.That(fall.Grounded, Is.True);
                Assert.That(_actor.Motor.GroundSupportCollider, Is.SameAs(_platform.Collider));
                Assert.That(Physics.GetIgnoreCollision(_actor.CC, _platform.Collider), Is.False);
            });
        }

        [UnityTest]
        public IEnumerator GrantedPassageContinuesInsideTopToleranceAndCanReverseBelow()
        {
            yield return FixedStep(() => CommitAndMove(.1f));
            yield return FixedStep(() =>
            {
                var p = _actor.CC.transform.position;
                p.y = _platform.Collider.bounds.max.y - .005f;
                _actor.CC.transform.position = p;
                Physics.SyncTransforms();
                CommitAndMove(.01f);
            });
            // A separate entry proves recovery also supports a reversal while still intersecting.
            _actor.Motor.RestoreCollisions();
            _actor.CC.transform.position = _path.Evaluate(10) + Vector3.down;
            Physics.SyncTransforms();
            yield return FixedStep(() => CommitAndMove(.1f));
            yield return FixedStep(() => CommitAndMove(-.1f));
            _actor.Motor.RestoreCollisions();
            Assert.That(Physics.GetIgnoreCollision(_actor.CC, _platform.Collider), Is.False);
        }

        [UnityTest]
        public IEnumerator ActualSecondBlockerRejectsWithoutGrantingFirstCharacter()
        {
            var blocker = CreateActor(-1, 11);
            yield return FixedStep(() =>
            {
                Publish(_actor, .1f);
                Publish(blocker, -.1f);
                Assert.That(_platform.TryPrepareMove(Vector3.down * .01f, .02f), Is.False);
                Assert.That(_platform.HasPreparedMove, Is.False);
                Assert.That(_platform.CommitPreparedMove(), Is.False);
                Assert.That(_platform.StepSequence, Is.Zero);
                Assert.That(Physics.GetIgnoreCollision(_actor.CC, _platform.Collider), Is.False);
                Assert.That(Physics.GetIgnoreCollision(blocker.CC, _platform.Collider), Is.False);
                // Above-threshold upward motion without a real prior grant must still reject.
                blocker.CC.gameObject.SetActive(false);
                var p = _actor.CC.transform.position;
                p.y = _platform.Collider.bounds.max.y - .005f;
                _actor.CC.transform.position = p;
                Physics.SyncTransforms();
                Publish(_actor, .01f);
                Assert.That(_platform.TryPrepareMove(Vector3.down * .01f, .02f), Is.False);
                Assert.That(Physics.GetIgnoreCollision(_actor.CC, _platform.Collider), Is.False);
            });
        }

        [UnityTest]
        public IEnumerator MarkerAndPassengerDisableClearPriorPassageIdentity()
        {
            yield return FixedStep(() => CommitAndMove(.1f));
            var marker = _platform.GetComponent<OneWayPlatform>();
            marker.enabled = false;
            Assert.That(Physics.GetIgnoreCollision(_actor.CC, _platform.Collider), Is.False);
            marker.enabled = true;
            yield return FixedStep(() => CommitAndMove(.1f));
            _actor.Passenger.enabled = false;
            Assert.That(Physics.GetIgnoreCollision(_actor.CC, _platform.Collider), Is.False);
        }
    }
}
