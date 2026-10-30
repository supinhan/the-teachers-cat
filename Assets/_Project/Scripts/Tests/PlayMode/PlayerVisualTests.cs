using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TeachersCat.Gameplay;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Tests
{
    /// <summary>验证显示只控制 UV 朝向，不覆盖由美术动画负责的节点旋转。</summary>
    public sealed class PlayerVisualTests
    {
        private GameObject _root;
        private Transform _billboard;
        private Transform _spin;
        private PlayerVisual _visual;
        private Material _sourceMaterial;
        private Texture2D _texture;
        private Quaternion _base;

        [TearDown]
        public void TearDown()
        {
            if (_root) Object.DestroyImmediate(_root);
            if (_sourceMaterial) Object.DestroyImmediate(_sourceMaterial);
            if (_texture) Object.DestroyImmediate(_texture);
        }

        private void CreateVisual()
        {
            _root = new GameObject("PlayerVisualTestRoot");
            _root.SetActive(false);
            _root.AddComponent<CharacterController>();
            _root.transform.rotation = Quaternion.Euler(0, 27, 0);
            _billboard = new GameObject("BillboardRoot").transform;
            _billboard.SetParent(_root.transform, false);
            _billboard.localRotation = Quaternion.Euler(8, 19, 0);
            _billboard.gameObject.AddComponent<SpriteBillboard>().enabled = false;
            _spin = new GameObject("SpinRoot").transform;
            _spin.SetParent(_billboard, false);
            _base = Quaternion.Euler(0, 0, 13);
            _spin.localRotation = _base;
            var sprite = new GameObject("Sprite");
            sprite.transform.SetParent(_spin, false);
            var renderer = sprite.AddComponent<MeshRenderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            Assert.That(shader, Is.Not.Null, "[PlayerVisualTests] 试验环境必须提供 URP Unlit 着色器。");
            _sourceMaterial = new Material(shader);
            _texture = new Texture2D(2, 2);
            _sourceMaterial.SetTexture("_BaseMap", _texture);
            renderer.sharedMaterial = _sourceMaterial;
            _visual = sprite.AddComponent<PlayerVisual>();
            SetField("_spriteRenderer", renderer);
            _root.SetActive(true);
        }

        private void SetField(string name, object value) => typeof(PlayerVisual)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_visual, value);

        private static PlayerRenderSnapshot Snapshot(JumpPhase phase, float elapsed, float duration = 1,
            bool grounded = false, bool jumping = true) =>
            new PlayerRenderSnapshot(1, grounded, jumping, 0, 1, phase, elapsed, duration);

        private static void SameRotation(Quaternion actual, Quaternion expected)
        {
            Assert.That(Quaternion.Angle(actual, expected), Is.LessThan(.01f),
                "[PlayerVisualTests] 节点局部旋转与预期不符。");
        }

        private GameObject CreateEffect(string fieldName)
        {
            var effect = new GameObject(fieldName);
            effect.transform.SetParent(_root.transform, false);
            effect.SetActive(false);
            SetField(fieldName, effect);
            return effect;
        }

        private void SetVisualActive(bool active, bool disableRoot)
        {
            if (disableRoot) _root.SetActive(active);
            else _visual.enabled = active;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DisabledSnapshotCachesLatestFactsAndReenableDoesNotReplayEvents(bool disableRoot)
        {
            CreateVisual();
            var presented = new List<PlayerPresentationEvent>();
            _visual.Presented += presented.Add;
            Assert.That(_visual.HasSnapshot, Is.False);
            _visual.Render(Snapshot(JumpPhase.B, .25f));
            var material = _visual.GetComponent<MeshRenderer>().material;
            Assert.That(material.GetTextureScale("_BaseMap").x, Is.EqualTo(-1));
            _visual.ReceiveEvent(new PlayerPresentationEvent(1, 10, PlayerPresentationEventKind.JumpStarted));
            Assert.That(presented.Count, Is.EqualTo(1));
            presented.Clear();

            SetVisualActive(false, disableRoot);
            _visual.Render(new PlayerRenderSnapshot(1, true, false, 0, 11, JumpPhase.None, 0, 0));
            var latest = new PlayerRenderSnapshot(-1, false, false, -3, 12, JumpPhase.None, 0, 0,
                dashActive: true, dashAirborne: true, dashElapsed: .2f, dashRemaining: .3f,
                idleStretchActive: true, idleElapsed: 4, idleStretchActionId: 77);
            _visual.Render(latest);
            Assert.That(_visual.HasSnapshot, Is.True);
            Assert.That(_visual.CurrentSnapshot, Is.EqualTo(latest), "禁用时仍缓存最后一次完整快照。");
            Assert.That(material.GetTextureScale("_BaseMap").x, Is.EqualTo(-1), "禁用时不得应用新朝向。");
            _visual.ReceiveEvent(new PlayerPresentationEvent(2, 11, PlayerPresentationEventKind.Landed));
            _visual.ReceiveEvent(new PlayerPresentationEvent(4, 12, PlayerPresentationEventKind.DashStarted));
            _visual.ReceiveEvent(new PlayerPresentationEvent(3, 11, PlayerPresentationEventKind.WallRefreshed));
            Assert.That(presented, Is.Empty);

            SetVisualActive(true, disableRoot);
            Assert.That(_visual.CurrentSnapshot, Is.EqualTo(latest));
            Assert.That(material.GetTextureScale("_BaseMap").x, Is.EqualTo(1), "启用即恢复最新朝向，不必再 Render。");
            Assert.That(presented, Is.Empty, "启用不得重播禁用期间的历史事件。");
            _visual.ReceiveEvent(new PlayerPresentationEvent(4, 12, PlayerPresentationEventKind.DashStarted));
            _visual.ReceiveEvent(new PlayerPresentationEvent(3, 11, PlayerPresentationEventKind.WallRefreshed));
            Assert.That(presented, Is.Empty, "禁用期间也必须推进事件序列高水位。");
            _visual.ReceiveEvent(new PlayerPresentationEvent(5, 12, PlayerPresentationEventKind.DashEnded));
            Assert.That(presented.Count, Is.EqualTo(1));
            Assert.That(presented[0].Sequence, Is.EqualTo(5));
            Assert.That(presented[0].Kind, Is.EqualTo(PlayerPresentationEventKind.DashEnded));
        }

        [Test]
        public void MultipleEventsInSameFramePreserveOrderAndDeduplicateBySequenceNotActionId()
        {
            CreateVisual();
            var presented = new List<PlayerPresentationEvent>();
            _visual.Presented += presented.Add;
            var kinds = new[]
            {
                PlayerPresentationEventKind.JumpStarted,
                PlayerPresentationEventKind.WallJumpStarted,
                PlayerPresentationEventKind.WallRefreshed,
                PlayerPresentationEventKind.Landed,
                PlayerPresentationEventKind.DashStarted,
                PlayerPresentationEventKind.DashEnded,
                PlayerPresentationEventKind.IdleStretchStarted
            };

            // 无 yield：所有事件在同一帧到达，同一 action 的不同事件仍须独立呈现。
            for (var i = 0; i < kinds.Length; i++)
            {
                var item = new PlayerPresentationEvent(i + 1, 42, kinds[i]);
                _visual.ReceiveEvent(item);
                _visual.ReceiveEvent(item);
            }
            _visual.ReceiveEvent(new PlayerPresentationEvent(2, 999, PlayerPresentationEventKind.JumpStarted));
            _visual.ReceiveEvent(new PlayerPresentationEvent(7, 999, PlayerPresentationEventKind.Landed));

            Assert.That(presented.Count, Is.EqualTo(kinds.Length));
            for (var i = 0; i < kinds.Length; i++)
            {
                Assert.That(presented[i].Sequence, Is.EqualTo(i + 1));
                Assert.That(presented[i].ActionId, Is.EqualTo(42));
                Assert.That(presented[i].Kind, Is.EqualTo(kinds[i]));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PersistentEffectsFollowSnapshotAndRebuildLatestStateOnEnable(bool disableRoot)
        {
            CreateVisual();
            var dash = CreateEffect("_dashEffect");
            var blocked = CreateEffect("_dashBlockedEffect");
            var idle = CreateEffect("_idleStretchEffect");
            var all = new PlayerRenderSnapshot(1, false, false, 0, 1, JumpPhase.None, 0, 0,
                dashActive: true, dashBlocked: true, idleStretchActive: true,
                idleElapsed: 3, idleStretchActionId: 8);
            _visual.Render(all);
            Assert.That(dash.activeSelf, Is.True);
            Assert.That(blocked.activeSelf, Is.True);
            Assert.That(idle.activeSelf, Is.True);

            SetVisualActive(false, disableRoot);
            Assert.That(dash.activeSelf, Is.False, "OnDisable 必须关闭 dash 占位对象本身。");
            Assert.That(blocked.activeSelf, Is.False);
            Assert.That(idle.activeSelf, Is.False);
            SetVisualActive(true, disableRoot);
            Assert.That(dash.activeSelf, Is.True, "OnEnable 应从缓存恢复持续效果。");
            Assert.That(blocked.activeSelf, Is.True);
            Assert.That(idle.activeSelf, Is.True);

            SetVisualActive(false, disableRoot);
            var latest = new PlayerRenderSnapshot(-1, true, false, 0, 2, JumpPhase.None, 0, 0,
                dashActive: false, dashBlocked: true, idleStretchActive: false, idleElapsed: 0);
            _visual.Render(latest);
            Assert.That(dash.activeSelf, Is.False);
            Assert.That(blocked.activeSelf, Is.False, "禁用时 Render 仅缓存，不激活效果。");
            Assert.That(idle.activeSelf, Is.False);
            SetVisualActive(true, disableRoot);
            Assert.That(dash.activeSelf, Is.False);
            Assert.That(blocked.activeSelf, Is.True, "按最新 snapshot 的独立 bool 恢复，而不是旧状态。");
            Assert.That(idle.activeSelf, Is.False);

            _visual.Render(new PlayerRenderSnapshot(1, true, false, 0, 3, JumpPhase.None, 0, 0,
                idleStretchActive: true, idleElapsed: 5, idleStretchActionId: 9));
            Assert.That(dash.activeSelf, Is.False);
            Assert.That(blocked.activeSelf, Is.False);
            Assert.That(idle.activeSelf, Is.True);
            _visual.Render(Snapshot(JumpPhase.None, 0, grounded: true, jumping: false));
            Assert.That(dash.activeSelf, Is.False);
            Assert.That(blocked.activeSelf, Is.False);
            Assert.That(idle.activeSelf, Is.False);
        }

        [Test]
        public void SnapshotAndEnableRebuildNeverChangeRootTransformOrArtRotation()
        {
            CreateVisual();
            _root.transform.position = new Vector3(3, 5, -7);
            _root.transform.localScale = new Vector3(2, 3, 4);
            var position = _root.transform.position;
            var scale = _root.transform.localScale;
            var rootRotation = _root.transform.rotation;
            var billboardRotation = _billboard.localRotation;
            var spinRotation = _spin.localRotation;
            var active = new PlayerRenderSnapshot(-1, false, true, -5, 22, JumpPhase.B, .8f, 1,
                wallJumpArmed: true, dashActive: true, dashAirborne: true, dashFall: true,
                dashBlocked: true, idleStretchActive: true, idleElapsed: 4, idleStretchActionId: 23);
            _visual.Render(active);
            AssertRootAndArtUnchanged();
            _visual.enabled = false;
            _visual.Render(Snapshot(JumpPhase.None, 0, grounded: true, jumping: false));
            AssertRootAndArtUnchanged();
            _visual.enabled = true;
            AssertRootAndArtUnchanged();
            _visual.Render(active);
            AssertRootAndArtUnchanged();

            void AssertRootAndArtUnchanged()
            {
                Assert.That(_root.transform.position, Is.EqualTo(position));
                Assert.That(_root.transform.localScale, Is.EqualTo(scale));
                SameRotation(_root.transform.rotation, rootRotation);
                SameRotation(_billboard.localRotation, billboardRotation);
                SameRotation(_spin.localRotation, spinRotation);
            }
        }

        [Test]
        public void BJumpPreservesArtRotationAtEveryProgress()
        {
            CreateVisual();
            var rootRotation = _root.transform.rotation;
            var billboardRotation = _billboard.localRotation;
            _visual.Render(Snapshot(JumpPhase.B, .25f));
            SameRotation(_spin.localRotation, _base);
            _visual.Render(Snapshot(JumpPhase.B, .5f));
            SameRotation(_spin.localRotation, _base);
            _visual.Render(Snapshot(JumpPhase.B, 1));
            SameRotation(_spin.localRotation, _base);
            _visual.Render(Snapshot(JumpPhase.B, 2));
            SameRotation(_spin.localRotation, _base);
            _visual.Render(Snapshot(JumpPhase.B, -1));
            SameRotation(_spin.localRotation, _base);
            SameRotation(_root.transform.rotation, rootRotation);
            SameRotation(_billboard.localRotation, billboardRotation);
        }

        [Test]
        public void LandingInterruptionAndDisableDoNotResetAnimationRotation()
        {
            CreateVisual();
            // 模拟动画在初始化后写入旋转，显示层不得在落地或禁用时覆盖它。
            _base = Quaternion.Euler(0, 0, 123);
            _spin.localRotation = _base;
            _visual.Render(Snapshot(JumpPhase.B, .25f));
            _visual.Render(Snapshot(JumpPhase.None, 0, grounded: true, jumping: false));
            SameRotation(_spin.localRotation, _base);
            _visual.Render(Snapshot(JumpPhase.B, .25f));
            _visual.Render(Snapshot(JumpPhase.A, .25f));
            SameRotation(_spin.localRotation, _base);
            _visual.Render(Snapshot(JumpPhase.B, .25f));
            _visual.enabled = false;
            SameRotation(_spin.localRotation, _base);
            _visual.enabled = true;
            _visual.Render(Snapshot(JumpPhase.B, .5f));
            SameRotation(_spin.localRotation, _base);
            _visual.Render(Snapshot(JumpPhase.B, .5f, 0));
            SameRotation(_spin.localRotation, _base);
        }

        [Test]
        public void FacingStillChangesUvWithoutRotatingArt()
        {
            CreateVisual();
            _visual.Render(new PlayerRenderSnapshot(-1, false, true, 0, 1, JumpPhase.B, .25f, 1));
            var material = _visual.GetComponent<MeshRenderer>().material;
            Assert.That(material.GetTextureScale("_BaseMap").x, Is.EqualTo(1));
            _visual.Render(Snapshot(JumpPhase.B, .5f));
            Assert.That(material.GetTextureScale("_BaseMap").x, Is.EqualTo(-1));
            SameRotation(_spin.localRotation, _base);
        }
    }
}
