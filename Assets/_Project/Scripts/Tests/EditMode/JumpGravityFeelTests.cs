using System;
using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>Pure numerical gravity contracts: no scene, Unity clock, or physics required.</summary>
    public sealed class JumpGravityFeelTests
    {
        private static PlayerMotionConfig Feel(float fall = 1.6f, float apex = .4f, float hang = .08f) =>
            new PlayerMotionConfig(fallGravityMultiplier: fall, apexGravityMultiplier: apex,
                apexSpeedThreshold: .75f, apexHangTime: hang,
                bJump: new JumpMotionConfig(fallGravityMultiplier: fall, apexGravityMultiplier: apex,
                    apexSpeedThreshold: .75f, apexHangTime: hang));

        private static PlayerRules Rules(PlayerMotionConfig config, bool grounded = true)
        {
            var r = new PlayerRules(config, new ChapterAbilitySet(new[] {
                SkillIds.Jump, SkillIds.DoubleJump, SkillIds.WallReset, SkillIds.Dash, SkillIds.AirDash }));
            r.Reset(grounded);
            return r;
        }

        private static PathMotionRequest Step(PlayerRules r, float dt, bool ceiling = false,
            bool grounded = false, bool wall = false)
        {
            var q = r.BeginStep(dt);
            r.CompleteStep(new MotorResult(q.DeltaS, q.DeltaY, grounded, ceilingHit: ceiling,
                wallContact: wall, wallContactEpoch: wall ? 1 : 0, wallAwayDirection: -1));
            return q;
        }

        private static double Integrate(PlayerRules r, double duration, float dt)
        {
            double y = 0;
            while (duration > .00000001)
            {
                float slice = (float)Math.Min(duration, dt);
                y += Step(r, slice).DeltaY;
                duration -= slice;
            }
            return y;
        }

        [TestCase(.001f)] [TestCase(.013f)] [TestCase(.04f)] [TestCase(.7f)]
        public void BudgetExpiryAndThresholdsAreIntegratedExactlyAcrossStepSizes(float dt)
        {
            var c = Feel();
            var r = Rules(c); r.PressJump(1);
            double entry = (c.JumpSpeed - c.ApexSpeedThreshold) / c.Gravity;
            double duration = entry + c.ApexHangTime + .2;
            double y = Integrate(r, duration, dt);
            double v1 = c.ApexSpeedThreshold;
            double apexGravity = (double)c.Gravity * c.ApexGravityMultiplier;
            double v2 = v1 - apexGravity * c.ApexHangTime;
            double expected = c.JumpSpeed * entry - .5 * c.Gravity * entry * entry;
            expected += v1 * c.ApexHangTime - .5 * apexGravity * c.ApexHangTime * c.ApexHangTime;
            Assert.That(v2, Is.LessThan(0), "This fixture expires its budget just after zero velocity.");
            expected += v2 * .2 - .5 * c.Gravity * c.FallGravityMultiplier * .2 * .2;
            Assert.That(y, Is.EqualTo(expected).Within(.00003));
            Assert.That(r.VerticalSpeed, Is.EqualTo(v2 - c.Gravity * c.FallGravityMultiplier * .2).Within(.0001));
            Assert.That(r.ApexHangRemaining, Is.Zero);
            Step(r, .1f);
            Assert.That(r.ApexHangRemaining, Is.Zero, "Crossing zero/the lower threshold cannot renew the budget.");
        }

        [Test]
        public void ExactBudgetBoundaryConsumesOnlyConfiguredTime()
        {
            var c = Feel(); var r = Rules(c); r.PressJump(1);
            Step(r, (c.JumpSpeed - c.ApexSpeedThreshold) / c.Gravity);
            Step(r, .03f);
            Assert.That(r.ApexHangRemaining, Is.EqualTo(.05f).Within(.000001));
            Step(r, .05f);
            Assert.That(r.ApexHangRemaining, Is.EqualTo(0).Within(.000001));
            float v = r.VerticalSpeed;
            var q = Step(r, .002f);
            Assert.That(q.DeltaY, Is.EqualTo(v * .002f - .5f * c.Gravity * c.FallGravityMultiplier * .002f * .002f).Within(.000001));
        }

        [TestCase(.01f)] [TestCase(.4f)] [TestCase(1f)]
        public void AsymmetricFallUsesExactSplitAtZero(float duration)
        {
            var c = Feel(hang: 0); var r = Rules(c); r.PressJump(1);
            var q = Step(r, duration);
            double rise = Math.Min(duration, c.ApexTime);
            double fall = Math.Max(0, duration - c.ApexTime);
            double y = c.JumpSpeed * rise - .5 * c.Gravity * rise * rise -
                .5 * c.Gravity * c.FallGravityMultiplier * fall * fall;
            Assert.That(q.DeltaY, Is.EqualTo(y).Within(.00002));
        }

        [TestCase(.01f)] [TestCase(.7f)]
        public void NeutralSettingsFollowBallisticEquation(float dt)
        {
            var c = new PlayerMotionConfig(fallGravityMultiplier: 1, apexGravityMultiplier: 1, apexHangTime: 0);
            var r = Rules(c); r.PressJump(1);
            float v = c.JumpSpeed;
            for (int i = 0; i < 8; i++)
            {
                float expected = v * dt - .5f * c.Gravity * dt * dt;
                v -= c.Gravity * dt;
                Assert.That(Step(r, dt).DeltaY, Is.EqualTo(expected).Within(.0001f));
                Assert.That(r.VerticalSpeed, Is.EqualTo(v).Within(.0001f));
            }
        }

        [Test]
        public void CeilingCancelsApexForEntireSegment()
        {
            var c = Feel(); var r = Rules(c); r.PressJump(1);
            Step(r, .01f, ceiling: true);
            Assert.That(r.VerticalSpeed, Is.Zero);
            Assert.That(r.ApexHangRemaining, Is.Zero);
            var q = Step(r, .02f);
            Assert.That(q.DeltaY, Is.EqualTo(-.5f * c.Gravity * c.FallGravityMultiplier * .02f * .02f).Within(.000001));
            Assert.That(r.ApexHangRemaining, Is.Zero);
        }

        [Test]
        public void AThenBThenWallJumpEachReceiveFreshSingleBudget()
        {
            var c = Feel(); var r = Rules(c); r.PressJump(1);
            Step(r, .7f);
            Assert.That(r.ApexHangRemaining, Is.Zero);
            r.ReleaseJump(); r.PressJump(2); Step(r, .01f);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.B));
            Assert.That(r.ApexHangRemaining, Is.EqualTo(.08f));
            Step(r, .7f);
            Step(r, .01f, wall: true);
            r.ReleaseJump(); r.PressJump(3); Step(r, .01f);
            Assert.That(r.WallJumpStartedThisStep, Is.True);
            Assert.That(r.ApexHangRemaining, Is.EqualTo(.08f));
            Step(r, .7f);
            Assert.That(r.ApexHangRemaining, Is.Zero);
        }

        [Test]
        public void LandingAndResetClearUnspentBudget()
        {
            var c = Feel(); var r = Rules(c); r.PressJump(1);
            Step(r, .01f); Assert.That(r.ApexHangRemaining, Is.GreaterThan(0));
            r.Reset(false); Assert.That(r.ApexHangRemaining, Is.Zero);
            r = Rules(Feel(hang: 2)); r.PressJump(1);
            Step(r, .43f);
            Assert.That(r.VerticalSpeed, Is.LessThan(0));
            Assert.That(r.ApexHangRemaining, Is.GreaterThan(0));
            Step(r, .001f, grounded: true);
            Assert.That(r.IsGrounded, Is.True);
            Assert.That(r.ApexHangRemaining, Is.Zero);
        }

        [Test]
        public void LongBudgetStopsAtLowerVelocityBandRatherThanContinuingHang()
        {
            var c = Feel(hang: 2); var r = Rules(c); r.PressJump(1);
            Step(r, .7f);
            Assert.That(r.VerticalSpeed, Is.LessThan(-c.ApexSpeedThreshold));
            Assert.That(r.ApexHangRemaining, Is.Zero);
            float v = r.VerticalSpeed;
            var q = Step(r, .1f);
            Assert.That(q.DeltaY, Is.EqualTo(v * .1f - .5f * c.Gravity * c.FallGravityMultiplier * .1f * .1f).Within(.00001));
        }

        [TestCase(false)] [TestCase(true)]
        public void DashAndDedicatedDashFallIgnoreAllFeelMultipliers(bool grounded)
        {
            var c = Feel(); var neutral = new PlayerMotionConfig();
            var r = Rules(c, grounded); var old = Rules(neutral, grounded);
            r.AcceptDash(1); old.AcceptDash(1);
            foreach (float dt in new[] { .03f, .1f, .2f, .3f })
            {
                var a = Step(r, dt, grounded: grounded); var b = Step(old, dt, grounded: grounded);
                Assert.That(a.DeltaS, Is.EqualTo(b.DeltaS));
                Assert.That(a.DeltaY, Is.EqualTo(b.DeltaY));
                Assert.That(r.VerticalSpeed, Is.EqualTo(old.VerticalSpeed));
            }
        }
    }
}
