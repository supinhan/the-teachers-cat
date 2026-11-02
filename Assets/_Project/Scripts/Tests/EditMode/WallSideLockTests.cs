using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    /// <summary>Wall-side reuse is gated by successful alternating wall jumps, not collider epochs.</summary>
    public sealed class WallSideLockTests
    {
        private const float Dt = .02f;

        private static ChapterAbilitySet Abilities(bool doubleJump = false, bool wallReset = true)
        {
            var ids = new System.Collections.Generic.List<string> { SkillIds.Jump };
            if (doubleJump) ids.Add(SkillIds.DoubleJump);
            if (wallReset) ids.Add(SkillIds.WallReset);
            return new ChapterAbilitySet(ids);
        }

        private static void Step(PlayerRules rules, bool contact = false, int epoch = 0,
            int away = -1, bool grounded = false)
        {
            var motion = rules.BeginStep(Dt);
            rules.CompleteStep(new MotorResult(motion.DeltaS, motion.DeltaY, grounded,
                wallContactEpoch: epoch, wallContact: contact, wallAwayDirection: away));
        }

        private static void Press(PlayerRules rules, long sequence)
        {
            rules.ReleaseJump();
            rules.PressJump(sequence);
        }

        private static PlayerRules StartA(bool doubleJump = false)
        {
            var rules = new PlayerRules(PlayerMotionConfig.Default, Abilities(doubleJump));
            rules.Reset(true);
            Press(rules, 1);
            Step(rules);
            return rules;
        }

        private static PlayerRules UseFirstWall(bool doubleJump = false)
        {
            var rules = StartA(doubleJump);
            Step(rules, contact: true, epoch: 1);
            Assert.That(rules.WallJumpArmed, Is.True);
            Press(rules, 2);
            Step(rules, contact: true, epoch: 1);
            Assert.That(rules.WallJumpStartedThisStep, Is.True);
            return rules;
        }

        [TestCase(false)] [TestCase(true)]
        public void UsedSingleWallRejectsContinuousContactAndNewEpoch(bool newEpoch)
        {
            var rules = UseFirstWall();
            if (newEpoch) Step(rules);
            int epoch = newEpoch ? 2 : 1;
            Step(rules, contact: true, epoch: epoch);
            Assert.That(rules.WallRefreshedThisStep, Is.False);
            Assert.That(rules.WallJumpArmed, Is.False);
            Press(rules, 3);
            Step(rules, contact: true, epoch: epoch);
            Assert.That(rules.WallJumpStartedThisStep, Is.False);
            Assert.That(rules.ActionInstanceId, Is.EqualTo(2));
            Assert.That(rules.LastConsumedJumpSequence, Is.EqualTo(2));
        }

        [Test]
        public void SuccessfulOppositeWallJumpAllowsOriginalWallAgainRepeatedly()
        {
            var rules = UseFirstWall();
            for (int epoch = 2; epoch <= 10; epoch++)
            {
                int away = epoch % 2 == 0 ? 1 : -1;
                Step(rules);
                Step(rules, contact: true, epoch: epoch, away: away);
                Assert.That(rules.WallRefreshedThisStep, Is.True, "epoch " + epoch);
                Assert.That(rules.WallJumpArmed, Is.True);
                Press(rules, epoch + 1);
                Step(rules, contact: true, epoch: epoch, away: away);
                Assert.That(rules.WallJumpStartedThisStep, Is.True, "epoch " + epoch);
                Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.A));
            }
            Assert.That(rules.ActionInstanceId, Is.EqualTo(11));
        }

        [Test]
        public void TouchingOppositeWallWithoutJumpDoesNotUnlockOriginalWall()
        {
            var rules = UseFirstWall();
            Step(rules);
            Step(rules, contact: true, epoch: 2, away: 1);
            Assert.That(rules.WallJumpArmed, Is.True);
            Step(rules);
            Step(rules, contact: true, epoch: 3, away: -1);
            Assert.That(rules.WallRefreshedThisStep, Is.False);
            Assert.That(rules.WallJumpArmed, Is.False);
            Press(rules, 3);
            Step(rules, contact: true, epoch: 3, away: -1);
            Assert.That(rules.WallJumpStartedThisStep, Is.False);
            Assert.That(rules.ActionInstanceId, Is.EqualTo(2));
        }

        [Test]
        public void FollowUpBConsumesBudgetWithoutClearingSideLockOrRefillingOnBlockedWall()
        {
            var rules = UseFirstWall(doubleJump: true);
            Assert.That(rules.CanDoubleJump, Is.True);
            Press(rules, 3);
            Step(rules, contact: true, epoch: 1);
            Assert.That(rules.JumpStartedThisStep, Is.True);
            Assert.That(rules.WallJumpStartedThisStep, Is.False);
            Assert.That(rules.JumpPhase, Is.EqualTo(JumpPhase.B));
            Assert.That(rules.CanDoubleJump, Is.False);
            Step(rules);
            for (int epoch = 2; epoch <= 4; epoch++)
            {
                Step(rules, contact: true, epoch: epoch);
                Assert.That(rules.WallRefreshedThisStep, Is.False);
                Assert.That(rules.WallJumpArmed, Is.False);
                Assert.That(rules.CanDoubleJump, Is.False);
                Press(rules, epoch + 2);
                Step(rules, contact: true, epoch: epoch);
                Assert.That(rules.JumpStartedThisStep, Is.False);
                Step(rules);
            }
            Assert.That(rules.ActionInstanceId, Is.EqualTo(3));
            Assert.That(rules.LastConsumedJumpSequence, Is.EqualTo(3));
        }

        [TestCase(false)] [TestCase(true)]
        public void LandingOrResetClearsUsedSideLock(bool reset)
        {
            var rules = UseFirstWall();
            if (reset) rules.Reset(true);
            else
            {
                // A reported floor contact is ignored while rising; reach the descending half first.
                for (int tick = 0; tick < 100 && rules.VerticalSpeed > 0; tick++) Step(rules);
                Assert.That(rules.VerticalSpeed, Is.LessThanOrEqualTo(0));
                Step(rules, grounded: true);
                Assert.That(rules.LandedThisStep, Is.True);
            }
            Press(rules, 3);
            Step(rules);
            Step(rules, contact: true, epoch: 2);
            Assert.That(rules.WallRefreshedThisStep, Is.True);
            Assert.That(rules.WallJumpArmed, Is.True);
            Press(rules, 4);
            Step(rules, contact: true, epoch: 2);
            Assert.That(rules.WallJumpStartedThisStep, Is.True);
            Assert.That(rules.LastConsumedJumpSequence, Is.EqualTo(4));
        }

        [Test]
        public void PressWithoutWallAuthorityDoesNotRecordUnusedSide()
        {
            var rules = StartA();
            Step(rules, contact: true, epoch: 1);
            Press(rules, 2);
            rules.SetAbilities(Abilities(wallReset: false));
            Step(rules, contact: true, epoch: 1);
            Assert.That(rules.WallJumpStartedThisStep, Is.False);
            Assert.That(rules.ActionInstanceId, Is.EqualTo(1));
            rules.ClearInput(); // 隔离未消费的跳跃缓冲，单独验证失败尝试没有记录墙侧。
            rules.SetAbilities(Abilities());
            Step(rules);
            Step(rules, contact: true, epoch: 2);
            Assert.That(rules.WallRefreshedThisStep, Is.True);
            Assert.That(rules.WallJumpArmed, Is.True);
            Press(rules, 3);
            Step(rules, contact: true, epoch: 2);
            Assert.That(rules.WallJumpStartedThisStep, Is.True);
            Assert.That(rules.LastConsumedJumpSequence, Is.EqualTo(3));
        }

        [Test]
        public void SplitColliderEpochChangesOnSameSideCannotBypassLock()
        {
            var rules = UseFirstWall();
            for (int epoch = 2; epoch <= 8; epoch++)
            {
                // Adjacent colliders may report a new epoch without an intervening no-contact step.
                Step(rules, contact: true, epoch: epoch, away: -1);
                Assert.That(rules.WallRefreshedThisStep, Is.False, "collider epoch " + epoch);
                Assert.That(rules.WallJumpArmed, Is.False);
                Press(rules, epoch + 1);
                Step(rules, contact: true, epoch: epoch, away: -1);
                Assert.That(rules.WallJumpStartedThisStep, Is.False);
            }
            Assert.That(rules.ActionInstanceId, Is.EqualTo(2));
        }
    }
}
