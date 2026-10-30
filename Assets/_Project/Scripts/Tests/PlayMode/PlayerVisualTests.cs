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
