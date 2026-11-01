using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>S05：B 跳共享弹道、释放边沿、一次资格、权限与落地缓冲策略回归。</summary>
    public sealed class DoubleJumpTests
    {
        private static ChapterAbilitySet Abilities => new ChapterAbilitySet(new[] { SkillIds.Jump, SkillIds.DoubleJump });
        private static PlayerRules NewRules(bool buffer = true)
        {
            var rules = new PlayerRules(new PlayerMotionConfig(bufferUnavailableAirJump: buffer), Abilities);
            rules.Reset(true); return rules;
        }
        private static PathMotionRequest Step(PlayerRules r, bool grounded = false, bool ceiling = false)
        {
            var q = r.BeginStep(.02f);
            r.CompleteStep(new MotorResult(q.DeltaS, q.DeltaY, grounded, ceiling));
            return q;
        }
        [Test] public void HeldPressCannotBecomeBAndFreshReleasedPressCan()
        {
            var r = NewRules(); r.PressJump(1); Step(r);
            r.PressJump(2); Step(r);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
            r.ReleaseJump(); r.PressJump(3); Step(r);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.B));
            Assert.That(r.LastConsumedJumpSequence, Is.EqualTo(3));
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
            r.ReleaseJump(); r.PressJump(4); Step(r);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
        }
        [TestCase(1)] [TestCase(18)] [TestCase(30)]
        public void BRestartsSameBallisticVelocityDuringRiseApexOrFall(int ticks)
        {
            var c = PlayerMotionConfig.Default;
            var r = NewRules(); r.AcceptMove(1); r.PressJump(1);
            for (int i = 0; i < ticks; i++) Step(r);
            r.ReleaseJump(); r.PressJump(2);
            var b = Step(r);
            Assert.That(b.DeltaY, Is.EqualTo(c.JumpSpeed * .02f - .5f * c.Gravity * .02f * .02f).Within(.00001f));
            Assert.That(b.DeltaS, Is.EqualTo(c.HorizontalJumpSpeed * .02f).Within(.00001f));
            Assert.That(r.JumpElapsed, Is.EqualTo(.02f).Within(.00001f));
            float y = b.DeltaY, s = b.DeltaS;
            for (int i = 1; i < 30; i++) { var q = Step(r); y += q.DeltaY; s += q.DeltaS; }
            Assert.That(y, Is.EqualTo(c.JumpSpeed * .6f - .5f * c.Gravity * .36f).Within(.0001f));
            Assert.That(s, Is.EqualTo(c.HorizontalJumpSpeed * .6f).Within(.0001f));
        }
        [Test] public void AAndBCanReverseContinuouslyAndNeutralBInheritsCurrentVelocity()
        {
            float speed = PlayerMotionConfig.Default.HorizontalJumpSpeed;
            var r = NewRules(); r.AcceptMove(1); r.PressJump(1); Step(r);
            r.AcceptMove(-1);
            Assert.That(Step(r).DeltaS, Is.EqualTo(-speed * .02f).Within(.00001f));
            r.ReleaseJump(); r.PressJump(2); r.AcceptMove(1);
            Assert.That(Step(r).DeltaS, Is.EqualTo(speed * .02f).Within(.00001f));
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.B));
            r.AcceptMove(-1);
            Assert.That(Step(r).DeltaS, Is.EqualTo(-speed * .02f).Within(.00001f));
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
            r = NewRules(); r.AcceptMove(1); r.PressJump(1); Step(r);
            r.AcceptMove(-1); Step(r);
            r.AcceptMove(0); r.ReleaseJump(); r.PressJump(2);
            Assert.That(Step(r).DeltaS, Is.EqualTo(-speed * .02f).Within(.00001f));
            Assert.That(r.AirHorizontalSpeed, Is.EqualTo(-speed).Within(.00001f));
        }
        [Test] public void NaturalFallAndPermissionRevocationDoNotGrantB()
        {
            var r = NewRules(); r.Reset(false); r.PressJump(1); Step(r);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.None));
            r = NewRules(); r.PressJump(1); Step(r); r.SetAbilities(ChapterAbilitySet.Initial);
            r.ReleaseJump(); r.PressJump(2); Step(r);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
            r.SetAbilities(ChapterAbilitySet.Empty); r.ReleaseJump(); r.PressJump(3); Step(r);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
        }
        [Test] public void CeilingAndSideContactDoNotRestoreSpentB()
        {
            var r = NewRules(); r.PressJump(1); Step(r);
            r.ReleaseJump(); r.PressJump(2); Step(r, ceiling: true);
            Assert.That(r.VerticalSpeed, Is.Zero);
            r.ReleaseJump(); r.PressJump(3);
            var q = r.BeginStep(.02f);
            r.CompleteStep(new MotorResult(0, q.DeltaY, false, sideHit: true));
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
            Assert.That(r.CanDoubleJump, Is.False);
        }
        [TestCase(true)] [TestCase(false)]
        public void UnavailableAirPressUsesExplicitLandingBufferPolicy(bool buffer)
        {
            var r = NewRules(buffer); r.Reset(false); r.PressJump(1); Step(r, grounded: true); Step(r);
            Assert.That(r.JumpStartedThisStep, Is.EqualTo(buffer));
        }
        [Test] public void LandingRestoresNextRoundButHoldingNeverAutoJumps()
        {
            var r = NewRules(); r.PressJump(1); Step(r, ceiling: true);
            Step(r, grounded: true); Step(r, grounded: true);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.None));
            Assert.That(r.JumpStartedThisStep, Is.False);
            r.ReleaseJump(); r.PressJump(2); Step(r);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
            Assert.That(r.CanDoubleJump, Is.True);
        }
        [Test] public void ResetCommandCarriesHistoricalHeldNotLatestDeviceValue()
        {
            var queue = new TeachersCat.Core.InputCommandQueue();
            queue.ClearGameplayState(0, 0, false, false);
            queue.RecordJump(true, 1);
            var r = NewRules();
            while (queue.TryDequeue(out var command))
            {
                if (command.Kind == TeachersCat.Core.GameplayInputCommandKind.Reset)
                    r.ClearInput(command.Move, command.JumpHeld);
                else if (command.Kind == TeachersCat.Core.GameplayInputCommandKind.JumpPressed)
                    r.PressJump(command.Sequence);
            }
            Step(r);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
        }
        [Test] public void ResetHeldSnapshotDoesNotReplayPressOrLoseFreshEdge()
        {
            var r = NewRules(); r.ClearInput(0, true); r.PressJump(1); Step(r, grounded: true);
            Assert.That(r.JumpStartedThisStep, Is.False);
            r.ReleaseJump(); r.PressJump(2); Step(r);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
        }
    }
}
