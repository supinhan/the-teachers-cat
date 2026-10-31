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
    /// <summary>组合平台的真实物理回归；仅承诺接地承载和静止平台穿越，不宣称动态 TOI 落地。</summary>
    public sealed class MovingOneWayPlatformTests
    {
        private GameObject _root;
        private GameplayPath _path;
        private MovingPlatform _platform;
        private OneWayPlatform _marker;
        private readonly List<CharacterControllerMotor> _motors = new List<CharacterControllerMotor>();

        private sealed class Character
        {
            public CharacterController Controller;
            public PathFollower Follower;
            public CharacterControllerMotor Motor;
            public PlatformPassenger Passenger;
        }

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("MovingOneWayPlatformTests");
            _root.transform.position = new Vector3(8500, 850, 8500);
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
            _marker = platformObject.AddComponent<OneWayPlatform>();
            _platform = platformObject.AddComponent<MovingPlatform>();
            Physics.SyncTransforms();
        }

        private Character CreateCharacter(float foot, float s = 10, bool bind = true)
        {
            var go = new GameObject("Character");
            go.transform.SetParent(_root.transform, false);
            go.transform.position = _path.Evaluate(s) + Vector3.up * foot;
            var cc = go.AddComponent<CharacterController>();
            cc.height = 2; cc.radius = .3f; cc.center = Vector3.up;
            cc.skinWidth = .01f; cc.stepOffset = 0; cc.minMoveDistance = 0;
            var follower = go.AddComponent<PathFollower>();
            follower.Initialize(_path, s);
            var passenger = go.AddComponent<PlatformPassenger>();
            CharacterControllerMotor motor = null;
            if (bind)
            {
                motor = new CharacterControllerMotor(cc, follower, PlayerMotionConfig.Default);
                _motors.Add(motor);
                passenger.Bind(motor);
            }
            Physics.SyncTransforms();
            return new Character { Controller = cc, Follower = follower, Motor = motor, Passenger = passenger };
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var motor in _motors) motor.Dispose();
            _motors.Clear();
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [Test]
        public void SameBoxMarkerConfigurationIsValidAndDisabledMarkerIsOrdinarySolid()
        {
            Assert.That(_platform.IsConfigurationValid(), Is.True);
            Assert.That(_marker.Collider, Is.SameAs(_platform.Collider));
            Assert.That(_marker.TryGetTop(out _), Is.True);
            _marker.enabled = false;
            Assert.That(_platform.IsConfigurationValid(), Is.True);
            Assert.That(_marker.TryGetTop(out _), Is.False);
            _marker.enabled = true;
            _platform.transform.rotation = Quaternion.Euler(0, 10, 0);
            Assert.That(_platform.IsConfigurationValid(), Is.False);
            _platform.transform.rotation = Quaternion.identity;
            _platform.transform.localScale = Vector3.one * 2;
            Assert.That(_platform.IsConfigurationValid(), Is.False);
        }

        [UnityTest]
        public IEnumerator GroundedRiderIsCarriedUpAndDownWithoutChangingPairOwnership()
        {
            var rider = CreateCharacter(.52f);
            rider.Passenger.CarryAllowed = true;
            Assert.That(rider.Motor.Move(new PathMotionRequest(0, -.1f), .02f).Grounded, Is.True);
            rider.Passenger.RefreshSupport();
            Assert.That(rider.Passenger.Support, Is.SameAs(_platform));
            foreach (var delta in new[] { Vector3.up * .4f, Vector3.down * .6f })
            {
                Vector3 before = rider.Controller.transform.position;
                Assert.That(_platform.TryMove(delta, .02f), Is.True);
                yield return new WaitForFixedUpdate();
                Assert.That(Vector3.Distance(_platform.ActualDelta, delta), Is.LessThan(.001f),
                    "远坐标Rigidbody位移允许单精度量化误差。");
                Assert.That(Vector3.Distance(rider.Controller.transform.position, before + delta), Is.LessThan(.025f));
                Assert.That(rider.Passenger.Support, Is.SameAs(_platform));
                Assert.That(Physics.GetIgnoreCollision(rider.Controller, _platform.Collider), Is.False);
                Assert.That(rider.Motor.Move(new PathMotionRequest(0, -.03f), .02f).Grounded, Is.True);
            }
        }

        [UnityTest]
        public IEnumerator PlatformUpSweepRejectsNonRiderDespiteRuntimeIgnoreAndMissingContext()
        {
            var character = CreateCharacter(2);
            character.Motor.Move(new PathMotionRequest(0, .1f), .02f);
            Assert.That(Physics.GetIgnoreCollision(character.Controller, _platform.Collider), Is.True);
            Vector3 platformBefore = _platform.transform.position, before = character.Controller.transform.position;
            Assert.That(_platform.TryMove(Vector3.up * 5, .02f), Is.False,
                "未发布自身快照也必须通过静态 sweep 捕获临时忽略的角色。");
            yield return new WaitForFixedUpdate();
            Assert.That(_platform.transform.position, Is.EqualTo(platformBefore));
            Assert.That(character.Controller.transform.position, Is.EqualTo(before));
            Assert.That(Physics.GetIgnoreCollision(character.Controller, _platform.Collider), Is.True);
        }

        [UnityTest]
        public IEnumerator InitialOverlapFromBelowIsRejectedEvenWithRuntimeIgnore()
        {
            var character = CreateCharacter(-1);
            character.Motor.Move(new PathMotionRequest(0, .05f), .02f);
            Assert.That(Physics.GetIgnoreCollision(character.Controller, _platform.Collider), Is.True);
            Assert.That(_platform.TryMove(Vector3.up * .5f, .02f), Is.False);
            yield return new WaitForFixedUpdate();
            Assert.That(_platform.StepSequence, Is.Zero);
        }

        [Test]
        public void FutureEnvelopeAllowsBelowHorizontalRiseWithoutTakingPairDuringPrepare()
        {
            var character = CreateCharacter(-4, 16);
            character.Motor.Move(new PathMotionRequest(0, .01f), .02f);
            Assert.That(Physics.GetIgnoreCollision(character.Controller, _platform.Collider), Is.True);
            character.Passenger.PublishOwnStep(Time.fixedTime, character.Controller.transform.position,
                character.Follower.S, new PathMotionRequest(-6, 6), default, false);
            Assert.That(character.Passenger.TryGetOwnMotionEnvelope(out _), Is.True);
            Assert.That(_platform.TryMove(Vector3.right * .5f, .02f), Is.True,
                "从下方上升的横跳按穿越规则批准，不再因未来包络相交停止平台。");
            Assert.That(Physics.GetIgnoreCollision(character.Controller, _platform.Collider), Is.True,
                "预检保持进入前的规则过滤状态。");
            _platform.CancelPreparedMove();
            character.Passenger.PublishOwnStep(Time.fixedTime, character.Controller.transform.position,
                character.Follower.S, new PathMotionRequest(0, 1), default, false);
            Assert.That(_platform.TryMove(Vector3.left * .5f, .02f), Is.True,
                "互不相遇的平台运动不应全局阻止角色自身上升。");
        }

        [UnityTest]
        public IEnumerator CharacterPassesUpThroughStationaryCombinationThenLandsOnTop()
        {
            var character = CreateCharacter(-2);
            yield return null;
            var rise = character.Motor.Move(new PathMotionRequest(0, 3), .02f);
            Assert.That(rise.ActualDeltaY, Is.EqualTo(3).Within(.04f));
            Assert.That(rise.CeilingHit, Is.False);
            Assert.That(rise.Grounded, Is.False);
            Assert.That(character.Motor.ProbeGround(), Is.False);
            var fall = character.Motor.Move(new PathMotionRequest(0, -2), .02f);
            Assert.That(fall.Grounded, Is.True);
            Assert.That(character.Controller.transform.position.y,
                Is.EqualTo(_root.transform.position.y + .5f).Within(.04f));
            Assert.That(character.Motor.GroundSupportCollider, Is.SameAs(_platform.Collider));
            Assert.That(Physics.GetIgnoreCollision(character.Controller, _platform.Collider), Is.False);
            Assert.That(_platform.StepSequence, Is.Zero);
        }

        [UnityTest]
        public IEnumerator MarkerDisableAndDestroyRestoreOwnedPairAndDisabledMarkerBlocksRise()
        {
            var character = CreateCharacter(-3);
            character.Motor.Move(new PathMotionRequest(0, .1f), .02f);
            Assert.That(Physics.GetIgnoreCollision(character.Controller, _platform.Collider), Is.True);
            _marker.enabled = false;
            Assert.That(Physics.GetIgnoreCollision(character.Controller, _platform.Collider), Is.False);
            Assert.That(_platform.IsConfigurationValid(), Is.True);
            var solidRise = character.Motor.Move(new PathMotionRequest(0, 3), .02f);
            Assert.That(solidRise.CeilingHit, Is.True);
            Assert.That(solidRise.ActualDeltaY, Is.LessThan(2));
            _marker.enabled = true;
            character.Motor.Move(new PathMotionRequest(0, .01f), .02f);
            Assert.That(Physics.GetIgnoreCollision(character.Controller, _platform.Collider), Is.True);
            Object.Destroy(_marker);
            yield return null;
            Assert.That(Physics.GetIgnoreCollision(character.Controller, _platform.Collider), Is.False);
            Assert.That(_platform.IsConfigurationValid(), Is.True);
        }

        [UnityTest]
        public IEnumerator ExternalIgnoreIsPreservedWhileUnknownIgnoredCharacterStillBlocks()
        {
            var external = CreateCharacter(2);
            Physics.IgnoreCollision(external.Controller, _platform.Collider, true);
            external.Motor.Move(new PathMotionRequest(0, .01f), .02f);
            Assert.That(_platform.TryMove(Vector3.up * 5, .02f), Is.True,
                "Motor 捕获的原始外部 ignore 仍应受到尊重。");
            _platform.CancelPreparedMove();
            _marker.enabled = false;
            Assert.That(Physics.GetIgnoreCollision(external.Controller, _platform.Collider), Is.True);
            Object.Destroy(_marker);
            yield return null;
            external.Motor.RestoreCollisions();
            Assert.That(Physics.GetIgnoreCollision(external.Controller, _platform.Collider), Is.True);
            var unknown = CreateCharacter(2, 11, false);
            Physics.IgnoreCollision(unknown.Controller, _platform.Collider, true);
            Assert.That(_platform.TryMove(Vector3.up * 5, .02f), Is.False,
                "未绑定 Motor 的 CC 无法证明原 ignore，必须保守拒绝但不改写外部状态。");
            Assert.That(Physics.GetIgnoreCollision(unknown.Controller, _platform.Collider), Is.True);
            Assert.That(Physics.GetIgnoreCollision(external.Controller, _platform.Collider), Is.True);
        }
    }
}
