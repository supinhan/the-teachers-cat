using System.Collections;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>最终位置墙探测独立回归；不经过规则或玩家行为组件。</summary>
    public sealed class PlayerMotionWallProbeTests
    {
        private GameObject _root;
        private GameplayPath _path;
        private PathFollower _follower;
        private CharacterController _controller;
        private CharacterControllerMotor _motor;

        [SetUp]
        public void SetUp() => CreateRig(Vector3.right);

        private void CreateRig(Vector3 direction)
        {
            if (_root) Object.DestroyImmediate(_root);
            _root = new GameObject("PlayerMotionWallProbeTests");
            _root.transform.position = new Vector3(1800, 200, 1800);
            var pathObject = new GameObject("Path");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(direction * 10), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
            var player = new GameObject("Motor");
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

        private BoxCollider Box(string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = center;
            var collider = go.AddComponent<BoxCollider>();
            collider.size = size;
            Physics.SyncTransforms();
            return collider;
        }

        private MotorResult Idle()
        {
            Physics.SyncTransforms();
            return _motor.Move(new PathMotionRequest(0, 0), .02f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator IdleContactDoesNotMoveOrRequireCollisionCallback()
        {
            Box("Wall", new Vector3(1.77f, 3, 0), new Vector3(1, 6, 4));
            yield return null;
            Vector3 before = _controller.transform.position;
            MotorResult first = Idle();
            Assert.That(first.WallContact, Is.True);
            Assert.That(first.WallAwayDirection, Is.EqualTo(-1));
            Assert.That(first.WallNormalX, Is.LessThan(-.99f));
            Assert.That(first.WallContactEpoch, Is.EqualTo(1));
            for (int i = 0; i < 5; i++)
            {
                MotorResult next = Idle();
                Assert.That(next.WallContact, Is.True);
                Assert.That(next.WallContactEpoch, Is.EqualTo(first.WallContactEpoch));
            }
            Assert.That(Vector3.Distance(before, _controller.transform.position), Is.LessThan(.001f));
        }

        [UnityTest]
        public IEnumerator LeavingAndReturningCreatesExactlyOneNewEpoch()
        {
            Box("Wall", new Vector3(1.77f, 3, 0), new Vector3(1, 6, 4));
            yield return null;
            MotorResult first = Idle();
            MotorResult leave = _motor.Move(new PathMotionRequest(-.3f, 0), .02f);
            Assert.That(leave.WallContact, Is.False);
            Assert.That(leave.WallAwayDirection, Is.Zero);
            Assert.That(leave.WallContactEpoch, Is.EqualTo(first.WallContactEpoch));
            MotorResult back = _motor.Move(new PathMotionRequest(.3f, 0), .02f);
            Assert.That(back.WallContact, Is.True);
            Assert.That(back.WallContactEpoch, Is.EqualTo(first.WallContactEpoch + 1));
            Assert.That(Idle().WallContactEpoch, Is.EqualTo(back.WallContactEpoch));
        }

        [UnityTest]
        public IEnumerator PositiveZPathUsesPathRelativeAwaySign()
        {
            CreateRig(Vector3.forward);
            Box("ForwardWall", new Vector3(0, 3, 1.77f), new Vector3(4, 6, 1));
            yield return null;
            MotorResult result = Idle();
            Assert.That(result.WallContact, Is.True);
            Assert.That(result.WallNormalZ, Is.LessThan(-.99f));
            Assert.That(result.WallAwayDirection, Is.EqualTo(-1));
        }

        [UnityTest]
        public IEnumerator NegativeZPathUsesPathRelativeAwaySign()
        {
            CreateRig(Vector3.back);
            // 墙在路径后方：法线为 -Z，但离墙应沿路径正方向（-Z）。
            Box("RearWall", new Vector3(0, 3, -.23f), new Vector3(4, 6, 1));
            yield return null;
            MotorResult result = Idle();
            Assert.That(result.WallContact, Is.True);
            Assert.That(result.WallNormalZ, Is.LessThan(-.99f));
            Assert.That(result.WallAwayDirection, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator TriggerAndPathSideDoNotCountAsWall()
        {
            Box("Trigger", new Vector3(1.77f, 3, 0), new Vector3(1, 6, 4)).isTrigger = true;
            Box("PathSide", new Vector3(1, 3, .77f), new Vector3(5, 6, 1));
            yield return null;
            Assert.That(Idle().WallContact, Is.False);
        }

        [UnityTest]
        public IEnumerator IgnoredPairAndLayerDoNotCountAsWall()
        {
            var wall = Box("IgnoredWall", new Vector3(1.77f, 3, 0), new Vector3(1, 6, 4));
            Physics.IgnoreCollision(_controller, wall, true);
            yield return null;
            Assert.That(Idle().WallContact, Is.False);
            Physics.IgnoreCollision(_controller, wall, false);
            int originalLayer = wall.gameObject.layer;
            const int ignoredLayer = 31;
            bool originalIgnore = Physics.GetIgnoreLayerCollision(_controller.gameObject.layer, ignoredLayer);
            try
            {
                wall.gameObject.layer = ignoredLayer;
                Physics.IgnoreLayerCollision(_controller.gameObject.layer, ignoredLayer, true);
                Assert.That(Idle().WallContact, Is.False);
            }
            finally
            {
                Physics.IgnoreLayerCollision(_controller.gameObject.layer, ignoredLayer, originalIgnore);
                wall.gameObject.layer = originalLayer;
            }
        }

        [UnityTest]
        public IEnumerator ChildColliderIsNotAnExternalWall()
        {
            var child = Box("Child", new Vector3(1.77f, 3, 0), new Vector3(1, 6, 4));
            child.transform.SetParent(_controller.transform, true);
            yield return null;
            Assert.That(Idle().WallContact, Is.False);
        }

        [UnityTest]
        public IEnumerator MovingAboveWallTopClearsFinalContactButKeepsStepHit()
        {
            Box("LowWall", new Vector3(1.77f, 1.5f, 0), new Vector3(1, 3, 4));
            yield return null;
            MotorResult first = Idle();
            Assert.That(first.WallContact, Is.True);
            // 开始阶段撞墙，但本步最终胶囊已完全高于墙顶。
            MotorResult over = _motor.Move(new PathMotionRequest(.6f, 3), .02f);
            Assert.That(over.SideHit, Is.True);
            Assert.That(over.WallContact, Is.False);
            Assert.That(over.WallAwayDirection, Is.Zero);
            Assert.That(over.WallContactEpoch, Is.EqualTo(first.WallContactEpoch));
        }

        [UnityTest]
        public IEnumerator CompoundFacesUseStableIdTieBreakAndDoNotRestartEpochOnFaceChange()
        {
            var right = Box("Right", new Vector3(1.77f, 3, 0), new Vector3(1, 6, 4));
            var left = Box("Left", new Vector3(.23f, 3, 0), new Vector3(1, 6, 4));
            yield return null;
            int expected = right.GetInstanceID() < left.GetInstanceID() ? -1 : 1;
            MotorResult first = Idle();
            Assert.That(first.WallContact, Is.True);
            Assert.That(first.WallAwayDirection, Is.EqualTo(expected));
            for (int i = 0; i < 8; i++)
                Assert.That(Idle().WallAwayDirection, Is.EqualTo(expected));
            var chosen = expected == -1 ? right : left;
            chosen.enabled = false;
            MotorResult switched = Idle();
            Assert.That(switched.WallAwayDirection, Is.EqualTo(-expected));
            Assert.That(switched.WallContactEpoch, Is.EqualTo(first.WallContactEpoch));
        }

        [UnityTest]
        public IEnumerator FaceScoreBeatsInstanceIdAndConfiguredThresholdRejectsObliqueFace()
        {
            // 法线与切线夹角 30 度，面到角色中心的法向距离为 .27。
            var oblique = Box("Oblique", new Vector3(1 + .77f / Mathf.Cos(30 * Mathf.Deg2Rad), 3, 0),
                new Vector3(1, 6, 4));
            oblique.transform.localRotation = Quaternion.Euler(0, 30, 0);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(Idle().WallContact, Is.True);
            _motor = new CharacterControllerMotor(_controller, _follower,
                new PlayerMotionConfig(wallNormalThreshold: .95f));
            Assert.That(Idle().WallContact, Is.False);
            var straight = Box("Straight", new Vector3(.23f, 3, 0), new Vector3(1, 6, 4));
            _motor = new CharacterControllerMotor(_controller, _follower, PlayerMotionConfig.Default);
            MotorResult result = Idle();
            Assert.That(result.WallContact, Is.True);
            Assert.That(result.WallAwayDirection, Is.EqualTo(1));
            Assert.That(result.WallNormalX, Is.GreaterThan(.99f));
            Assert.That(straight.enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator WalkableSlopeDoesNotCountAsWall()
        {
            _controller.slopeLimit = 60;
            var slope = Box("WalkableSlope", new Vector3(1 + .77f / Mathf.Cos(45 * Mathf.Deg2Rad), 2.25f, 0),
                new Vector3(1, 6, 4));
            slope.transform.localRotation = Quaternion.Euler(0, 0, -45);
            yield return null;
            Assert.That(Idle().WallContact, Is.False);
        }

        [UnityTest]
        public IEnumerator RealMotorContactRefreshesRulesAndNewPressJumpsAwayWithoutCallback()
        {
            Box("JumpWall", new Vector3(2.2f, 4, 0), new Vector3(1, 8, 4));
            yield return null;
            var rules = new PlayerRules(PlayerMotionConfig.Default,
                new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.DoubleJump, SkillIds.WallReset }));
            rules.Reset(true);
            rules.AcceptMove(1);
            rules.PressJump(1);
            bool refreshed = false;
            for (int i = 0; i < 20; i++)
            {
                MotorResult result = _motor.Move(rules.BeginStep(.02f), .02f);
                rules.CompleteStep(result);
                if (!rules.WallRefreshedThisStep) continue;
                Assert.That(result.WallContact, Is.True);
                Assert.That(result.WallAwayDirection, Is.EqualTo(-1));
                refreshed = true;
                break;
            }
            Assert.That(refreshed, Is.True);
            Assert.That(rules.WallJumpArmed, Is.True);
            rules.ReleaseJump();
            // 新空中操控允许立即按回墙；本例验证松键后仍保留墙跳离墙初速。
            rules.AcceptMove(0);
            rules.PressJump(2);
            PathMotionRequest away = rules.BeginStep(.02f);
            Assert.That(rules.WallJumpStartedThisStep, Is.True);
            Assert.That(away.DeltaS, Is.LessThan(0));
            Assert.That(away.DeltaY, Is.GreaterThan(0));
            MotorResult departed = _motor.Move(away, .02f);
            rules.CompleteStep(departed);
            Assert.That(departed.WallContact, Is.False);
            Assert.That(rules.LastConsumedJumpSequence, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator GroundCeilingAndLargeGapDoNotCountAsWall()
        {
            Box("Floor", new Vector3(1, 1.48f, 0), new Vector3(10, 1, 10));
            Box("Ceiling", new Vector3(1, 4.02f, 0), new Vector3(10, 1, 10));
            Box("DistantWall", new Vector3(1.9f, 3, 0), new Vector3(1, 2, 4));
            yield return null;
            Assert.That(Idle().WallContact, Is.False);
        }
    }
}
