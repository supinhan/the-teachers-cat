using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>固定 A 跳、空中转向、权限与一次性缓冲的纯规则回归。</summary>
    public sealed class PlayerRulesTests
    {
        private static PlayerRules NewRules(float coyote = .1f, float buffer = .12f)
        {
            var rules = new PlayerRules(new PlayerMotionConfig(coyoteTime: coyote, jumpBufferTime: buffer), ChapterAbilitySet.Initial);
            rules.Reset(true);
            return rules;
        }
        [Test] public void InitialJumpWorksWithZeroAssistWindows()
        {
            var r = NewRules(0, 0); r.PressJump(1);
            Assert.That(r.BeginStep(.02f).DeltaY, Is.GreaterThan(0));
            Assert.That(r.LastConsumedJumpSequence, Is.EqualTo(1));
        }
        [Test] public void AirDirectionReversesWithoutStartingASecondA()
        {
            var r = NewRules(); r.AcceptMove(1); r.PressJump(1);
            var first = r.BeginStep(.02f); r.CompleteStep(new MotorResult(first.DeltaS, first.DeltaY, false));
            r.AcceptMove(-1); r.PressJump(2);
            var second = r.BeginStep(.02f);
            Assert.That(second.DeltaS, Is.EqualTo(-PlayerMotionConfig.Default.HorizontalJumpSpeed * .02f).Within(.00001f));
            Assert.That(r.AirHorizontalSpeed, Is.EqualTo(-PlayerMotionConfig.Default.HorizontalJumpSpeed).Within(.00001f));
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            Assert.That(r.LastConsumedJumpSequence, Is.EqualTo(1));
            Assert.That(r.JumpStartedThisStep, Is.False);
        }
        [Test] public void ExactBallisticIncrementMatchesReference()
        {
            var c = PlayerMotionConfig.Default;
            var r = new PlayerRules(c, ChapterAbilitySet.Initial); r.Reset(true); r.AcceptMove(1); r.PressJump(1);
            float y = 0, s = 0; const float dt = .01f;
            for (int i = 0; i < 50; i++)
            {
                var request = r.BeginStep(dt); y += request.DeltaY; s += request.DeltaS;
                r.CompleteStep(new MotorResult(request.DeltaS, request.DeltaY, false));
            }
            Assert.That(y, Is.EqualTo(c.JumpSpeed * .5f - .5f * c.Gravity * .25f).Within(.0001f));
            Assert.That(s, Is.EqualTo(c.HorizontalJumpSpeed * .5f).Within(.0001f));
        }
        [Test] public void CoyoteIsAvailableAfterWalkingOffButExpires()
        {
            var r = NewRules(); r.BeginStep(.02f); r.CompleteStep(new MotorResult(0, 0, false));
            r.PressJump(1); r.BeginStep(.02f);
            Assert.That(r.JumpStartedThisStep, Is.True);
            r = NewRules();
            for (int i = 0; i < 10; i++) { r.BeginStep(.02f); r.CompleteStep(new MotorResult(0, -.1f, false)); }
            r.PressJump(1); r.BeginStep(.02f);
            Assert.That(r.JumpStartedThisStep, Is.False);
        }
        [Test] public void BufferedNewPressFiresOnceAfterLanding()
        {
            var r = NewRules(); r.Reset(false); r.PressJump(1);
            r.BeginStep(.02f); r.CompleteStep(new MotorResult(0, 0, true));
            r.BeginStep(.02f); Assert.That(r.JumpStartedThisStep, Is.True);
            r.CompleteStep(new MotorResult(0, .1f, false));
            r.BeginStep(.02f); Assert.That(r.JumpStartedThisStep, Is.False);
        }
        [Test] public void ExpiredBufferAndRepeatedSequenceCannotJump()
        {
            var r = NewRules(buffer: .01f); r.Reset(false); r.PressJump(1);
            r.BeginStep(.02f); r.CompleteStep(new MotorResult(0, 0, true));
            r.PressJump(1); r.BeginStep(.02f);
            Assert.That(r.JumpStartedThisStep, Is.False);
        }
        [Test] public void CeilingStopsRisingWithoutGrantingAnotherJump()
        {
            var r = NewRules(); r.PressJump(1); r.BeginStep(.02f);
            r.CompleteStep(new MotorResult(0, 0, false, true));
            Assert.That(r.VerticalSpeed, Is.EqualTo(0));
            Assert.That(r.BeginStep(.02f).DeltaY, Is.LessThan(0));
        }
        [Test] public void DisabledJumpAndClearedBufferAreSafe()
        {
            var r = NewRules(); r.SetAbilities(ChapterAbilitySet.Empty); r.PressJump(1);
            r.BeginStep(.02f); Assert.That(r.JumpStartedThisStep, Is.False);
            r.ClearInput(); r.SetAbilities(ChapterAbilitySet.Initial);
            r.CompleteStep(new MotorResult(0, 0, true)); r.BeginStep(.02f);
            Assert.That(r.JumpStartedThisStep, Is.False);
        }
        [Test] public void JumpUsesLatestQueuedMoveAtTakeoff()
        {
            var r = NewRules(); r.AcceptMove(1); r.PressJump(1); r.AcceptMove(-1);
            Assert.That(r.BeginStep(.02f).DeltaS,
                Is.EqualTo(-PlayerMotionConfig.Default.HorizontalJumpSpeed * .02f).Within(.00001f));
            Assert.That(r.JumpStartedThisStep, Is.True);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
        }
        [Test] public void NonFiniteStepIsRejected()
        {
            var r = NewRules();
            Assert.Throws<System.ArgumentOutOfRangeException>(() => r.BeginStep(float.NaN));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => r.BeginStep(float.PositiveInfinity));
        }
        [Test] public void GroundedConfigChangesSpeedAndClearsBufferWithoutReusingActionIds()
        {
            var r = NewRules(); r.AcceptMove(-1); r.PressJump(1); r.BeginStep(.02f);
            r.CompleteStep(new MotorResult(0, 0, false, true));
            r.BeginStep(.02f); r.CompleteStep(new MotorResult(0, 0, true));
            long action = r.ActionInstanceId;
            r.ReleaseJump(); r.PressJump(2);
            r.ApplyGroundedConfig(new PlayerMotionConfig(walkSpeed: 8), ChapterAbilitySet.Initial);
            Assert.That(r.Facing, Is.EqualTo(-1));
            Assert.That(r.ActionInstanceId, Is.EqualTo(action));
            r.AcceptMove(1);
            var request = r.BeginStep(.02f);
            Assert.That(request.DeltaS, Is.EqualTo(.16f).Within(.00001f));
            Assert.That(r.JumpStartedThisStep, Is.False);
            r.CompleteStep(new MotorResult(request.DeltaS, 0, true));
            r.PressJump(2); r.BeginStep(.02f);
            Assert.That(r.JumpStartedThisStep, Is.False);
            r.CompleteStep(new MotorResult(0, 0, true));
            r.ReleaseJump(); r.PressJump(3); r.BeginStep(.02f);
            Assert.That(r.ActionInstanceId, Is.EqualTo(action + 1));
        }
        [Test] public void AirborneConfigChangeIsRejectedWithoutChangingTrajectory()
        {
            var r = NewRules(); r.PressJump(1); r.BeginStep(.02f);
            Assert.Throws<System.InvalidOperationException>(() =>
                r.ApplyGroundedConfig(new PlayerMotionConfig(jumpHeight: 10), ChapterAbilitySet.Empty));
            Assert.That(r.IsJumping, Is.True);
        }
        [Test] public void EndPointBlockDoesNotCreateLandingOrRefresh()
        {
            var r = NewRules(); r.AcceptMove(1); r.PressJump(1); r.BeginStep(.02f);
            r.CompleteStep(new MotorResult(0, .1f, false));
            Assert.That(r.IsGrounded, Is.False);
            Assert.That(r.IsJumping, Is.True);
            Assert.That(r.BeginStep(.02f).DeltaS, Is.GreaterThan(0));
        }
    }
}
