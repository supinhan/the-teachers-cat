using System;
using System.Collections.Generic;
using NUnit.Framework;
using TeachersCat.Core;
using UnityEngine;

namespace TeachersCat.Tests
{
    public class ArcLengthTableTests
    {
        private const float Tolerance = 1e-3f;

        private static List<Vector3> Line(Vector3 from, Vector3 to, int count)
        {
            var points = new List<Vector3>(count);
            for (int i = 0; i < count; i++) points.Add(Vector3.Lerp(from, to, i / (float)(count - 1)));
            return points;
        }

        // 圆心在原点、半径 r 的圆弧，从 +x 轴逆时针（俯视）转过 sweep 弧度
        private static List<Vector3> Arc(float r, float sweep, int count)
        {
            var points = new List<Vector3>(count);
            for (int i = 0; i < count; i++)
            {
                float a = sweep * i / (count - 1);
                points.Add(new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r));
            }
            return points;
        }

        private static void AssertVector(Vector3 expected, Vector3 actual, float tolerance = Tolerance)
        {
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(tolerance), $"expected {expected}, actual {actual}");
        }

        [Test]
        public void StraightLine_LengthAndEvaluate()
        {
            var table = new ArcLengthTable(Line(Vector3.zero, new Vector3(10, 0, 0), 101));
            Assert.That(table.Length, Is.EqualTo(10).Within(Tolerance));
            AssertVector(new Vector3(2.5f, 0, 0), table.Evaluate(2.5f));
            AssertVector(Vector3.right, table.Tangent(5));
        }

        [Test]
        public void CameraSide_IsLeftOfTravelDirection()
        {
            // 沿 +x 前进时相机在 -z 侧，看向 +z，此时 +x 在屏幕右侧
            var table = new ArcLengthTable(Line(Vector3.zero, new Vector3(10, 0, 0), 11));
            AssertVector(Vector3.back, table.CameraSide(5));
        }

        [Test]
        public void DiagonalLine_Length()
        {
            var table = new ArcLengthTable(Line(Vector3.zero, new Vector3(3, 0, 4), 51));
            Assert.That(table.Length, Is.EqualTo(5).Within(Tolerance));
            AssertVector(new Vector3(.6f, 0, .8f), table.Tangent(2.5f));
        }

        [Test]
        public void Semicircle_LengthMatchesPiR()
        {
            var table = new ArcLengthTable(Arc(5, Mathf.PI, 2001));
            Assert.That(table.Length, Is.EqualTo(5 * Mathf.PI).Within(.01f));
        }

        [Test]
        public void Height_IsIgnoredForLength()
        {
            var points = new List<Vector3> { new(0, 0, 0), new(5, 3, 0), new(10, -2, 0) };
            var table = new ArcLengthTable(points);
            Assert.That(table.Length, Is.EqualTo(10).Within(Tolerance));
            Assert.That(table.Evaluate(5).y, Is.EqualTo(0));
            Assert.That(table.EvaluateHeight(5), Is.EqualTo(3).Within(Tolerance));
        }

        [Test]
        public void Evaluate_ClampsOutsideRange()
        {
            var table = new ArcLengthTable(Line(Vector3.zero, new Vector3(10, 0, 0), 11));
            AssertVector(Vector3.zero, table.Evaluate(-3));
            AssertVector(new Vector3(10, 0, 0), table.Evaluate(13));
        }

        [Test]
        public void ArcLengthIsUniformOnCurve()
        {
            var table = new ArcLengthTable(Arc(4, Mathf.PI * 1.5f, 3001));
            const float step = .1f;
            for (float s = 0; s + step <= table.Length; s += step)
            {
                float d = Vector3.Distance(table.Evaluate(s), table.Evaluate(s + step));
                Assert.That(d, Is.EqualTo(step).Within(1e-3f), $"s = {s}");
            }
        }

        [Test]
        public void Project_RoundTrip()
        {
            var table = new ArcLengthTable(Arc(6, Mathf.PI, 2001));
            for (float s = 0; s <= table.Length; s += .37f)
            {
                var onPath = table.Evaluate(s);
                Assert.That(table.Project(onPath), Is.EqualTo(s).Within(1e-2f), $"s = {s}");

                var offset = onPath + table.CameraSide(s) * .4f + Vector3.up * 2;
                Assert.That(table.Project(offset), Is.EqualTo(s).Within(5e-2f), $"offset s = {s}");
            }
        }

        [Test]
        public void Project_WithHintSearchesLocally()
        {
            // U 形路径：起点和终点附近的两条边彼此靠近
            var points = new List<Vector3>();
            points.AddRange(Line(new Vector3(0, 0, 0), new Vector3(10, 0, 0), 101));
            points.AddRange(Arc(1, Mathf.PI, 101).ConvertAll(p => new Vector3(10 + p.z, 0, 1 - p.x)));
            points.AddRange(Line(new Vector3(10, 0, 2), new Vector3(0, 0, 2), 101));
            var table = new ArcLengthTable(points);

            // 该点离返程边更近；全局搜索落在返程边，带提示搜索则保持在去程边
            var point = new Vector3(5, 0, 1.05f);
            Assert.That(table.Project(point), Is.EqualTo(10 + Mathf.PI + 5).Within(.05f));
            Assert.That(table.Project(point, 5, 2), Is.EqualTo(5).Within(.05f));
        }

        [Test]
        public void SmoothTangent_OnStraightLineEqualsTangent()
        {
            var table = new ArcLengthTable(Line(Vector3.zero, new Vector3(3, 0, 4), 51));
            AssertVector(table.Tangent(2.5f), table.SmoothTangent(2.5f, 3));
        }

        [Test]
        public void SmoothTangent_AtArcMidpointEqualsTangent()
        {
            var table = new ArcLengthTable(Arc(10, Mathf.PI, 3001));
            float mid = table.Length / 2;
            AssertVector(table.Tangent(mid), table.SmoothTangent(mid, 3), 1e-2f);
        }

        [Test]
        public void TurnRadius_MatchesCircle()
        {
            var table = new ArcLengthTable(Arc(5, Mathf.PI, 2001));
            Assert.That(table.TurnRadius(table.Length / 2), Is.EqualTo(5).Within(.05f));

            var straight = new ArcLengthTable(Line(Vector3.zero, new Vector3(10, 0, 0), 11));
            Assert.That(float.IsPositiveInfinity(straight.TurnRadius(5)));
        }

        [Test]
        public void DuplicatePointsAreRemoved()
        {
            var points = new List<Vector3> { Vector3.zero, Vector3.zero, new(1, 0, 0), new(1, 5, 0), new(2, 0, 0) };
            var table = new ArcLengthTable(points);
            Assert.That(table.SampleCount, Is.EqualTo(3));
            Assert.That(table.Length, Is.EqualTo(2).Within(Tolerance));
        }

        [Test]
        public void TooFewPoints_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ArcLengthTable(new List<Vector3> { Vector3.zero }));
            Assert.Throws<ArgumentException>(() => new ArcLengthTable(new List<Vector3> { Vector3.zero, Vector3.up }));
        }
    }
}
