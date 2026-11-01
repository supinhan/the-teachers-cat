using UnityEditor;
using UnityEngine;

namespace TeachersCat.Editor
{
    /// <summary>
    /// 像素贴图导入规则（规范 7.4），按目录自动应用：
    /// 场景贴图双线性 + 多级渐远（配合着色器的平滑像素采样：近处像素内部锐利，远处不闪烁）；
    /// 角色、特效、插画双线性、无多级渐远；界面贴图点过滤。均不压缩、不缩放到 2 的幂。
    /// </summary>
    public sealed class PixelTextureImportRules : AssetPostprocessor
    {
        private const string Root = "Assets/_Project/Art/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root)) return;
            var importer = (TextureImporter)assetImporter;
            string folder = assetPath.Substring(Root.Length);
            bool environment = folder.StartsWith("Environment/");
            bool ui = folder.StartsWith("UI/");

            importer.filterMode = ui ? FilterMode.Point : FilterMode.Bilinear;
            importer.mipmapEnabled = environment;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            if (!environment) importer.alphaIsTransparency = true;   // 双线性混合时透明像素不带出黑边
        }
    }
}
