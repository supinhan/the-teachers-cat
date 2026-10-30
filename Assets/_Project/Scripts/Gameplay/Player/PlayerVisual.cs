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

        /// <summary>快照只驱动 UV 朝向；B 跳旋转由美术动画负责，代码不写入或复位节点旋转。</summary>
        public void Render(in PlayerRenderSnapshot snapshot)
        {
            if (!isActiveAndEnabled) return;
            SetFacing(snapshot.Facing);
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
