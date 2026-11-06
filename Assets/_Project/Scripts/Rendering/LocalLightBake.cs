using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>
    /// 局部光源（点光源、聚光灯）的烘焙结果：按美术像素（1/32 米）烘焙到环境表面的光照图集，设为全局着色参数。
    /// 启用后 HD2D/EnvLit 用图集里的光，不再逐像素计算这些实时光源，实时光源只照猫等精灵（HD2D/SpriteLit）。
    /// 网格第三套 UV 为图集纹素坐标；没有第三套 UV 的网格读到图集左下角的"未烘焙"纹素（透明度 0），仍按实时光源计算。
    /// 图集由编辑器菜单 Tools/TeachersCat/Bake Local Lights 生成（LocalLightBaker），光源或几何改变后须重新烘焙。
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(-100)]
    public sealed class LocalLightBake : MonoBehaviour
    {
        [Tooltip("烘焙图集（RGB 为局部光源的入射光，A 为 1 表示已烘焙）")]
        [SerializeField] private Texture2D _atlas;

        public Texture2D Atlas
        {
            get => _atlas;
            set { _atlas = value; Apply(); }
        }

        private void OnEnable() => Apply();

        private void OnValidate() => Apply();

        private void OnDisable()
        {
            Shader.SetGlobalVector(ShaderIds.LocalLightParams, Vector4.zero);
        }

        private void Apply()
        {
            if (!isActiveAndEnabled) return;
            Shader.SetGlobalTexture(ShaderIds.LocalLightAtlas, _atlas ? _atlas : Texture2D.blackTexture);
            Shader.SetGlobalVector(ShaderIds.LocalLightParams, new Vector4(_atlas ? 1 : 0, 0, 0, 0));
        }
    }
}
