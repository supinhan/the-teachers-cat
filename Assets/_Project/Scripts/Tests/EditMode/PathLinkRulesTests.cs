using NUnit.Framework;
using TeachersCat.Core;

namespace TeachersCat.Tests
{
    public class PathLinkRulesTests
    {
        [Test]
        public void Any_AllowsStandingStill()
        {
            Assert.That(PathLinkRules.Allows(PathTravelDirection.Any, 0, false, false));
        }

        [Test]
        public void Forward_RequiresPositiveSpeed()
        {
            Assert.That(PathLinkRules.Allows(PathTravelDirection.Forward, 2, false, true));
            Assert.That(PathLinkRules.Allows(PathTravelDirection.Forward, 0, false, true), Is.False);
            Assert.That(PathLinkRules.Allows(PathTravelDirection.Forward, -2, false, true), Is.False);
        }

        [Test]
        public void Backward_RequiresNegativeSpeed()
        {
            Assert.That(PathLinkRules.Allows(PathTravelDirection.Backward, -2, false, true));
            Assert.That(PathLinkRules.Allows(PathTravelDirection.Backward, 2, false, true), Is.False);
        }

        [Test]
        public void RequireGrounded_BlocksWhileAirborne()
        {
            Assert.That(PathLinkRules.Allows(PathTravelDirection.Any, 2, true, false), Is.False);
            Assert.That(PathLinkRules.Allows(PathTravelDirection.Any, 2, true, true));
        }
    }
}
