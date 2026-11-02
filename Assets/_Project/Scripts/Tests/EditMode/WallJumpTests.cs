using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>S07：持续墙接触只刷新资格，新释放边沿强制离墙 A；不依赖 Unity 或物理场景。</summary>
    public sealed class WallJumpTests
    {
        private const float Dt = .02f;
        private static ChapterAbilitySet Abilities(bool doubleJump = true, bool wallReset = true, bool jump = true)
        {
            var ids = new System.Collections.Generic.List<string>();
            if (jump) ids.Add(SkillIds.Jump);
            if (doubleJump) ids.Add(SkillIds.DoubleJump);
            if (wallReset) ids.Add(SkillIds.WallReset);
            return new ChapterAbilitySet(ids);
        }
        private static PlayerRules NewRules(bool doubleJump = true)
        {
            var r = new PlayerRules(PlayerMotionConfig.Default, Abilities(doubleJump));
            r.Reset(true);
            return r;
        }
        private static PathMotionRequest Step(PlayerRules r, bool contact = false, int epoch = 0,
            int away = 1, bool grounded = false, bool sideHit = false)
        {
            var q = r.BeginStep(Dt);
            r.CompleteStep(new MotorResult(q.DeltaS, q.DeltaY, grounded, sideHit: sideHit,
                wallContactEpoch: epoch, wallContact: contact, wallAwayDirection: away));
            return q;
        }
        private static void FreshPress(PlayerRules r, long sequence)
        {
            r.ReleaseJump();
            r.PressJump(sequence);
        }
        private static PlayerRules StartA(bool doubleJump = true)
        {
            var r = NewRules(doubleJump);
            r.AcceptMove(1);
            r.PressJump(1);
            Step(r);
            return r;
        }
        private static PlayerRules StartB()
        {
            var r = StartA();
            FreshPress(r, 2);
            Step(r);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.B));
            Assert.That(r.CanDoubleJump, Is.False);
            return r;
        }

        [TestCase(.01f)] [TestCase(.02f)] [TestCase(.0333333f)]
        public void WallJumpUsesSharedAnalyticTrajectoryAtDifferentFixedSteps(float dt)
        {
            var r = StartA();
            r.BeginStep(dt);
            r.CompleteStep(new MotorResult(0, 0, false, wallContactEpoch: 1,
                wallContact: true, wallAwayDirection: -1));
            r.AcceptMove(0); // Neutral input preserves the initial away velocity throughout this trajectory check.
            FreshPress(r, 2);
            var c = PlayerMotionConfig.Default;
            float y = 0, s = 0;
            const int steps = 12;
            for (int i = 0; i < steps; i++)
            {
                var q = r.BeginStep(dt);
                y += q.DeltaY; s += q.DeltaS;
                r.CompleteStep(new MotorResult(q.DeltaS, q.DeltaY, false));
                Assert.That(r.WallJumpStartedThisStep, Is.EqualTo(i == 0));
            }
            float duration = dt * steps;
            Assert.That(y, Is.EqualTo(c.JumpSpeed * duration - .5f * c.Gravity * duration * duration).Within(.0001f));
            Assert.That(s, Is.EqualTo(-c.HorizontalJumpSpeed * duration).Within(.0001f));
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
        }

        [TestCase(false)] [TestCase(true)]
        public void FirstContactDuringAOrBRefreshesWithoutStartingAnotherAction(bool duringB)
        {
            var r = duringB ? StartB() : StartA();
            long action = r.ActionInstanceId;
            var phase = r.JumpPhase;
            float elapsed = r.JumpElapsed;
            Step(r, contact: true, epoch: 1);
            Assert.That(r.WallRefreshedThisStep, Is.True);
            Assert.That(r.WallJumpArmed, Is.True);
            Assert.That(r.CanDoubleJump, Is.True);
            Assert.That(r.JumpPhase, Is.EqualTo(phase));
            Assert.That(r.JumpElapsed, Is.EqualTo(elapsed + Dt).Within(.00001f));
            Assert.That(r.ActionInstanceId, Is.EqualTo(action));
            Assert.That(r.JumpStartedThisStep, Is.False);
            Assert.That(r.WallJumpStartedThisStep, Is.False);
        }

        [Test] public void HoldingJumpAndEvenAnotherSequenceCannotAutoWallJump()
        {
            var r = StartB();
            Step(r, contact: true, epoch: 1);
            r.PressJump(3);
            Step(r, contact: true, epoch: 1);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
            Assert.That(r.WallJumpArmed, Is.True);
            Assert.That(r.WallJumpStartedThisStep, Is.False);
            FreshPress(r, 4);
            Step(r, contact: true, epoch: 1);
            Assert.That(r.WallJumpStartedThisStep, Is.True);
            Assert.That(r.LastConsumedJumpSequence, Is.EqualTo(4));
        }

        [TestCase(-1, -1)] [TestCase(-1, 0)] [TestCase(-1, 1)]
        [TestCase(1, -1)] [TestCase(1, 0)] [TestCase(1, 1)]
        public void FreshWallEdgeHasPriorityOverBAndLatestMoveSteersImmediately(int away, int move)
        {
            var r = StartB();
            Step(r, contact: true, epoch: 1, away: away);
            r.AcceptMove(move);
            FreshPress(r, 3);
            r.AcceptMove(-move);
            var q = Step(r, contact: true, epoch: 1, away: away);
            Assert.That(r.WallJumpStartedThisStep, Is.True);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
            int expectedDirection = move == 0 ? away : -move;
            Assert.That(q.DeltaS, Is.EqualTo(expectedDirection * PlayerMotionConfig.Default.HorizontalJumpSpeed * Dt).Within(.00001f));
            Assert.That(r.AirHorizontalSpeed, Is.EqualTo(expectedDirection * PlayerMotionConfig.Default.HorizontalJumpSpeed).Within(.00001f));
            Assert.That(q.DeltaY, Is.EqualTo(PlayerMotionConfig.Default.JumpSpeed * Dt -
                .5f * PlayerMotionConfig.Default.Gravity * Dt * Dt).Within(.00001f));
            Assert.That(r.Facing, Is.EqualTo(expectedDirection));
            Assert.That(r.CanDoubleJump, Is.True);
            Assert.That(r.WallJumpArmed, Is.False);
        }

        [Test] public void WallAAllowsExactlyOneFollowUpBInTheSameContactEpoch()
        {
            var r = StartB();
            Step(r, contact: true, epoch: 1, away: -1);
            r.AcceptMove(0);
            FreshPress(r, 3); Step(r, contact: true, epoch: 1, away: -1);
            r.AcceptMove(0);
            FreshPress(r, 4);
            var b = Step(r, contact: true, epoch: 1, away: -1);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.B));
            Assert.That(r.WallJumpStartedThisStep, Is.False);
            Assert.That(b.DeltaS, Is.LessThan(0));
            Assert.That(r.CanDoubleJump, Is.False);
            FreshPress(r, 5); Step(r, contact: true, epoch: 1, away: -1);
            Assert.That(r.ActionInstanceId, Is.EqualTo(4));
            Assert.That(r.WallRefreshedThisStep, Is.False);
        }

        [Test] public void PreRefreshUnavailableAirBufferCannotBecomeWallAOrRefilledB()
        {
            var r = StartB();
            FreshPress(r, 3);
            Step(r, contact: true, epoch: 1);
            Assert.That(r.WallRefreshedThisStep, Is.True);
            Step(r, contact: true, epoch: 1);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
            Assert.That(r.LastConsumedJumpSequence, Is.EqualTo(2));
            r.ReleaseJump(); r.PressJump(3);
            Step(r, contact: true, epoch: 1);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2), "A replayed pre-refresh sequence is not a fresh edge.");
            FreshPress(r, 4); Step(r, contact: true, epoch: 1);
            Assert.That(r.WallJumpStartedThisStep, Is.True);
            Assert.That(r.LastConsumedJumpSequence, Is.EqualTo(4));
        }

        [Test] public void SameContactEpochDoesNotRestoreSpentBudgetEvenIfWallSideChanges()
        {
            var r = StartB();
            Step(r, contact: true, epoch: 7, away: -1);
            FreshPress(r, 3); Step(r, contact: true, epoch: 7, away: -1);
            FreshPress(r, 4); Step(r, contact: true, epoch: 7, away: 1);
            Step(r, contact: true, epoch: 7, away: 1);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.CanDoubleJump, Is.False);
        }

        [Test] public void LeavingWallClearsTokenAndReturningWithSameEpochCannotRearm()
        {
            var r = StartA(doubleJump: false);
            Step(r, contact: true, epoch: 1);
            Step(r);
            Assert.That(r.WallJumpArmed, Is.False);
            Step(r, contact: true, epoch: 1);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            FreshPress(r, 2); Step(r, contact: true, epoch: 1);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            Assert.That(r.WallJumpStartedThisStep, Is.False);
        }

        [Test] public void AlternatingWallsCanRepeatWallAAndBWithoutGlobalLimit()
        {
            var r = StartB();
            long sequence = 2;
            for (int epoch = 1; epoch <= 12; epoch++)
            {
                Step(r, contact: true, epoch: epoch, away: epoch % 2 == 0 ? 1 : -1);
                Assert.That(r.WallRefreshedThisStep, Is.True, "epoch " + epoch);
                FreshPress(r, ++sequence); Step(r, contact: true, epoch: epoch, away: epoch % 2 == 0 ? 1 : -1);
                Assert.That(r.WallJumpStartedThisStep, Is.True, "epoch " + epoch);
                FreshPress(r, ++sequence); Step(r, contact: true, epoch: epoch, away: epoch % 2 == 0 ? 1 : -1);
                Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.B));
                Assert.That(r.CanDoubleJump, Is.False);
                Step(r);
            }
            Assert.That(r.ActionInstanceId, Is.EqualTo(26));
        }

        [Test] public void NoDoubleJumpPermissionStillAllowsWallAButNeverB()
        {
            var r = StartA(doubleJump: false);
            Step(r, contact: true, epoch: 1, away: -1);
            Assert.That(r.WallJumpArmed, Is.True);
            Assert.That(r.CanDoubleJump, Is.False);
            FreshPress(r, 2); Step(r, contact: true, epoch: 1, away: -1);
            Assert.That(r.WallJumpStartedThisStep, Is.True);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
            Assert.That(r.CanDoubleJump, Is.False);
            FreshPress(r, 3); Step(r, contact: true, epoch: 1, away: -1);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
        }

        [TestCase(true, false)] [TestCase(false, true)]
        public void MissingJumpOrWallResetPermissionCannotRefresh(bool jump, bool wallReset)
        {
            var r = StartB();
            r.SetAbilities(Abilities(jump: jump, wallReset: wallReset));
            Step(r, contact: true, epoch: 1);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.CanDoubleJump, Is.False);
            r.SetAbilities(Abilities());
            Step(r, contact: true, epoch: 1);
            Assert.That(r.WallRefreshedThisStep, Is.False, "An ineligible contact epoch is already consumed.");
        }

        [Test] public void RevokingWallResetBetweenPressAndStepCannotExecuteAnArmedToken()
        {
            var r = StartA(doubleJump: false);
            Step(r, contact: true, epoch: 1);
            FreshPress(r, 2);
            r.SetAbilities(Abilities(doubleJump: false, wallReset: false));
            Step(r, contact: true, epoch: 1);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.WallJumpStartedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
        }

        [Test] public void NaturalFallContactCannotRefreshOrGrantJumpBudget()
        {
            var r = NewRules(); r.Reset(false);
            Step(r, contact: true, epoch: 1);
            Assert.That(r.IsJumping, Is.False);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.CanDoubleJump, Is.False);
            FreshPress(r, 1); Step(r, contact: true, epoch: 1);
            Assert.That(r.ActionInstanceId, Is.Zero);
        }

        [Test] public void GroundContactConsumesEpochBeforeJumpingAlongTheSameWall()
        {
            var r = NewRules();
            Step(r, contact: true, epoch: 1, grounded: true);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            r.PressJump(1); Step(r, contact: true, epoch: 1);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.A));
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpArmed, Is.False);
            Step(r); Step(r, contact: true, epoch: 2);
            Assert.That(r.WallRefreshedThisStep, Is.True);
        }

        [TestCase(0)] [TestCase(-1)]
        public void NonPositiveEpochCannotRefresh(int epoch)
        {
            var r = StartB(); Step(r, contact: true, epoch: epoch);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.CanDoubleJump, Is.False);
        }

        [TestCase(0)] [TestCase(2)] [TestCase(-2)]
        public void InvalidAwayDirectionCannotRefresh(int away)
        {
            var r = StartB(); Step(r, contact: true, epoch: 1, away: away);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.CanDoubleJump, Is.False);
        }

        [Test] public void SideHitWithoutFinalWallContactDoesNotRefresh()
        {
            var r = StartB();
            Step(r, contact: false, epoch: 1, sideHit: true);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.CanDoubleJump, Is.False);
        }

        [Test] public void SustainedWallContactNeedsNoNewSideHitToRefresh()
        {
            var r = StartB();
            Step(r, contact: true, epoch: 1, sideHit: false);
            Assert.That(r.WallRefreshedThisStep, Is.True);
            Assert.That(r.WallJumpArmed, Is.True);
        }

        [TestCase(0)] [TestCase(35)]
        public void RefreshDoesNotZeroVerticalSpeedOrChangeGravityDuringRiseOrFall(int ticks)
        {
            var r = StartA();
            var control = StartA();
            for (int i = 0; i < ticks; i++) { Step(r); Step(control); }
            float before = r.VerticalSpeed;
            var q = Step(r, contact: true, epoch: 1);
            var expected = Step(control);
            Assert.That(r.WallRefreshedThisStep, Is.True);
            Assert.That(r.VerticalSpeed, Is.EqualTo(before - PlayerMotionConfig.Default.Gravity * Dt).Within(.00001f));
            Assert.That(r.VerticalSpeed, Is.EqualTo(control.VerticalSpeed).Within(.00001f));
            Assert.That(q.DeltaY, Is.EqualTo(expected.DeltaY).Within(.00001f));
            Assert.That(q.DeltaS, Is.EqualTo(expected.DeltaS).Within(.00001f));
            Assert.That(r.JumpElapsed, Is.EqualTo(control.JumpElapsed).Within(.00001f));
        }

        [Test] public void ClearInputCancelsArmedAndQueuedWallJumpWithoutReusingEpoch()
        {
            var r = StartA(doubleJump: false);
            Step(r, contact: true, epoch: 1);
            FreshPress(r, 2);
            r.ClearInput(0, true);
            Step(r, contact: true, epoch: 1);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.WallJumpStartedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            FreshPress(r, 3); Step(r, contact: true, epoch: 1);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            Step(r); Step(r, contact: true, epoch: 2);
            Assert.That(r.WallJumpArmed, Is.True);
        }

        [TestCase(true)] [TestCase(false)]
        public void ResetClearsWallStatePendingInputAndPulses(bool grounded)
        {
            var r = StartA(doubleJump: false);
            Step(r, contact: true, epoch: 1);
            FreshPress(r, 2);
            r.Reset(grounded);
            Assert.That(r.WallJumpArmed, Is.False);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpStartedThisStep, Is.False);
            Assert.That(r.CanDoubleJump, Is.False);
            Assert.That(r.JumpPhase, Is.EqualTo(JumpPhase.None));
            Step(r, grounded: grounded);
            Assert.That(r.JumpStartedThisStep, Is.False);
            Assert.That(r.ActionInstanceId, Is.EqualTo(1));
            r.PressJump(2); Step(r, grounded: grounded);
            Assert.That(r.JumpStartedThisStep, Is.False, "Reset must preserve sequence deduplication.");
        }

        [Test] public void WallEventFlagsAreOneStepPulses()
        {
            var r = StartA(); Step(r, contact: true, epoch: 1);
            Assert.That(r.WallRefreshedThisStep, Is.True);
            FreshPress(r, 2); Step(r, contact: true, epoch: 1);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpStartedThisStep, Is.True);
            Step(r, contact: true, epoch: 1);
            Assert.That(r.WallRefreshedThisStep, Is.False);
            Assert.That(r.WallJumpStartedThisStep, Is.False);
        }
    }
}
