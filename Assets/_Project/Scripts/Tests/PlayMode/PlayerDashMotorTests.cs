using System.Collections;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>S08：真实 CharacterController + 路径 Motor 的冲刺碰撞及到期分段回归。</summary>
    public sealed class PlayerDashMotorTests
    {
        private GameObject _root;
        private GameplayPath _path;
        private PathFollower _follower;
        private CharacterController _controller;
        private CharacterControllerMotor _motor;
        private PlayerMotionConfig _config;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("PlayerDashMotorTests");
            _root.transform.position = new Vector3(1200, 100, 1200);
            var pathObject = new GameObject("SinglePath");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(new Vector3(10, 0, 0)), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
            var player = new GameObject("DashMotorPlayer");
            player.transform.SetParent(_root.transform, false);
            player.transform.position = _path.Evaluate(1) + Vector3.up * 2;
            _controller = player.AddComponent<CharacterController>();
            _controller.height = 1.5f;
            _controller.radius = .25f;
            _controller.center = Vector3.up * .75f;
            _controller.skinWidth = .01f;
            _controller.stepOffset = 0;
            _controller.minMoveDistance = 0;
            _follower = player.AddComponent<PathFollower>();
            _follower.Initialize(_path, 1);
            _config = PlayerMotionConfig.Default;
            _motor = new CharacterControllerMotor(_controller, _follower, _config);
            Physics.SyncTransforms();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        private PlayerRules NewRules(bool grounded = false)
        {
            var abilities = new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.DoubleJump,
                SkillIds.WallReset, SkillIds.Dash, SkillIds.AirDash });
            var r = new PlayerRules(_config, abilities);
            r.Reset(grounded);
            return r;
        }

        private GameObject AddWall(float x)
        {
            var wall = new GameObject("ThinDashWall");
            wall.transform.SetParent(_root.transform, false);
            wall.transform.localPosition = new Vector3(x, 2, 0);
            wall.AddComponent<BoxCollider>().size = new Vector3(.08f, 10, 6);
            Physics.SyncTransforms();
            return wall;
        }

        // 与 PlayerController 一致：到期前后逐段碰撞，再明确传入 dash 段真实位移。
        private MotorResult Step(PlayerRules r, float dt)
        {
            var request = r.BeginStep(dt);
            if (!r.HasSplitMotion)
            {
                var single = _motor.Move(request, dt);
                r.CompleteStep(single);
                return single;
            }
            var first = _motor.Move(r.FirstMotion, r.FirstMotionDuration);
            var second = _motor.Move(r.SecondMotion, r.SecondMotionDuration);
            var result = Combine(first, second);
            r.CompleteStep(result, first.ActualDeltaS);
            return result;
        }

        private static MotorResult Combine(MotorResult first, MotorResult second)
        {
            return new MotorResult(first.ActualDeltaS + second.ActualDeltaS,
                first.ActualDeltaY + second.ActualDeltaY, second.Grounded,
                first.CeilingHit || second.CeilingHit, first.SideHit || second.SideHit,
                second.WallNormalX, second.WallNormalZ, second.WallContactEpoch,
                second.WallContact, second.WallAwayDirection);
        }

        [UnityTest]
        public IEnumerator HighSpeedDashCannotTunnelThroughThinWallAndBlockedTimerStillRuns()
        {
            _config = new PlayerMotionConfig(dashSpeed: 40);
            _motor = new CharacterControllerMotor(_controller, _follower, _config);
            var wall = AddWall(2);
            yield return null;
            var r = NewRules();
            float initialY = _controller.transform.position.y;
            r.AcceptDash(1);
            var hit = Step(r, .07f); // 2.8m requested against an 8cm wall.
            Assert.That(hit.ActualDeltaS, Is.LessThan(1));
            Assert.That(r.DashBlocked, Is.True);
            Assert.That(r.DashActive, Is.True);
            Assert.That(r.DashElapsed, Is.EqualTo(.07f).Within(.0001f));
            Assert.That(_controller.transform.position.x + _controller.radius,
                Is.LessThanOrEqualTo(wall.transform.position.x - .04f + .04f));
            Step(r, .07f);
            Assert.That(r.DashActive, Is.True);
            Assert.That(r.DashElapsed, Is.EqualTo(.14f).Within(.0001f));
            Assert.That(_controller.transform.position.y, Is.EqualTo(initialY).Within(.015f));
            Step(r, .07f);
            Assert.That(r.DashActive, Is.False);
            Assert.That(r.DashEndedThisStep, Is.True);
            Assert.That(r.DashElapsed, Is.EqualTo(.2f).Within(.0001f));
            Assert.That(_follower.S, Is.LessThan(2));
            Assert.That(_follower.Path, Is.SameAs(_path));
        }

        [UnityTest]
        public IEnumerator AirDashHoldsWorldHeightThenFallsOnlyForExpirationRemainder()
        {
            yield return null;
            var r = NewRules();
            float initialY = _controller.transform.position.y, initialS = _follower.S;
            r.AcceptDash(1);
            Step(r, .07f);
            Assert.That(_controller.transform.position.y, Is.EqualTo(initialY).Within(.015f));
            Step(r, .07f);
            Assert.That(_controller.transform.position.y, Is.EqualTo(initialY).Within(.015f));
            Step(r, .07f);
            Assert.That(r.HasSplitMotion, Is.True);
            Assert.That(r.DashEndedThisStep, Is.True);
            Assert.That(r.DashFall, Is.True);
            float expectedY = initialY - .5f * _config.Gravity * .01f * .01f;
            Assert.That(_controller.transform.position.y, Is.EqualTo(expectedY).Within(.001f));
            Assert.That(_follower.S - initialS, Is.EqualTo(2).Within(.025f));
            float endedS = _follower.S;
            Step(r, .07f);
            expectedY = initialY - .5f * _config.Gravity * .08f * .08f;
            Assert.That(_controller.transform.position.y, Is.EqualTo(expectedY).Within(.002f));
            Assert.That(_follower.S, Is.EqualTo(endedS).Within(.005f));
            Assert.That(r.DashEndedThisStep, Is.False);
        }

        [UnityTest]
        public IEnumerator EndpointClipsDashButPreservesRemainderAndSubsequentVerticalFall()
        {
            _controller.enabled = false;
            _follower.Initialize(_path, _path.Length - .3f);
            _controller.transform.position = _path.Evaluate(_follower.S) + Vector3.up * 2;
            _controller.enabled = true;
            Physics.SyncTransforms();
            yield return null;
            var r = NewRules();
            float initialY = _controller.transform.position.y;
            r.AcceptDash(1);
            Step(r, .14f);
            Assert.That(r.DashActive, Is.True);
            Assert.That(r.DashBlocked, Is.True);
            Assert.That(_follower.S, Is.EqualTo(_path.Length).Within(.025f));
            Assert.That(_controller.transform.position.y, Is.EqualTo(initialY).Within(.015f));
            Step(r, .14f); // .06s dash, followed by .08s falling at an endpoint.
            Assert.That(r.DashEndedThisStep, Is.True);
            Assert.That(r.DashFall, Is.True);
            Assert.That(r.DashBlocked, Is.True);
            Assert.That(r.IsGrounded, Is.False);
            Assert.That(_controller.transform.position.y,
                Is.EqualTo(initialY - .5f * _config.Gravity * .08f * .08f).Within(.002f));
            Step(r, .02f);
            Assert.That(_follower.S, Is.EqualTo(_path.Length).Within(.025f));
            Assert.That(_controller.transform.position.y,
                Is.EqualTo(initialY - .5f * _config.Gravity * .1f * .1f).Within(.002f));
        }

        [UnityTest]
        public IEnumerator CurvedSplineDashFollowsArcLengthAndCannotTunnelThroughTangentAlignedThinWall()
        {
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.AutoSmooth);
            spline.Add(new BezierKnot(new Vector3(3, 0, 3)), TangentMode.AutoSmooth);
            spline.Add(new BezierKnot(new Vector3(6, 0, 0)), TangentMode.AutoSmooth);
            _path.GetComponent<SplineContainer>().Spline = spline;
            _path.Rebuild();
            _config = new PlayerMotionConfig(dashSpeed: 40, maxPathChordError: .005f);
            _motor = new CharacterControllerMotor(_controller, _follower, _config);
            _controller.enabled = false;
            _follower.Initialize(_path, 1);
            _controller.transform.position = _path.Evaluate(1) + Vector3.up * 2;
            _controller.enabled = true;
            Physics.SyncTransforms();
            yield return null;
            Assert.That(Vector3.Angle(_path.Tangent(1), _path.Tangent(5)), Is.GreaterThan(20),
                "This regression must exercise a continuous curved spline, not a rotated straight segment.");
            float initialY = _controller.transform.position.y;
            var free = NewRules();
            free.AcceptDash(1);
            var freeResult = Step(free, .1f);
            Assert.That(freeResult.ActualDeltaS, Is.EqualTo(4).Within(.035f));
            Assert.That(_follower.S, Is.EqualTo(5).Within(.035f));
            Assert.That(_follower.Path, Is.SameAs(_path));
            Assert.That(free.DashBlocked, Is.False);
            Assert.That(_controller.transform.position.y, Is.EqualTo(initialY).Within(.015f));
            var expected = _path.Evaluate(_follower.S);
            var actual = _controller.transform.position;
            Assert.That(Vector2.Distance(new Vector2(actual.x, actual.z),
                new Vector2(expected.x, expected.z)), Is.LessThan(.035f));

            // Replay from the same location with an 8cm wall normal to the curved path tangent.
            _controller.enabled = false;
            _follower.Initialize(_path, 1);
            _controller.transform.position = _path.Evaluate(1) + Vector3.up * 2;
            _controller.enabled = true;
            var wall = new GameObject("CurvedPathThinWall");
            wall.transform.SetParent(_root.transform, false);
            const float wallS = 3;
            var tangent = _path.Tangent(wallS);
            tangent.y = 0;
            tangent.Normalize();
            wall.transform.position = _path.Evaluate(wallS) + Vector3.up * 2;
            wall.transform.rotation = Quaternion.LookRotation(tangent, Vector3.up);
            wall.AddComponent<BoxCollider>().size = new Vector3(8, 10, .08f);
            _motor = new CharacterControllerMotor(_controller, _follower, _config);
            Physics.SyncTransforms();
            yield return null;
            var blocked = NewRules();
            blocked.AcceptDash(1);
            var hit = Step(blocked, .1f);
            Assert.That(hit.ActualDeltaS, Is.GreaterThan(.1f));
            Assert.That(hit.ActualDeltaS, Is.LessThan(2.1f));
            Assert.That(_follower.S, Is.LessThan(wallS));
            Assert.That(blocked.DashBlocked, Is.True);
            Assert.That(blocked.DashActive, Is.True);
            Assert.That(blocked.DashElapsed, Is.EqualTo(.1f).Within(.0001f));
            Assert.That(Vector3.Dot(_controller.transform.position - wall.transform.position, tangent),
                Is.LessThanOrEqualTo(-_controller.radius + .04f));
            Assert.That(_controller.transform.position.y, Is.EqualTo(initialY).Within(.015f));
            Step(blocked, .07f);
            Assert.That(blocked.DashActive, Is.True);
            Assert.That(Vector3.Dot(_controller.transform.position - wall.transform.position, tangent),
                Is.LessThanOrEqualTo(0));
            Step(blocked, .07f);
            Assert.That(blocked.DashActive, Is.False);
            Assert.That(blocked.DashEndedThisStep, Is.True);
            Assert.That(_follower.Path, Is.SameAs(_path));
        }

        [UnityTest]
        public IEnumerator SplitDashHitsForwardWallBeforeOppositeOrdinaryMotionEvenWhenNetRequestIsZero()
        {
            // 2m forward dash + .1s * -20m/s = zero net request. A combined Move would miss the wall.
            _config = new PlayerMotionConfig(walkSpeed: 20);
            _motor = new CharacterControllerMotor(_controller, _follower, _config);
            AddWall(1.8f);
            yield return null;
            var r = NewRules(true);
            float initialS = _follower.S;
            r.AcceptMove(-1); r.AcceptDash(1);
            var net = r.BeginStep(.3f);
            Assert.That(net.DeltaS, Is.EqualTo(0).Within(.0001f));
            Assert.That(r.HasSplitMotion, Is.True);
            Assert.That(r.FirstMotion.DeltaS, Is.EqualTo(2).Within(.0001f));
            Assert.That(r.SecondMotion.DeltaS, Is.EqualTo(-2).Within(.0001f));
            var first = _motor.Move(r.FirstMotion, r.FirstMotionDuration);
            float turnS = _follower.S;
            Assert.That(first.ActualDeltaS, Is.GreaterThan(.1f));
            Assert.That(first.ActualDeltaS, Is.LessThan(.8f));
            Assert.That(turnS, Is.LessThan(1.8f));
            var second = _motor.Move(r.SecondMotion, r.SecondMotionDuration);
            Assert.That(second.ActualDeltaS, Is.LessThan(-1));
            r.CompleteStep(Combine(first, second), first.ActualDeltaS);
            Assert.That(r.DashBlocked, Is.True);
            Assert.That(r.DashEndedThisStep, Is.True);
            Assert.That(r.DashActive, Is.False);
            Assert.That(_follower.S, Is.LessThan(initialS - .5f),
                "The reverse remainder must execute from the actual wall stop, not from a net-zero shortcut.");
            Assert.That(_follower.Path, Is.SameAs(_path));
        }
    }
}
