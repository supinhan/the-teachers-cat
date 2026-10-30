using System.Collections;
using NUnit.Framework;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>首阶段边界：平台只移动自身，角色阻挡时整步拒绝，没有乘员携带或推挤保证。</summary>
    public sealed class MovingPlatformMotionTests
    {
        private GameObject _root;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("MovingPlatformMotionTests");
            _root.transform.position = new Vector3(5000, 500, 5000);
        }

        private MovingPlatform Platform(Vector3 offset)
        {
            var go = new GameObject("Platform");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = offset;
            var box = go.AddComponent<BoxCollider>();
            box.size = Vector3.one;
            return go.AddComponent<MovingPlatform>();
        }

        private BoxCollider Box(Vector3 offset, Vector3 size)
        {
            var go = new GameObject("Obstacle");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = offset;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        private CharacterController Character(Vector3 offset)
        {
            var go = new GameObject("Character");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = offset;
            var controller = go.AddComponent<CharacterController>();
            controller.height = 2f;
            controller.radius = .3f;
            controller.center = Vector3.up;
            controller.skinWidth = .01f;
            controller.stepOffset = 0f;
            return controller;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PrepareDoesNotMoveAndFixedCommitPublishesWorldSnapshot()
        {
            var platform = Platform(Vector3.zero);
            Vector3 before = platform.transform.position;
            Assert.That(platform.TryPrepareMove(Vector3.right * 2f, .1f), Is.True);
            Assert.That(platform.transform.position, Is.EqualTo(before));
            Assert.That(platform.StepSequence, Is.Zero);
            Assert.That(platform.CommitPreparedMove(), Is.False, "[MovingPlatform] 帧内不能抢先提交。");
            yield return new WaitForFixedUpdate();
            Assert.That(platform.PreviousWorldPosition, Is.EqualTo(before));
            Assert.That(platform.CurrentWorldPosition, Is.EqualTo(before + Vector3.right * 2f));
            Assert.That(platform.ActualDelta, Is.EqualTo(Vector3.right * 2f));
            Assert.That(platform.Velocity, Is.EqualTo(Vector3.right * 20f));
            Assert.That(platform.StepSequence, Is.EqualTo(1UL));
            Assert.That(platform.HasPreparedMove, Is.False);
        }

        [UnityTest]
        public IEnumerator NoExternalRequestMeansNoAutonomousMotionAndIdleClearsVelocity()
        {
            var platform = Platform(Vector3.zero);
            Vector3 start = platform.transform.position;
            yield return new WaitForFixedUpdate();
            Assert.That(platform.transform.position, Is.EqualTo(start));
            Assert.That(platform.StepSequence, Is.Zero);
            Assert.That(platform.TryMove(Vector3.right, .02f), Is.True);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(platform.transform.position, Is.EqualTo(start + Vector3.right));
            Assert.That(platform.ActualDelta, Is.EqualTo(Vector3.zero));
            Assert.That(platform.Velocity, Is.EqualTo(Vector3.zero));
            Assert.That(platform.StepSequence, Is.EqualTo(1UL));
        }

        [UnityTest]
        public IEnumerator ThinWallAndCeilingRejectWholeSweepBeforeEndpoint()
        {
            var platform = Platform(Vector3.zero);
            Box(new Vector3(2, 0, 0), new Vector3(.02f, 4, 4));
            Box(new Vector3(0, 2, 0), new Vector3(4, .02f, 4));
            Vector3 before = platform.transform.position;
            Assert.That(platform.TryMove(Vector3.right * 5, .02f), Is.False);
            Assert.That(platform.TryMove(Vector3.up * 5, .02f), Is.False);
            yield return new WaitForFixedUpdate();
            Assert.That(platform.transform.position, Is.EqualTo(before));
            Assert.That(platform.StepSequence, Is.Zero);
        }

        [UnityTest]
        public IEnumerator CharacterInSweepIsNotTeleportedOrPushedEvenWithCeiling()
        {
            var platform = Platform(Vector3.zero);
            var character = Character(new Vector3(2, -.5f, 0));
            Box(new Vector3(2, 1.7f, 0), new Vector3(2, .2f, 2));
            Vector3 playerBefore = character.transform.position;
            Vector3 platformBefore = platform.transform.position;
            Assert.That(platform.TryMove(Vector3.right * 5, .02f), Is.False);
            yield return new WaitForFixedUpdate();
            Assert.That(platform.transform.position, Is.EqualTo(platformBefore));
            Assert.That(character.transform.position, Is.EqualTo(playerBefore));
            Assert.That(Physics.GetIgnoreCollision(platform.Collider, character), Is.False);
        }

        [UnityTest]
        public IEnumerator ObstacleAddedAfterPrepareCancelsCommitWithoutPartialMotion()
        {
            var platform = Platform(Vector3.zero);
            Vector3 before = platform.transform.position;
            Assert.That(platform.TryMove(Vector3.right * 4, .02f), Is.True);
            Box(new Vector3(2, 0, 0), new Vector3(.05f, 2, 2));
            yield return new WaitForFixedUpdate();
            Assert.That(platform.transform.position, Is.EqualTo(before));
            Assert.That(platform.ActualDelta, Is.EqualTo(Vector3.zero));
            Assert.That(platform.Velocity, Is.EqualTo(Vector3.zero));
            Assert.That(platform.StepSequence, Is.EqualTo(1UL));
        }

        [UnityTest]
        public IEnumerator TwoPlatformsHaveIndependentRequestsSnapshotsAndLifecycle()
        {
            int baseline = MovingPlatform.Count;
            var first = Platform(Vector3.zero);
            var second = Platform(Vector3.forward * 8);
            Assert.That(MovingPlatform.Count, Is.EqualTo(baseline + 2));
            Box(Vector3.right * 2, new Vector3(.05f, 3, 3));
            Assert.That(first.TryMove(Vector3.right * 4, .02f), Is.False);
            Assert.That(second.TryMove(Vector3.left, .02f), Is.True);
            Vector3 firstStart = first.transform.position;
            Vector3 secondStart = second.transform.position;
            yield return new WaitForFixedUpdate();
            Assert.That(first.transform.position, Is.EqualTo(firstStart));
            Assert.That(first.StepSequence, Is.Zero);
            Assert.That(second.transform.position, Is.EqualTo(secondStart + Vector3.left));
            Assert.That(second.StepSequence, Is.EqualTo(1UL));
            Assert.That(second.TryMove(Vector3.left, .02f), Is.True);
            first.enabled = false;
            Assert.That(MovingPlatform.Count, Is.EqualTo(baseline + 1));
            yield return new WaitForFixedUpdate();
            Assert.That(second.StepSequence, Is.EqualTo(2UL));
            Assert.That(second.ActualDelta, Is.EqualTo(Vector3.left));
            first.enabled = true;
            Assert.That(MovingPlatform.Count, Is.EqualTo(baseline + 2));
            Assert.That(first.HasPreparedMove, Is.False);
            Assert.That(first.Velocity, Is.EqualTo(Vector3.zero));
        }

        [UnityTest]
        public IEnumerator DisableCancelsPendingRequestAndNotifiesOnlyItsOwnInstance()
        {
            var first = Platform(Vector3.zero);
            var second = Platform(Vector3.forward * 8);
            MovingPlatform unavailable = null;
            System.Action<MovingPlatform> handler = value => unavailable = value;
            MovingPlatform.Unavailable += handler;
            try
            {
                Assert.That(first.TryMove(Vector3.right, .02f), Is.True);
                Vector3 before = first.transform.position;
                first.enabled = false;
                Assert.That(unavailable, Is.SameAs(first));
                Assert.That(second.isActiveAndEnabled, Is.True);
                first.enabled = true;
                yield return new WaitForFixedUpdate();
                Assert.That(first.transform.position, Is.EqualTo(before));
                Assert.That(first.HasPreparedMove, Is.False);
            }
            finally { MovingPlatform.Unavailable -= handler; }
        }

        [Test]
        public void InvalidInputTransformAndInitialOverlapRejectAndCancelOldRequest()
        {
            var platform = Platform(Vector3.zero);
            Assert.That(platform.TryMove(Vector3.right, .02f), Is.True);
            Assert.That(platform.TryMove(Vector3.right, 0), Is.False);
            Assert.That(platform.HasPreparedMove, Is.False);
            Assert.That(platform.TryMove(new Vector3(float.NaN, 0, 0), .02f), Is.False);
            Assert.That(platform.TryMove(Vector3.right * 65, .02f), Is.False);
            platform.transform.localScale = Vector3.one * 2;
            Assert.That(platform.TryMove(Vector3.right, .02f), Is.False);
            platform.transform.localScale = Vector3.one;
            platform.transform.rotation = Quaternion.Euler(0, 10, 0);
            Assert.That(platform.TryMove(Vector3.right, .02f), Is.False);
            platform.transform.rotation = Quaternion.identity;
            Box(Vector3.zero, Vector3.one);
            Assert.That(platform.TryMove(Vector3.right, .02f), Is.False);
        }

        [UnityTest]
        public IEnumerator RiderOverlappingTopIsRejectedRatherThanClaimingCarriage()
        {
            var platform = Platform(Vector3.zero);
            var character = Character(new Vector3(0, .49f, 0));
            Vector3 before = character.transform.position;
            Assert.That(platform.TryMove(Vector3.up, .02f), Is.False);
            Assert.That(platform.TryMove(Vector3.right, .02f), Is.False);
            yield return new WaitForFixedUpdate();
            Assert.That(character.transform.position, Is.EqualTo(before));
            Assert.That(platform.StepSequence, Is.Zero);
        }

        [Test]
        public void FullQueryBufferFailsClosedAndIgnoredPairIsNotModified()
        {
            var platform = Platform(Vector3.zero);
            var obstacle = Box(Vector3.right * 2, Vector3.one);
            Physics.IgnoreCollision(platform.Collider, obstacle, true);
            Assert.That(platform.TryMove(Vector3.right * 4, .02f), Is.True);
            Assert.That(Physics.GetIgnoreCollision(platform.Collider, obstacle), Is.True);
            // 大量候选即使全为忽略对，也不能从截断结果宣称路径安全。
            for (int i = 0; i < 64; i++)
            {
                var crowded = Box(Vector3.zero, Vector3.one);
                Physics.IgnoreCollision(platform.Collider, crowded, true);
            }
            Assert.That(platform.TryMove(Vector3.right, .02f), Is.False);
            Assert.That(platform.HasPreparedMove, Is.False);
            Assert.That(Physics.GetIgnoreCollision(platform.Collider, obstacle), Is.True);
        }

        [Test]
        public void TriggerDoesNotBlockAndNoCollisionOwnershipIsTaken()
        {
            var platform = Platform(Vector3.zero);
            var trigger = Box(Vector3.right * 2, new Vector3(.1f, 4, 4));
            trigger.isTrigger = true;
            Assert.That(platform.TryMove(Vector3.right * 4, .02f), Is.True);
            Assert.That(Physics.GetIgnoreCollision(platform.Collider, trigger), Is.False);
        }
    }
}
