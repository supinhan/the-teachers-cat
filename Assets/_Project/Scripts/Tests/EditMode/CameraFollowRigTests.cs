using System.Collections.Generic;
using NUnit.Framework;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Tests
{
    public sealed class CameraFollowRigTests
    {
        private const float Dt = .02f;
        private CameraFollowSettings _settings;
        private CameraFollowRig _rig;
        private Vector3 _cat;

        [SetUp]
        public void SetUp()
        {
            _settings = new CameraFollowSettings();
            _rig = new CameraFollowRig(_settings);
            _cat = Vector3.zero;
            _rig.Reset(_cat);
        }

        private void Run(float seconds, Vector3 velocity)
        {
            for (float t = 0; t < seconds; t += Dt)
            {
                _cat += velocity * Dt;
                _rig.Step(_cat, 1, Dt);
            }
        }

        [Test]
        public void WalkingRight_ShowsMoreAheadOfTheCat()
        {
            Run(4, Vector3.right * _settings.RunSpeed);
            Assert.Greater(_rig.Focus.x, _cat.x + 1);
        }

        [Test]
        public void TurningAround_SwingsTheLeadToTheOtherSide()
        {
            Run(4, Vector3.right * _settings.RunSpeed);
            Run(5, Vector3.left * _settings.RunSpeed);
            Assert.Less(_rig.Focus.x, _cat.x - 1);
        }

        [Test]
        public void Stopping_KeepsPartOfTheLead()
        {
            Run(4, Vector3.right * _settings.RunSpeed);
            Run(5, Vector3.zero);
            Assert.That(_rig.Focus.x - _cat.x, Is.EqualTo(_settings.LeadDistance * _settings.IdleLead).Within(_settings.DeadZoneX + .1f));
        }

        [Test]
        public void VeryFastDash_NeverLeavesTheCatPastMaxOffset()
        {
            for (float t = 0; t < 3; t += Dt)
            {
                _cat += Vector3.right * 40 * Dt;
                _rig.Step(_cat, 1, Dt);
                Assert.LessOrEqual(Mathf.Abs(_rig.Focus.x - _cat.x), _settings.MaxOffsetX + 1e-3f);
            }
        }

        [Test]
        public void SmallHop_DoesNotMoveTheFramingUntilLanding()
        {
            Run(1, Vector3.zero);
            float before = _rig.Focus.y;
            Run(.2f, Vector3.up * 5);
            Run(.2f, Vector3.down * 5);
            Assert.That(_rig.Focus.y, Is.EqualTo(before).Within(.05f));
        }

        [Test]
        public void LandingOnAHigherPlatform_ReframesAfterSettling()
        {
            Run(.6f, Vector3.up * 5);
            Run(6, Vector3.zero);
            Assert.That(_rig.Focus.y, Is.EqualTo(_cat.y).Within(.05f));
        }

        [Test]
        public void LongFall_KeepsTheCatWithinTheDeadZoneMargin()
        {
            _cat = Vector3.up * 20;
            _rig.Reset(_cat);
            for (float t = 0; t < 1.5f; t += Dt)
            {
                _cat += Vector3.down * 10 * Dt;
                _rig.Step(_cat, 1, Dt);
            }
            Assert.LessOrEqual(_rig.Focus.y - _cat.y, _settings.MaxOffsetAbove + .5f);
        }

        [Test]
        public void HardLanding_DipsThenRecovers()
        {
            var still = new CameraFollowRig(new CameraFollowSettings { LandingKick = 0 });
            _cat = Vector3.up * 10;
            _rig.Reset(_cat);
            still.Reset(_cat);
            for (float t = 0; t < .5f; t += Dt)
            {
                _cat += Vector3.down * 10 * Dt;
                _rig.Step(_cat, 1, Dt);
                still.Step(_cat, 1, Dt);
            }

            float deepest = 0;
            for (float t = 0; t < 6; t += Dt)
            {
                _rig.Step(_cat, 1, Dt);
                still.Step(_cat, 1, Dt);
                deepest = Mathf.Min(deepest, _rig.Focus.y - still.Focus.y);
            }
            Assert.Less(deepest, -.01f);
            Assert.That(_rig.Focus.y, Is.EqualTo(still.Focus.y).Within(.001f));
        }

        [Test]
        public void Teleport_SnapsInsteadOfPanningAcrossTheLevel()
        {
            Run(1, Vector3.right);
            _cat = new Vector3(200, 12, -7);
            _rig.Step(_cat, 1, Dt);
            Assert.Less((_rig.Focus - _cat).magnitude, _settings.LeadDistance + .01f);
        }

        [Test]
        public void StandingStill_PushesInThenReleasesWhenMoving()
        {
            Run(10, Vector3.zero);
            Assert.Greater(_rig.Idle, .8f);
            Run(2, Vector3.right * _settings.RunSpeed);
            Assert.Less(_rig.Idle, .1f);
        }

        [Test]
        public void ZoneWeight_IsOneInsideAndFadesToZeroOutside()
        {
            var x = new Vector2(10, 20);
            var y = new Vector2(-1000, 1000);
            Assert.AreEqual(1, CameraComposition.Weight(new Vector2(15, 0), x, y, 4), 1e-4f);
            Assert.AreEqual(0, CameraComposition.Weight(new Vector2(5, 0), x, y, 4), 1e-4f);
            Assert.AreEqual(.5f, CameraComposition.Weight(new Vector2(8, 0), x, y, 4), 1e-4f);
            Assert.AreEqual(0, CameraComposition.Weight(new Vector2(15, 0), x, new Vector2(10, 20), 0), 1e-4f);
        }

        [Test]
        public void OverlappingZones_ShareWeightAndNeverZoomBelowTheBase()
        {
            var a = new CameraComposition { ZoomIn = .2f, Yaw = 10 };
            var b = new CameraComposition { ZoomIn = .4f, Yaw = -10 };
            var blended = CameraComposition.Blend(new List<(CameraComposition, float)> { (a, 1), (b, 1) });
            Assert.AreEqual(.3f, blended.ZoomIn, 1e-4f);
            Assert.AreEqual(0, blended.Yaw, 1e-4f);
            Assert.GreaterOrEqual(CameraComposition.Blend(new List<(CameraComposition, float)>()).ZoomIn, 0);
        }
    }
}
