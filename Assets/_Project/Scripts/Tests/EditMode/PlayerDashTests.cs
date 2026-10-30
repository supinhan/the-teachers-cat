using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>S08：Dash 的纯规则契约；只注入运动结果，不依赖 Unity 场景或物理。</summary>
    public sealed class PlayerDashTests
    {
        private const float Dt = .02f;
        private const float Epsilon = .0001f;
        private static ChapterAbilitySet Abilities(bool dash = true, bool airDash = true,
            bool jump = true, bool doubleJump = true, bool wallReset = true)
        {
            var ids = new System.Collections.Generic.List<string>();
            if (dash) ids.Add(SkillIds.Dash);
            if (airDash) ids.Add(SkillIds.AirDash);
            if (jump) ids.Add(SkillIds.Jump);
            if (doubleJump) ids.Add(SkillIds.DoubleJump);
            if (wallReset) ids.Add(SkillIds.WallReset);
            return new ChapterAbilitySet(ids);
        }

        private static PlayerRules NewRules(bool grounded = true, ChapterAbilitySet abilities = null)
        {
            var r = new PlayerRules(PlayerMotionConfig.Default, abilities ?? Abilities());
            r.Reset(grounded);
            return r;
        }

        private static PathMotionRequest Step(PlayerRules r, float dt = Dt, bool grounded = false,
            bool wall = false, int epoch = 0, int away = -1)
        {
            var q = r.BeginStep(dt);
            r.CompleteStep(new MotorResult(q.DeltaS, q.DeltaY, grounded,
                wallContactEpoch: epoch, wallContact: wall, wallAwayDirection: away));
            return q;
        }

        private static void FinishDash(PlayerRules r, bool grounded = false)
        {
            int guard = 0;
            while (r.DashActive && guard++ < 32) Step(r, grounded: grounded);
            Assert.That(r.DashActive, Is.False, "Dash must finish without requiring successful movement.");
        }

        private static void FreshJump(PlayerRules r, long sequence)
        {
            r.ReleaseJump();
            r.PressJump(sequence);
        }

        [TestCase(.01f)] [TestCase(.02f)] [TestCase(.07f)] [TestCase(.3f)]
        public void AirDashHasExactlyTwoMetresAndSingleStartEndPulseAtEveryStepSize(float dt)
        {
            var r = NewRules(false);
            r.AcceptDash(1);
            float distance = 0;
            int starts = 0, ends = 0;
            for (int i = 0; i < 32; i++)
            {
                var q = Step(r, dt);
                distance += q.DeltaS;
                if (r.DashStartedThisStep) starts++;
                if (r.DashEndedThisStep) ends++;
                if (!r.DashActive) break;
            }
            Assert.That(distance, Is.EqualTo(2f).Within(Epsilon));
            Assert.That(r.DashActive, Is.False);
            Assert.That(r.DashRemaining, Is.EqualTo(0).Within(Epsilon));
            Assert.That(r.DashElapsed, Is.EqualTo(.2f).Within(Epsilon));
            Assert.That(starts, Is.EqualTo(1));
            Assert.That(ends, Is.EqualTo(1));
            Assert.That(r.DashFall, Is.True);
            var after = Step(r, dt);
            Assert.That(after.DeltaS, Is.EqualTo(0).Within(Epsilon));
            Assert.That(r.DashStartedThisStep, Is.False);
            Assert.That(r.DashEndedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            Assert.That(r.DashActionInstanceId, Is.EqualTo(1));
        }

        [TestCase(.01f)] [TestCase(.02f)] [TestCase(.07f)] [TestCase(.3f)]
        public void AirDashExpirationUsesOnlyRemainderForAnalyticGravity(float dt)
        {
            var r = NewRules(false);
            r.AcceptDash(-1);
            float elapsed = 0, y = 0;
            do
            {
                var q = Step(r, dt);
                elapsed += dt;
                y += q.DeltaY;
            } while (r.DashActive && elapsed < 1);
            float fallTime = System.Math.Max(0, elapsed - .2f);
            var c = PlayerMotionConfig.Default;
            Assert.That(y, Is.EqualTo(-.5f * c.Gravity * fallTime * fallTime).Within(Epsilon));
            Assert.That(r.VerticalSpeed, Is.EqualTo(-c.Gravity * fallTime).Within(Epsilon));
            var next = Step(r, dt);
            Assert.That(next.DeltaY, Is.EqualTo(-c.Gravity * fallTime * dt -
                .5f * c.Gravity * dt * dt).Within(Epsilon));
            Assert.That(next.DeltaS, Is.EqualTo(0).Within(Epsilon));
        }

        [TestCase(-1)] [TestCase(1)]
        public void AirDashClearsVelocityAndJumpPhaseAndLocksHeightDirection(int direction)
        {
            var r = NewRules();
            r.AcceptMove(-direction); r.PressJump(1); Step(r);
            Assert.That(r.VerticalSpeed, Is.GreaterThan(0));
            Assert.That(r.CanDoubleJump, Is.True);
            r.AcceptDash(direction);
            for (int i = 0; i < 4; i++)
            {
                r.AcceptMove(-direction);
                var q = Step(r);
                Assert.That(q.DeltaS, Is.EqualTo(direction * .2f).Within(Epsilon));
                Assert.That(q.DeltaY, Is.EqualTo(0).Within(Epsilon));
                Assert.That(r.VerticalSpeed, Is.EqualTo(0).Within(Epsilon));
                Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.None));
                Assert.That(r.IsJumping, Is.False);
                Assert.That(r.CanDoubleJump, Is.False);
                Assert.That(r.DashAirborne, Is.True);
                Assert.That(r.Facing, Is.EqualTo(direction));
            }
            Assert.That(r.DashElapsed, Is.EqualTo(.08f).Within(Epsilon));
            Assert.That(r.DashRemaining, Is.EqualTo(.12f).Within(Epsilon));
        }

        [TestCase(true, true)] [TestCase(true, false)]
        [TestCase(false, true)] [TestCase(false, false)]
        public void GroundDashRequiresDashButNotAirDash(bool dash, bool airDash)
        {
            var r = NewRules(abilities: Abilities(dash, airDash, jump: false));
            r.AcceptDash(1); Step(r, grounded: true);
            Assert.That(r.DashStartedThisStep, Is.EqualTo(dash));
            Assert.That(r.DashActive, Is.EqualTo(dash));
            Assert.That(r.DashAirborne, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(dash ? 1 : 0));
        }

        [TestCase(true, true)] [TestCase(true, false)]
        [TestCase(false, true)] [TestCase(false, false)]
        public void AirDashRequiresBothDashAndAirDashButNotJump(bool dash, bool airDash)
        {
            var r = NewRules(false, Abilities(dash, airDash, jump: false));
            r.AcceptDash(1); Step(r);
            Assert.That(r.DashStartedThisStep, Is.EqualTo(dash && airDash));
            Assert.That(r.DashActive, Is.EqualTo(dash && airDash));
            Assert.That(r.ActionInstanceId, Is.EqualTo(dash && airDash ? 1 : 0));
        }

        [Test] public void DashIntentIsAuthorizedAtBeginStepNotAcceptTime()
        {
            var r = NewRules(abilities: ChapterAbilitySet.Empty);
            r.AcceptDash(1);
            Assert.That(r.DashActive, Is.False);
            Assert.That(r.ActionInstanceId, Is.Zero);
            r.SetAbilities(Abilities()); Step(r, grounded: true);
            Assert.That(r.DashStartedThisStep, Is.True);
            r = NewRules(); r.AcceptDash(1); r.SetAbilities(ChapterAbilitySet.Empty);
            Step(r, grounded: true);
            Assert.That(r.DashStartedThisStep, Is.False);
            r.SetAbilities(Abilities()); Step(r, grounded: true);
            Assert.That(r.DashStartedThisStep, Is.False, "Denied dash intent must not remain buffered.");
        }

        [TestCase(true)] [TestCase(false)]
        public void RevokingAbilitiesDoesNotInterruptAnExistingDash(bool grounded)
        {
            var r = NewRules(grounded); r.AcceptDash(1); Step(r, grounded: grounded);
            r.SetAbilities(ChapterAbilitySet.Empty);
            var q = Step(r, grounded: grounded);
            Assert.That(r.DashActive, Is.True);
            Assert.That(q.DeltaS, Is.EqualTo(.2f).Within(Epsilon));
            Assert.That(r.DashElapsed, Is.EqualTo(.04f).Within(Epsilon));
            FinishDash(r, grounded);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
        }

        [Test] public void ResetAirborneHasOneDashAndLandingRestoresExactlyOne()
        {
            var r = NewRules(false); r.AcceptDash(1); Step(r); FinishDash(r);
            r.AcceptDash(-1); Step(r);
            Assert.That(r.DashStartedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            Step(r, grounded: true);
            Assert.That(r.DashFall, Is.False);
            Step(r); // Leave the ground without consuming the replenished air budget.
            r.AcceptDash(-1); Step(r); FinishDash(r);
            Assert.That(r.DashActionInstanceId, Is.EqualTo(2));
            r.AcceptDash(1); Step(r);
            Assert.That(r.DashStartedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
        }

        [Test] public void GroundDashDoesNotConsumeTheAirDashBudget()
        {
            var r = NewRules(); r.AcceptDash(1); Step(r, grounded: true); FinishDash(r, true);
            Step(r); r.AcceptDash(-1); Step(r);
            Assert.That(r.DashStartedThisStep, Is.True);
            Assert.That(r.DashAirborne, Is.True);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
        }

        [Test] public void AirDashClearsAnArmedWallTokenAndWallsCannotRefreshDuringDashOrDashFall()
        {
            var r = NewRules(); r.PressJump(1); Step(r, wall: true, epoch: 1);
            Assert.That(r.WallJumpArmed, Is.True);
            r.AcceptDash(1); Step(r, wall: true, epoch: 2);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.CanDoubleJump, Is.False);
            for (int i = 0; i < 32 && r.DashActive; i++)
            {
                Step(r, wall: true, epoch: 3);
                Assert.That(r.WallRefreshedThisStep, Is.False);
                Assert.That(r.WallJumpArmed, Is.False);
            }
            Assert.That(r.DashActive, Is.False);
            Step(r, wall: true, epoch: 4);
            FreshJump(r, 2); r.AcceptDash(-1); Step(r, wall: true, epoch: 5);
            Assert.That(r.DashStartedThisStep, Is.False);
            Assert.That(r.JumpStartedThisStep, Is.False);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.CanDoubleJump, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
        }

        [Test] public void DashFallCannotUseAOrBOrLandingBufferFromSuppressedJump()
        {
            var r = NewRules(); r.PressJump(1); Step(r);
            r.AcceptDash(1); Step(r); FinishDash(r);
            FreshJump(r, 2); Step(r);
            Assert.That(r.JumpStartedThisStep, Is.False);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.None));
            Assert.That(r.CanDoubleJump, Is.False);
            Step(r, grounded: true); Step(r, grounded: true);
            Assert.That(r.JumpStartedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
            FreshJump(r, 3); Step(r);
            Assert.That(r.JumpStartedThisStep, Is.True);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
        }

        [TestCase(true)] [TestCase(false)]
        public void SameTickJumpHasPriorityAndDoesNotDeferDash(bool dashFirst)
        {
            var r = NewRules();
            if (dashFirst) r.AcceptDash(-1);
            r.PressJump(1);
            if (!dashFirst) r.AcceptDash(-1);
            Step(r);
            Assert.That(r.JumpStartedThisStep, Is.True);
            Assert.That(r.DashStartedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            Step(r);
            Assert.That(r.DashStartedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
        }

        [Test] public void JumpDuringGroundDashOnlyUpdatesHeldAndNeverCancelsOrBuffers()
        {
            var r = NewRules(); r.AcceptDash(1); Step(r, grounded: true);
            r.PressJump(1); Step(r, grounded: true);
            Assert.That(r.DashActive, Is.True);
            Assert.That(r.JumpStartedThisStep, Is.False);
            FinishDash(r, true); Step(r, grounded: true);
            Assert.That(r.JumpStartedThisStep, Is.False);
            r.PressJump(2); Step(r, grounded: true);
            Assert.That(r.JumpStartedThisStep, Is.False, "Suppressed press still establishes held state.");
            FreshJump(r, 3); Step(r);
            Assert.That(r.JumpStartedThisStep, Is.True);
        }

        [Test] public void RepeatedDashInputCannotReverseRestartExtendOrQueueAnotherDash()
        {
            var r = NewRules(); r.AcceptDash(1); Step(r, grounded: true);
            r.AcceptDash(-1); var q = Step(r, grounded: true);
            Assert.That(q.DeltaS, Is.EqualTo(.2f).Within(Epsilon));
            Assert.That(r.DashElapsed, Is.EqualTo(.04f).Within(Epsilon));
            Assert.That(r.DashStartedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            FinishDash(r, true); Step(r, grounded: true);
            Assert.That(r.DashActive, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
        }

        [TestCase(-1)] [TestCase(0)] [TestCase(1)]
        public void GroundDashEndRemainderUsesCurrentMoveAndNextStepKeepsIt(int move)
        {
            var r = NewRules(); r.AcceptMove(1); r.AcceptDash(1);
            Step(r, .07f, true); Step(r, .07f, true);
            r.AcceptMove(move);
            var q = Step(r, .07f, true);
            float expected = .06f * 10 + .01f * move * PlayerMotionConfig.Default.WalkSpeed;
            Assert.That(q.DeltaS, Is.EqualTo(expected).Within(Epsilon));
            Assert.That(r.DashEndedThisStep, Is.True);
            Assert.That(r.DashFall, Is.False);
            Assert.That(Step(r, grounded: true).DeltaS,
                Is.EqualTo(move * PlayerMotionConfig.Default.WalkSpeed * Dt).Within(Epsilon));
        }

        [TestCase(.01f)] [TestCase(.02f)] [TestCase(.07f)] [TestCase(.3f)]
        public void NeutralGroundDashNeverTravelsBeyondTwoMetres(float dt)
        {
            var r = NewRules(); r.AcceptDash(1);
            float s = 0;
            for (int i = 0; i < 32; i++)
            {
                s += Step(r, dt, true).DeltaS;
                if (!r.DashActive) break;
            }
            Assert.That(s, Is.EqualTo(2).Within(Epsilon));
            Assert.That(Step(r, dt, true).DeltaS, Is.EqualTo(0).Within(Epsilon));
        }

        [Test] public void GroundDashLeavingLedgeKeepsGroundClassificationAndContinuesGravity()
        {
            var r = NewRules(abilities: Abilities(airDash: false));
            r.AcceptDash(1); Step(r); // Motor reports that the ground dash left the ledge.
            Assert.That(r.IsGrounded, Is.False);
            Assert.That(r.DashActive, Is.True);
            Assert.That(r.DashAirborne, Is.False);
            var q = Step(r);
            Assert.That(q.DeltaS, Is.EqualTo(.2f).Within(Epsilon));
            Assert.That(q.DeltaY, Is.LessThan(0));
            Assert.That(r.VerticalSpeed, Is.LessThan(0));
            Assert.That(r.DashAirborne, Is.False);
        }

        [TestCase(false)] [TestCase(true)]
        public void ShortActualDeltaMarksDashBlockedEvenWithoutSideHitAtAnEndpoint(bool sideHit)
        {
            var r = NewRules(false); r.AcceptDash(1);
            var q = r.BeginStep(Dt);
            r.CompleteStep(new MotorResult(q.DeltaS * .25f, q.DeltaY, false, sideHit: sideHit));
            Assert.That(r.DashBlocked, Is.True);
            Assert.That(r.DashActive, Is.True);
            Assert.That(r.DashElapsed, Is.EqualTo(Dt).Within(Epsilon));
        }

        [Test] public void SideHitAloneDoesNotMeanDashBlockedWhenFullDistanceWasAchieved()
        {
            var r = NewRules(false); r.AcceptDash(-1);
            var q = r.BeginStep(Dt);
            r.CompleteStep(new MotorResult(q.DeltaS, q.DeltaY, false, sideHit: true));
            Assert.That(r.DashBlocked, Is.False);
        }

        [Test] public void DashBlockedClearsWhenNextDashStepAchievesItsFullDistance()
        {
            var r = NewRules(false); r.AcceptDash(-1);
            var q = r.BeginStep(Dt);
            r.CompleteStep(new MotorResult(0, q.DeltaY, false));
            Assert.That(r.DashBlocked, Is.True);
            Step(r);
            Assert.That(r.DashActive, Is.True);
            Assert.That(r.DashBlocked, Is.False);
        }

        [Test] public void BlockedDashTimerStillExpiresAndEndPulseDoesNotRepeat()
        {
            var r = NewRules(false); r.AcceptDash(1);
            for (int i = 0; i < 3; i++)
            {
                var q = r.BeginStep(.07f);
                r.CompleteStep(new MotorResult(0, q.DeltaY, false));
                Assert.That(r.DashBlocked, Is.True);
            }
            Assert.That(r.DashActive, Is.False);
            Assert.That(r.DashEndedThisStep, Is.True);
            Assert.That(r.DashElapsed, Is.EqualTo(.2f).Within(Epsilon));
            Step(r);
            Assert.That(r.DashBlocked, Is.False);
            Assert.That(r.DashEndedThisStep, Is.False);
        }

        [Test] public void ClearInputDiscardsPendingDashWithoutStartingIt()
        {
            var r = NewRules(); r.AcceptDash(1); r.ClearInput(); Step(r, grounded: true);
            Assert.That(r.DashStartedThisStep, Is.False);
            Assert.That(r.DashActive, Is.False);
            Assert.That(r.ActionInstanceId, Is.Zero);
        }

        [Test] public void ClearInputPreservesActiveDashAndDoesNotAdvancePausedTime()
        {
            var r = NewRules(false); r.AcceptDash(1); Step(r);
            float elapsed = r.DashElapsed, remaining = r.DashRemaining;
            r.AcceptDash(-1); r.ClearInput();
            Assert.That(r.DashActive, Is.True);
            Assert.That(r.DashElapsed, Is.EqualTo(elapsed));
            Assert.That(r.DashRemaining, Is.EqualTo(remaining));
            var q = Step(r);
            Assert.That(q.DeltaS, Is.EqualTo(.2f).Within(Epsilon));
            Assert.That(r.DashElapsed, Is.EqualTo(elapsed + Dt).Within(Epsilon));
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
        }

        [TestCase(true)] [TestCase(false)]
        public void ResetInterruptsDashClearsPulsesAndRestoresInitialBudget(bool grounded)
        {
            var r = NewRules(false); r.AcceptDash(1); Step(r);
            r.AcceptDash(-1); r.Reset(grounded);
            Assert.That(r.DashActive, Is.False);
            Assert.That(r.DashAirborne, Is.False);
            Assert.That(r.DashFall, Is.False);
            Assert.That(r.DashBlocked, Is.False);
            Assert.That(r.DashStartedThisStep, Is.False);
            Assert.That(r.DashEndedThisStep, Is.False);
            Assert.That(r.DashElapsed, Is.EqualTo(0).Within(Epsilon));
            Step(r, grounded: grounded);
            Assert.That(r.DashStartedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            r.AcceptDash(-1); Step(r, grounded: grounded);
            Assert.That(r.DashStartedThisStep, Is.True);
            Assert.That(r.DashActionInstanceId, Is.EqualTo(2));
        }

        [Test] public void GroundedConfigReplacementIsRejectedDuringActiveDash()
        {
            var r = NewRules(); r.AcceptDash(1); Step(r, grounded: true);
            Assert.That(r.IsGrounded, Is.True);
            Assert.Throws<System.InvalidOperationException>(() =>
                r.ApplyGroundedConfig(new PlayerMotionConfig(dashSpeed: 30), ChapterAbilitySet.Empty));
            Assert.That(r.DashActive, Is.True);
            Assert.That(Step(r, grounded: true).DeltaS, Is.EqualTo(.2f).Within(Epsilon));
        }

        [Test] public void DashAndJumpShareMonotonicActionIdsButKeepDashIdentity()
        {
            var r = NewRules(); r.PressJump(1); Step(r);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            r.AcceptDash(1); Step(r);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
            Assert.That(r.DashActionInstanceId, Is.EqualTo(2));
            FinishDash(r); Step(r, grounded: true);
            FreshJump(r, 2); Step(r);
            Assert.That(r.ActionInstanceId, Is.EqualTo(3));
            Assert.That(r.DashActionInstanceId, Is.EqualTo(2));
            r.AcceptDash(-1); Step(r);
            Assert.That(r.ActionInstanceId, Is.EqualTo(4));
            Assert.That(r.DashActionInstanceId, Is.EqualTo(4));
        }
    }
}
