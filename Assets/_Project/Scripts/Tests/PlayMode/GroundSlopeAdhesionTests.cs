using System.Collections;
using NUnit.Framework;
using TeachersCat.Core;
using TeachersCat.Gameplay;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.TestTools;

namespace TeachersCat.Tests
{
    /// <summary>真实 CC + 路径移动的贴坡回归；所有正例先由 Move 落到同一个普通斜面。</summary>
    public sealed class GroundSlopeAdhesionTests
    {
        private const float Dt = .02f;
        private GameObject _root;
        private GameplayPath _path;
        private CharacterController _controller;
        private PathFollower _follower;
        private CharacterControllerMotor _motor;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("GroundSlopeAdhesionTests");
            _root.transform.position = new Vector3(2200, 200, 2200);
            var pathObject = new GameObject("Path");
            pathObject.transform.SetParent(_root.transform, false);
            var container = pathObject.AddComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.Linear);
            spline.Add(new BezierKnot(new Vector3(30, 0, 0)), TangentMode.Linear);
            container.Spline = spline;
            _path = pathObject.AddComponent<GameplayPath>();
            _path.Rebuild();
            var player = new GameObject("Player");
            player.transform.SetParent(_root.transform, false);
            _controller = player.AddComponent<CharacterController>();
            _controller.height = 1.5f;
            _controller.radius = .25f;
            _controller.center = Vector3.up * .75f;
            _controller.skinWidth = .01f;
            _controller.minMoveDistance = 0;
            _controller.stepOffset = 0;
            _controller.slopeLimit = 45;
            _follower = player.AddComponent<PathFollower>();
            _follower.Initialize(_path, 5);
            Configure();
        }

        private void Configure(bool enabled = true, float distance = .15f, float maxAngle = 60)
        {
            _motor?.Dispose();
            _motor = new CharacterControllerMotor(_controller, _follower,
                new PlayerMotionConfig(groundSnapEnabled: enabled, groundSnapDistance: distance,
                    groundSnapMaxAngle: maxAngle));
        }

        private BoxCollider Ramp(float angle = 30, float length = 30, float centerX = 10)
        {
            var go = new GameObject("OrdinaryRamp");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = new Vector3(centerX, 3, 0);
            go.transform.localRotation = Quaternion.Euler(0, 0, -angle);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(length, .2f, 4);
            return box;
        }

        private BoxCollider Flat(string name, float left, float right, float top, bool oneWay = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = new Vector3((left + right) * .5f, top - .1f, 0);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(right - left, .2f, 4);
            if (oneWay) go.AddComponent<OneWayPlatform>();
            return box;
        }

        private void SetFoot(float s, float worldY)
        {
            _controller.enabled = false;
            Vector3 position = _path.Evaluate(s);
            position.y = worldY;
            _controller.transform.position = position;
            _controller.enabled = true;
            _follower.CommitPosition(s);
            Physics.SyncTransforms();
        }

        private RaycastHit SurfaceBelow(BoxCollider ramp, float s)
        {
            Vector3 origin = _path.Evaluate(s);
            origin.y = _root.transform.position.y + 30;
            Assert.That(ramp.Raycast(new Ray(origin, Vector3.down), out var hit, 60), Is.True,
                "测试脚点必须位于真实斜面的上表面内，而不是 AABB 上。");
            return hit;
        }

        private float ExactStandY(BoxCollider ramp, float s)
        {
            RaycastHit hit = SurfaceBelow(ramp, s);
            // 圆底胶囊脚点高度：表面高度 + r(sec(theta)-1)，不能直接放在轴线射线交点。
            return hit.point.y + _controller.radius * (1f / hit.normal.y - 1f);
        }

        private void Settle(BoxCollider ramp, float s = 5)
        {
            Physics.SyncTransforms();
            SetFoot(s, ExactStandY(ramp, s) + _controller.skinWidth + .04f);
            MotorResult result = default;
            for (int i = 0; i < 12; i++) result = _motor.Move(new PathMotionRequest(0, -.01f), Dt);
            Assert.That(result.Grounded, Is.True, "正例前置条件必须是真实 CC.Move 已落地。");
            Assert.That(_controller.isGrounded, Is.True);
            Assert.That(_motor.GroundSupportCollider, Is.SameAs(ramp));
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            _motor?.Dispose();
            if (_root) Object.Destroy(_root);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SettledThirtyDegreeRampStaysGroundedAtWalkAndHighSpeed()
        {
            var ramp = Ramp();
            yield return null;
            foreach (float speed in new[] { 4.5f, 20f })
            {
                // .4 m/step at 20 m/s drops .231 m on this slope: explicitly enlarge
                // the per-Move budget; the default .15 must not silently multiply by substeps.
                Configure(distance: speed > 10 ? .4f : .15f);
                Settle(ramp);
                float startY = _controller.transform.position.y;
                float startS = _follower.S;
                for (int i = 0; i < 16; i++)
                {
                    var result = _motor.Move(new PathMotionRequest(speed * Dt, -.002f), Dt);
                    Assert.That(result.Grounded, Is.True, $"speed={speed}, step={i}");
                    Assert.That(_motor.GroundSupportCollider, Is.SameAs(ramp));
                    Assert.That(result.ActualDeltaY, Is.LessThan(-.015f), "实际脚点必须随坡下降，而非仅放宽 grounded。");
                    Assert.That(_controller.transform.position.y,
                        Is.EqualTo(ExactStandY(ramp, _follower.S)).Within(.035f));
                    Vector3 normal = SurfaceBelow(ramp, _follower.S).normal;
                    Assert.That(Vector3.Angle(normal, Vector3.up), Is.EqualTo(30).Within(.1f));
                    Assert.That(normal.x, Is.GreaterThan(.49f), "下坡方向应与上表面法线的水平分量一致。");
                    Assert.That(result.ActualDeltaS, Is.EqualTo(speed * Dt).Within(.015f));
                }
                Assert.That(startY - _controller.transform.position.y,
                    Is.EqualTo((_follower.S - startS) * Mathf.Tan(30 * Mathf.Deg2Rad)).Within(.05f));
            }
        }

        [UnityTest]
        public IEnumerator DisabledOrZeroDistanceRetainsUnsnapBaselineAndLosesSupport()
        {
            var ramp = Ramp();
            yield return null;
            foreach (bool disabled in new[] { true, false })
            {
                Configure(!disabled, disabled ? .15f : 0);
                Settle(ramp);
                float before = _controller.transform.position.y;
                bool lostGround = false;
                for (int i = 0; i < 12; i++)
                {
                    var result = _motor.Move(new PathMotionRequest(.09f, -.002f), Dt);
                    lostGround |= !result.Grounded;
                }
                Assert.That(lostGround, Is.True, "关闭/零距离必须保留旧的离坡行为，作为正例对照。");
                Assert.That(_motor.GroundSupportCollider, Is.Null);
                Assert.That(before - _controller.transform.position.y, Is.LessThan(.08f));
            }
        }

        [UnityTest]
        public IEnumerator SnapBudgetIsPerWholeMoveNotPerInternalSubstep()
        {
            var ramp = Ramp();
            yield return null;
            Configure(distance: .02f);
            Settle(ramp);
            float before = _controller.transform.position.y;
            var move = _motor.Move(new PathMotionRequest(.4f, 0), Dt);
            Assert.That(before - _controller.transform.position.y, Is.LessThanOrEqualTo(.025f));
            Assert.That(move.Grounded, Is.False);
            Assert.That(_motor.GroundSupportCollider, Is.Null);
        }

        [UnityTest]
        public IEnumerator SnapAngleBelowRampAngleRejectsAdhesion()
        {
            var ramp = Ramp();
            yield return null;
            Configure(maxAngle: 20);
            Settle(ramp);
            for (int i = 0; i < 8; i++) _motor.Move(new PathMotionRequest(.09f, -.002f), Dt);
            Assert.That(_motor.GroundSupportCollider, Is.Null);
            Assert.That(_controller.transform.position.y - ExactStandY(ramp, _follower.S), Is.GreaterThan(.2f));
        }

        [UnityTest]
        public IEnumerator CarryDoesNotInvokeSlopeSnap()
        {
            var ramp = Ramp();
            yield return null;
            Settle(ramp);
            float before = _controller.transform.position.y;
            var carry = _motor.MoveCarry(new Vector3(.4f, 0, 0), Dt, ramp);
            Assert.That(carry.ActualDeltaY, Is.EqualTo(0).Within(.015f));
            Assert.That(_controller.transform.position.y, Is.EqualTo(before).Within(.015f));
            Assert.That(Physics.GetIgnoreCollision(_controller, ramp), Is.False);
        }

        [UnityTest]
        public IEnumerator InvalidatedSupportPairsTriggersAndLayersCannotSnap()
        {
            var ramp = Ramp();
            yield return null;
            for (int mode = 0; mode < 3; mode++)
            {
                Configure();
                ramp.isTrigger = false;
                ramp.gameObject.layer = 0;
                Physics.IgnoreCollision(_controller, ramp, false);
                Settle(ramp);
                bool originalLayerIgnore = Physics.GetIgnoreLayerCollision(_controller.gameObject.layer, 30);
                try
                {
                    if (mode == 0) ramp.isTrigger = true;
                    if (mode == 1) Physics.IgnoreCollision(_controller, ramp, true);
                    if (mode == 2)
                    {
                        ramp.gameObject.layer = 30;
                        Physics.IgnoreLayerCollision(_controller.gameObject.layer, 30, true);
                    }
                    Physics.SyncTransforms();
                    float before = _controller.transform.position.y;
                    var move = _motor.Move(new PathMotionRequest(.4f, 0), Dt);
                    Assert.That(move.ActualDeltaY, Is.EqualTo(0).Within(.015f), $"mode={mode}");
                    Assert.That(_controller.transform.position.y, Is.EqualTo(before).Within(.015f));
                    Assert.That(_motor.GroundSupportCollider, Is.Null);
                }
                finally
                {
                    ramp.isTrigger = false;
                    Physics.IgnoreCollision(_controller, ramp, false);
                    Physics.IgnoreLayerCollision(_controller.gameObject.layer, 30, originalLayerIgnore);
                    ramp.gameObject.layer = 0;
                }
            }
        }

        [UnityTest]
        public IEnumerator UphillIsUnchangedByGroundSnap()
        {
            var ramp = Ramp();
            yield return null;
            Vector3 baseline = default;
            foreach (bool enabled in new[] { false, true })
            {
                Configure(enabled);
                Settle(ramp, 8);
                for (int i = 0; i < 12; i++)
                    _motor.Move(new PathMotionRequest(-.09f, -.002f), Dt);
                if (!enabled) baseline = _controller.transform.position;
                else Assert.That(Vector3.Distance(baseline, _controller.transform.position), Is.LessThan(.015f));
            }
        }

        [UnityTest]
        public IEnumerator AscendingJumpIsNeverPulledBackToRamp()
        {
            var ramp = Ramp();
            yield return null;
            Settle(ramp);
            float before = _controller.transform.position.y;
            var jump = _motor.Move(new PathMotionRequest(.09f, .12f), Dt);
            Assert.That(jump.ActualDeltaY, Is.EqualTo(.12f).Within(.015f));
            Assert.That(jump.Grounded, Is.False);
            Assert.That(_motor.GroundSupportCollider, Is.Null);
            Assert.That(_controller.transform.position.y - before, Is.GreaterThan(.1f));
        }

        [UnityTest]
        public IEnumerator DownwardAirborneNearRampDoesNotAcquireSnap()
        {
            var ramp = Ramp();
            yield return null;
            SetFoot(5, ExactStandY(ramp, 5) + .10f);
            Assert.That(_controller.isGrounded, Is.False);
            float before = _controller.transform.position.y;
            var fall = _motor.Move(new PathMotionRequest(.09f, -.005f), Dt);
            Assert.That(fall.ActualDeltaY, Is.EqualTo(-.005f).Within(.01f));
            Assert.That(_controller.transform.position.y, Is.GreaterThan(before - .02f));
            Assert.That(_motor.GroundSupportCollider, Is.Null);
        }

        [UnityTest]
        public IEnumerator ExitingRampCannotSnapToDifferentLowerFlat()
        {
            var ramp = Ramp(length: 4, centerX: 6);
            Physics.SyncTransforms();
            // 右端顶点 x = center + halfLength*cos + halfThickness*sin。
            float endX = 6 + 2 * Mathf.Cos(30 * Mathf.Deg2Rad) + .1f * Mathf.Sin(30 * Mathf.Deg2Rad);
            float endTop = 3 - 2 * Mathf.Sin(30 * Mathf.Deg2Rad) + .1f * Mathf.Cos(30 * Mathf.Deg2Rad);
            var lower = Flat("LowerFlatBeyondRamp", endX + .3f, 15, endTop - .08f);
            yield return null;
            Settle(ramp, endX - .35f);
            float before = _controller.transform.position.y;
            // Leave more than the full capsule radius beyond the finite ramp. A merely
            // advanced center can still have legitimate support on its rounded trailing foot.
            var exit = _motor.Move(new PathMotionRequest(1.8f, 0), Dt);
            float localX = _controller.transform.position.x - _root.transform.position.x;
            string context = $"actualS={_follower.S}, localX={localX}, endX={endX}, " +
                $"footY={_controller.transform.position.y - _root.transform.position.y}, " +
                $"support={_motor.GroundSupportCollider}, actualDeltaS={exit.ActualDeltaS}";
            Assert.That(localX, Is.GreaterThan(endX + _controller.radius + .1f), context);
            Assert.That(_motor.GroundSupportCollider, Is.Not.SameAs(lower), context);
            Assert.That(_motor.GroundSupportCollider, Is.Null, context);
            Assert.That(exit.Grounded, Is.False, context);
            // 可以沿仍有支撑的坡走到边，但不应继续吸至另一个下层平面。
            Assert.That(_controller.transform.position.y, Is.GreaterThan(_root.transform.position.y + endTop - .03f));
            Assert.That(before - _controller.transform.position.y, Is.LessThan(.30f));
        }

        [UnityTest]
        public IEnumerator SixtyDegreeRampIsNotWalkableDespiteSixtyDegreeSnapLimit()
        {
            var ramp = Ramp(60);
            yield return null;
            Physics.SyncTransforms();
            SetFoot(8, ExactStandY(ramp, 8) + .05f);
            for (int i = 0; i < 12; i++) _motor.Move(new PathMotionRequest(0, -.01f), Dt);
            Assert.That(_motor.ProbeGround(), Is.False, "有效贴坡角度仍须受 CC.slopeLimit=45 限制。");
            Assert.That(_motor.GroundSupportCollider, Is.Null);
            float before = _controller.transform.position.y;
            var move = _motor.Move(new PathMotionRequest(.4f, -.002f), Dt);
            Assert.That(move.Grounded, Is.False);
            Assert.That(_motor.GroundSupportCollider, Is.Null);
            Assert.That(before - _controller.transform.position.y, Is.LessThan(.15f));
        }

        [UnityTest]
        public IEnumerator HorizontalOneWayEdgeCannotAttractPlayerToLowerLayer()
        {
            var upper = Flat("UpperOneWay", 0, 6, 3, true);
            var lower = Flat("LowerOneWay", 6.3f, 15, 2.9f, true);
            yield return null;
            SetFoot(5.6f, _root.transform.position.y + 3.04f);
            for (int i = 0; i < 8; i++) _motor.Move(new PathMotionRequest(0, -.01f), Dt);
            Assert.That(_motor.GroundSupportCollider, Is.SameAs(upper));
            float before = _controller.transform.position.y;
            var move = _motor.Move(new PathMotionRequest(1.2f, 0), Dt);
            Assert.That(move.ActualDeltaY, Is.EqualTo(0).Within(.015f));
            Assert.That(_controller.transform.position.y, Is.EqualTo(before).Within(.015f));
            Assert.That(_motor.GroundSupportCollider, Is.Not.SameAs(lower));
            Assert.That(move.Grounded, Is.False);
        }
    }
}
