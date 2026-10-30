using System;
using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    public sealed class OneWayRelativeMotionTests
    {
        [TestCase(2, -2, 0, 0, true)]
        [TestCase(-2, 2, 0, 0, false)]
        [TestCase(2, 2, 0, 3, true)]
        [TestCase(-2, -2, 0, -3, false)]
        [TestCase(2, 3, 0, 2, true)]
        [TestCase(2, 3, 0, 0, false)]
        [TestCase(0, 0, 0, 0, true)]
        [TestCase(-.005f, -.1f, 0, 0, true)]
        [TestCase(-.02f, -.1f, 0, 0, false)]
        public void UsesRelativeMotionAndStartingSide(float foot0, float foot1,
            float top0, float top1, bool block)
        {
            Assert.That(OneWayRelativeMotion.Evaluate(foot0, foot1, top0, top1, .01f),
                Is.EqualTo(block ? OneWayRelativeMotion.Decision.Block : OneWayRelativeMotion.Decision.Ignore));
        }

        [Test]
        public void CrossingFromBelowStaysIgnoredUntilNextDescendingSubstep()
        {
            Assert.That(OneWayRelativeMotion.Evaluate(-1, 1, 0, 0, .01f),
                Is.EqualTo(OneWayRelativeMotion.Decision.Ignore));
            Assert.That(OneWayRelativeMotion.Evaluate(1, .5f, 0, 0, .01f),
                Is.EqualTo(OneWayRelativeMotion.Decision.Block));
        }

        [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)] [TestCase(float.NegativeInfinity)]
        public void RejectsNonFiniteInputs(float value)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => OneWayRelativeMotion.Evaluate(value, 1, 0, 0, .01f));
            Assert.Throws<ArgumentOutOfRangeException>(() => OneWayRelativeMotion.Evaluate(1, value, 0, 0, .01f));
            Assert.Throws<ArgumentOutOfRangeException>(() => OneWayRelativeMotion.Evaluate(1, 1, value, 0, .01f));
            Assert.Throws<ArgumentOutOfRangeException>(() => OneWayRelativeMotion.Evaluate(1, 1, 0, value, .01f));
            Assert.Throws<ArgumentOutOfRangeException>(() => OneWayRelativeMotion.Evaluate(1, 1, 0, 0, value));
        }

        [Test]
        public void RejectsNegativeTolerance()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => OneWayRelativeMotion.Evaluate(1, 1, 0, 0, -.01f));
        }
    }
}
