using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>逻辑轴双击识别不依赖物理键，释放、反向、边界与重置回归。</summary>
    public sealed class DirectionDoubleTapTests
    {
        [TestCase(-1)] [TestCase(1)]
        public void ReleasedSameDirectionCreatesOnlyOneIntent(int direction)
        {
            var r = new DirectionDoubleTap(.25);
            Assert.That(r.Observe(direction, 1, 1), Is.Zero);
            Assert.That(r.Observe(0, 1.1, 2), Is.Zero);
            Assert.That(r.Observe(direction, 1.2, 3), Is.EqualTo(direction));
            Assert.That(r.Observe(direction, 1.21, 4), Is.Zero);
            Assert.That(r.Observe(0, 1.22, 5), Is.Zero);
            Assert.That(r.Observe(direction, 1.23, 6), Is.Zero);
        }
        [Test] public void HoldAndOppositeNeverCountAsSecondSamePress()
        {
            var r = new DirectionDoubleTap(.25);
            r.Observe(1, 1, 1);
            Assert.That(r.Observe(1, 1.1, 2), Is.Zero);
            Assert.That(r.Observe(-1, 1.12, 3), Is.Zero);
            r.Observe(0, 1.14, 4);
            Assert.That(r.Observe(1, 1.15, 5), Is.Zero);
        }
        [TestCase(.25, 1)] [TestCase(.251, 0)]
        public void WindowBoundaryIsInclusive(double delay, int expected)
        {
            var r = new DirectionDoubleTap(.25);
            r.Observe(1, 1, 1); r.Observe(0, 1.1, 2);
            Assert.That(r.Observe(1, 1 + delay, 3), Is.EqualTo(expected));
        }
        [Test] public void ResetSynchronizesHeldWithoutInventingFirstTap()
        {
            var r = new DirectionDoubleTap(.25);
            r.Observe(1, 1, 1); r.Reset(1);
            Assert.That(r.Observe(1, 1.1, 2), Is.Zero);
            r.Observe(0, 1.12, 3);
            Assert.That(r.Observe(1, 1.13, 4), Is.Zero);
            r.Observe(0, 1.14, 5);
            Assert.That(r.Observe(1, 1.15, 6), Is.EqualTo(1));
        }
        [Test] public void DuplicateSequencesAndOutOfOrderTimesCannotReplayDash()
        {
            var r = new DirectionDoubleTap(.25);
            r.Observe(1, 10, 1); r.Observe(0, 10.1, 2);
            Assert.That(r.Observe(1, 10.2, 2), Is.Zero);
            Assert.That(r.Observe(1, 9, 3), Is.Zero);
        }
        [Test] public void QueuedLogicalEdgesDriveDashWithoutDelayingFirstWalk()
        {
            var queue = new TeachersCat.Core.InputCommandQueue();
            queue.RecordMove(1, 1);
            var detector = new DirectionDoubleTap(.25);
            var rules = new PlayerRules(PlayerMotionConfig.Default,
                new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.Dash }));
            rules.Reset(true);
            while (queue.TryDequeue(out var command))
            {
                rules.AcceptMove(command.Move);
                int direction = detector.Observe(command.Move, command.Timestamp, command.Sequence);
                if (direction != 0) rules.AcceptDash(direction);
            }
            var first = rules.BeginStep(.02f);
            Assert.That(first.DeltaS, Is.EqualTo(PlayerMotionConfig.Default.WalkSpeed * .02f).Within(.00001f));
            Assert.That(rules.DashActive, Is.False);
            rules.CompleteStep(new MotorResult(first.DeltaS, first.DeltaY, true));
            queue.RecordMove(0, 1.05); queue.RecordMove(1, 1.1);
            while (queue.TryDequeue(out var command))
            {
                rules.AcceptMove(command.Move);
                int direction = detector.Observe(command.Move, command.Timestamp, command.Sequence);
                if (direction != 0) rules.AcceptDash(direction);
            }
            var dash = rules.BeginStep(.02f);
            Assert.That(rules.DashStartedThisStep, Is.True);
            Assert.That(dash.DeltaS, Is.EqualTo(PlayerMotionConfig.Default.DashSpeed * .02f).Within(.00001f));
        }
        [TestCase(0)] [TestCase(1)]
        public void JumpBoundaryDiscardsGroundTapAndRequiresTwoFreshAirPresses(int heldAtJump)
        {
            var detector = new DirectionDoubleTap(.25);
            detector.Observe(1, 1, 1);
            if (heldAtJump == 0) detector.Observe(0, 1.01, 2);
            // 对应 Controller 在 JumpPressed 和实际起跳/落地边界同步按住状态。
            detector.Reset(heldAtJump);
            if (heldAtJump != 0) detector.Observe(0, 1.02, 3);
            Assert.That(detector.Observe(1, 1.03, 4), Is.Zero,
                "[DirectionDoubleTapTests] 空中一次方向按下不能接上地面首击。");
            detector.Observe(0, 1.04, 5);
            Assert.That(detector.Observe(1, 1.05, 6), Is.EqualTo(1));
        }
        [Test] public void InvalidWindowsAndTimestampsFailClearly()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new DirectionDoubleTap(0));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new DirectionDoubleTap(double.NaN));
            var r = new DirectionDoubleTap(.25);
            Assert.Throws<System.ArgumentOutOfRangeException>(() => r.Observe(1, double.PositiveInfinity, 1));
        }
    }
}
