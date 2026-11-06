using NUnit.Framework;
using TeachersCat.Narrative;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Tests.EditMode
{
    public class ScreenLayerTests
    {
        [Test]
        public void FadesInHoldsAndFadesOut()
        {
            Assert.AreEqual(0f, ScreenLayerBehaviour.Alpha(0, 10, 2, 1), 1e-6);
            Assert.AreEqual(.5f, ScreenLayerBehaviour.Alpha(1, 10, 2, 1), 1e-6);
            Assert.AreEqual(1f, ScreenLayerBehaviour.Alpha(5, 10, 2, 1), 1e-6);
            Assert.AreEqual(.5f, ScreenLayerBehaviour.Alpha(9.5, 10, 2, 1), 1e-6);
            Assert.AreEqual(0f, ScreenLayerBehaviour.Alpha(10, 10, 2, 1), 1e-6);
        }

        [Test]
        public void NoFadeMeansFullyVisibleForTheWholeClip()
        {
            Assert.AreEqual(1f, ScreenLayerBehaviour.Alpha(0, 2, 0, 0), 1e-6);
            Assert.AreEqual(1f, ScreenLayerBehaviour.Alpha(2, 2, 0, 0), 1e-6);
        }

        [Test]
        public void ShortClipTakesTheSmallerOfBothFades()
        {
            Assert.AreEqual(.5f, ScreenLayerBehaviour.Alpha(.5, 1, 1, 1), 1e-6);
        }

        [Test]
        public void DriftMovesInWholeArtPixels()
        {
            var from = new Vector2(40, 360);
            var drift = new Vector2(4, 0);
            Assert.AreEqual(from, ScreenLayerBehaviour.PositionAt(from, drift, 0, 10));
            Assert.AreEqual(new Vector2(41, 360), ScreenLayerBehaviour.PositionAt(from, drift, 3, 10));
            Assert.AreEqual(new Vector2(44, 360), ScreenLayerBehaviour.PositionAt(from, drift, 10, 10));
            for (double t = 0; t <= 10; t += .37)
            {
                var p = ScreenLayerBehaviour.PositionAt(from, drift, t, 10);
                Assert.AreEqual(Mathf.Round(p.x), p.x);
            }
        }

        [Test]
        public void AreaLightsPickNearestBoxesWithinReach()
        {
            AreaLightField.Box At(float x) => new() { Min = new Vector3(x, 0, 0), Max = new Vector3(x + 1, 1, 1) };
            var boxes = new[] { At(100), At(0), At(30), At(10) };
            var result = new System.Collections.Generic.List<int>();
            AreaLightField.Select(boxes, 0, 40, 64, result);
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, result);
            AreaLightField.Select(boxes, 0, 40, 2, result);
            CollectionAssert.AreEqual(new[] { 1, 3 }, result);
        }

        [Test]
        public void StepsHopUpAndLandAtTheEnd()
        {
            var from = new Vector2(0, 360);
            Assert.AreEqual(from, ScreenLayerBehaviour.PositionAt(from, Vector2.zero, 0, 2, 2, 4));
            Assert.AreEqual(new Vector2(0, 356), ScreenLayerBehaviour.PositionAt(from, Vector2.zero, .5, 2, 2, 4));
            Assert.AreEqual(from, ScreenLayerBehaviour.PositionAt(from, Vector2.zero, 2, 2, 2, 4));
        }

        [Test]
        public void ZeroDurationStaysAtTheStart()
        {
            Assert.AreEqual(new Vector2(1, 2), ScreenLayerBehaviour.PositionAt(new Vector2(1, 2), new Vector2(9, 9), 0, 0));
        }
    }
}
