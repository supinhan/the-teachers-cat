using System;
using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    public sealed class AccelerationMotionTests
    {
        private static PlayerRules Rules(bool grounded = true)
        {
            var r = new PlayerRules(new PlayerMotionConfig(), new ChapterAbilitySet(new[] {
                SkillIds.Jump, SkillIds.DoubleJump, SkillIds.Dash, SkillIds.AirDash, SkillIds.WallReset }));
            r.Reset(grounded); return r;
        }
        private static PathMotionRequest Step(PlayerRules r, float dt = .02f, bool grounded = true)
        {
            var q = r.BeginStep(dt);
            r.CompleteStep(new MotorResult(q.DeltaS, q.DeltaY, grounded));
            return q;
        }

        [Test] public void GlideIntegratesAccelerationExactlyAcrossTargetSpeed()
        {
            var r = Rules();
            Assert.That(r.TryStartAcceleration(new AccelerationMotionConfig(10, 20), 1), Is.True);
            var q = Step(r, 1);
            Assert.That(q.DeltaS, Is.EqualTo(7.5f).Within(.00001f));
            Assert.That(q.DeltaY, Is.EqualTo(-.002f));
            Assert.That(r.GroundSpeed, Is.EqualTo(10));
            Assert.That(r.AccelerationActive, Is.True);
            Assert.That(r.DashActive, Is.False);
            Assert.That(r.JumpStartedThisStep, Is.False);
        }

        [Test] public void PartitionedAccelerationAndWholeStepHaveSameDistance()
        {
            var whole = Rules(); var split = Rules();
            whole.TryStartAcceleration(new AccelerationMotionConfig(10, 20), -1);
            split.TryStartAcceleration(new AccelerationMotionConfig(10, 20), -1);
            float distance = 0;
            for (int i = 0; i < 50; i++) distance += Step(split).DeltaS;
            Assert.That(distance, Is.EqualTo(Step(whole, 1).DeltaS).Within(.0001f));
            Assert.That(split.Facing, Is.EqualTo(-1));
        }

        [Test] public void LaunchUsesCurrentSpeedAndBallisticGravityWithoutAirSteering()
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(20, 40), 1);
            Step(r, .5f);
            Assert.That(r.TryLaunchAcceleration(45), Is.True);
            float velocity = 20f / (float)Math.Sqrt(2);
            Assert.That(r.VerticalSpeed, Is.EqualTo(velocity).Within(.00001f));
            Assert.That(r.CanDoubleJump, Is.False);
            r.AcceptMove(-1); r.PressJump(1); r.AcceptDash(-1);
            var q = Step(r, .1f, false);
            Assert.That(q.DeltaS, Is.EqualTo(velocity * .1f).Within(.00001f));
            Assert.That(q.DeltaY, Is.EqualTo(velocity * .1f - .5f * PlayerMotionConfig.Default.Gravity * .01f).Within(.00001f));
            Assert.That(r.DashActive || r.JumpStartedThisStep || r.WallRefreshedThisStep, Is.False);
            Assert.That(r.TryLaunchAcceleration(45), Is.False);
        }

        [Test] public void DepartureAllowsExitLaunchOnlyUntilNextStep()
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(r, .1f, false);
            Assert.That(r.AccelerationAirborne, Is.True);
            Assert.That(r.TryLaunchAcceleration(30), Is.True);
            Assert.That(r.VerticalSpeed, Is.EqualTo(1.5f).Within(.00001f));
            var later = Rules(); later.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(later, .1f, false); Step(later, .02f, false);
            Assert.That(later.TryLaunchAcceleration(30), Is.False);
            Assert.That(later.VerticalSpeed, Is.LessThan(0));
            Assert.That(later.AirHorizontalSpeed, Is.EqualTo(3));
        }

        [Test] public void LandingEndsBoostAndDiscardsCommandsWithoutSyntheticJump()
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(r, .1f); r.TryLaunchAcceleration(0);
            r.PressJump(1); r.AcceptDash(1);
            Step(r, .1f, true);
            Assert.That(r.AccelerationActive, Is.False);
            Assert.That(r.LandedThisStep, Is.True);
            Step(r);
            Assert.That(r.JumpStartedThisStep || r.DashStartedThisStep, Is.False);
        }

        [Test] public void CeilingStopsAscentAndSideCollisionCancelsHorizontalMomentum()
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(r, .1f); r.TryLaunchAcceleration(45);
            var q = r.BeginStep(.02f);
            r.CompleteStep(new MotorResult(q.DeltaS, 0, false, ceilingHit: true));
            Assert.That(r.VerticalSpeed, Is.Zero);
            q = r.BeginStep(.02f);
            r.CompleteStep(new MotorResult(0, q.DeltaY, false, sideHit: true, wallContact: true));
            Assert.That(r.AccelerationActive, Is.False);
            Assert.That(r.AirHorizontalSpeed, Is.Zero);
        }

        [Test] public void SubMillimeterProjectionRoundingAndSlopeSideFlagDoNotCancel()
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            var q = r.BeginStep(.1f);
            r.CompleteStep(new MotorResult(q.DeltaS - .0005f, q.DeltaY, true, sideHit: true));
            Assert.That(r.AccelerationActive, Is.True);
            q = r.BeginStep(.1f);
            r.CompleteStep(new MotorResult(q.DeltaS * .55f, q.DeltaY, true, sideHit: true));
            Assert.That(r.AccelerationActive, Is.True, "坡面投影仍有真实前进，不能按短缺量取消。");
            q = r.BeginStep(.1f);
            r.CompleteStep(new MotorResult(q.DeltaS - .002f, q.DeltaY, true, sideHit: true, wallContact: true));
            Assert.That(r.AccelerationActive, Is.False);
        }

        [Test] public void EndpointTruncationAlsoCancelsWithoutSideFlag()
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            var q = r.BeginStep(.1f);
            r.CompleteStep(new MotorResult(0, q.DeltaY, true));
            Assert.That(r.AccelerationActive, Is.False);
            Assert.That(r.GroundSpeed, Is.Zero);
        }

        [Test] public void TimeoutAndExplicitCancelPreserveFlightVelocityAndClearPendingInputs()
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(maxDuration: .2f), 1);
            Step(r, .1f); r.TryLaunchAcceleration(0);
            Step(r, .1f, false);
            Assert.That(r.AccelerationActive, Is.False);
            Assert.That(r.AirHorizontalSpeed, Is.EqualTo(3));
            Assert.That(Step(r, .1f, false).DeltaS, Is.EqualTo(.3f).Within(.00001f));
            var ground = Rules(); ground.PressJump(4); ground.AcceptDash(1);
            ground.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            ground.ClearInput();
            Assert.That(ground.AccelerationActive, Is.True);
            ground.CancelAcceleration(); Step(ground);
            Assert.That(ground.JumpStartedThisStep || ground.DashStartedThisStep, Is.False);
        }

        [Test] public void ResetCancelsAndStartRequiresGroundedAvailableState()
        {
            var r = Rules(false);
            Assert.That(r.TryStartAcceleration(new AccelerationMotionConfig(), 1), Is.False);
            r.Reset(true);
            Assert.That(r.TryStartAcceleration(new AccelerationMotionConfig(), 0), Is.False);
            Assert.That(r.TryStartAcceleration(new AccelerationMotionConfig(), 1), Is.True);
            Assert.That(r.TryStartAcceleration(new AccelerationMotionConfig(), -1), Is.False);
            r.Reset(false);
            Assert.That(r.AccelerationActive || r.AccelerationAirborne, Is.False);
            Assert.That(r.VerticalSpeed, Is.Zero);
        }

        [Test] public void RailEntryRequiresAccelerationGlideOrSameStepDeparture()
        {
            var r = Rules();
            Assert.That(r.TryBeginRailMotion(), Is.False);
            r.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(r, .1f);
            float speed = r.AccelerationSpeed;
            float elapsed = r.AccelerationElapsed;
            Assert.That(r.TryBeginRailMotion(), Is.True);
            Assert.That(r.TryBeginRailMotion(), Is.False);
            Assert.That(r.RailMotionActive && r.AccelerationActive, Is.True);
            Assert.That(r.IsGrounded, Is.False);
            Assert.That(r.IsJumping, Is.True);
            Assert.That(r.GroundSpeed, Is.Zero);
            Assert.That(r.AccelerationSpeed, Is.EqualTo(speed));
            Assert.That(r.AccelerationElapsed, Is.EqualTo(elapsed));
            Assert.That(r.TryLaunchAcceleration(45), Is.False);
            Assert.Throws<InvalidOperationException>(() => r.BeginStep(.02f));
            Assert.Throws<InvalidOperationException>(() => r.CompleteStep(default));
            var departure = Rules(); departure.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(departure, .1f, false);
            Assert.That(departure.TryBeginRailMotion(), Is.True);
            var late = Rules(); late.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(late, .1f, false); Step(late, .02f, false);
            Assert.That(late.TryBeginRailMotion(), Is.False);
            var launched = Rules(); launched.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(launched, .1f); launched.TryLaunchAcceleration(45);
            Assert.That(launched.TryBeginRailMotion(), Is.False);
        }

        [Test] public void RailReleasePreservesSpecifiedVelocityAndRestartsFlightTimeout()
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(maxDuration: .2f), 1);
            Step(r, .1f); r.TryBeginRailMotion();
            r.UpdateRailPresentation(12, 16);
            Assert.That(r.AccelerationSpeed, Is.EqualTo(20));
            Assert.That(r.AccelerationElapsed, Is.EqualTo(.1f));
            r.ClearInput();
            Assert.That(r.RailMotionActive, Is.True);
            Assert.That(r.TryReleaseRailMotion(6, 8), Is.True);
            Assert.That(r.RailMotionActive, Is.False);
            Assert.That(r.AccelerationAirborne && r.AccelerationActive, Is.True);
            Assert.That(r.AccelerationElapsed, Is.Zero);
            Assert.That(r.AccelerationSpeed, Is.EqualTo(10));
            Assert.That(r.CanDoubleJump || r.WallJumpArmed, Is.False);
            Assert.That(r.TryReleaseRailMotion(1, 1), Is.False);
            var q = Step(r, .05f, false);
            Assert.That(q.DeltaS, Is.EqualTo(.3f).Within(.00001f));
            Assert.That(q.DeltaY, Is.EqualTo(.4f - .5f * PlayerMotionConfig.Default.Gravity * .0025f).Within(.00001f));
            Assert.That(r.VerticalSpeed, Is.EqualTo(8 - PlayerMotionConfig.Default.Gravity * .05f).Within(.00001f));
        }

        [Test] public void RailPresentationAndReleaseSupportReverseAndVerticalTangents()
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(r, .1f); r.TryBeginRailMotion();
            r.UpdateRailPresentation(-3, -4);
            Assert.That(r.AccelerationSpeed, Is.EqualTo(5));
            Assert.That(r.Facing, Is.EqualTo(-1));
            Assert.That(r.AccelerationElapsed, Is.EqualTo(.1f));
            r.UpdateRailPresentation(0, 5);
            Assert.That(r.Facing, Is.EqualTo(-1));
            Assert.That(r.TryReleaseRailMotion(-6, 8), Is.True);
            Assert.That(Step(r, .02f, false).DeltaS, Is.EqualTo(-.12f).Within(.00001f));
            Assert.That(r.Facing, Is.EqualTo(-1));
        }

        [Test] public void CancelAndResetAlwaysReleaseRailOwnership()
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(r, .1f); r.TryBeginRailMotion();
            r.UpdateRailPresentation(-3, 4);
            r.CancelAcceleration();
            Assert.That(r.RailMotionActive || r.AccelerationActive, Is.False);
            Assert.That(r.AirHorizontalSpeed, Is.EqualTo(-3));
            Assert.That(r.VerticalSpeed, Is.EqualTo(4));
            r.Reset(true);
            r.TryStartAcceleration(new AccelerationMotionConfig(), 1); r.TryBeginRailMotion();
            r.Reset(false);
            Assert.That(r.RailMotionActive || r.AccelerationActive || r.AccelerationAirborne, Is.False);
            Assert.That(r.VerticalSpeed, Is.Zero);
            Assert.DoesNotThrow(() => r.BeginStep(.02f));
            Assert.Throws<InvalidOperationException>(() => r.UpdateRailPresentation(0, 0));
        }

        [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)] [TestCase(float.NegativeInfinity)]
        public void InvalidRailVelocityDoesNotMutateOwnershipOrPresentation(float value)
        {
            var r = Rules(); r.TryStartAcceleration(new AccelerationMotionConfig(), 1);
            Step(r, .1f); r.TryBeginRailMotion();
            r.UpdateRailPresentation(3, 4);
            Assert.Throws<ArgumentOutOfRangeException>(() => r.TryReleaseRailMotion(value, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => r.TryReleaseRailMotion(1, value));
            Assert.Throws<ArgumentOutOfRangeException>(() => r.UpdateRailPresentation(value, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => r.UpdateRailPresentation(1, value));
            Assert.Throws<ArgumentOutOfRangeException>(() => r.TryReleaseRailMotion(float.MaxValue, float.MaxValue));
            Assert.That(r.RailMotionActive, Is.True);
            Assert.That(r.AirHorizontalSpeed, Is.EqualTo(3));
            Assert.That(r.VerticalSpeed, Is.EqualTo(4));
            Assert.That(r.AccelerationSpeed, Is.EqualTo(5));
        }

        [TestCase(0f)] [TestCase(-1f)] [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)]
        public void InvalidConfigFailsEarly(float value)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new AccelerationMotionConfig(targetSpeed: value));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AccelerationMotionConfig(acceleration: value));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AccelerationMotionConfig(maxDuration: value));
        }
        [TestCase(-1f)] [TestCase(90f)] [TestCase(float.NaN)]
        public void InvalidLaunchAngleFailsEarly(float value)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Rules().TryLaunchAcceleration(value));
        }
    }
}
