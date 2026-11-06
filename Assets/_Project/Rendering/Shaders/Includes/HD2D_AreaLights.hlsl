// 盒状面光（AreaLightField）：贴合能踩的方块的轴对齐盒子，盒子里的表面整面被照亮，边缘很快淡出，不照到盒子外面。
// 朝上的面用顶面亮度，竖直的面用墙面亮度，朝下的面不亮。没有 AreaLightField 的场景数量为 0，不做任何计算。
// 第 2 章的平台比盒子深：朝上的面在盒子后面还能多照 _HD2D_AreaTopReach 米，墙不会被照到。
// _HD2D_AreaHalo 大于 0 时，有墙面亮度的盒子后面的墙（朝镜头的面）上有一圈光晕：从盒子顶面往上渐隐，宽度盖满整个盒子，按美术像素成格。
// _HD2D_AreaWallFade 大于 0 时，竖直的面从盒子顶面往下这么多米从墙面亮度渐暗到打底亮度（第 1 章提示光照在墙上就是这样）。
// _HD2D_AreaPool 大于 0 时，低处悬空的盒子下方的地面上有一片光（第 1 章的 UnderCues）。
#ifndef HD2D_AREA_LIGHTS_INCLUDED
#define HD2D_AREA_LIGHTS_INCLUDED

#define HD2D_MAX_AREA_LIGHTS 64

float _HD2D_AreaCount;
float4 _HD2D_AreaColor;
float4 _HD2D_AreaMin[HD2D_MAX_AREA_LIGHTS];   // xyz 盒子最小角，w 顶面亮度
float4 _HD2D_AreaMax[HD2D_MAX_AREA_LIGHTS];   // xyz 盒子最大角，w 墙面亮度
float _HD2D_AreaTopReach;
float _HD2D_AreaHalo;
float _HD2D_AreaWallFade;
float _HD2D_AreaPool;

#define HD2D_HALO_DEPTH 1.5    // 盒子后面多远以内的墙有光晕（米）
#define HD2D_HALO_HEIGHT 1.2   // 光晕往上多高（米）：第 1 章墙上的光到平台上方约 1 米就没了
#define HD2D_HALO_SIDE 0.6     // 光晕从盒子两端往外多远（米）
#define HD2D_WALL_BASE 0.5     // 竖直的面渐暗到的打底亮度，与第 1 章的墙面亮度相同
#define HD2D_POOL_REACH 4.5    // 盒子底面离地多高以内下方有光（米）
#define HD2D_POOL_DEPTH 1.3    // 地面的光前后多宽（米）
#define HD2D_POOL_LANE 1.05    // 路中线在盒子后沿前这么远（米）
#define HD2D_HALO_INSET 0.3    // 光晕从盒子两端往里这么远开始渐隐（米）

half3 AreaLighting(float3 positionWS, float3 normalWS)
{
    const float soft = .08;
    float strength = 0;
    int count = (int)_HD2D_AreaCount;
    float3 topReach = float3(0, 0, normalWS.y > 0.5 ? _HD2D_AreaTopReach : 0.0);
    bool halo = _HD2D_AreaHalo > 0.0 && normalWS.z < -0.5;
    float2 pixel = floor(positionWS.xy * 32.0) / 32.0;
    bool pool = _HD2D_AreaPool > 0.0 && normalWS.y > 0.5 && positionWS.y < 0.2;
    for (int i = 0; i < count; i++)
    {
        if (halo && _HD2D_AreaMax[i].w > 0.0)
        {
            float behind = positionWS.z - _HD2D_AreaMax[i].z;
            float up = (pixel.y - _HD2D_AreaMax[i].y) / HD2D_HALO_HEIGHT;
            if (behind > -0.01 && behind < HD2D_HALO_DEPTH && up > -0.05)
            {
                float centerX = (_HD2D_AreaMin[i].x + _HD2D_AreaMax[i].x) * 0.5;
                float halfWidth = (_HD2D_AreaMax[i].x - _HD2D_AreaMin[i].x) * 0.5;
                float side = max(0.0, abs(pixel.x - centerX) - max(0.0, halfWidth - HD2D_HALO_INSET)) / HD2D_HALO_SIDE;
                float glow = saturate(1.0 - sqrt(side * side + max(up, 0.0) * max(up, 0.0)));
                strength = max(strength, _HD2D_AreaHalo * glow * glow);
            }
        }
        if (pool && _HD2D_AreaMax[i].w > 0.0 && _HD2D_AreaMin[i].y > 0.1 && _HD2D_AreaMin[i].y < HD2D_POOL_REACH)
        {
            float2 ground = floor(positionWS.xz * 32.0) / 32.0;
            float centerX = (_HD2D_AreaMin[i].x + _HD2D_AreaMax[i].x) * 0.5;
            float halfWidth = (_HD2D_AreaMax[i].x - _HD2D_AreaMin[i].x) * 0.5;
            float side = max(0.0, abs(ground.x - centerX) - max(0.0, halfWidth - HD2D_HALO_INSET)) / HD2D_HALO_SIDE;
            float depth = abs(ground.y - (_HD2D_AreaMax[i].z - HD2D_POOL_LANE)) / HD2D_POOL_DEPTH;
            float glow = saturate(1.0 - sqrt(side * side + depth * depth));
            strength = max(strength, _HD2D_AreaPool * glow * glow);
        }
        float3 outside = max(_HD2D_AreaMin[i].xyz - positionWS, positionWS - _HD2D_AreaMax[i].xyz - topReach);
        float distance = max(outside.x, max(outside.y, outside.z));
        if (distance >= soft) continue;
        float edge = saturate(1 - distance / soft);
        float wall = _HD2D_AreaMax[i].w;
        if (_HD2D_AreaWallFade > 0.0) wall = lerp(min(wall, HD2D_WALL_BASE), wall, saturate(1.0 - (_HD2D_AreaMax[i].y - pixel.y) / _HD2D_AreaWallFade));
        float level = lerp(wall, _HD2D_AreaMin[i].w, saturate(normalWS.y));
        // 几个盒子重叠时取最亮的，不叠加，接缝处不会更亮
        strength = max(strength, edge * level * saturate(normalWS.y + 1));
    }
    return _HD2D_AreaColor.rgb * strength;
}

#endif
