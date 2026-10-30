using NUnit.Framework;
using TeachersCat.Gameplay;

namespace TeachersCat.Tests
{
    public sealed class PlayerDebugAbilitiesTests
    {
        [Test] public void DefaultDebugSelectionContainsOnlyA()
        {
            var config = new PlayerDebugAbilities();
            Assert.That(config.OverrideChapter, Is.False);
            Assert.That(config.CreateAbilities().Count, Is.EqualTo(1));
            Assert.That(config.CreateAbilities().Contains(SkillIds.Jump), Is.True);
        }
        [Test] public void MissingPrerequisitesNeverAutoGrantSkills()
        {
            var config = new PlayerDebugAbilities { Jump = false, DoubleJump = true,
                WallReset = true, Dash = false, AirDash = true, Roll = true, Crouch = true };
            var set = config.CreateAbilities();
            Assert.That(set.Count, Is.EqualTo(1));
            Assert.That(set.Contains(SkillIds.Crouch), Is.True);
        }
        [Test] public void AllValidSelectionsAreGrantedWithoutChapterRestrictions()
        {
            var config = new PlayerDebugAbilities { Jump = true, DoubleJump = true, WallReset = true,
                Dash = true, AirDash = true, Roll = true, Crouch = true, IdleStretch = true };
            Assert.That(config.CreateAbilities().Count, Is.EqualTo(SkillIds.All.Count));
            config.Dash = false;
            Assert.That(config.CreateAbilities().Contains(SkillIds.AirDash), Is.False);
            Assert.That(config.CreateAbilities().Contains(SkillIds.Roll), Is.False);
            Assert.That(config.CreateAbilities().Contains(SkillIds.DoubleJump), Is.True);
        }
    }
}
