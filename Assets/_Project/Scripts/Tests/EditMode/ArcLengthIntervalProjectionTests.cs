using System;
using NUnit.Framework;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Tests
{
    public class ArcLengthIntervalProjectionTests
    {
        private const float Tolerance = 1e-4f;

        private static ArcLengthTable LongLine()
        {
            return new ArcLengthTable(new[] { Vector3.zero, new Vector3(100, 0, 0) });
        }

        [TestCase(-20f, 40f)]
        [TestCase(45f, 45f)]
        [TestCase(90f, 60f)]
        public void LongSegment_ClampsProjectionToWindow(float x, float expected)
        {
            // 窗口两端都在线段内部，必须约束段内系数，不能只约束线段下标。
            var table = LongLine();
            float actual = table.ProjectIntervalXZ(new Vector3(x, 50, 3), 40, 60);
            Assert.That(actual, Is.EqualTo(expected).Within(Tolerance));
            Assert.That(actual, Is.InRange(40f, 60f));
        }

        [Test]
        public void SeveralSegments_ConsidersInteriorAndBothClippedEnds()
        {
            var table = new ArcLengthTable(new[]
            {
                Vector3.zero, new Vector3(10, 0, 0),
                new Vector3(10, 0, 10), new Vector3(20, 0, 10)
            });
            Assert.That(table.ProjectIntervalXZ(new Vector3(10, 0, 6), 8, 22),
                Is.EqualTo(16).Within(Tolerance));
            Assert.That(table.ProjectIntervalXZ(Vector3.zero, 8, 22),
                Is.EqualTo(8).Within(Tolerance));
            Assert.That(table.ProjectIntervalXZ(new Vector3(20, 0, 10), 8, 22),
                Is.EqualTo(22).Within(Tolerance));
        }

        [Test]
        public void SelfIntersection_StaysOnRequestedBranch()
        {
            var table = new ArcLengthTable(new[]
            {
                new Vector3(-10, 0, -10), new Vector3(10, 0, 10),
                new Vector3(-10, 0, 10), new Vector3(10, 0, -10)
            });
            float diagonal = Mathf.Sqrt(800);
            float earlyCrossing = diagonal / 2;
            float lateCrossing = diagonal + 20 + diagonal / 2;
            var position = new Vector3(2, 100, -2);
            // 后一条支路更近，但前一窗口仍只能返回前一条支路的投影。
            Assert.That(table.Project(position), Is.GreaterThan(diagonal + 20));
            Assert.That(table.ProjectIntervalXZ(position, earlyCrossing - 2, earlyCrossing + 2),
                Is.EqualTo(earlyCrossing).Within(Tolerance));
            Assert.That(table.ProjectIntervalXZ(Vector3.zero, lateCrossing - 2, lateCrossing + 2),
                Is.EqualTo(lateCrossing).Within(Tolerance));
        }

        [TestCase(-20f, -10f, 0f)]
        [TestCase(110f, 120f, 100f)]
        [TestCase(37f, 37f, 37f)]
        [TestCase(0f, 0f, 0f)]
        [TestCase(100f, 100f, 100f)]
        public void OutsideOrZeroWidthInterval_ReturnsItsOnlyPoint(float minS, float maxS, float expected)
        {
            Assert.That(LongLine().ProjectIntervalXZ(new Vector3(50, 0, 4), minS, maxS),
                Is.EqualTo(expected));
        }

        [Test]
        public void OversizedInterval_ClampsToWholePath()
        {
            var table = LongLine();
            Assert.That(table.ProjectIntervalXZ(new Vector3(70, 0, 4), -20, 120),
                Is.EqualTo(70).Within(Tolerance));
        }

        [TestCase(60f, 40f)]
        [TestCase(-10f, -20f)]
        [TestCase(120f, 110f)]
        public void ReversedInterval_ThrowsBeforeClamping(float minS, float maxS)
        {
            var table = LongLine();
            var exception = Assert.Throws<ArgumentException>(() =>
                table.ProjectIntervalXZ(Vector3.zero, minS, maxS));
            Assert.That(exception.Message, Does.Contain("[ArcLengthTable]"));
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void InvalidHorizontalCoordinatesOrBounds_Throw(float invalid)
        {
            var table = LongLine();
            AssertInvalid(() => table.ProjectIntervalXZ(new Vector3(invalid, 0, 0), 0, 100));
            AssertInvalid(() => table.ProjectIntervalXZ(new Vector3(0, 0, invalid), 0, 100));
            AssertInvalid(() => table.ProjectIntervalXZ(Vector3.zero, invalid, 100));
            AssertInvalid(() => table.ProjectIntervalXZ(Vector3.zero, 0, invalid));
            // 零宽查询仍必须验证位置。
            AssertInvalid(() => table.ProjectIntervalXZ(new Vector3(invalid, 0, 0), 5, 5));
        }

        private static void AssertInvalid(TestDelegate query)
        {
            var exception = Assert.Throws<ArgumentException>(query);
            Assert.That(exception.Message, Does.Contain("[ArcLengthTable]"));
        }

        [TestCase(10000f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void Height_IsIgnoredEvenWhenNonFinite(float y)
        {
            Assert.That(LongLine().ProjectIntervalXZ(new Vector3(47, y, 8), 40, 60),
                Is.EqualTo(47).Within(Tolerance));
        }

        [Test]
        public void LargeFiniteHorizontalCoordinates_DoNotOverflowProjection()
        {
            var table = LongLine();
            Assert.That(table.ProjectIntervalXZ(new Vector3(float.MaxValue, 0, 0), 40, 60),
                Is.EqualTo(60));
            Assert.That(table.ProjectIntervalXZ(new Vector3(-float.MaxValue, 0, 0), 40, 60),
                Is.EqualTo(40));
        }

        [Test]
        public void ExistingProjectionOverloads_KeepWholeSegmentBehavior()
        {
            var table = LongLine();
            var position = new Vector3(90, 0, 0);
            Assert.That(table.Project(position), Is.EqualTo(90).Within(Tolerance));
            Assert.That(table.Project(position, 50, 10), Is.EqualTo(90).Within(Tolerance));
            Assert.That(table.ProjectIntervalXZ(position, 40, 60), Is.EqualTo(60));
        }

        [Test]
        public void RepeatedValidQueries_DoNotAllocateManagedMemory()
        {
            var table = LongLine();
            var position = new Vector3(47, 200, 8);
            // 预热后只测查询本体，构造与 NUnit 断言均放在测量范围外。
            for (int i = 0; i < 32; i++) table.ProjectIntervalXZ(position, 40, 60);
            GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            float result = 0;
            for (int i = 0; i < 1024; i++)
            {
                result += table.ProjectIntervalXZ(position, 40, 60);
                result += table.ProjectIntervalXZ(position, 50, 50);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.EqualTo(0L));
            Assert.That(result, Is.EqualTo(97f * 1024).Within(.1f));
        }
    }
}
