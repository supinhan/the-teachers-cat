using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>掉进虚空的复原时机。</summary>
    public sealed class VoidRecoveryTests
    {
        private const float Dt = .01f;

        // 连续 seconds 秒在虚空，返回第一个非 None 的动作及它出现时已过的时间
        private static (VoidRecovery.Action Action, float Time) Run(VoidRecovery rules, float seconds)
        {
            int steps = UnityEngine.Mathf.CeilToInt(seconds / Dt);
            for (int i = 1; i <= steps; i++)
            {
                var action = rules.Tick(Dt, true);
                if (action != VoidRecovery.Action.None) return (action, i * Dt);
            }
            return (VoidRecovery.Action.None, seconds);
        }

        [Test]
        public void RestoresHereAfterOneSecond()
        {
            var result = Run(new VoidRecovery(), 2f);
            Assert.AreEqual(VoidRecovery.Action.RestoreHere, result.Action);
            Assert.AreEqual(VoidRecovery.FallSeconds, result.Time, Dt * 1.5f);
        }

        [Test]
        public void StillInVoidAfterRestoreGoesRightAfterRetrySeconds()
        {
            var rules = new VoidRecovery();
            Run(rules, 2f);
            var result = Run(rules, 1f);
            Assert.AreEqual(VoidRecovery.Action.RestoreRight, result.Action);
            Assert.AreEqual(VoidRecovery.RetrySeconds, result.Time, Dt * 1.5f);
        }

        [Test]
        public void AfterGoingRightCountsTheFullSecondAgain()
        {
            var rules = new VoidRecovery();
            Run(rules, 2f);
            Run(rules, 1f);
            var result = Run(rules, 2f);
            Assert.AreEqual(VoidRecovery.Action.RestoreHere, result.Action);
            Assert.AreEqual(VoidRecovery.FallSeconds, result.Time, Dt * 1.5f);
        }

        [Test]
        public void LeavingTheVoidClearsTheTimerAndTheRetry()
        {
            var rules = new VoidRecovery();
            Run(rules, .9f);
            Assert.AreEqual(VoidRecovery.Action.None, rules.Tick(Dt, false));
            Assert.AreEqual(VoidRecovery.Action.None, Run(rules, .9f).Action);

            Assert.AreEqual(VoidRecovery.Action.RestoreHere, Run(rules, 2f).Action);
            rules.Tick(Dt, false);
            Assert.AreEqual(VoidRecovery.Action.RestoreHere, Run(rules, 2f).Action);
        }
    }
}
