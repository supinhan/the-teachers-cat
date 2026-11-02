using System;
using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>Independent A/B runtime configuration; no Unity scene, clock, or physics required.</summary>
    public sealed class IndependentJumpConfigTests
    {
        private const float Dt = .02f;
        private static JumpMotionConfig B() => new JumpMotionConfig(
            jumpHeight: 4f, apexTime: .5f, horizontalRange: 6f);

        private static PlayerRules Rules(PlayerMotionConfig config)
        {
            var r = new PlayerRules(config, new ChapterAbilitySet(new[] {
                SkillIds.Jump, SkillIds.DoubleJump, SkillIds.WallReset }));
            r.Reset(true);
            return r;
        }

        private static PathMotionRequest Step(PlayerRules r, float dt = Dt,
            bool grounded = false, bool wall = false)
        {
            var q = r.BeginStep(dt);
            r.CompleteStep(new MotorResult(q.DeltaS, q.DeltaY, grounded,
                wallContact: wall, wallContactEpoch: wall ? 1 : 0, wallAwayDirection: -1));
            return q;
        }

        private static void FreshPress(PlayerRules r, long sequence)
        {
            r.ReleaseJump();
            r.PressJump(sequence);
        }

        private static PlayerRules StartB(PlayerMotionConfig config, int direction = 1)
        {
            var r = Rules(config);
            r.AcceptMove(direction); r.PressJump(1); Step(r);
            FreshPress(r, 2);
            return r; // B starts on the caller's next step, allowing exact segment integration.
        }

        [Test]
        public void MissingBUsesIndependentDefaultsAndSuppliedBIsNotRecursivelyResolved()
        {
            var a = new PlayerMotionConfig(jumpHeight: 3f, apexTime: .8f, horizontalRange: 9f,
                instantAirControl: false, airControlAcceleration: 2f, fallGravityMultiplier: 3f,
                apexGravityMultiplier: .2f, apexSpeedThreshold: 2f, apexHangTime: .5f);
            var defaults = new JumpMotionConfig();
            Assert.That(a.BJump, Is.Not.SameAs(a));
            Assert.That(a.BJump.GetType(), Is.EqualTo(typeof(JumpMotionConfig)));
            Assert.That(a.BJump.JumpHeight, Is.EqualTo(defaults.JumpHeight));
            Assert.That(a.BJump.ApexTime, Is.EqualTo(defaults.ApexTime));
            Assert.That(a.BJump.HorizontalRange, Is.EqualTo(defaults.HorizontalRange));
            Assert.That(a.BJump.InstantAirControl, Is.EqualTo(defaults.InstantAirControl));
            Assert.That(a.BJump.AirControlAcceleration, Is.EqualTo(defaults.AirControlAcceleration));
            Assert.That(a.BJump.FallGravityMultiplier, Is.EqualTo(1f));
            Assert.That(a.BJump.ApexGravityMultiplier, Is.EqualTo(1f));
            Assert.That(a.BJump.ApexSpeedThreshold, Is.EqualTo(defaults.ApexSpeedThreshold));
            Assert.That(a.BJump.ApexHangTime, Is.Zero);
            Assert.That(a.BJump.Gravity, Is.EqualTo(defaults.Gravity));
            Assert.That(a.BJump.JumpSpeed, Is.EqualTo(defaults.JumpSpeed));
            Assert.That(a.BJump.HorizontalJumpSpeed, Is.EqualTo(defaults.HorizontalJumpSpeed));
            Assert.That(new PlayerMotionConfig(bJump: null).BJump, Is.Not.SameAs(a.BJump));
            var defaultB = StartB(a);
            var defaultMotion = Step(defaultB);
            Assert.That(defaultMotion.DeltaY, Is.EqualTo(defaults.JumpSpeed * Dt -
                .5f * defaults.Gravity * Dt * Dt).Within(.00001f));
            var nested = new JumpMotionConfig(jumpHeight: 9f);
            var b = new PlayerMotionConfig(jumpHeight: 4f, bJump: nested);
            var main = new PlayerMotionConfig(bJump: b);
            Assert.That(main.BJump, Is.SameAs(b));
            var r = StartB(main);
            var q = Step(r);
            Assert.That(q.DeltaY, Is.EqualTo(b.JumpSpeed * Dt - .5f * b.Gravity * Dt * Dt).Within(.00001f));
        }

        [Test]
        public void BUsesItsOwnDerivedSpeedGravityHeightRangeAndReferenceDuration()
        {
            var b = B();
            var r = StartB(new PlayerMotionConfig(bJump: b));
            Assert.That(b.Gravity, Is.EqualTo(32f));
            Assert.That(b.JumpSpeed, Is.EqualTo(16f));
            Assert.That(b.HorizontalJumpSpeed, Is.EqualTo(6f));
            var rise = Step(r, .5f);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.B));
            Assert.That(r.JumpDuration, Is.EqualTo(1f));
            Assert.That(rise.DeltaY, Is.EqualTo(b.JumpHeight).Within(.00001f));
            Assert.That(r.VerticalSpeed, Is.Zero.Within(.00001f));
            var fall = Step(r, .5f);
            Assert.That(rise.DeltaY + fall.DeltaY, Is.Zero.Within(.00001f));
            Assert.That(rise.DeltaS + fall.DeltaS, Is.EqualTo(b.HorizontalRange).Within(.00001f));
        }

        [Test]
        public void BSettingsDoNotChangeAOrItsAirControlAndGravityFeel()
        {
            var unusualB = new JumpMotionConfig(jumpHeight: 7f, apexTime: .8f,
                horizontalRange: 12f, instantAirControl: false, airControlAcceleration: 0f,
                fallGravityMultiplier: 3f, apexGravityMultiplier: .2f, apexHangTime: .5f);
            var r = Rules(new PlayerMotionConfig(bJump: unusualB));
            var legacy = Rules(new PlayerMotionConfig());
            r.AcceptMove(1); legacy.AcceptMove(1); r.PressJump(1); legacy.PressJump(1);
            for (int i = 0; i < 40; i++)
            {
                if (i == 2) { r.AcceptMove(-1); legacy.AcceptMove(-1); }
                var actual = Step(r); var expected = Step(legacy);
                Assert.That(actual.DeltaS, Is.EqualTo(expected.DeltaS));
                Assert.That(actual.DeltaY, Is.EqualTo(expected.DeltaY));
                Assert.That(r.ApexHangRemaining, Is.EqualTo(legacy.ApexHangRemaining));
                Assert.That(r.JumpDuration, Is.EqualTo(legacy.JumpDuration));
            }
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
        }

        [Test]
        public void BInstantControlUsesNegativeInputAndLatestDirectionImmediately()
        {
            var b = B();
            var r = StartB(new PlayerMotionConfig(instantAirControl: false,
                airControlAcceleration: 0f, bJump: b), -1);
            Assert.That(Step(r).DeltaS, Is.EqualTo(-b.HorizontalJumpSpeed * Dt).Within(.00001f));
            r.AcceptMove(1);
            Assert.That(Step(r).DeltaS, Is.EqualTo(b.HorizontalJumpSpeed * Dt).Within(.00001f));
            r.AcceptMove(-1);
            Assert.That(Step(r).DeltaS, Is.EqualTo(-b.HorizontalJumpSpeed * Dt).Within(.00001f));
            Assert.That(r.Facing, Is.EqualTo(-1));
        }

        [Test]
        public void BNeutralInheritsActualVelocityThenUsesItsOwnFiniteAcceleration()
        {
            var b = new JumpMotionConfig(jumpHeight: 4f, apexTime: .5f, horizontalRange: 6f,
                instantAirControl: false, airControlAcceleration: 2f);
            var config = new PlayerMotionConfig(bJump: b);
            var r = Rules(config);
            r.AcceptMove(-1); r.PressJump(1); Step(r);
            float inherited = r.AirHorizontalSpeed;
            r.AcceptMove(0); FreshPress(r, 2);
            Assert.That(Step(r).DeltaS, Is.EqualTo(inherited * Dt).Within(.00001f),
                "Neutral B preserves actual A velocity rather than rescaling it to B range.");
            r.AcceptMove(1);
            Step(r);
            Assert.That(r.AirHorizontalSpeed, Is.EqualTo(inherited + 2f * Dt).Within(.00001f));
            r.AcceptMove(0); Step(r);
            Assert.That(r.AirHorizontalSpeed, Is.EqualTo(inherited + 2f * Dt).Within(.00001f));
        }

        [Test]
        public void BFallMultiplierIsUsedAfterItsOwnApex()
        {
            var b = new JumpMotionConfig(jumpHeight: 4f, apexTime: .5f,
                horizontalRange: 6f, fallGravityMultiplier: 2f);
            var r = StartB(new PlayerMotionConfig(bJump: b));
            var q = Step(r, .7f);
            float fallTime = .7f - b.ApexTime;
            Assert.That(q.DeltaY, Is.EqualTo(b.JumpHeight - .5f * b.Gravity *
                b.FallGravityMultiplier * fallTime * fallTime).Within(.00002f));
            Assert.That(r.VerticalSpeed, Is.EqualTo(-b.Gravity * b.FallGravityMultiplier * fallTime).Within(.00002f));
        }

        [Test]
        public void BReceivesItsOwnApexThresholdMultiplierAndSingleHangBudget()
        {
            var b = new JumpMotionConfig(jumpHeight: 4f, apexTime: .5f,
                apexSpeedThreshold: 2f, apexGravityMultiplier: .25f, apexHangTime: .08f);
            var r = StartB(new PlayerMotionConfig(apexHangTime: .01f, bJump: b));
            float entry = (b.JumpSpeed - b.ApexSpeedThreshold) / b.Gravity;
            Step(r, entry);
            Assert.That(r.ApexHangRemaining, Is.EqualTo(.08f).Within(.000001f));
            var q = Step(r, .03f);
            Assert.That(q.DeltaY, Is.EqualTo(2f * .03f - .5f * b.Gravity * .25f * .03f * .03f).Within(.000001f));
            Assert.That(r.ApexHangRemaining, Is.EqualTo(.05f).Within(.000001f));
            Step(r, .05f);
            Assert.That(r.ApexHangRemaining, Is.Zero.Within(.000001f));
            Step(r, .3f);
            Assert.That(r.ApexHangRemaining, Is.Zero);
        }

        [Test]
        public void WallJumpAfterBReturnsToAParametersAndBudget()
        {
            var a = new PlayerMotionConfig(apexHangTime: .03f, bJump:
                new JumpMotionConfig(jumpHeight: 4f, apexTime: .5f, apexHangTime: .2f));
            var r = StartB(a); Step(r); Step(r, wall: true);
            r.AcceptMove(0); FreshPress(r, 3);
            var q = Step(r);
            Assert.That(r.WallJumpStartedThisStep, Is.True);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
            Assert.That(q.DeltaY, Is.EqualTo(a.JumpSpeed * Dt - .5f * a.Gravity * Dt * Dt).Within(.00001f));
            Assert.That(q.DeltaS, Is.EqualTo(-a.HorizontalJumpSpeed * Dt).Within(.00001f));
            Assert.That(r.JumpDuration, Is.EqualTo(2f * a.ApexTime));
            Assert.That(r.ApexHangRemaining, Is.EqualTo(.03f));
        }

        [Test]
        public void LandingAfterBRestoresAForNextGroundJump()
        {
            var a = new PlayerMotionConfig(bJump: B());
            var r = StartB(a); Step(r, .7f); Step(r, grounded: true);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.None));
            Assert.That(r.JumpDuration, Is.EqualTo(2f * a.ApexTime));
            Assert.That(r.ApexHangRemaining, Is.Zero);
            FreshPress(r, 3);
            var q = Step(r);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
            Assert.That(q.DeltaY, Is.EqualTo(a.JumpSpeed * Dt - .5f * a.Gravity * Dt * Dt).Within(.00001f));
            Assert.That(q.DeltaS, Is.EqualTo(a.HorizontalJumpSpeed * Dt).Within(.00001f));
        }

        [Test]
        public void BConstructionRetainsExistingNumericValidation()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(bJump: new JumpMotionConfig(jumpHeight: 0f)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(bJump: new JumpMotionConfig(apexTime: float.NaN)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(bJump: new JumpMotionConfig(horizontalRange: -1f)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(bJump: new JumpMotionConfig(airControlAcceleration: float.PositiveInfinity)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(bJump: new JumpMotionConfig(fallGravityMultiplier: 0f)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(bJump: new JumpMotionConfig(apexGravityMultiplier: 1.1f)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(bJump: new JumpMotionConfig(apexHangTime: -1f)));
        }
    }
}
