using UnityEngine;

namespace TeachersCat.Rendering
{
    /// <summary>着色器属性 ID 的集中定义；业务代码不得直接使用属性名字符串。</summary>
    public static class ShaderIds
    {
        public static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        public static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public static readonly int Smoothness = Shader.PropertyToID("_Smoothness");

        // 暴雨与闪光（StormController）
        public static readonly int Storm = Shader.PropertyToID("_HD2D_Storm");
        public static readonly int CatWet = Shader.PropertyToID("_HD2D_CatWet");
        public static readonly int StormFlash = Shader.PropertyToID("_HD2D_StormFlash");
        public static readonly int StormHaze = Shader.PropertyToID("_HD2D_StormHaze");
        public static readonly int StormPlanes = Shader.PropertyToID("_HD2D_StormPlanes");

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

        // 局部光源烘焙（LocalLightBake）
        public static readonly int LocalLightAtlas = Shader.PropertyToID("_HD2D_LocalLightAtlas");
        public static readonly int LocalLightParams = Shader.PropertyToID("_HD2D_LocalLightParams");

        // 遮挡透视（SeeThroughFocus）
        public static readonly int SeeThroughHiddenMin = Shader.PropertyToID("_HD2D_SeeThroughHiddenMin");
        public static readonly int SeeThroughHiddenMax = Shader.PropertyToID("_HD2D_SeeThroughHiddenMax");
        public static readonly int SeeThroughVeilMin = Shader.PropertyToID("_HD2D_SeeThroughVeilMin");
        public static readonly int SeeThroughVeilMax = Shader.PropertyToID("_HD2D_SeeThroughVeilMax");
        public static readonly int SeeThroughVeilParams = Shader.PropertyToID("_HD2D_SeeThroughVeilParams");
        public static readonly int SeeThroughHouses = Shader.PropertyToID("_HD2D_SeeThroughHouses");
        public static readonly int SeeThroughActive = Shader.PropertyToID("_HD2D_SeeThroughActive");
        public static readonly int SeeThroughVeilActive = Shader.PropertyToID("_HD2D_SeeThroughVeilActive");
        public static readonly int SeeThroughOpeningCount = Shader.PropertyToID("_HD2D_SeeThroughOpeningCount");
        public static readonly int SeeThroughOpeningMin = Shader.PropertyToID("_HD2D_SeeThroughOpeningMin");
        public static readonly int SeeThroughOpeningMax = Shader.PropertyToID("_HD2D_SeeThroughOpeningMax");

        // 遮挡物图层（OccluderLayerFeature）
        public static readonly int OccluderColor = Shader.PropertyToID("_HD2D_OccluderColor");
        public static readonly int OccluderFront = Shader.PropertyToID("_HD2D_OccluderFront");
        public static readonly int OccluderDepth = Shader.PropertyToID("_HD2D_OccluderDepth");
        public static readonly int OccluderPeelDepth = Shader.PropertyToID("_HD2D_OccluderPeelDepth");
        public static readonly int OccluderPeelColor = Shader.PropertyToID("_HD2D_OccluderPeelColor");
        public static readonly int SeeThroughNearest = Shader.PropertyToID("_HD2D_SeeThroughNearest");
        public static readonly int OccluderOverPlayPlane = Shader.PropertyToID("_HD2D_OccluderOverPlayPlane");
        public static readonly int OccluderBlurSource = Shader.PropertyToID("_HD2D_OccluderBlurSource");
        public static readonly int OccluderBlurStep = Shader.PropertyToID("_HD2D_OccluderBlurStep");

        // 盒状面光（AreaLightField）
        public static readonly int AreaCount = Shader.PropertyToID("_HD2D_AreaCount");
        public static readonly int AreaTopReach = Shader.PropertyToID("_HD2D_AreaTopReach");
        public static readonly int AreaHalo = Shader.PropertyToID("_HD2D_AreaHalo");
        public static readonly int AreaWallFade = Shader.PropertyToID("_HD2D_AreaWallFade");
        public static readonly int AreaPool = Shader.PropertyToID("_HD2D_AreaPool");
        public static readonly int LightsSpritesOnly = Shader.PropertyToID("_HD2D_LightsSpritesOnly");
        public static readonly int AreaColor = Shader.PropertyToID("_HD2D_AreaColor");
        public static readonly int AreaMin = Shader.PropertyToID("_HD2D_AreaMin");
        public static readonly int AreaMax = Shader.PropertyToID("_HD2D_AreaMax");

        // 分层像素体积雾（VolumetricFog）
        public static readonly int FogParams = Shader.PropertyToID("_HD2D_FogParams");
        public static readonly int FogNoise = Shader.PropertyToID("_HD2D_FogNoise");
        public static readonly int FogWind = Shader.PropertyToID("_HD2D_FogWind");
        public static readonly int FogLitColor = Shader.PropertyToID("_HD2D_FogLitColor");
        public static readonly int FogShadowColor = Shader.PropertyToID("_HD2D_FogShadowColor");
        public static readonly int FogShaftAtlas = Shader.PropertyToID("_HD2D_FogShaftAtlas");
        public static readonly int FogShaftParams = Shader.PropertyToID("_HD2D_FogShaftParams");
        public static readonly int FogShaftSize = Shader.PropertyToID("_HD2D_FogShaftSize");
        public static readonly int FogDepthFade = Shader.PropertyToID("_HD2D_FogDepthFade");
        public static readonly int FogAtlas = Shader.PropertyToID("_HD2D_FogAtlas");
        public static readonly int FogAtlasSize = Shader.PropertyToID("_HD2D_FogAtlasSize");
        public static readonly int FogLayout = Shader.PropertyToID("_HD2D_FogLayout");
        public static readonly int FogSlices = Shader.PropertyToID("_HD2D_FogSlices");
        public static readonly int FogSliceBands = Shader.PropertyToID("_HD2D_FogSliceBands");
        public static readonly int FogToLight = Shader.PropertyToID("_HD2D_FogToLight");
    }
}
