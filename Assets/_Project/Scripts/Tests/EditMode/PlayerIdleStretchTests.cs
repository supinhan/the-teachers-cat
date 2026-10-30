using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>S10：真实安全接地静止五秒，每个无操作周期仅启动一次，动画不驱动运动。</summary>
    public sealed class PlayerIdleStretchTests
    {
        private static ChapterAbilitySet IdleOnly => new ChapterAbilitySet(new[] { SkillIds.IdleStretch });
        private static PlayerRules NewRules(ChapterAbilitySet abilities = null, bool grounded = true)
        {
            var r = new PlayerRules(PlayerMotionConfig.Default, abilities ?? IdleOnly);
            r.Reset(grounded);
            return r;
        }

        private static PathMotionRequest Step(PlayerRules r, float dt = .02f, bool grounded = true,
            bool side = false, bool ceiling = false, float deltaS = 0, float deltaY = 0)
        {
            var q = r.BeginStep(dt);
            r.CompleteStep(new MotorResult(deltaS, deltaY, grounded, ceilingHit: ceiling, sideHit: side));
            return q;
        }

        [TestCase(.01f)] [TestCase(.02f)] [TestCase(.07f)] [TestCase(.3f)]
        public void StartsAtFiveSecondsUsingCompletedStepTime(float dt)
        {
            var r = NewRules();
            double elapsed = 0;
            while (elapsed + dt < 4.99999)
            {
                Step(r, dt); elapsed += dt;
                Assert.That(r.IdleStretchActive, Is.False);
                Assert.That(r.IdleStretchStartedThisStep, Is.False);
            }
            Step(r, (float)(5 - elapsed));
            Assert.That(r.IdleStretchActive, Is.True);
            Assert.That(r.IdleStretchStartedThisStep, Is.True);
            Assert.That(r.IdleElapsed, Is.EqualTo(5));
            Assert.That(r.IdleStretchActionId, Is.EqualTo(1));
        }

        [Test] public void FiveSecondsDoesNotMeanAlmostFiveSeconds()
        {
            var r = NewRules(); Step(r, 4.999f);
            Assert.That(r.IdleStretchActive, Is.False);
            Step(r, .001f);
            Assert.That(r.IdleStretchActive, Is.True);
        }

        [Test] public void PermissionIsRequiredAndRevocationInterruptsImmediately()
        {
            var r = NewRules(ChapterAbilitySet.Empty); Step(r, 10);
            Assert.That(r.IdleElapsed, Is.Zero);
            Assert.That(r.ActionInstanceId, Is.Zero);
            r.SetAbilities(IdleOnly); Step(r, 5);
            Assert.That(r.IdleStretchActive, Is.True);
            r.SetAbilities(ChapterAbilitySet.Empty);
            Assert.That(r.IdleStretchActive, Is.False);
            Assert.That(r.IdleElapsed, Is.Zero);
            r.SetAbilities(IdleOnly); Step(r, 10);
            Assert.That(r.IdleStretchActive, Is.False, "Revocation is not a new input cycle.");
        }

        [Test] public void ActiveHasNoAnimationDeadlineAndStartsOnlyOnce()
        {
            var r = NewRules(); Step(r, 5);
            for (int i = 0; i < 20; i++)
            {
                Step(r, 10);
                Assert.That(r.IdleStretchActive, Is.True);
                Assert.That(r.IdleStretchStartedThisStep, Is.False);
                Assert.That(r.ActionInstanceId, Is.EqualTo(1));
                Assert.That(r.IdleElapsed, Is.EqualTo(5));
            }
        }

        [TestCase("jump")] [TestCase("dash")] [TestCase("move")]
        [TestCase("crouch")] [TestCase("other")]
        public void EffectiveInputInterruptsImmediatelyEvenWhenAbilityIsDenied(string input)
        {
            var r = NewRules(); Step(r, 5);
            if (input == "jump") r.PressJump(1);
            if (input == "dash") r.AcceptDash(1);
            if (input == "move") r.AcceptMove(1);
            if (input == "crouch") r.SetCrouchHeld(true);
            if (input == "other") r.NotifyActivity();
            Assert.That(r.IdleStretchActive, Is.False);
            Assert.That(r.IdleElapsed, Is.Zero);
            Assert.That(r.IdleStretchStartedThisStep, Is.True, "Input must not erase the start-only event.");
            Assert.That(new PlayerRenderSnapshot(r).IdleStretchActive, Is.False);
            Step(r);
            Assert.That(r.IdleStretchStartedThisStep, Is.False);
            Assert.That(r.JumpStartedThisStep, Is.False);
            Assert.That(r.DashStartedThisStep, Is.False);
        }

        [Test] public void NeutralMovePollingAndInvalidInputsDoNotCountAsActivity()
        {
            var r = NewRules();
            for (int i = 0; i < 250; i++)
            {
                r.AcceptMove(0); r.AcceptMove(.001f); r.AcceptMove(float.NaN);
                r.AcceptMove(float.PositiveInfinity); r.AcceptDash(0); r.PressJump(0);
                r.ReleaseJump(); r.SetCrouchHeld(false); Step(r);
            }
            Assert.That(r.IdleStretchActive, Is.True);
            r.AcceptMove(0); r.AcceptDash(2); r.PressJump(-1);
            Assert.That(r.IdleStretchActive, Is.True);
        }

        [Test] public void EveryValidNonzeroMoveAndTransitionToZeroResetTimer()
        {
            var r = NewRules(); Step(r, 4);
            r.AcceptMove(1); Step(r, 10);
            Assert.That(r.IdleElapsed, Is.Zero);
            r.AcceptMove(1);
            r.AcceptMove(0); Step(r, 4.9f);
            Assert.That(r.IdleStretchActive, Is.False);
            Step(r, .1f);
            Assert.That(r.IdleStretchActive, Is.True);
        }

        [TestCase(true)] [TestCase(false)]
        public void HeldJumpOrCrouchNeverAccumulatesEvenWithoutPermission(bool jump)
        {
            var r = NewRules();
            if (jump) r.PressJump(1); else r.SetCrouchHeld(true);
            Step(r, 10); Step(r, 10);
            Assert.That(r.IdleElapsed, Is.Zero);
            Assert.That(r.IdleStretchActive, Is.False);
            if (jump) r.ReleaseJump(); else r.SetCrouchHeld(false);
            Step(r, 4.9f); Assert.That(r.IdleStretchActive, Is.False);
            Step(r, .1f); Assert.That(r.IdleStretchActive, Is.True);
        }

        [Test] public void AirborneAndLandingStepCannotAccumulateWholeStep()
        {
            var r = NewRules(grounded: false);
            Step(r, 8, grounded: false);
            Assert.That(r.IdleElapsed, Is.Zero);
            Step(r, 8, grounded: true);
            Assert.That(r.LandedThisStep, Is.True);
            Assert.That(r.IdleElapsed, Is.Zero);
            Step(r, 4.9f); Assert.That(r.IdleStretchActive, Is.False);
            Step(r, .1f); Assert.That(r.IdleStretchActive, Is.True);
            Step(r, grounded: false);
            Assert.That(r.IdleStretchActive, Is.False);
        }

        [TestCase("side")] [TestCase("ceiling")] [TestCase("horizontal")] [TestCase("vertical")]
        public void CollisionAndActualDisplacementResetAndInterrupt(string unsafeKind)
        {
            var r = NewRules(); Step(r, 4);
            Step(r, 1, side: unsafeKind == "side", ceiling: unsafeKind == "ceiling",
                deltaS: unsafeKind == "horizontal" ? .001f : 0,
                deltaY: unsafeKind == "vertical" ? -.001f : 0);
            Assert.That(r.IdleElapsed, Is.Zero);
            Step(r, 5); Assert.That(r.IdleStretchActive, Is.True);
            Step(r, side: true); Assert.That(r.IdleStretchActive, Is.False);
            Step(r, 10);
            Assert.That(r.IdleStretchActive, Is.False, "Unsafe interruption must not replay in the same inactivity cycle.");
        }

        [Test] public void ExplicitActivityRestartsCycleAndActionIdsAreGlobalMonotonic()
        {
            var abilities = new ChapterAbilitySet(new[] { SkillIds.IdleStretch, SkillIds.Jump, SkillIds.Dash });
            var r = NewRules(abilities); Step(r, 5);
            Assert.That(r.IdleStretchActionId, Is.EqualTo(1));
            r.PressJump(1); Step(r, grounded: false);
            Assert.That(r.ActionInstanceId, Is.EqualTo(2));
            r.Reset(true); Step(r, 5);
            Assert.That(r.IdleStretchActionId, Is.EqualTo(3));
            r.AcceptDash(1); Step(r);
            Assert.That(r.DashActionInstanceId, Is.EqualTo(4));
            r.Reset(true); r.NotifyActivity(); Step(r, 5);
            Assert.That(r.IdleStretchActionId, Is.EqualTo(5));
        }

        [Test] public void ClearInputAndResetInterruptAndStartNewInactivityCycle()
        {
            var r = NewRules(); Step(r, 5);
            r.SetCrouchHeld(true); r.ClearInput();
            Assert.That(r.IdleStretchActive, Is.False);
            Assert.That(r.IdleElapsed, Is.Zero);
            Step(r, 5); Assert.That(r.IdleStretchActionId, Is.EqualTo(2));
            r.Reset(true);
            Assert.That(r.IdleStretchStartedThisStep, Is.False);
            Assert.That(r.IdleStretchActionId, Is.Zero);
            Step(r, 5); Assert.That(r.IdleStretchActionId, Is.EqualTo(3));
        }

        [Test] public void SnapshotCopiesContinuousFactsAndValueConstructorDefaultsRemainCompatible()
        {
            var r = NewRules(); Step(r, 5);
            var snapshot = new PlayerRenderSnapshot(r);
            Assert.That(snapshot.IdleStretchActive, Is.True);
            Assert.That(snapshot.IdleElapsed, Is.EqualTo(5));
            Assert.That(snapshot.IdleStretchActionId, Is.EqualTo(r.ActionInstanceId));
            r.NotifyActivity();
            Assert.That(snapshot.IdleStretchActive, Is.True, "Snapshot must remain immutable.");
            var legacy = new PlayerRenderSnapshot(1, true, false, 0, 0, JumpPhase.None, 0, 0);
            Assert.That(legacy.IdleStretchActive, Is.False);
            Assert.That(legacy.IdleElapsed, Is.Zero);
            Assert.That(legacy.IdleStretchActionId, Is.Zero);
        }

        [TestCase(.01f)] [TestCase(.02f)] [TestCase(.07f)]
        public void IdleStretchDoesNotAlterJumpBallisticsOrMotionRequests(float dt)
        {
            var enabled = NewRules(new ChapterAbilitySet(new[] { SkillIds.IdleStretch, SkillIds.Jump }));
            var baseline = NewRules(new ChapterAbilitySet(new[] { SkillIds.Jump }));
            var idle = Step(enabled, 5);
            var ordinary = Step(baseline, 5);
            Assert.That(idle.DeltaS, Is.EqualTo(ordinary.DeltaS));
            Assert.That(idle.DeltaY, Is.EqualTo(ordinary.DeltaY));
            enabled.AcceptMove(1); baseline.AcceptMove(1);
            enabled.PressJump(1); baseline.PressJump(1);
            for (int i = 0; i < 100; i++)
            {
                var a = enabled.BeginStep(dt); var b = baseline.BeginStep(dt);
                Assert.That(a.DeltaS, Is.EqualTo(b.DeltaS));
                Assert.That(a.DeltaY, Is.EqualTo(b.DeltaY));
                enabled.CompleteStep(new MotorResult(a.DeltaS, a.DeltaY, false));
                baseline.CompleteStep(new MotorResult(b.DeltaS, b.DeltaY, false));
                Assert.That(enabled.VerticalSpeed, Is.EqualTo(baseline.VerticalSpeed));
                Assert.That(enabled.JumpElapsed, Is.EqualTo(baseline.JumpElapsed));
                Assert.That(enabled.IdleElapsed, Is.Zero);
            }
        }

        [Test] public void TinyControllerContactDriftCountsAsStationaryButVisibleMotionDoesNot()
        {
            var r = NewRules();
            Step(r, 5, deltaS: .000001f, deltaY: -.000001f);
            Assert.That(r.IdleStretchActive, Is.True);
            Step(r, deltaS: .00002f);
            Assert.That(r.IdleStretchActive, Is.False);
        }

        [Test] public void InputBetweenBeginAndCompleteCannotCountThatStepAsIdle()
        {
            var r = NewRules(); Step(r, 4.9f);
            r.BeginStep(.1f); r.NotifyActivity();
            r.CompleteStep(new MotorResult(0, 0, true));
            Assert.That(r.IdleElapsed, Is.Zero);
            Assert.That(r.IdleStretchActive, Is.False);
        }
    }
}
