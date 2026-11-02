using NUnit.Framework;
using TeachersCat.Narrative;

namespace TeachersCat.Tests.EditMode
{
    public class DialogueEnvelopeTests
    {
        [Test]
        public void RampsInHoldsAndRampsOut()
        {
            Assert.AreEqual(0f, DialogueEnvelope.Alpha(0, 3, .5), 1e-6);
            Assert.AreEqual(.5f, DialogueEnvelope.Alpha(.25, 3, .5), 1e-6);
            Assert.AreEqual(1f, DialogueEnvelope.Alpha(1.5, 3, .5), 1e-6);
            Assert.AreEqual(.5f, DialogueEnvelope.Alpha(2.75, 3, .5), 1e-6);
            Assert.AreEqual(0f, DialogueEnvelope.Alpha(3, 3, .5), 1e-6);
        }

        [Test]
        public void ShortClipSplitsFadeInHalf()
        {
            Assert.AreEqual(1f, DialogueEnvelope.Alpha(.5, 1, 2), 1e-6);
            Assert.AreEqual(.5f, DialogueEnvelope.Alpha(.25, 1, 2), 1e-6);
        }

        [Test]
        public void OutsideClipOrZeroFadeIsHandled()
        {
            Assert.AreEqual(0f, DialogueEnvelope.Alpha(-.1, 1, .2), 1e-6);
            Assert.AreEqual(0f, DialogueEnvelope.Alpha(1.1, 1, .2), 1e-6);
            Assert.AreEqual(1f, DialogueEnvelope.Alpha(0, 1, 0), 1e-6);
            Assert.AreEqual(0f, DialogueEnvelope.Alpha(0, 0, .2), 1e-6);
        }
    }
}
