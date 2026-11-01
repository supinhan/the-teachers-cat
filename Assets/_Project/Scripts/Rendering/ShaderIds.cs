using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>着色器属性 ID 的集中定义；业务代码不得直接使用属性名字符串。</summary>
    public static class ShaderIds
    {
        public static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        public static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public static readonly int Smoothness = Shader.PropertyToID("_Smoothness");

        // 天空与地平线（SkyController）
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
        public static readonly int PixelRows = Shader.PropertyToID("_PixelRows");

        // 静态像素阴影（StaticShadowBake）
        public static readonly int StaticShadowAtlas = Shader.PropertyToID("_HD2D_StaticShadowAtlas");
        public static readonly int StaticShadowParams = Shader.PropertyToID("_HD2D_StaticShadowParams");
        public static readonly int ShadowColor = Shader.PropertyToID("_HD2D_ShadowColor");

        // 分层像素体积雾（VolumetricFog）
        public static readonly int FogParams = Shader.PropertyToID("_HD2D_FogParams");
        public static readonly int FogNoise = Shader.PropertyToID("_HD2D_FogNoise");
        public static readonly int FogWind = Shader.PropertyToID("_HD2D_FogWind");
        public static readonly int FogLitColor = Shader.PropertyToID("_HD2D_FogLitColor");
        public static readonly int FogShadowColor = Shader.PropertyToID("_HD2D_FogShadowColor");
        public static readonly int FogShaftAtlas = Shader.PropertyToID("_HD2D_FogShaftAtlas");
        public static readonly int FogShaftParams = Shader.PropertyToID("_HD2D_FogShaftParams");
        public static readonly int FogShaftSize = Shader.PropertyToID("_HD2D_FogShaftSize");
        public static readonly int FogAtlas = Shader.PropertyToID("_HD2D_FogAtlas");
        public static readonly int FogAtlasSize = Shader.PropertyToID("_HD2D_FogAtlasSize");
        public static readonly int FogLayout = Shader.PropertyToID("_HD2D_FogLayout");
        public static readonly int FogSlices = Shader.PropertyToID("_HD2D_FogSlices");
        public static readonly int FogSliceBands = Shader.PropertyToID("_HD2D_FogSliceBands");
        public static readonly int FogToLight = Shader.PropertyToID("_HD2D_FogToLight");
    }
}
