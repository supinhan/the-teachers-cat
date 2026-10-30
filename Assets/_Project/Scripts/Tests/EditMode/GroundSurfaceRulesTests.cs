using System;
using NUnit.Framework;
using TeachersCat.Gameplay;
using UnityEngine;

namespace TeachersCat.Tests
{
    /// <summary>S11：表面只改变地面末速度半隐式行走，不改变 A/B 弹道与短冲长度。</summary>
    public sealed class GroundSurfaceRulesTests
    {
        private static PlayerRules NewRules()
        {
            var r = new PlayerRules(PlayerMotionConfig.Default, new ChapterAbilitySet(new[]
            { SkillIds.Jump, SkillIds.DoubleJump, SkillIds.Dash, SkillIds.AirDash, SkillIds.IdleStretch }));
            r.Reset(true);
            return r;
        }
        private static PathMotionRequest Step(PlayerRules r, float dt = .1f, bool grounded = true)
        {
            var q = r.BeginStep(dt);
            r.CompleteStep(new MotorResult(q.DeltaS, grounded ? 0 : q.DeltaY, grounded));
            return q;
        }

        [Test] public void DefaultAndNormalKeepImmediateStartReverseAndStop()
        {
            foreach (var surface in new[] { default(GroundSurfaceMotion), GroundSurfaceMotion.Normal,
                new GroundSurfaceMotion(SurfaceType.Normal) })
            {
                var r = NewRules(); r.SetGroundSurface(surface);
                r.AcceptMove(1); Assert.That(Step(r).DeltaS, Is.EqualTo(.45f).Within(.00001f));
                r.AcceptMove(-1); Assert.That(Step(r).DeltaS, Is.EqualTo(-.45f).Within(.00001f));
                r.AcceptMove(0); Assert.That(Step(r).DeltaS, Is.Zero);
                Assert.That(surface.SpeedMultiplier, Is.EqualTo(1));
            }
        }

        [Test] public void IceAcceleratesCoastsBrakesAndReversesWithoutOvershoot()
        {
            var r = NewRules(); r.SetGroundSurface(new GroundSurfaceMotion(SurfaceType.Ice, 1, 2, 1));
            r.AcceptMove(1); Step(r); Assert.That(r.GroundSpeed, Is.EqualTo(.2f).Within(.00001f));
            Step(r); Assert.That(r.GroundSpeed, Is.EqualTo(.4f).Within(.00001f));
            r.AcceptMove(0); Assert.That(Step(r).DeltaS, Is.EqualTo(.03f).Within(.00001f));
            r.AcceptMove(-1); Step(r); Assert.That(r.GroundSpeed, Is.EqualTo(.2f).Within(.00001f));
            Step(r); Step(r); Step(r); Assert.That(r.GroundSpeed, Is.LessThan(0));
            for (int i = 0; i < 100; i++) Step(r);
            Assert.That(r.GroundSpeed, Is.EqualTo(-PlayerMotionConfig.Default.WalkSpeed));
        }

        [Test] public void SlowUsesExplicitMultiplierAndZeroMultiplierIsValid()
        {
            var r = NewRules(); r.SetGroundSurface(new GroundSurfaceMotion(SurfaceType.Slow, .25f));
            r.AcceptMove(1); Assert.That(Step(r).DeltaS, Is.EqualTo(.1125f).Within(.00001f));
            var snapshot = new PlayerRenderSnapshot(r);
            Assert.That(snapshot.GroundSpeed, Is.EqualTo(1.125f));
            Assert.That(snapshot.SurfaceType, Is.EqualTo(SurfaceType.Slow));
            r.SetGroundSurface(new GroundSurfaceMotion(SurfaceType.Slow, 0));
            Assert.That(Step(r).DeltaS, Is.Zero);
        }

        [Test] public void ABRemainExactlyEqualToNormalEvenWhenSurfaceChangesInAir()
        {
            var normal = NewRules(); var ice = NewRules();
            ice.SetGroundSurface(new GroundSurfaceMotion(SurfaceType.Ice, .1f, 1, 1));
            normal.AcceptMove(1); ice.AcceptMove(1); Step(normal); Step(ice);
            normal.PressJump(1); ice.PressJump(1);
            for (int i = 0; i < 12; i++)
            {
                if (i == 3)
                {
                    normal.AcceptMove(-1); ice.AcceptMove(-1);
                    normal.ReleaseJump(); ice.ReleaseJump(); normal.PressJump(2); ice.PressJump(2);
                    ice.SetGroundSurface(new GroundSurfaceMotion(SurfaceType.Slow, 0));
                }
                var a = Step(normal, .02f, false); var b = Step(ice, .02f, false);
                Assert.That(b.DeltaS, Is.EqualTo(a.DeltaS));
                Assert.That(b.DeltaY, Is.EqualTo(a.DeltaY));
                Assert.That(ice.JumpPhase, Is.EqualTo(normal.JumpPhase));
            }
            Assert.That(ice.JumpPhase, Is.EqualTo(JumpPhase.B));
        }

