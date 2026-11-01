using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>无方向普通 A 跳的单次方向宽限；不改变弹道、动作编号或 B/墙跳规则。</summary>
    public sealed class JumpDirectionGraceTests
    {
        private const float Dt = .02f;
        private static PlayerRules NewRules(PlayerMotionConfig config = null, ChapterAbilitySet abilities = null)
        {
            var rules = new PlayerRules(config ?? PlayerMotionConfig.Default, abilities ?? ChapterAbilitySet.Initial);
            rules.Reset(true);
            return rules;
        }
        private static PathMotionRequest Step(PlayerRules rules, float dt = Dt)
        {
            var request = rules.BeginStep(dt);
            rules.CompleteStep(new MotorResult(request.DeltaS, request.DeltaY, false));
            return request;
        }

        [Test] public void NeutralAStartsVerticallyThenAcceptsDirectionWithoutRestartingBallistics()
        {
            var config = PlayerMotionConfig.Default;
            var rules = NewRules();
            var baseline = NewRules();
            rules.PressJump(1); baseline.PressJump(1);
            var first = Step(rules); var referenceFirst = Step(baseline);
            Assert.That(first.DeltaS, Is.Zero);
            Assert.That(first.DeltaY, Is.GreaterThan(0));
            Assert.That(first.DeltaY, Is.EqualTo(referenceFirst.DeltaY));
            long action = rules.ActionInstanceId;
            rules.AcceptMove(1);
            var directed = Step(rules); var reference = Step(baseline);
            Assert.That(directed.DeltaS, Is.EqualTo(config.HorizontalJumpSpeed * Dt).Within(.00001f));
            Assert.That(directed.DeltaY, Is.EqualTo(reference.DeltaY).Within(.00001f));
            Assert.That(rules.VerticalSpeed, Is.EqualTo(baseline.VerticalSpeed));
            Assert.That(rules.JumpElapsed, Is.EqualTo(baseline.JumpElapsed));
            Assert.That(rules.ActionInstanceId, Is.EqualTo(action));
            Assert.That(rules.LastConsumedJumpSequence, Is.EqualTo(1));
            Assert.That(rules.JumpStartedThisStep, Is.False);
        }

        [TestCase(false)] [TestCase(true)]
        public void FirstDirectionLocksAgainstReversalAndRelease(bool directedAtPress)
        {
            var rules = NewRules();
            if (directedAtPress) rules.AcceptMove(1);
            rules.PressJump(1); Step(rules);
            if (!directedAtPress) rules.AcceptMove(1);
            rules.AcceptMove(-1);
            Assert.That(Step(rules).DeltaS, Is.EqualTo(PlayerMotionConfig.Default.HorizontalJumpSpeed * Dt).Within(.00001f));
            rules.AcceptMove(0);
            Assert.That(Step(rules).DeltaS, Is.EqualTo(PlayerMotionConfig.Default.HorizontalJumpSpeed * Dt).Within(.00001f));
            Assert.That(rules.Facing, Is.EqualTo(1));
            Assert.That(rules.ActionInstanceId, Is.EqualTo(1));
        }

        [TestCase(.08f, true)] [TestCase(.0801f, false)]
        public void DefaultWindowIncludesExactBoundaryButNotTimeBeyondIt(float elapsed, bool accepted)
        {
            var rules = NewRules(); rules.PressJump(1); Step(rules, elapsed);
            Assert.That(rules.JumpElapsed, Is.EqualTo(elapsed));
            rules.AcceptMove(-1);
            Assert.That(Step(rules).DeltaS, Is.EqualTo(accepted ? -PlayerMotionConfig.Default.HorizontalJumpSpeed * Dt : 0).Within(.00001f));
            Assert.That(rules.ActionInstanceId, Is.EqualTo(1));
        }

        [Test] public void ZeroGraceDisablesLateAndSameBatchDirectionRepair()
        {
            var config = new PlayerMotionConfig(jumpDirectionGraceTime: 0);
            var late = NewRules(config); late.PressJump(1); Step(late);
            late.AcceptMove(1);
            Assert.That(Step(late).DeltaS, Is.Zero);
            var sameBatch = NewRules(config); sameBatch.PressJump(1); sameBatch.AcceptMove(1);
            Assert.That(Step(sameBatch).DeltaS, Is.Zero);
        }

        [Test] public void JumpThenMoveInSameBatchRepairsNeutralPressAtTakeoff()
        {
            var rules = NewRules(); rules.PressJump(1); rules.AcceptMove(-1);
            var request = Step(rules);
            Assert.That(request.DeltaS, Is.EqualTo(-PlayerMotionConfig.Default.HorizontalJumpSpeed * Dt).Within(.00001f));
            Assert.That(request.DeltaY, Is.GreaterThan(0));
            Assert.That(rules.JumpStartedThisStep, Is.True);
            Assert.That(rules.ActionInstanceId, Is.EqualTo(1));
            rules.AcceptMove(1);
            Assert.That(Step(rules).DeltaS, Is.LessThan(0));
        }

        [Test] public void NeutralBHasNoLateDirectionWindowOrSameBatchRepair()
        {
            var abilities = new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.DoubleJump });
            foreach (bool sameBatch in new[] { false, true })
            {
                var rules = NewRules(abilities: abilities); rules.PressJump(1); Step(rules);
                rules.ReleaseJump(); rules.PressJump(2);
                if (sameBatch) rules.AcceptMove(1);
                Assert.That(Step(rules).DeltaS, Is.Zero);
                Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.B));
                rules.AcceptMove(-1);
                Assert.That(Step(rules).DeltaS, Is.Zero);
                Assert.That(rules.ActionInstanceId, Is.EqualTo(2));
            }
        }

        [TestCase(false)] [TestCase(true)]
        public void ClearInputOrResetCancelsOpenWindow(bool reset)
        {
            var rules = NewRules(); rules.PressJump(1); Step(rules);
            if (reset) rules.Reset(false); else rules.ClearInput();
            rules.AcceptMove(1);
            Assert.That(Step(rules).DeltaS, Is.Zero);
            Assert.That(rules.ActionInstanceId, Is.EqualTo(1));
        }

        [Test] public void ClearInputWithMoveCannotSpendWindowWhileCancellingIt()
        {
            var rules = NewRules(); rules.PressJump(1); Step(rules);
            rules.ClearInput(move: 1);
            Assert.That(Step(rules).DeltaS, Is.Zero);
            rules.AcceptMove(-1);
            Assert.That(Step(rules).DeltaS, Is.Zero);
        }

        [Test] public void WallJumpKeepsForcedAwayDirectionDespiteGraceInput()
        {
            var abilities = new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.WallReset });
            var rules = NewRules(abilities: abilities); rules.PressJump(1);
            var request = rules.BeginStep(Dt);
            rules.CompleteStep(new MotorResult(request.DeltaS, request.DeltaY, false,
                wallContactEpoch: 1, wallContact: true, wallAwayDirection: -1));
            rules.ReleaseJump(); rules.PressJump(2);
            Assert.That(Step(rules).DeltaS, Is.LessThan(0));
            Assert.That(rules.WallJumpStartedThisStep, Is.True);
            rules.AcceptMove(1);
            Assert.That(Step(rules).DeltaS, Is.EqualTo(-PlayerMotionConfig.Default.HorizontalJumpSpeed * Dt).Within(.00001f));
            Assert.That(rules.ActionInstanceId, Is.EqualTo(2));
        }
    }
}
