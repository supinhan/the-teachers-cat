using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 让会动的物体（猫的精灵等）在静态影子中整体变暗：每帧从物体中心朝光源发一条射线，被静态几何挡住即使用场景的影子色。
    /// 颜色通过 MaterialPropertyBlock 设置 _BaseColor，该渲染器因此不参与 SRP Batcher 合批。
    /// </summary>
    public sealed class StaticShadowProbe : MonoBehaviour
    {
        [SerializeField] private Renderer _renderer;
        [SerializeField] private StaticShadowBake _bake;
        [SerializeField, Min(1f)] private float _maxDistance = 200f;

        private readonly RaycastHit[] _hits = new RaycastHit[8];
        private MaterialPropertyBlock _block;
        private bool _inShadow;
        private bool _applied;
        private Color _appliedColor;

        public bool InShadow => _inShadow;

        private void Awake() => _block = new MaterialPropertyBlock();

        private void LateUpdate()
        {
            if (!_renderer || !_bake) return;
            Vector3 origin = _renderer.bounds.center;
            Vector3 toLight = _bake.CurrentToLight;
            int count = Physics.RaycastNonAlloc(origin, toLight, _hits, _maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool shadow = false;
            for (int i = 0; i < count && !shadow; i++)
                shadow = IsStatic(_hits[i].collider);
            Color color = shadow ? _bake.ShadowColor : Color.white;
            if (shadow == _inShadow && _applied && color == _appliedColor) return;
            _inShadow = shadow;
            _applied = true;
            _appliedColor = color;
            _renderer.GetPropertyBlock(_block);
            _block.SetColor(ShaderIds.BaseColor, color);
            _renderer.SetPropertyBlock(_block);
        }

        // 角色自身、移动平台等带刚体或角色控制器的碰撞体不算遮挡
        private static bool IsStatic(Collider collider) =>
            collider && !collider.attachedRigidbody && collider is not CharacterController;
    }
}
