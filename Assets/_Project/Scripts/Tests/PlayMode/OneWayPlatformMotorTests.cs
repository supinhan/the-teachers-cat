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
            _controller.GetComponent<PathFollower>().CommitPosition(2);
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
        public IEnumerator CarryScopeCannotBeOverriddenByStaticOneWayPairManagement()
        {
            var box = Platform();
            SetFoot(1.01f);
            yield return null;
            _motor.Move(new PathMotionRequest(0, -.1f), .02f);
            float before = _controller.transform.position.y;
            // 直接测试承载作用域，不放开MovingPlatform与OneWay组合。
            _motor.MoveCarry(Vector3.down * .25f, .02f, box);
            Assert.That(_controller.transform.position.y - before, Is.EqualTo(-.25f).Within(.025f));
            Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.False);
            Physics.IgnoreCollision(_controller, box, true);
            _motor.MoveCarry(Vector3.down * .1f, .02f, box);
            Assert.That(Physics.GetIgnoreCollision(_controller, box), Is.True, "原有忽略状态必须保持。");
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
        public IEnumerator OrdinarySlopesRespectControllerSlopeLimit()
        {
            var ramp = Platform(false, 0);
            ramp.size = new Vector3(10, .2f, 4);
            _controller.slopeLimit = 45;
            foreach (float angle in new[] { 30f, 60f })
            {
                ramp.transform.localPosition = new Vector3(4, Mathf.Tan(angle * Mathf.Deg2Rad) * 2, 0);
                ramp.transform.localRotation = Quaternion.Euler(0, 0, angle);
                float cosine = Mathf.Cos(angle * Mathf.Deg2Rad);
                float surfaceY = .1f / cosine;
                // 胶囊底部球心的竖直支撑高度不是斜面在轴线处的高度：
                // 球心到斜面的法向距离须至少为radius，因此脚底额外抬高r*(secθ-1)。
                // 从无穿插的位置逐步下落贴面，避免初始去穿透伪装成爬陡坡。
                float supportLift = _controller.radius * (1f / cosine - 1f);
                SetFoot(surfaceY + supportLift + _controller.skinWidth + .04f);
                yield return null;
                for (int settle = 0; settle < 10; settle++)
                    _motor.Move(new PathMotionRequest(0, -.01f), .02f);
                float before = _controller.transform.position.y;
                float actualDeltaS = 0;
                for (int advance = 0; advance < 20; advance++)
                    actualDeltaS += _motor.Move(new PathMotionRequest(.05f, -.01f), .02f).ActualDeltaS;
                if (angle < 45)
                {
                    Assert.That(actualDeltaS, Is.GreaterThan(.5f), "可走坡应允许前进");
                    Assert.That(_controller.transform.position.y - before, Is.GreaterThan(.25f));
                }
                else
                    Assert.That(_controller.transform.position.y - before, Is.LessThan(.15f), "陡坡不应当作可走坡爬升");
            }
        }

        [UnityTest]
        public IEnumerator StepOffsetClimbsLowStepButNotTallStep()
        {
            Platform(false, 0);
            var step = new GameObject("Step");
            step.transform.SetParent(_root.transform, false);
            var box = step.AddComponent<BoxCollider>();
            _controller.stepOffset = .15f;
            foreach (float height in new[] { .08f, .8f })
            {
                step.transform.localPosition = new Vector3(4, height * .5f, 0);
                box.size = new Vector3(2, height, 4);
                SetFoot(.025f);
                yield return null;
                _motor.Move(new PathMotionRequest(0, -.1f), .02f);
                var move = _motor.Move(new PathMotionRequest(3, -.02f), .02f);
                if (height < .15f)
                {
                    Assert.That(move.ActualDeltaS, Is.GreaterThan(2));
                    Assert.That(_controller.transform.position.y - _root.transform.position.y, Is.GreaterThan(.04f));
                }
                else
                {
                    Assert.That(move.ActualDeltaS, Is.LessThan(1.1f));
                    Assert.That(_controller.transform.position.y - _root.transform.position.y, Is.LessThan(.2f));
                }
            }
        }

        [UnityTest]
        public IEnumerator OrdinaryCeilingBlocksRiseThenAllowsFallingAway()
        {
            var ceiling = Platform(false, 3);
            ceiling.size = new Vector3(20, .2f, 4);
            SetFoot(1);
            yield return null;
            var rise = _motor.Move(new PathMotionRequest(0, 2), .02f);
            Assert.That(rise.CeilingHit, Is.True);
            Assert.That(rise.Grounded, Is.False);
            float before = _controller.transform.position.y;
            var fall = _motor.Move(new PathMotionRequest(0, -.5f), .02f);
            Assert.That(fall.ActualDeltaY, Is.EqualTo(-.5f).Within(.04f));
            Assert.That(_controller.transform.position.y, Is.LessThan(before - .45f));
            Assert.That(fall.CeilingHit, Is.False);
        }

        [UnityTest]
        public IEnumerator SolidWallCornerBlocksForwardButAllowsReverse()
        {
            Platform(false, 0);
            var wall = new GameObject("CornerWall");
            wall.transform.SetParent(_root.transform, false);
            wall.transform.localPosition = new Vector3(4, 2, 0);
            wall.AddComponent<BoxCollider>().size = new Vector3(.2f, 4, 4);
            SetFoot(.025f);
            yield return null;
            _motor.Move(new PathMotionRequest(0, -.1f), .02f);
            var forward = _motor.Move(new PathMotionRequest(4, -.02f), .02f);
            Assert.That(forward.ActualDeltaS, Is.LessThan(1.9f));
            Assert.That(forward.SideHit, Is.True);
            float before = _controller.transform.position.x;
            var reverse = _motor.Move(new PathMotionRequest(-1, -.02f), .02f);
            Assert.That(reverse.ActualDeltaS, Is.LessThan(-.9f));
            Assert.That(_controller.transform.position.x, Is.LessThan(before - .9f));
        }

        [UnityTest]
        public IEnumerator OrdinaryFloorSlightInitialOverlapRecoversLocally()
        {
            Platform(false, 0);
            SetFoot(-.005f);
            yield return null;
            Vector3 before = _controller.transform.position;
            var result = _motor.Move(new PathMotionRequest(0, -.1f), .02f);
            Assert.That(result.Grounded, Is.True);
            Assert.That(Vector3.Distance(before, _controller.transform.position), Is.LessThan(.08f));
            Assert.That(_controller.transform.position.y - _root.transform.position.y, Is.InRange(-.025f, .04f));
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
