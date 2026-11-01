using System;
using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>A、B 与墙跳共享空中水平控制；松开保速，竖直弹道与动作资格保持独立。</summary>
    public sealed class JumpAirSteeringTests
    {
        private const float Dt = .02f;
        private const float Epsilon = .00001f;
        private static ChapterAbilitySet Abilities => new ChapterAbilitySet(new[]
            { SkillIds.Jump, SkillIds.DoubleJump, SkillIds.WallReset, SkillIds.Dash, SkillIds.AirDash });
        private static PlayerRules NewRules(PlayerMotionConfig config = null)
        {
            var rules = new PlayerRules(config ?? PlayerMotionConfig.Default, Abilities);
            rules.Reset(true);
            return rules;
        }
        private static PathMotionRequest Step(PlayerRules rules, float dt = Dt)
        {
            var request = rules.BeginStep(dt);
            rules.CompleteStep(new MotorResult(request.DeltaS, request.DeltaY, false));
            return request;
        }
        private static PlayerRules StartJump(string kind, PlayerMotionConfig config = null)
        {
            var rules = NewRules(config);
            rules.AcceptMove(1); rules.PressJump(1); Step(rules);
            if (kind == "B")
            {
                rules.ReleaseJump(); rules.PressJump(2); Step(rules);
                Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.B));
            }
            else if (kind == "wall")
            {
                var request = rules.BeginStep(Dt);
                rules.CompleteStep(new MotorResult(request.DeltaS, request.DeltaY, false,
                    wallContactEpoch: 1, wallContact: true, wallAwayDirection: -1));
                rules.AcceptMove(0); rules.ReleaseJump(); rules.PressJump(2); Step(rules);
                Assert.That(rules.WallJumpStartedThisStep, Is.True);
                Assert.That(rules.AirHorizontalSpeed, Is.EqualTo(-(config ?? PlayerMotionConfig.Default).HorizontalJumpSpeed).Within(Epsilon));
            }
            return rules;
        }

        [TestCase("A")] [TestCase("B")] [TestCase("wall")]
        public void InstantControlReversesEveryJumpWithoutStartingAnotherAction(string kind)
        {
            var rules = StartJump(kind);
            long action = rules.ActionInstanceId;
            long sequence = rules.LastConsumedJumpSequence;
            int direction = kind == "wall" ? 1 : -1;
            rules.AcceptMove(direction);
            var request = Step(rules);
            float target = direction * PlayerMotionConfig.Default.HorizontalJumpSpeed;
            Assert.That(rules.AirHorizontalSpeed, Is.EqualTo(target).Within(Epsilon));
            Assert.That(request.DeltaS, Is.EqualTo(target * Dt).Within(Epsilon));
            Assert.That(rules.Facing, Is.EqualTo(direction));
            Assert.That(rules.ActionInstanceId, Is.EqualTo(action));
            Assert.That(rules.LastConsumedJumpSequence, Is.EqualTo(sequence));
            Assert.That(rules.JumpStartedThisStep, Is.False);
        }

        [Test] public void LatestDirectionInTakeoffBatchControlsAAndBAndWall()
        {
            foreach (string kind in new[] { "A", "B", "wall" })
            {
                var rules = NewRules();
                if (kind != "A")
                {
                    rules.PressJump(1);
                    var request = rules.BeginStep(Dt);
                    rules.CompleteStep(new MotorResult(request.DeltaS, request.DeltaY, false,
                        wallContactEpoch: kind == "wall" ? 1 : 0,
                        wallContact: kind == "wall", wallAwayDirection: -1));
                    rules.ReleaseJump();
                }
                rules.AcceptMove(-1); rules.PressJump(kind == "A" ? 1 : 2); rules.AcceptMove(1);
                Assert.That(Step(rules).DeltaS,
                    Is.EqualTo(PlayerMotionConfig.Default.HorizontalJumpSpeed * Dt).Within(Epsilon), kind);
                Assert.That(rules.JumpStartedThisStep, Is.True, kind);
                Assert.That(rules.WallJumpStartedThisStep, Is.EqualTo(kind == "wall"));
            }
        }

        [Test] public void GradualThirtyUsesVelocityMoveTowardsAndNeverOvershoots()
        {
            var config = new PlayerMotionConfig(instantAirControl: false);
            var rules = StartJump("A", config);
            float expected = config.HorizontalJumpSpeed;
            rules.AcceptMove(-1);
            for (int i = 0; i < 20; i++)
            {
                expected = Math.Max(-config.HorizontalJumpSpeed, expected - 30f * Dt);
                var request = Step(rules);
                Assert.That(rules.AirHorizontalSpeed, Is.EqualTo(expected).Within(Epsilon), "tick " + i);
                Assert.That(request.DeltaS, Is.EqualTo(expected * Dt).Within(Epsilon), "tick " + i);
            }
            Assert.That(rules.AirHorizontalSpeed, Is.EqualTo(-config.HorizontalJumpSpeed).Within(Epsilon));
        }

        [Test] public void ZeroGradualAccelerationPreservesDirectedAndNeutralVelocity()
        {
            var config = new PlayerMotionConfig(airControlAcceleration: 0, instantAirControl: false);
            var directed = StartJump("A", config);
            directed.AcceptMove(-1);
            Assert.That(Step(directed).DeltaS, Is.EqualTo(config.HorizontalJumpSpeed * Dt).Within(Epsilon));
            var neutral = NewRules(config); neutral.PressJump(1); Step(neutral);
            neutral.AcceptMove(1);
            Assert.That(Step(neutral).DeltaS, Is.Zero);
            Assert.That(neutral.AirHorizontalSpeed, Is.Zero);
        }

        [TestCase(true)] [TestCase(false)]
        public void ReleaseHoldsCurrentVelocityIncludingPartiallySteeredSpeed(bool instant)
        {
            var rules = StartJump("A", new PlayerMotionConfig(instantAirControl: instant));
            rules.AcceptMove(-1); Step(rules);
            float held = rules.AirHorizontalSpeed;
            rules.AcceptMove(0);
            for (int i = 0; i < 5; i++)
            {
                Assert.That(Step(rules).DeltaS, Is.EqualTo(held * Dt).Within(Epsilon));
                Assert.That(rules.AirHorizontalSpeed, Is.EqualTo(held).Within(Epsilon));
            }
        }

        [TestCase("A", .08f)] [TestCase("A", .0801f)] [TestCase("A", 1f)]
        [TestCase("B", .08f)] [TestCase("B", 1f)]
        public void NeutralStartAcceptsDirectionAtAnyElapsedTime(string kind, float elapsed)
        {
            var rules = NewRules(); rules.PressJump(1); Step(rules);
            if (kind == "B") { rules.ReleaseJump(); rules.PressJump(2); Step(rules); }
            Assert.That(Step(rules, elapsed).DeltaS, Is.Zero);
            long action = rules.ActionInstanceId;
            rules.AcceptMove(-1);
            Assert.That(Step(rules).DeltaS,
                Is.EqualTo(-PlayerMotionConfig.Default.HorizontalJumpSpeed * Dt).Within(Epsilon));
            Assert.That(rules.ActionInstanceId, Is.EqualTo(action));
        }

        [TestCase("A")] [TestCase("B")] [TestCase("wall")]
        public void SteeringLeavesVerticalBaselineElapsedAndActionUnchanged(string kind)
        {
            var rules = StartJump(kind);
            var baseline = StartJump(kind);
            long action = rules.ActionInstanceId;
            for (int i = 0; i < 40; i++)
            {
                rules.AcceptMove(i % 3 - 1);
                var actual = Step(rules); var expected = Step(baseline);
                Assert.That(actual.DeltaY, Is.EqualTo(expected.DeltaY).Within(Epsilon));
                Assert.That(rules.VerticalSpeed, Is.EqualTo(baseline.VerticalSpeed).Within(Epsilon));
                Assert.That(rules.JumpElapsed, Is.EqualTo(baseline.JumpElapsed).Within(Epsilon));
                Assert.That(rules.JumpPhase, Is.EqualTo(baseline.JumpPhase));
                Assert.That(rules.ActionInstanceId, Is.EqualTo(action));
            }
        }

        [Test] public void NeutralBInheritsActualPartiallySteeredVelocity()
        {
            var rules = StartJump("A", new PlayerMotionConfig(instantAirControl: false));
            rules.AcceptMove(-1); Step(rules);
            float inherited = rules.AirHorizontalSpeed;
            rules.AcceptMove(0); rules.ReleaseJump(); rules.PressJump(2);
            Assert.That(Step(rules).DeltaS, Is.EqualTo(inherited * Dt).Within(Epsilon));
            Assert.That(rules.AirHorizontalSpeed, Is.EqualTo(inherited).Within(Epsilon));
            Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.B));
        }

        [TestCase(true)] [TestCase(false)]
        public void DashAndDashFallIgnoreAirControl(bool instant)
        {
            var config = new PlayerMotionConfig(instantAirControl: instant);
            var rules = StartJump("A", config);
            rules.AcceptDash(1); rules.AcceptMove(-1);
            var dash = Step(rules, .1f);
            Assert.That(dash.DeltaS, Is.EqualTo(config.DashSpeed * .1f).Within(Epsilon));
            Assert.That(dash.DeltaY, Is.Zero);
            Assert.That(rules.AirHorizontalSpeed, Is.Zero);
            Step(rules, .15f);
            Assert.That(rules.DashActive, Is.False);
            rules.AcceptMove(1);
            var fall = Step(rules);
            Assert.That(fall.DeltaS, Is.Zero);
            Assert.That(fall.DeltaY, Is.LessThan(0));
            Assert.That(rules.AirHorizontalSpeed, Is.Zero);
            Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.None));
        }

        [Test] public void AirControlConfigDefaultsAndValidationAreExplicit()
        {
            Assert.That(PlayerMotionConfig.Default.AirControlAcceleration, Is.EqualTo(30f));
            Assert.That(PlayerMotionConfig.Default.InstantAirControl, Is.True);
            Assert.That(new PlayerMotionConfig(airControlAcceleration: 0).AirControlAcceleration, Is.Zero);
            Assert.That(new PlayerMotionConfig(instantAirControl: false).InstantAirControl, Is.False);
            foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
                    new PlayerMotionConfig(airControlAcceleration: invalid));
                Assert.That(error.ParamName, Is.EqualTo("airControlAcceleration"));
            }
        }
    }
}
