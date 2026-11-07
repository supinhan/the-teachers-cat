using NUnit.Framework;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Tests
{
    /// <summary>暴雨节奏与闪电折线。</summary>
    public sealed class StormRulesTests
    {
        [Test]
        public void RainStaysInRangeAndSwingsBetweenLightAndHeavy()
        {
            float min = 1, max = 0;
            for (float t = 0; t < 300; t += .1f)
            {
                float rain = StormCurve.Rain(t);
                Assert.That(rain, Is.InRange(StormCurve.MinRain, 1f));
                min = Mathf.Min(min, rain);
                max = Mathf.Max(max, rain);
            }
            Assert.Less(min, .45f);
            Assert.Greater(max, .85f);
        }

        [Test]
        public void BoltMainTrunkEndsAtTheStrikePoint()
        {
            var bottom = new Vector2(3, 0);
            var segments = LightningBolt.Generate(new System.Random(1), new Vector2(0, 40), bottom, .2f);
            Assert.IsTrue(segments.Exists(s => Vector2.Distance(s.B, bottom) < .001f));
        }

        [Test]
        public void BoltForksIntoThinnerBranches()
        {
            var segments = LightningBolt.Generate(new System.Random(2), new Vector2(0, 40), Vector2.zero, .2f);
            Assert.IsTrue(segments.Exists(s => s.Width < .2f * .6f));
            Assert.Greater(segments.Count, 64);
        }

        [Test]
        public void SameSeedGivesTheSameBolt()
        {
            var a = LightningBolt.Generate(new System.Random(3), new Vector2(0, 40), Vector2.zero, .2f);
            var b = LightningBolt.Generate(new System.Random(3), new Vector2(0, 40), Vector2.zero, .2f);
            Assert.AreEqual(a.Count, b.Count);
            Assert.AreEqual(a[a.Count / 2].A, b[b.Count / 2].A);
        }
    }
}