        [TestCase(true)] [TestCase(false)]
        public void SurfaceCannotChangeGroundOrAirDashDistance(bool grounded)
        {
            var r = NewRules(); r.Reset(grounded);
            r.SetGroundSurface(new GroundSurfaceMotion(SurfaceType.Slow, 0, 1, 1));
            r.AcceptDash(1); float distance = 0;
            do { distance += Step(r, .02f, grounded).DeltaS; } while (r.DashActive);
            Assert.That(distance, Is.EqualTo(PlayerMotionConfig.Default.DashSpeed * PlayerMotionConfig.Default.DashDuration).Within(.00001f));
        }

        [Test] public void WalkOffStillUsesLegacyInputDirectionAndUnscaledAirSpeed()
        {
            var r = NewRules(); r.SetGroundSurface(new GroundSurfaceMotion(SurfaceType.Ice, .5f, 2, 1));
            r.AcceptMove(1); Step(r, .1f, false); r.AcceptMove(-1);
            Assert.That(Step(r, .1f, false).DeltaS, Is.EqualTo(.45f).Within(.00001f));
        }

        [Test] public void SlidingWithZeroInputNeverAccumulatesIdleEvenWhenBlocked()
        {
            var r = NewRules(); r.SetGroundSurface(new GroundSurfaceMotion(SurfaceType.Ice, 1, 0, .01f));
            r.AcceptMove(1); Step(r); r.AcceptMove(0);
            for (int i = 0; i < 70; i++)
            {
                r.BeginStep(.1f); r.CompleteStep(new MotorResult(0, 0, true));
            }
            Assert.That(r.GroundSpeed, Is.GreaterThan(0));
            Assert.That(r.IdleElapsed, Is.Zero); Assert.That(r.IdleStretchActive, Is.False);
        }

        [Test] public void ImmediateStopCountsFirstNeutralStepButFiniteBrakingDoesNot()
        {
            var normal = NewRules(); var ice = NewRules();
            ice.SetGroundSurface(new GroundSurfaceMotion(SurfaceType.Ice, 1, 0, 100));
            normal.AcceptMove(1); ice.AcceptMove(1); Step(normal); Step(ice);
            normal.AcceptMove(0); ice.AcceptMove(0); Step(normal); Step(ice);
            Assert.That(normal.GroundSpeed, Is.Zero); Assert.That(ice.GroundSpeed, Is.Zero);
            Assert.That(normal.IdleElapsed, Is.EqualTo(.1f).Within(.00001f));
            Assert.That(ice.IdleElapsed, Is.Zero, "Finite braking occupied part of the step even when its final speed is zero.");
            Step(ice); Assert.That(ice.IdleElapsed, Is.EqualTo(.1f).Within(.00001f));
        }

        [Test] public void ResetClearsInertiaAndRestoresDefaultSurface()
        {
            var r = NewRules(); r.SetGroundSurface(new GroundSurfaceMotion(SurfaceType.Ice, .5f, 1, 1));
            r.AcceptMove(1); Step(r); r.Reset(true);
            Assert.That(r.GroundSpeed, Is.Zero); Assert.That(r.SurfaceType, Is.EqualTo(SurfaceType.Normal));
            r.AcceptMove(1); Assert.That(Step(r).DeltaS, Is.EqualTo(.45f).Within(.00001f));
        }

        [TestCase(-1f)] [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)]
        public void InvalidNumericConfigIsRejected(float invalid)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new GroundSurfaceMotion(SurfaceType.Ice, invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GroundSurfaceMotion(SurfaceType.Ice, 1, invalid));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GroundSurfaceMotion(SurfaceType.Ice, 1, 1, invalid));
        }

        [Test] public void WorldSurfaceExposesExplicitValidatedMotion()
        {
            var go = new GameObject("surface test");
            try
            {
                var surface = go.AddComponent<WorldSurface>();
                Assert.That(surface.Motion.SpeedMultiplier, Is.EqualTo(1));
                surface.Type = SurfaceType.Ice; surface.SpeedMultiplier = .8f;
                surface.Acceleration = 3; surface.Deceleration = 2;
                Assert.That(surface.Motion.Type, Is.EqualTo(SurfaceType.Ice));
                Assert.That(surface.Motion.Acceleration, Is.EqualTo(3));
                surface.Deceleration = float.NaN;
                Assert.Throws<ArgumentOutOfRangeException>(() => { var ignored = surface.Motion; });
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            Assert.Throws<ArgumentOutOfRangeException>(() => new GroundSurfaceMotion((SurfaceType)99));
        }
    }
}
