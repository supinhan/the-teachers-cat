// 盒状面光（AreaLightField）：贴合能踩的方块的轴对齐盒子，盒子里的表面整面被照亮，边缘很快淡出，不照到盒子外面。
// 朝上的面用顶面亮度，竖直的面用墙面亮度，朝下的面不亮。没有 AreaLightField 的场景数量为 0，不做任何计算。
#ifndef HD2D_AREA_LIGHTS_INCLUDED
#define HD2D_AREA_LIGHTS_INCLUDED

#define HD2D_MAX_AREA_LIGHTS 64

float _HD2D_AreaCount;
float4 _HD2D_AreaColor;
float4 _HD2D_AreaMin[HD2D_MAX_AREA_LIGHTS];   // xyz 盒子最小角，w 顶面亮度
float4 _HD2D_AreaMax[HD2D_MAX_AREA_LIGHTS];   // xyz 盒子最大角，w 墙面亮度

half3 AreaLighting(float3 positionWS, float3 normalWS)
{
    const float soft = .08;
    float strength = 0;
    int count = (int)_HD2D_AreaCount;
    for (int i = 0; i < count; i++)
    {
        float3 outside = max(_HD2D_AreaMin[i].xyz - positionWS, positionWS - _HD2D_AreaMax[i].xyz);
        float distance = max(outside.x, max(outside.y, outside.z));
        if (distance >= soft) continue;
        float edge = saturate(1 - distance / soft);
        float level = lerp(_HD2D_AreaMax[i].w, _HD2D_AreaMin[i].w, saturate(normalWS.y));
        // 几个盒子重叠时取最亮的，不叠加，接缝处不会更亮
        strength = max(strength, edge * level * saturate(normalWS.y + 1));
    }
    return _HD2D_AreaColor.rgb * strength;
}

#endif
