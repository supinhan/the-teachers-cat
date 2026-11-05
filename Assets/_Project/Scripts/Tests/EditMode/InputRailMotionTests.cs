using System;
using NUnit.Framework;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;

namespace TeachersCat.Tests
{
    public sealed class InputRailMotionTests
    {
        private GameObject _root;
        private SplineContainer _container;
        private SplineInputRail _rail;
        [SetUp] public void SetUp()
        {
            _root = new GameObject("InputRailTests");
            _container = _root.AddComponent<SplineContainer>();
            _rail = _root.AddComponent<SplineInputRail>();
        }
        [TearDown] public void TearDown() { UnityEngine.Object.DestroyImmediate(_root); }
        private void Line(Vector3 end, RailInputSection[] sections = null)
        {
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(end), TangentMode.Linear);
            _container.Spline = spline;
            _rail.Configure(sections ?? new[] { new RailInputSection(0, 1, 60, 20, 15) });
            Assert.That(_rail.IsValid, Is.True);
        }
        [Test] public void VerticalAndLeftwardGeometryKeepsWorldHeightAndContinuousSupport()
        {
            Line(new Vector3(0, 10, 0));
            Assert.That(_rail.Length, Is.EqualTo(10).Within(.001));
            Assert.That(_rail.EvaluateDistance(5).y, Is.EqualTo(5).Within(.001));
            Assert.That(_rail.TangentDistance(5), Is.EqualTo(Vector3.up));
            Assert.That(Vector3.Dot(_rail.UpDistance(5), Vector3.left), Is.GreaterThan(.999f));
            Line(new Vector3(-10, 0, 0));
            Assert.That(Vector3.Dot(_rail.UpDistance(5), Vector3.down), Is.GreaterThan(.999f));
        }
        [Test] public void CorrectDirectionAcceleratesWrongDirectionDeceleratesAndStallsWithoutAssist()
        {
            Line(new Vector3(100, 0, 0));
            var motion = new InputRailMotion(_rail, 5, 30);
            motion.Advance(.1f, 1);
            Assert.That(motion.Speed, Is.EqualTo(11).Within(.005));
            for (int i = 0; i < 20; i++) motion.Advance(.1f, -1);
            Assert.That(motion.Speed, Is.Zero);
            Vector3 stopped = motion.Position;
            motion.Advance(.1f, 0);
            Assert.That(motion.Position, Is.EqualTo(stopped));
            Assert.That(motion.Completed, Is.False);
            Assert.That(motion.Elapsed, Is.GreaterThan(2));
            motion.Advance(.1f, 1);
            Assert.That(motion.Speed, Is.GreaterThan(0));
        }
        [Test] public void SectionChangeRequiresHeldLeftButStillAdvancesForward()
        {
            Line(new Vector3(10, 0, 0), new[] { new RailInputSection(0, 1, 20, 10, 20), new RailInputSection(.5f, -1, 20, 10, 20) });
            var wrong = new InputRailMotion(_rail, 10, 30);
            for (int i = 0; i < 7; i++) wrong.Advance(.1f, 1);
            Assert.That(wrong.CurrentRequiredInput, Is.EqualTo(-1));
            float before = wrong.Speed;
            wrong.Advance(.1f, 1);
            Assert.That(wrong.Speed, Is.LessThan(before));
            float s = wrong.NormalizedProgress;
            wrong.Advance(.1f, -1);
            Assert.That(wrong.Speed, Is.GreaterThan(before - 2));
            Assert.That(wrong.NormalizedProgress, Is.GreaterThan(s));
        }
        [Test] public void UphillGravitySlowsWrongInputWithoutMinimumSpeedInjection()
        {
            Line(new Vector3(0, 100, 0));
            var up = new InputRailMotion(_rail, 10, 30);
            up.Advance(.1f, 0);
            Assert.That(up.Speed, Is.EqualTo(5.5f).Within(.01));
            var driven = new InputRailMotion(_rail, 10, 30);
            driven.Advance(.1f, 1);
            Assert.That(driven.Speed, Is.EqualTo(13).Within(.01));
        }
        [Test] public void CaptureOnlySearchesEntryIntervalAndBoundsDistance()
        {
            Line(new Vector3(100, 0, 0));
            Assert.That(_rail.TryCapture(new Vector3(1, .2f, 0), out float s, out _), Is.True);
            Assert.That(s, Is.EqualTo(1).Within(.001));
            Assert.That(_rail.TryCapture(new Vector3(50, 0, 0), out _, out _), Is.False);
            Assert.That(_rail.TryCapture(new Vector3(1, 1, 0), out _, out _), Is.False);
        }
        [Test] public void InvalidPlaneCuspAndRuntimeMutationInvalidateCache()
        {
            Line(new Vector3(10, 0, 0));
            var knot = _container.Spline[1]; knot.Position = new Vector3(10, 0, 1); _container.Spline[1] = knot;
            Assert.That(_rail.IsValid, Is.False);
            Assert.That(_rail.Rebuild(), Is.False);
            var cusp = new Spline();
            cusp.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            cusp.Add(new BezierKnot(new Vector3(5, 0, 0)), TangentMode.Linear);
            cusp.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            _container.Spline = cusp;
            Assert.That(_rail.Rebuild(), Is.False);
        }
        [Test] public void BoundedIntegrationAgreesAcrossTimeStepsAndClampsOutlet()
        {
            Line(new Vector3(10, 0, 0));
            var coarse = new InputRailMotion(_rail, 5, 30);
            var fine = new InputRailMotion(_rail, 5, 30);
            for (int i = 0; i < 5; i++) coarse.Advance(.1f, 1);
            for (int i = 0; i < 50; i++) fine.Advance(.01f, 1);
            Assert.That(Vector3.Distance(coarse.Position, fine.Position), Is.LessThan(.005));
            for (int i = 0; i < 20 && !coarse.Completed; i++) coarse.Advance(.1f, 1);
            Assert.That(coarse.Completed, Is.True);
            Assert.That(coarse.Position.x, Is.EqualTo(10).Within(.001));
            float elapsed = coarse.Elapsed; coarse.Advance(.1f, 1);
            Assert.That(coarse.Elapsed, Is.EqualTo(elapsed));
            Assert.Throws<ArgumentOutOfRangeException>(() => fine.Advance(10, 1));
        }
    }
}
