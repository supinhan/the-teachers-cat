using System;
using NUnit.Framework;
using TeachersCat.Gameplay;
using UnityEngine;

namespace TeachersCat.Tests
{
    public sealed class JumpFeelConfigTests
    {
        [Test] public void AssetDefaultsEnableFeelAndConstructorCanRestoreBaseline()
        {
            var asset = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                var c = asset.CreateMotionConfig();
                Assert.That(c.FallGravityMultiplier, Is.EqualTo(1.6f));
                Assert.That(c.ApexGravityMultiplier, Is.EqualTo(.4f));
                Assert.That(c.ApexSpeedThreshold, Is.EqualTo(.75f));
                Assert.That(c.ApexHangTime, Is.EqualTo(.08f));
                Assert.That(c.EdgeLandingTolerance, Is.True);
                Assert.That(c.GroundSnapEnabled, Is.True);
                Assert.That(c.GroundSnapDistance, Is.EqualTo(.15f));
                Assert.That(c.GroundSnapMaxAngle, Is.EqualTo(60f));
                Assert.That(c.CoyoteTime, Is.EqualTo(.1f));
                Assert.That(c.JumpBufferTime, Is.EqualTo(.12f));
                var baseline = new PlayerMotionConfig(edgeLandingTolerance: false);
                Assert.That(baseline.FallGravityMultiplier, Is.EqualTo(1));
                Assert.That(baseline.ApexHangTime, Is.Zero);
                Assert.That(baseline.EdgeLandingTolerance, Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(asset); }
        }

        [Test] public void BFieldsIndividuallyInheritAndExplicitZeroAndFalseRemainValid()
        {
            var asset = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                var serialized = new UnityEditor.SerializedObject(asset);
                serialized.FindProperty("_jumpHeight").floatValue = 5f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var initial = asset.CreateMotionConfig();
                Assert.That(initial.BJump, Is.Not.SameAs(initial));
                Assert.That(initial.BJump.JumpHeight, Is.EqualTo(5f));
                var b = serialized.FindProperty("_bJump");
                b.FindPropertyRelative("JumpHeight").stringValue = "3";
                b.FindPropertyRelative("AirControlAcceleration").stringValue = "0";
                b.FindPropertyRelative("InstantAirControl").stringValue = "false";
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var split = asset.CreateMotionConfig();
                Assert.That(split.JumpHeight, Is.EqualTo(5f));
                Assert.That(split.BJump.JumpHeight, Is.EqualTo(3f));
                Assert.That(split.BJump.ApexTime, Is.EqualTo(split.ApexTime));
                Assert.That(split.BJump.HorizontalRange, Is.EqualTo(split.HorizontalRange));
                Assert.That(split.BJump.FallGravityMultiplier, Is.EqualTo(split.FallGravityMultiplier));
                Assert.That(split.BJump.ApexGravityMultiplier, Is.EqualTo(split.ApexGravityMultiplier));
                Assert.That(split.BJump.ApexSpeedThreshold, Is.EqualTo(split.ApexSpeedThreshold));
                Assert.That(split.BJump.ApexHangTime, Is.EqualTo(split.ApexHangTime));
                Assert.That(split.BJump.AirControlAcceleration, Is.Zero);
                Assert.That(split.BJump.InstantAirControl, Is.False);
                serialized.FindProperty("_jumpHeight").floatValue = 7f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(asset.CreateMotionConfig().BJump.JumpHeight, Is.EqualTo(3f));
                b.FindPropertyRelative("JumpHeight").stringValue = "   ";
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(asset.CreateMotionConfig().BJump.JumpHeight, Is.EqualTo(7f));
            }
            finally { UnityEngine.Object.DestroyImmediate(asset); }
        }

        [TestCase("oops")] [TestCase("NaN")] [TestCase("Infinity")] [TestCase("1,5")]
        public void InvalidBTextIsNotSilentlyInherited(string text)
        {
            var asset = ScriptableObject.CreateInstance<GameConfig>();
            try
            {
                var serialized = new UnityEditor.SerializedObject(asset);
                serialized.FindProperty("_bJump").FindPropertyRelative("JumpHeight").stringValue = text;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.Throws<ArgumentException>(() => asset.CreateMotionConfig());
            }
            finally { UnityEngine.Object.DestroyImmediate(asset); }
        }

        [TestCase(-1f)] [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)]
        public void InvalidFeelParametersFailEarly(float value)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(fallGravityMultiplier: value));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(apexGravityMultiplier: value));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(apexHangTime: value));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(apexSpeedThreshold: value));
        }

        [Test] public void GroundSnapSettingsValidateBoundsAndCanBeDisabled()
        {
            foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(groundSnapDistance: invalid));
                Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(groundSnapMaxAngle: invalid));
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(groundSnapMaxAngle: 90));
            var off = new PlayerMotionConfig(groundSnapEnabled: false, groundSnapDistance: 0, groundSnapMaxAngle: 0);
            Assert.That(off.GroundSnapEnabled, Is.False);
            Assert.That(off.GroundSnapDistance, Is.Zero);
        }

        [Test] public void ZeroGravityIsRejectedButZeroWindowsAreValid()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(fallGravityMultiplier: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(apexGravityMultiplier: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PlayerMotionConfig(apexGravityMultiplier: 1.1f));
            Assert.DoesNotThrow(() => new PlayerMotionConfig(apexSpeedThreshold: 0, apexHangTime: 0, coyoteTime: 0, jumpBufferTime: 0));
        }
    }
}
