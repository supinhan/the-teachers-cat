using System;
using TeachersCat.Core;
using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 玩家精灵表现：按 PPU 设置面片尺寸，左右翻转通过 UV 实现（负缩放会使法线反向、光照变暗）。
    /// 翻转使用材质实例（Renderer.material），该物体因此不参与 SRP Batcher 合批。
    /// </summary>
    public class PlayerVisual : MonoBehaviour
    {
        [SerializeField] private Renderer _spriteRenderer;
        [SerializeField, Min(1)] private int _ppu = 32;
        [Tooltip("原图朝左时勾选")]
        [SerializeField] private bool _artFacesLeft = true;

        [Header("可选持续效果根（美术替换点，不得绑定角色或碰撞根）")]
        [SerializeField] private GameObject _dashEffect;
        [SerializeField] private GameObject _dashBlockedEffect;
        [SerializeField] private GameObject _idleStretchEffect;
        public PlayerRenderSnapshot CurrentSnapshot { get; private set; }
        public bool HasSnapshot { get; private set; }
        public event Action<PlayerPresentationEvent> Presented;
        private long _lastEventSequence;

        private Material _material;
        private int _facing;

        private void Awake()
        {
            if (!_spriteRenderer) { enabled = false; return; }
            _material = _spriteRenderer.material;
            var texture = _material.GetTexture(ShaderIds.BaseMap);
            if (!texture) return;

            var size = new Vector3(texture.width / (float)_ppu, texture.height / (float)_ppu, 1);
            _spriteRenderer.transform.localScale = size;
            _spriteRenderer.transform.localPosition = new Vector3(0, size.y / 2, 0);
        }

        /// <summary>快照驱动朝向与持续效果；B 跳/伸懒腰姿态由美术动画负责，不写入或复位节点旋转。</summary>
        public void Render(in PlayerRenderSnapshot snapshot)
        {
            CurrentSnapshot = snapshot;
            HasSnapshot = true;
            if (!isActiveAndEnabled) return;
            ApplySnapshot();
        }

        private void ApplySnapshot()
        {
            SetFacing(CurrentSnapshot.Facing);
            SetEffect(_dashEffect, CurrentSnapshot.DashActive);
            // 阻挡是本步事实；短冲刚到期的最后一步仍可显示阻挡，不依赖 Active。
            SetEffect(_dashBlockedEffect, CurrentSnapshot.DashBlocked);
            SetEffect(_idleStretchEffect, CurrentSnapshot.IdleStretchActive);
        }
        private void SetEffect(GameObject effect, bool active)
        {
            // 防止错误绑定禁用角色本身；效果只接受独立子树。
            if (!effect || transform.IsChildOf(effect.transform)) return;
            if (effect.activeSelf != active) effect.SetActive(active);
        }
        private void Start()
        {
            // 精灵面片画在物理步之间的插值位置上，碰撞根不动
            var interpolation = GetComponentInParent<FixedStepInterpolation>();
            if (interpolation && _spriteRenderer) interpolation.SetTarget(_spriteRenderer.transform);
        }

        private void OnEnable()
        {
            if (HasSnapshot) ApplySnapshot();
        }
        private void OnDisable()
        {
            SetEffect(_dashEffect, false);
            SetEffect(_dashBlockedEffect, false);
            SetEffect(_idleStretchEffect, false);
        }
        /// <summary>事件同步消费，不积压禁用期间的音效/触发器；持续状态只从快照恢复。</summary>
        public void ReceiveEvent(in PlayerPresentationEvent message)
        {
            if (message.Sequence <= _lastEventSequence) return;
            _lastEventSequence = message.Sequence;
            if (isActiveAndEnabled) Presented?.Invoke(message);
        }

        private void OnDestroy()
        {
            if (_material) Destroy(_material);
        }

        /// <summary>1 为屏幕右，-1 为屏幕左。</summary>
        public void SetFacing(int facing)
        {
            if (!_material || facing == _facing) return;
            _facing = facing;
            bool flip = (facing > 0) == _artFacesLeft;
            _material.SetTextureScale(ShaderIds.BaseMap, new Vector2(flip ? -1 : 1, 1));
            _material.SetTextureOffset(ShaderIds.BaseMap, new Vector2(flip ? 1 : 0, 0));
        }
    }
}
