using NUnit.Framework;
using TeachersCat.Core;

namespace TeachersCat.Tests
{
    public class InputCommandQueueTests
    {
        [Test]
        public void ShortTap_RetainsBothEdgesOnceAcrossMultipleSteps()
        {
            var queue = new InputCommandQueue();
            queue.RecordJump(true, 1);
            queue.RecordJump(false, 1.001);
            Assert.That(queue.JumpHeld, Is.False);
            Assert.That(queue.TryDequeue(out var press), Is.True);
            Assert.That(press.Kind, Is.EqualTo(GameplayInputCommandKind.JumpPressed));
            Assert.That(queue.TryDequeue(out var release), Is.True);
            Assert.That(release.Kind, Is.EqualTo(GameplayInputCommandKind.JumpReleased));
            Assert.That(release.Sequence, Is.GreaterThan(press.Sequence));
            Assert.That(queue.TryDequeue(out _), Is.False);
            Assert.That(queue.TryDequeue(out _), Is.False);
        }

        [Test]
        public void Boundary_DoesNotConsumeFuture_AndIsInclusive()
        {
            var queue = new InputCommandQueue();
            queue.RecordMove(1, 2);
            Assert.That(queue.TryDequeueThrough(1.99, out _), Is.False);
            Assert.That(queue.Count, Is.EqualTo(1));
            Assert.That(queue.TryDequeueThrough(double.NaN, out _), Is.False);
            Assert.That(queue.TryDequeueThrough(2, out var command), Is.True);
            Assert.That(command.Timestamp, Is.EqualTo(2));
        }

        [Test]
        public void EquivalentDirectionAndRepeatedHeld_DoNotCreateNewPress()
        {
            var queue = new InputCommandQueue();
            queue.RecordMove(-1, 1);
            queue.RecordMove(-1, 2); // 从 A 键改按左方向键，逻辑负方向仍保持按住。
            queue.RecordJump(true, 2);
            queue.RecordJump(true, 3);
            queue.RecordCrouch(true, 3);
            queue.RecordCrouch(true, 4);
            Assert.That(queue.Count, Is.EqualTo(3));
        }

        [Test]
        public void DirectionNeutralAndOppositeChanges_AreOrdered()
        {
            var queue = new InputCommandQueue();
            queue.RecordMove(-1, 1);
            queue.RecordMove(0, 2); // 同时按住相反方向：两边均不优先，结果为中立。
            queue.RecordMove(1, 3);
            foreach (float expected in new[] { -1f, 0f, 1f })
            {
                Assert.That(queue.TryDequeue(out var command), Is.True);
                Assert.That(command.Kind, Is.EqualTo(GameplayInputCommandKind.MoveChanged));
                Assert.That(command.Move, Is.EqualTo(expected));
            }
        }

        [Test]
        public void ClearWhileHeld_OnlyReset_ReleaseThenPressRequired()
        {
            var queue = new InputCommandQueue();
            queue.RecordJump(true, 1);
            queue.ClearGameplayState(2, 1, true, true);
            Assert.That(queue.Count, Is.EqualTo(1));
            Assert.That(queue.JumpHeld, Is.True);
            Assert.That(queue.CrouchHeld, Is.True);
            Assert.That(queue.TryDequeue(out var reset), Is.True);
            Assert.That(reset.Kind, Is.EqualTo(GameplayInputCommandKind.Reset));
            queue.RecordJump(true, 3);
            Assert.That(queue.Count, Is.Zero);
            queue.RecordJump(false, 4);
            queue.RecordJump(true, 5);
            Assert.That(queue.Count, Is.EqualTo(2));
        }

        [Test]
        public void DisabledTracking_ResumeDoesNotInventPress()
        {
            var queue = new InputCommandQueue();
            queue.SetGameplayEnabled(false, 1);
            queue.RecordJump(true, 2);
            queue.RecordMove(-1, 2);
            queue.SetGameplayEnabled(true, 3);
            Assert.That(queue.JumpHeld, Is.True);
            Assert.That(queue.Move, Is.EqualTo(-1));
            Assert.That(queue.TryDequeue(out var reset), Is.True);
            Assert.That(reset.Kind, Is.EqualTo(GameplayInputCommandKind.Reset));
            queue.RecordJump(true, 4);
            Assert.That(queue.Count, Is.Zero);
        }

        [Test]
        public void Overflow_DiscardsAmbiguousPressesAndPreservesReleasedHeld()
        {
            var queue = new InputCommandQueue(2);
            queue.RecordJump(true, 1);
            queue.RecordCrouch(true, 2);
            queue.RecordJump(false, 3);
            Assert.That(queue.OverflowCount, Is.EqualTo(1));
            Assert.That(queue.JumpHeld, Is.False);
            Assert.That(queue.CrouchHeld, Is.True);
            Assert.That(queue.Count, Is.EqualTo(1));
            Assert.That(queue.TryDequeue(out var reset), Is.True);
            Assert.That(reset.Kind, Is.EqualTo(GameplayInputCommandKind.Reset));
            Assert.That(reset.Sequence, Is.EqualTo(3));
        }

        [Test]
        public void Stress_WraparoundAndOverflowNeverDuplicateSequences()
        {
            var queue = new InputCommandQueue(3);
            long previous = 0;
            for (int i = 0; i < 10000; ++i)
            {
                queue.RecordJump(i % 2 == 0, i);
                if (i % 5 != 0) continue;
                while (queue.TryDequeue(out var command))
                {
                    Assert.That(command.Sequence, Is.GreaterThan(previous));
                    previous = command.Sequence;
                }
            }
            Assert.That(queue.OverflowCount, Is.GreaterThan(0));
            Assert.That(queue.JumpHeld, Is.False);
        }

        [Test]
        public void DashKey_CarriesHeldMove()
        {
            var queue = new InputCommandQueue();
            queue.RecordMove(-1, 1);
            queue.RecordDash(2);
            Assert.That(queue.TryDequeue(out _), Is.True);
            Assert.That(queue.TryDequeue(out var dash), Is.True);
            Assert.That(dash.Kind, Is.EqualTo(GameplayInputCommandKind.DashPressed));
            Assert.That(dash.Move, Is.EqualTo(-1));
        }

        [Test]
        public void LateCallbacks_AreMonotonicAndConsumedOnce()
        {
            var queue = new InputCommandQueue();
            queue.RecordJump(true, 5);
            queue.RecordJump(false, 4);
            Assert.That(queue.TryDequeueThrough(5, out var first), Is.True);
            Assert.That(queue.TryDequeueThrough(5, out var second), Is.True);
            Assert.That(second.Timestamp, Is.GreaterThanOrEqualTo(first.Timestamp));
            Assert.That(queue.TryDequeueThrough(5, out _), Is.False);
        }
    }
}
