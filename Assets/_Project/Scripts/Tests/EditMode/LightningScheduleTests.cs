using System;
using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>第 2 章落雷：间隔 3–5 秒、提前 1.25 秒预警、左右各 5 列选一列、只在劈下时判定。</summary>
    public sealed class LightningScheduleTests
    {
        private static Func<double> Fixed(params double[] values)
        {
            int i = 0;
            return () => values[Math.Min(i++, values.Length - 1)];
        }

        [Test] public void WarnsExactlyWarningTimeBeforeStrike()
        {
            // 第一次随机 0 → 间隔 3 秒，所以 1.75 秒时预警，3 秒时劈下
            var s = new LightningSchedule(Fixed(0, .5));
            Assert.That(s.Advance(1.7f, 10).Warned, Is.False);
            Assert.That(s.IsWarning, Is.False);
            var warn = s.Advance(.1f, 10);
            Assert.That(warn.Warned, Is.True);
            Assert.That(warn.Struck, Is.False);
            Assert.That(s.Advance(1.1f, 10).Struck, Is.False);
            Assert.That(s.Advance(.1f, 10).Struck, Is.True);
        }

        [TestCase(0.0, 3f)]
        [TestCase(0.5, 4f)]
        [TestCase(0.999, 5f)]
        public void IntervalBetweenStrikesStaysInThreeToFiveSeconds(double roll, float expected)
        {
            var s = new LightningSchedule(() => roll);
            Assert.That(s.UntilStrike, Is.EqualTo(expected).Within(.01f));
        }

        [Test] public void IntervalsMeasureFromStrikeToStrike()
        {
            var random = new Random(7);
            var s = new LightningSchedule(random.NextDouble);
            const float dt = .01f;
            float sinceStrike = 0;
            int strikes = 0;
            for (int i = 0; i < 100000 && strikes < 30; i++)
            {
                sinceStrike += dt;
                if (!s.Advance(dt, 50).Struck) continue;
                if (strikes > 0) Assert.That(sinceStrike, Is.InRange(3f - dt * 2, 5f + dt * 2));
                sinceStrike = 0;
                strikes++;
            }
            Assert.That(strikes, Is.EqualTo(30));
        }

        [TestCase(0.0, 5)]
        [TestCase(0.999, 15)]
        public void ColumnIsChosenWithinFiveColumnsOfCatAtWarning(double columnRoll, int expected)
        {
            var s = new LightningSchedule(Fixed(0, columnRoll));
            var warn = s.Advance(1.75f, 10);
            Assert.That(warn.Warned, Is.True);
            Assert.That(warn.Column, Is.EqualTo(expected));
        }

        [Test] public void EveryColumnInRangeIsReachable()
        {
            var random = new Random(3);
            var seen = new bool[11];
            var s = new LightningSchedule(random.NextDouble);
            for (int i = 0; i < 100000; i++)
            {
                var e = s.Advance(.05f, 100);
                if (!e.Warned) continue;
                Assert.That(e.Column, Is.InRange(95, 105));
                seen[e.Column - 95] = true;
            }
            Assert.That(seen, Is.All.True);
        }

        [Test] public void ColumnIsClampedToLevel()
        {
            var s = new LightningSchedule(Fixed(0, 0), 0, 236);
            Assert.That(s.Advance(1.75f, 2).Column, Is.EqualTo(0));
        }

        [Test] public void HitOnlyCountsWhereTheCatIsAtStrikeTime()
        {
            // 列 = 10 + (0.5×11=5) − 5 = 10
            var hitting = new LightningSchedule(Fixed(0, .5));
            Assert.That(hitting.Advance(1.75f, 10).Column, Is.EqualTo(10));
            Assert.That(hitting.Advance(1.25f, 10).Hit, Is.True);

            // 预警时在这一列，劈下前走开：不命中
            var dodged = new LightningSchedule(Fixed(0, .5));
            dodged.Advance(1.75f, 10);
            var missed = dodged.Advance(1.25f, 11);
            Assert.That(missed.Struck, Is.True);
            Assert.That(missed.Hit, Is.False);

            // 预警时不在这一列，劈下时走进去：命中，且列不随猫移动
            var walkedIn = new LightningSchedule(Fixed(0, 0));
            Assert.That(walkedIn.Advance(1.75f, 10).Column, Is.EqualTo(5));
            var hit = walkedIn.Advance(1.25f, 5);
            Assert.That(hit.Column, Is.EqualTo(5));
            Assert.That(hit.Hit, Is.True);
        }

        [Test] public void RestartCancelsWarning()
        {
            var s = new LightningSchedule(Fixed(0));
            s.Advance(2f, 10);
            Assert.That(s.IsWarning, Is.True);
            s.Restart();
            Assert.That(s.IsWarning, Is.False);
            Assert.That(s.UntilStrike, Is.EqualTo(3f).Within(.001f));
        }

        [Test] public void RejectsRandomOutsideRange() =>
            Assert.Throws<InvalidOperationException>(() => new LightningSchedule(() => 1d));

        [TestCase(0, 0.5, 0)]
        [TestCase(1, 0.0, 1)]
        [TestCase(1, 0.999, 1)]
        [TestCase(10, 0.0, 1)]
        [TestCase(10, 0.999, 10)]
        [TestCase(10, 0.5, 6)]
        public void DropCountIsOneToAllHeld(int held, double roll, int expected) =>
            Assert.That(NoteDrop.Count(held, roll), Is.EqualTo(expected));

        [TestCase(0.0, -2f)]
        [TestCase(0.5, 0f)]
        [TestCase(0.999, 1.996f)]
        public void DropOffsetStaysWithinTwoColumns(double roll, float expected) =>
            Assert.That(NoteDrop.Offset(roll), Is.EqualTo(expected).Within(.001f));
    }
}
