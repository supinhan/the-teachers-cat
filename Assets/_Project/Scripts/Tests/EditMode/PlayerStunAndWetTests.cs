using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>第 2 章：湿滑地面与被雷劈中后的眩晕。</summary>
    public sealed class PlayerStunAndWetTests
    {
        private const float Dt = .02f;

        private static PlayerRules NewRules(bool grounded = true)
        {
            var r = new PlayerRules(PlayerMotionConfig.Default, new ChapterAbilitySet(new[]
                { SkillIds.Jump, SkillIds.DoubleJump, SkillIds.Dash, SkillIds.AirDash, SkillIds.IdleStretch }));
            r.Reset(grounded);
            return r;
        }

        private static PathMotionRequest Step(PlayerRules r, bool grounded = true)
        {
            var q = r.BeginStep(Dt);
            r.CompleteStep(new MotorResult(q.DeltaS, grounded ? 0 : q.DeltaY, grounded));
            return q;
        }

        private static GroundSurfaceMotion Wet(float walk) =>
            GroundSurfaceMotion.Wet(GroundSurfaceMotion.WetDeceleration(walk, .5f, Dt));

        // ---------- 湿滑 ----------

        [Test] public void WetFullSpeedReleaseSlidesHalfAUnitForward()
        {
            float walk = PlayerMotionConfig.Default.WalkSpeed;
            var r = NewRules();
            r.SetGroundSurface(Wet(walk));
            r.AcceptMove(1);
            Step(r);
            Assert.That(r.GroundSpeed, Is.EqualTo(walk).Within(.0001f), "湿滑不影响起步");
            r.AcceptMove(0);
            float slide = 0;
            for (int i = 0; i < 200 && r.GroundSpeed != 0; i++) slide += Step(r).DeltaS;
            Assert.That(slide, Is.EqualTo(.5f).Within(.03f));
            Assert.That(r.GroundSpeed, Is.Zero);
        }

        [Test] public void WetReverseTurnsImmediatelyAndEndsSlide()
        {
            float walk = PlayerMotionConfig.Default.WalkSpeed;
            var r = NewRules();
            r.SetGroundSurface(Wet(walk));
            r.AcceptMove(1);
            Step(r);
            r.AcceptMove(0);
            Step(r);
            Assert.That(r.GroundSpeed, Is.GreaterThan(0), "正在打滑");
            r.AcceptMove(-1);
            var q = Step(r);
            Assert.That(r.GroundSpeed, Is.EqualTo(-walk).Within(.0001f));
            Assert.That(q.DeltaS, Is.EqualTo(-walk * Dt).Within(.0001f));
        }

        [Test] public void WetDoesNotChangeAirMovement()
        {
            float[] Run(GroundSurfaceMotion surface)
            {
                var r = NewRules();
                r.SetGroundSurface(surface);
                r.AcceptMove(1);
                r.PressJump(1);
                var result = new float[20];
                for (int i = 0; i < result.Length; i++)
                {
                    if (i == 5) r.AcceptMove(0);
                    result[i] = Step(r, false).DeltaS;
                }
                return result;
            }
            Assert.That(Run(Wet(PlayerMotionConfig.Default.WalkSpeed)), Is.EqualTo(Run(GroundSurfaceMotion.Normal)));
        }

        [Test] public void NormalSurfaceStillStopsAtOnce()
        {
            var r = NewRules();
            r.AcceptMove(1);
            Step(r);
            r.AcceptMove(0);
            Assert.That(Step(r).DeltaS, Is.Zero);
        }

        [Test] public void WetDecelerationRejectsInvalidInput() =>
            Assert.Throws<System.ArgumentOutOfRangeException>(() => GroundSurfaceMotion.WetDeceleration(5, 0, Dt));

        // ---------- 眩晕 ----------

        [Test] public void StunStopsMovementAndClearsDirectionAtOnce()
        {
            var r = NewRules();
            r.AcceptMove(1);
            Step(r);
            r.ApplyStun(1);
            Assert.That(r.StunActive, Is.True);
            Assert.That(r.GroundSpeed, Is.Zero);
            Assert.That(Step(r).DeltaS, Is.Zero);
        }

        [Test] public void StunDiscardsMoveJumpAndDash()
        {
            var r = NewRules();
            r.ApplyStun(1);
            r.AcceptMove(1);
            r.PressJump(1);
            r.AcceptDash(1);
            var q = r.BeginStep(Dt);
            Assert.That(q.DeltaS, Is.Zero);
            Assert.That(r.JumpStartedThisStep, Is.False);
            Assert.That(r.DashActive, Is.False);
        }

        [Test] public void JumpPressedDuringStunIsNotBufferedPastTheEnd()
        {
            var r = NewRules();
            r.ApplyStun(5 * Dt);
            r.PressJump(1);
            for (int i = 0; i < 10; i++)
            {
                Step(r);
                Assert.That(r.JumpStartedThisStep, Is.False);
            }
        }

        [Test] public void StunLastsItsDurationThenAcceptsInputAgain()
        {
            var r = NewRules();
            r.ApplyStun(1);
            int steps = 0;
            while (r.StunActive && steps < 200)
            {
                Step(r);
                steps++;
            }
            Assert.That(steps, Is.EqualTo(50));
            Assert.That(r.StunEndedThisStep, Is.True);
            r.AcceptMove(1);
            Assert.That(Step(r).DeltaS, Is.GreaterThan(0));
            Assert.That(r.StunEndedThisStep, Is.False);
        }

        [Test] public void StunInAirStopsHorizontalButGravityContinues()
        {
            var r = NewRules();
            r.AcceptMove(1);
            r.PressJump(1);
            Step(r, false);
            Assert.That(r.IsGrounded, Is.False);
            r.ApplyStun(1);
            Assert.That(r.VerticalSpeed, Is.LessThanOrEqualTo(0), "上升立刻中止");
            float previous = r.VerticalSpeed;
            for (int i = 0; i < 10; i++)
            {
                var q = Step(r, false);
                Assert.That(q.DeltaS, Is.Zero);
                Assert.That(q.DeltaY, Is.LessThan(0));
                Assert.That(r.VerticalSpeed, Is.LessThan(previous));
                previous = r.VerticalSpeed;
            }
        }

        [Test] public void StunCancelsDash()
        {
            var r = NewRules();
            r.AcceptDash(1);
            Step(r);
            Assert.That(r.DashActive, Is.True);
            r.ApplyStun(1);
            Assert.That(r.DashActive, Is.False);
            Assert.That(Step(r).DeltaS, Is.Zero);
        }

        [Test] public void StunBlocksIdleStretchTimer()
        {
            var r = NewRules();
            r.ApplyStun(1);
            Step(r);
            Assert.That(r.IdleElapsed, Is.Zero);
        }

        [Test] public void ResetClearsStun()
        {
            var r = NewRules();
            r.ApplyStun(1);
            r.Reset(true);
            Assert.That(r.StunActive, Is.False);
        }

        [Test] public void SnapshotExposesStun()
        {
            var r = NewRules();
            Assert.That(new PlayerRenderSnapshot(r).Stunned, Is.False);
            r.ApplyStun(1);
            Assert.That(new PlayerRenderSnapshot(r).Stunned, Is.True);
        }
    }
}
