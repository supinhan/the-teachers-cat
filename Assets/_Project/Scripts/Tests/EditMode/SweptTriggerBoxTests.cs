using NUnit.Framework;
using TeachersCat.Gameplay;
using UnityEngine;

namespace TeachersCat.Tests
{
    public sealed class SweptTriggerBoxTests
    {
        private GameObject _root;
        private BoxCollider _box;

        [SetUp] public void SetUp()
        {
            _root = new GameObject("SweptBoxGeometry");
            _box = _root.AddComponent<BoxCollider>();
            _box.size = Vector3.one * 2;
        }

        [TearDown] public void TearDown() => Object.DestroyImmediate(_root);

        [Test] public void BothEndpointsOutsideStillDetectsThinFullTraversal()
        {
            _box.size = new Vector3(.02f, 2, 2);
            Assert.That(SweptTriggerBox.TryIntersectSegment(_box, Vector3.left * 10, Vector3.right * 10, out float fraction), Is.True);
            Assert.That(fraction, Is.EqualTo(.4995f).Within(.00001f));
        }

        [Test] public void RotationScaleAndOffsetUseExactLocalBoxRatherThanWorldBounds()
        {
            _root.transform.position = new Vector3(4, 2, -3);
            _root.transform.rotation = Quaternion.Euler(0, 45, 0);
            _root.transform.localScale = new Vector3(2, .5f, 3);
            _box.center = new Vector3(.4f, .2f, -.5f);
            Vector3 a = _root.transform.TransformPoint(_box.center + Vector3.left * 3);
            Vector3 b = _root.transform.TransformPoint(_box.center + Vector3.right * 3);
            Assert.That(SweptTriggerBox.TryIntersectSegment(_box, a, b, out float fraction), Is.True);
            Assert.That(fraction, Is.EqualTo(1f / 3).Within(.00001f));
            a = _root.transform.TransformPoint(_box.center + new Vector3(-3, 0, 1.2f));
            b = _root.transform.TransformPoint(_box.center + new Vector3(3, 0, 1.2f));
            Assert.That(SweptTriggerBox.TryIntersectSegment(_box, a, b, out _), Is.False);
        }

        [Test] public void StationaryInsideAndBoundaryAreDetectedButOutsideIsRejected()
        {
            Assert.That(SweptTriggerBox.TryIntersectSegment(_box, Vector3.zero, Vector3.zero, out float fraction), Is.True);
            Assert.That(fraction, Is.Zero);
            Assert.That(SweptTriggerBox.TryIntersectSegment(_box, Vector3.right, Vector3.right, out _), Is.True);
            Assert.That(SweptTriggerBox.TryIntersectSegment(_box, Vector3.right * 2, Vector3.right * 2, out _), Is.False);
        }

        [Test] public void ParallelMissDegenerateScaleAndNonfiniteInputsAreRejected()
        {
            Assert.That(SweptTriggerBox.TryIntersectSegment(_box, new Vector3(-3, 2, 0), new Vector3(3, 2, 0), out _), Is.False);
            Assert.That(SweptTriggerBox.TryIntersectSegment(_box, new Vector3(float.NaN, 0, 0), Vector3.zero, out _), Is.False);
            _root.transform.localScale = new Vector3(0, 1, 1);
            Assert.That(SweptTriggerBox.TryIntersectSegment(_box, Vector3.left * 2, Vector3.right * 2, out _), Is.False);
        }
    }
}
