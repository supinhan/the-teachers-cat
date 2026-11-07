using TeachersCat.Rendering;
using UnityEngine;

namespace TeachersCat.Gameplay
{
    /// <summary>
    /// 猫淋湿：头顶没有遮挡时湿度慢慢升到 1，到屋檐下慢慢降。湿度写进全局参数，HD2D/SpriteLit（_WetResponse 不为 0 的材质）压暗并画自发光的水光，
    /// 不依赖任何光源；另外按湿度从身上滴水。只有下雨的章节挂这个组件。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CatWetness : MonoBehaviour
    {
        [SerializeField, Min(.1f), Tooltip("淋透要多久（秒）")] private float _wetTime = 6;
        [SerializeField, Min(.1f), Tooltip("躲雨时干透要多久（秒）")] private float _dryTime = 25;
        [SerializeField, Tooltip("挡雨的碰撞层")] private LayerMask _roofMask = ~0;
        [SerializeField, Min(1), Tooltip("往上查多高有没有遮挡（米）")] private float _roofReach = 30;
        [SerializeField, Tooltip("滴水，可为空")] private ParticleSystem _drips;
        [SerializeField, Min(0), Tooltip("淋透时每秒滴几滴")] private float _dripRate = 7;

        private float _wet;

        /// <summary>湿度，0 到 1。</summary>
        public float Wet => _wet;
        /// <summary>头顶没有遮挡（在淋雨）。</summary>
        public bool Exposed { get; private set; } = true;

        private void Update()
        {
            bool exposed = Exposed = !Physics.Raycast(transform.position + Vector3.up * .9f, Vector3.up, _roofReach, _roofMask, QueryTriggerInteraction.Ignore);
            _wet = Mathf.MoveTowards(_wet, exposed ? 1 : 0, Time.deltaTime / (exposed ? _wetTime : _dryTime));
            Shader.SetGlobalFloat(ShaderIds.CatWet, _wet);
            if (!_drips) return;
            var emission = _drips.emission;
            emission.rateOverTime = _wet * _wet * _dripRate;
        }

        private void OnDisable() => Shader.SetGlobalFloat(ShaderIds.CatWet, 0);
    }
}
