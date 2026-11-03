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
