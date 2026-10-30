using System.Collections;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>真实三维角色控制器的回归测试，不依赖玩家输入与场景资产。</summary>
    public sealed class PlayerMotionMotorTests
    {
        private GameObject _root;
        private GameplayPath _path;
        private PathFollower _follower;
        private CharacterController _controller;
        private CharacterControllerMotor _motor;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("PlayerMotionMotorTests");
            // 将物理测试对象放在远处，避免干扰已打开场景中的内容。
            _root.transform.position = new Vector3(1000, 100, 1000);
            var pathObject = new GameObject("SinglePath");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(new Vector3(10, 0, 0)), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
            var player = new GameObject("MotorOnlyPlayer");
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
            _motor = new CharacterControllerMotor(_controller, _follower, PlayerMotionConfig.Default);
            Physics.SyncTransforms();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PathEndpointClipsHorizontalButPreservesVerticalAndAllowsReverse()
        {
            yield return null;
            float initialY = _controller.transform.position.y;
            MotorResult endpoint = _motor.Move(new PathMotionRequest(20, -1), .02f);
            Assert.That(_follower.Path, Is.SameAs(_path));
            Assert.That(_follower.S, Is.EqualTo(_path.Length).Within(.025f));
            Assert.That(endpoint.ActualDeltaS, Is.EqualTo(9).Within(.025f));
            Assert.That(endpoint.ActualDeltaY, Is.EqualTo(-1).Within(.025f));
            Assert.That(_controller.transform.position.y, Is.EqualTo(initialY - 1).Within(.025f));
            Assert.That(endpoint.Grounded, Is.False);
            MotorResult reversed = _motor.Move(new PathMotionRequest(-1, -.2f), .02f);
            Assert.That(reversed.ActualDeltaS, Is.EqualTo(-1).Within(.025f));
            Assert.That(_follower.S, Is.EqualTo(_path.Length - 1).Within(.025f));
        }

        [UnityTest]
        public IEnumerator FixedJumpReturnsToFloorWithoutChangingPath()
        {
            var floor = new GameObject("Floor");
            floor.transform.SetParent(_root.transform, false);
            floor.transform.localPosition = new Vector3(5, -.5f, 0);
            floor.AddComponent<BoxCollider>().size = new Vector3(30, 1, 10);
            _controller.transform.position = _path.Evaluate(1) + Vector3.up * .02f;
            Physics.SyncTransforms();
            yield return null;
            var rules = new PlayerRules(PlayerMotionConfig.Default, ChapterAbilitySet.Initial);
            rules.Reset(false);
            for (int i = 0; i < 20 && !rules.IsGrounded; i++)
            {
                var request = rules.BeginStep(.02f);
                rules.CompleteStep(_motor.Move(request, .02f));
            }
            Assert.That(rules.IsGrounded, Is.True);
            float initialY = _controller.transform.position.y;
            float peak = initialY;
            rules.AcceptMove(1); rules.PressJump(1);
            for (int i = 0; i < 60; i++)
            {
                var request = rules.BeginStep(.02f);
                rules.CompleteStep(_motor.Move(request, .02f));
                peak = Mathf.Max(peak, _controller.transform.position.y);
                if (i > 0 && rules.IsGrounded) break;
            }
            Assert.That(peak - initialY, Is.EqualTo(2).Within(.06f));
            Assert.That(rules.IsGrounded, Is.True);
            Assert.That(_controller.transform.position.y, Is.EqualTo(initialY).Within(.04f));
            Assert.That(_follower.Path, Is.SameAs(_path));
        }

        [UnityTest]
        public IEnumerator DoubleJumpRestartsHeightAndLandsOnSamePath()
        {
            var floor = new GameObject("DoubleJumpFloor");
            floor.transform.SetParent(_root.transform, false);
            floor.transform.localPosition = new Vector3(5, -.5f, 0);
            floor.AddComponent<BoxCollider>().size = new Vector3(30, 1, 10);
            _controller.transform.position = _path.Evaluate(1) + Vector3.up * .02f;
            Physics.SyncTransforms();
            yield return null;
            var abilities = new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.DoubleJump });
            var rules = new PlayerRules(PlayerMotionConfig.Default, abilities);
            rules.Reset(false);
            for (int i = 0; i < 20 && !rules.IsGrounded; i++)
            {
                var request = rules.BeginStep(.02f); rules.CompleteStep(_motor.Move(request, .02f));
            }
            Assert.That(rules.IsGrounded, Is.True);
            float floorY = _controller.transform.position.y;
            rules.PressJump(1);
            for (int i = 0; i < 12; i++)
            {
                var request = rules.BeginStep(.02f); rules.CompleteStep(_motor.Move(request, .02f));
            }
            float bStartY = _controller.transform.position.y, peak = bStartY;
            rules.ReleaseJump(); rules.PressJump(2);
            for (int i = 0; i < 100; i++)
            {
                var request = rules.BeginStep(.02f); rules.CompleteStep(_motor.Move(request, .02f));
                peak = Mathf.Max(peak, _controller.transform.position.y);
                if (i == 0) Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.B));
                if (i > 0 && rules.IsGrounded) break;
            }
            Assert.That(peak - bStartY, Is.EqualTo(2).Within(.06f));
            Assert.That(rules.IsGrounded, Is.True);
            Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.None));
            Assert.That(_controller.transform.position.y, Is.EqualTo(floorY).Within(.04f));
            Assert.That(_follower.Path, Is.SameAs(_path));
        }

        [UnityTest]
        public IEnumerator LargeRequestCannotPassThroughThinThreeDimensionalWall()
        {
            var wall = new GameObject("ThinWall");
            wall.transform.SetParent(_root.transform, false);
            wall.transform.localPosition = new Vector3(4, 3, 0);
            var collider = wall.AddComponent<BoxCollider>();
            collider.size = new Vector3(.08f, 6, 6);
            Physics.SyncTransforms();
            yield return null;
            float before = _follower.S;
            MotorResult blocked = _motor.Move(new PathMotionRequest(7, 0), .02f);
            Assert.That(_follower.S, Is.GreaterThan(before));
            Assert.That(_follower.S, Is.LessThan(4f));
            Assert.That(_controller.transform.position.x + _controller.radius,
                Is.LessThanOrEqualTo(wall.transform.position.x - .04f + .04f));
            Assert.That(blocked.ActualDeltaS, Is.LessThan(3f));
            Assert.That(_follower.Path, Is.SameAs(_path));
            // 墙面法线与接触周期需要行为组件转发碰撞记录；此测试仅验证碰撞阻挡。
        }
    }
}
