using UnityEngine;

namespace TeachersCat.Sandbox
{
    /// <summary>第四章美术试验的着色参数 ID；效果定稿后并入 TeachersCat.Rendering.ShaderIds。</summary>
    public static class Ch04ArtShaderIds
    {
        public static readonly int SunDir = Shader.PropertyToID("_HD2D_SunDir");
        public static readonly int SkyZenith = Shader.PropertyToID("_HD2D_SkyZenith");
        public static readonly int SkyHorizon = Shader.PropertyToID("_HD2D_SkyHorizon");
        public static readonly int SkyAbyss = Shader.PropertyToID("_HD2D_SkyAbyss");
        public static readonly int SunColor = Shader.PropertyToID("_HD2D_SunColor");
        public static readonly int SunGlow = Shader.PropertyToID("_HD2D_SunGlow");
        public static readonly int SkyParams = Shader.PropertyToID("_HD2D_SkyParams");

        // HD2D/Sky 材质属性
        public static readonly int CloudCoverage = Shader.PropertyToID("_CloudCoverage");
        public static readonly int CirrusAmount = Shader.PropertyToID("_CirrusAmount");
        public static readonly int CloudScale = Shader.PropertyToID("_CloudScale");
        public static readonly int CloudSpeed = Shader.PropertyToID("_CloudSpeed");
    }
}
