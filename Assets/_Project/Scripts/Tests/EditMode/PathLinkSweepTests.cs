using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Core;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    public sealed class PathLinkSweepTests
    {
        private readonly List<GameObject> _objects = new();
        private GameplayPath _from, _to;
        private PathLink _link;

        [SetUp]
        public void SetUp()
        {
            _from = MakePath("source", Vector3.zero, new Vector3(5, 0, 0));
            _to = MakePath("target", new Vector3(5, 0, 0), new Vector3(10, 0, 0));
            _link = MakeLink(_from, _to, 5, 0);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--) Object.DestroyImmediate(_objects[i]);
            _objects.Clear();
        }

        [Test]
        public void FastSweepUsesCommonSeamInsteadOfBoxEntry()
        {
            Assert.That(_link.TrySweep(new Vector3(4, 0, 0), new Vector3(6, 0, 0), 20, true, out float f, out float s));
            Assert.That(f, Is.EqualTo(.5f).Within(1e-5));
            Assert.That(s, Is.EqualTo(0).Within(.001));
        }

        [Test]
        public void TransitionAtStartIsAllowedButZeroArcMotionIsNot()
        {
            Assert.That(_link.TryGetTransition(5, 5.2f, new Vector3(5, 0, 0), new Vector3(5.2f, 0, 0), 2, true, out float f, out _));
            Assert.That(f, Is.Zero);
            Assert.That(_link.TryGetTransition(5, 5, new Vector3(5, 0, 0), new Vector3(5, 0, 0), 0, true, out _, out _), Is.False);
        }

        [Test]
        public void GateEntryBeforeSeamDoesNotSwitch()
        {
            Assert.That(_link.TryGetTransition(4.9f, 4.98f, new Vector3(4.9f, 0, 0), new Vector3(4.98f, 0, 0), 2, true, out _, out _), Is.False);
        }

        [Test]
        public void HeightAndGroundedAreFactsAtCandidateSegment()
        {
            Set(_link, "_requireGrounded", true);
            Assert.That(_link.TrySweep(new Vector3(4, 0, 0), new Vector3(6, 0, 0), 2, false, out _, out _), Is.False);
            Assert.That(_link.TrySweep(new Vector3(4, 3, 0), new Vector3(6, 3, 0), 2, true, out _, out _), Is.False);
        }

        [Test]
        public void MissingAnchorNonpositiveSizeAndNonfiniteInputFailClosed()
        {
            Set(_link, "_fromS", -1f);
            Assert.That(_link.IsConfigurationValid(out _), Is.False);
            Set(_link, "_fromS", 5f);
            Set(_link, "_size", new Vector3(0, 2, 2));
            Assert.That(_link.IsConfigurationValid(out _), Is.False);
            Set(_link, "_size", new Vector3(.1f, 2, 2));
            Assert.That(_link.TrySweep(new Vector3(float.NaN, 0, 0), Vector3.zero, 2, true, out _, out _), Is.False);
        }

        [Test]
        public void SeparatedAnchorsCannotTeleport()
        {
            Set(_link, "_toS", 1f);
            Assert.That(_link.IsConfigurationValid(out _), Is.False);
            Assert.That(_link.TrySweep(new Vector3(4, 0, 0), new Vector3(6, 0, 0), 2, true, out _, out _), Is.False);
        }

        [Test]
        public void OrientedScaledBoxUsesFullWorldMatrix()
        {
            _link.transform.rotation = Quaternion.Euler(0, 35, 0);
            _link.transform.localScale = new Vector3(2, 1, .5f);
            Assert.That(_link.TrySweep(new Vector3(4, 0, 0), new Vector3(6, 0, 0), 2, true, out float f, out _));
            Assert.That(f, Is.EqualTo(.5f).Within(1e-5));
            _link.transform.localScale = Vector3.zero;
            Assert.That(_link.IsConfigurationValid(out _), Is.False);
        }

        [Test]
        public void FollowerRejectsEarliestTieIndependentOfRegistrationOrder()
        {
            MakeLink(_from, _to, 5, 0);
            var follower = MakeFollower();
            LogAssert.Expect(LogType.Warning, "[PathFollower] 最早切换位置存在多个合法连接，本次运动已阻止。");
            Assert.That(follower.TryFindLink(4, 5, new Vector3(4, 0, 0), new Vector3(5, 0, 0), 2, true,
                out _, out _, out _, out bool blocked), Is.False);
            Assert.That(blocked);
            Assert.That(follower.Path, Is.SameAs(_from));
        }

        [Test]
        public void CommitPreservesTransformAndAllowsAnotherGateInSameStep()
        {
            var third = MakePath("third", new Vector3(10, 0, 0), new Vector3(15, 0, 0));
            MakeLink(_to, third, 5, 0);
            var follower = MakeFollower();
            var worldPosition = follower.transform.position;
            follower.BeginMotionStep(.02f);
            Assert.That(follower.TryFindLink(4, 5, new Vector3(4, 0, 0), new Vector3(5, 0, 0), 2, true,
                out var link, out _, out float s, out _));
            Assert.That(follower.CommitLink(link, s));
            Assert.That(follower.transform.position, Is.EqualTo(worldPosition));
            Assert.That(follower.TryFindLink(0, 5, new Vector3(5, 0, 0), new Vector3(10, 0, 0), 2, true,
                out link, out _, out s, out _));
            Assert.That(follower.CommitLink(link, s));
            Assert.That(follower.Path, Is.SameAs(third));
        }

        [Test]
        public void AnyReverseGateRequiresLeavingAndExplicitCooldown()
        {
            Set(_link, "_direction", PathTravelDirection.Any);
            var reverse = MakeLink(_to, _from, 0, 5);
            Set(reverse, "_direction", PathTravelDirection.Any);
            var follower = MakeFollower();
            follower.BeginMotionStep(.02f);
            Assert.That(follower.TryFindLink(4, 5, new Vector3(4, 0, 0), new Vector3(5, 0, 0), 2, true,
                out var link, out _, out float s, out _));
            Assert.That(follower.CommitLink(link, s));
            follower.BeginMotionStep(1);
            Assert.That(follower.TryFindLink(0, .1f, new Vector3(5, 0, 0), new Vector3(5.1f, 0, 0), 2, true,
                out _, out _, out _, out _), Is.False);
            Assert.That(follower.TryFindLink(1, 0, new Vector3(6, 0, 0), new Vector3(5, 0, 0), -2, true,
                out link, out _, out s, out _));
            Assert.That(link, Is.SameAs(reverse));
        }

        private PathFollower MakeFollower()
        {
            var follower = NewObject("follower").AddComponent<PathFollower>();
            follower.Initialize(_from, 4);
            return follower;
        }
        private GameplayPath MakePath(string name, Vector3 a, Vector3 b)
        {
            var go = NewObject(name);
            var container = go.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(a), TangentMode.Linear);
            spline.Add(new BezierKnot(b), TangentMode.Linear);
            container.Spline = spline;
            var path = go.AddComponent<GameplayPath>();
            path.Rebuild();
            return path;
        }
        private PathLink MakeLink(GameplayPath from, GameplayPath to, float fromS, float toS)
        {
            var go = NewObject("gate");
            go.SetActive(false);
            go.transform.position = from.Evaluate(fromS);
            var link = go.AddComponent<PathLink>();
            Set(link, "_from", from); Set(link, "_to", to);
            Set(link, "_fromS", fromS); Set(link, "_toS", toS);
            Set(link, "_size", new Vector3(.1f, 2, 2));
            go.SetActive(true);
            return link;
        }
        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            _objects.Add(go);
            return go;
        }
        private static void Set(object target, string field, object value) =>
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }
}
