using System;
using NUnit.Framework;
using TeachersCat.Gameplay;
using UnityEngine;

namespace TeachersCat.Tests
{
    public sealed class LoopRailMotionTests
    {
        private GameObject _root;
        private CircularLoopRail _rail;
        [SetUp] public void SetUp()
        {
            _root = new GameObject("AnalyticLoopRailTests");
            _rail = _root.AddComponent<CircularLoopRail>();
            _rail.Configure(4);
        }
        [TearDown] public void TearDown() { UnityEngine.Object.DestroyImmediate(_root); }

        [Test] public void CircleFramesAreContinuousAtBottomSideTopAndSeam()
        {
            Assert.That(_rail.Evaluate(0), Is.EqualTo(Vector3.zero));
            Assert.That(Vector3.Distance(_rail.Evaluate(Mathf.PI / 2), new Vector3(4, 4, 0)), Is.LessThan(.00001f));
            Assert.That(Vector3.Distance(_rail.Evaluate(Mathf.PI), new Vector3(0, 8, 0)), Is.LessThan(.00001f));
            Assert.That(Vector3.Distance(_rail.Up(Mathf.PI), Vector3.down), Is.LessThan(.00001f));
            Assert.That(Vector3.Distance(_rail.Evaluate(2 * Mathf.PI), _rail.Evaluate(0)), Is.LessThan(.00001f));
            for (int i = 0; i <= 100; i++)
            {
                float angle = i * Mathf.PI * 2 / 100;
                Assert.That(_rail.Up(angle).magnitude, Is.EqualTo(1).Within(.00001f));
                Assert.That(_rail.Tangent(angle).magnitude, Is.EqualTo(1).Within(.00001f));
                Assert.That(Vector3.Dot(_rail.Up(angle), _rail.Tangent(angle)), Is.Zero.Within(.00001f));
            }
        }
        [Test] public void SupportsYawButRejectsTiltAndDoesNotScaleWorldRadius()
        {
            _root.transform.rotation = Quaternion.Euler(0, 90, 0);
            _root.transform.localScale = new Vector3(3, 3, 3);
            Assert.That(_rail.IsValid, Is.True);
            Assert.That(Vector3.Distance(_rail.Evaluate(Mathf.PI / 2), new Vector3(0, 4, -4)), Is.LessThan(.00001f));
            _root.transform.rotation = Quaternion.Euler(1, 90, 0);
            Assert.That(_rail.IsValid, Is.False);
            Assert.Throws<ArgumentException>(() => new LoopRailMotion(_rail, 10, 30));
        }
        [Test] public void GravitySlowsClimbAndEnergyIsConservedWithoutMotorAssist()
        {
            var motion = new LoopRailMotion(_rail, 30, 30);
            for (int i = 0; i < 100 && motion.Angle < Mathf.PI; i++) motion.Advance(.005f);
            Assert.That(motion.Angle, Is.GreaterThan(0));
            Assert.That(motion.Speed, Is.LessThan(30));
            Assert.That(motion.Speed * motion.Speed + 60 * motion.Position.y, Is.EqualTo(900).Within(.002f));
        }
        [Test] public void InsufficientEntrySpeedUsesDeclaredMotorFloorAndCompletesLoop()
        {
            var motion = new LoopRailMotion(_rail, .5f, 30);
            bool sawTop = false;
            for (int i = 0; i < 4000 && !motion.Completed; i++)
            {
                motion.Advance(.01f);
                sawTop |= motion.Position.y > 7.9f;
                Assert.That(motion.Speed, Is.GreaterThanOrEqualTo(_rail.MinimumSpeed - .00001f));
            }
            Assert.That(sawTop, Is.True);
            Assert.That(motion.Completed, Is.True);
            Assert.That(motion.Angle, Is.EqualTo(2 * Mathf.PI).Within(.00001f));
            Assert.That(Vector3.Distance(motion.Position, _rail.EntryPosition), Is.LessThan(.00001f));
            Assert.That(motion.Speed, Is.GreaterThan(.5f), "强约束最低速是明确补能，不是保守物理脱轨。");
        }
        [Test] public void DesignatedExitClampsAfterOneCircleAndProvidesTangentVelocity()
        {
            _rail.Configure(4, 405);
            var motion = new LoopRailMotion(_rail, 30, 30);
            while (!motion.Completed) motion.Advance(.02f);
            Assert.That(motion.Angle * Mathf.Rad2Deg, Is.EqualTo(405).Within(.0001f));
            Assert.That(Vector3.Dot(motion.Tangent, new Vector3(1, 1, 0).normalized), Is.EqualTo(1).Within(.00001f));
            Vector3 position = motion.Position;
            float elapsed = motion.Elapsed;
            Assert.That(motion.Advance(.02f), Is.True);
            Assert.That(motion.Position, Is.EqualTo(position));
            Assert.That(motion.Elapsed, Is.EqualTo(elapsed));
        }
        [Test] public void SubdivisionMakesDifferentFixedStepsAgree()
        {
            var coarse = new LoopRailMotion(_rail, 25, 30);
            var fine = new LoopRailMotion(_rail, 25, 30);
            for (int i = 0; i < 50; i++) coarse.Advance(.02f);
            for (int i = 0; i < 200; i++) fine.Advance(.005f);
            Assert.That(coarse.Angle, Is.EqualTo(fine.Angle).Within(.0002f));
            Assert.That(coarse.Speed, Is.EqualTo(fine.Speed).Within(.002f));
            Assert.That(coarse.Elapsed, Is.EqualTo(fine.Elapsed).Within(.0001f));
        }
        [Test] public void InvalidConfigurationAndUnboundedAdvanceFailBeforeStateChanges()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => _rail.Configure(.9f));
            Assert.Throws<ArgumentOutOfRangeException>(() => _rail.Configure(4, 359));
            Assert.Throws<ArgumentOutOfRangeException>(() => _rail.Configure(4, 450));
            Assert.Throws<ArgumentOutOfRangeException>(() => _rail.Configure(4, minimumSpeed: float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LoopRailMotion(_rail, 0, 30));
            Assert.Throws<ArgumentOutOfRangeException>(() => new LoopRailMotion(_rail, 10, float.PositiveInfinity));
            var motion = new LoopRailMotion(_rail, 20, 30);
            Assert.Throws<ArgumentOutOfRangeException>(() => motion.Advance(float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => motion.Advance(10));
            Assert.That(motion.Angle, Is.Zero);
            Assert.That(motion.Elapsed, Is.Zero);
        }
    }
}
