// 遮挡透视，全局参数由 SeeThroughFocus（挂在猫上）设置；未设置（全为 0）时不生效。
// - 猫可穿过的房屋：猫（或老师、NPC）进入某栋后（最多同时 4 栋），该栋正面墙（HD2D/Graybox 勾选 See Through）最下面一排以上的部分在主场景与深度图里整片剔除，
//   改由 OccluderLayerFeature 以 "HD2DSeeThrough" 通道按不透明度半透明画回画面；该通道连同不透的最下面一排把整面正面墙在模板写入标记 1。
//   侧墙与屋顶不透；生成场景时最下面一排的高度设为 0，整面正面墙都透。
// - 游戏平面前方的房屋（遮挡物）：镜头进入某栋时，原点落在该栋范围内的物体（墙体、屋顶）一起淡出；
//   镜头到猫的视线穿过的房屋（最多 4 栋），离地若干米以上整面半透明。阴影投射不调用。
// - 目标所在房屋的窗口、门口：视线先穿过片元、再进入洞口的透视范围时，片元半透明（不分房屋和材质），洞口里面的东西不受影响。
//   目标站在窗口的平台上时，挡在镜头和平台之间的片元、这面侧墙外面挂的水管和隅石也半透明。
#ifndef HD2D_SEE_THROUGH_INCLUDED
#define HD2D_SEE_THROUGH_INCLUDED

float4 _HD2D_SeeThroughHouses[4]; // 目标所在房屋：x、y 世界 x 范围，z 不透的最下面一排顶部高度，w 透明程度（1 − 不透明度，0 为不生效）
float4 _HD2D_SeeThroughHiddenMin; // 镜头所在的遮挡物房屋：xyz 范围最小点，w 淡出程度（1 为完全消失，0 为不生效）
float4 _HD2D_SeeThroughHiddenMax; // xyz 范围最大点
float4 _HD2D_SeeThroughVeilMin[128]; // 视线穿过的遮挡物房屋：xyz 范围最小点，w 半透明程度（0 为不生效）
float4 _HD2D_SeeThroughVeilMax[128]; // xyz 范围最大点
float4 _HD2D_SeeThroughVeilParams; // x 半透明时的不透明度，y 离地多高以下保持不透明（米）
float _HD2D_SeeThroughOpeningCount;
float4 _HD2D_SeeThroughOpeningMin[8]; // xyz 范围最小点，w 透明程度
float4 _HD2D_SeeThroughOpeningMax[8]; // xyz 范围最大点；w 为 1 时范围里的片元透（侧墙外面挂的东西），为 0 时挡在镜头和范围之间的片元透（洞口、窗口平台）

// 片元要透时的透明程度，否则为 0
float HD2DOpeningCut(float3 positionWS)
{
    int count = (int)_HD2D_SeeThroughOpeningCount;
    if (count <= 0) return 0.0;
    // 视线参数：镜头处 t = 0，片元处 t = 1
    float3 direction = positionWS - _WorldSpaceCameraPos;
    float3 inverse = 1.0 / (direction + (abs(direction) < 1e-5) * 1e-5);
    float amount = 0.0;
    for (int i = 0; i < count; i++)
    {
        if (_HD2D_SeeThroughOpeningMax[i].w > 0.5)
        {
            if (all(positionWS >= _HD2D_SeeThroughOpeningMin[i].xyz) && all(positionWS <= _HD2D_SeeThroughOpeningMax[i].xyz))
                amount = max(amount, _HD2D_SeeThroughOpeningMin[i].w);
            continue;
        }
        float3 a = (_HD2D_SeeThroughOpeningMin[i].xyz - _WorldSpaceCameraPos) * inverse;
        float3 b = (_HD2D_SeeThroughOpeningMax[i].xyz - _WorldSpaceCameraPos) * inverse;
        float3 nearT = min(a, b), farT = max(a, b);
        float enter = max(nearT.x, max(nearT.y, nearT.z)), leave = min(farT.x, min(farT.y, farT.z));
        // 片元在进入点之前才算挡着；留一点余量，洞口边上的墙面（正好在范围表面上）不透
        if (leave >= enter && enter > 1.0005) amount = max(amount, _HD2D_SeeThroughOpeningMin[i].w);
    }
    return amount;
}

// 片元所在房屋的透明程度：x 范围内为该栋的 w，front 为 true 时还须高于最下面一排；不在任何一栋内为 0
float HD2DSeeThroughAmount(float3 positionWS, bool front)
{
    float amount = 0.0;
    for (int i = 0; i < 4; i++)
    {
        float4 house = _HD2D_SeeThroughHouses[i];
        if (house.w > 0.001 && positionWS.x >= house.x && positionWS.x <= house.y && (!front || positionWS.y > house.z))
            amount = max(amount, house.w);
    }
    return amount;
}

// 片元落在目标所在房屋的 x 范围内
bool HD2DInSeeThroughHouse(float3 positionWS)
{
    return HD2DSeeThroughAmount(positionWS, false) > 0.001;
}

// 片元属于目标所在房屋的半透明部分（最下面一排以上）
bool HD2DInSeeThroughFront(float3 positionWS)
{
    return HD2DSeeThroughAmount(positionWS, true) > 0.001;
}

// 遮挡物的显示程度：1 为完全显示，0 为完全消失（物体原点落在镜头所在房屋的范围内时按淡出程度降低）
float HD2DOccluderVisibility()
{
    float3 origin = UNITY_MATRIX_M._m03_m13_m23;
    bool inside = all(origin >= _HD2D_SeeThroughHiddenMin.xyz) && all(origin <= _HD2D_SeeThroughHiddenMax.xyz);
    return inside ? 1.0 - _HD2D_SeeThroughHiddenMin.w : 1.0;
}

// 遮挡物整面半透明：物体原点落在视线穿过的房屋范围内时，按半透明程度降到给定不透明度；只有朝左右的侧面，离该房屋底面不到给定高度的部分保持不透明
float HD2DOccluderVeil(float3 positionWS, float3 normalWS)
{
    float3 origin = UNITY_MATRIX_M._m03_m13_m23;
    float solidBase = abs(normalWS.x) >= 0.5 ? _HD2D_SeeThroughVeilParams.y : 0.0;
    float veil = 1.0;
    for (int i = 0; i < 128; i++)
    {
        float4 lo = _HD2D_SeeThroughVeilMin[i];
        if (lo.w <= 0.0) break;   // 按半透明程度从大到小排好，后面都是空位
        bool inside = all(origin >= lo.xyz) && all(origin <= _HD2D_SeeThroughVeilMax[i].xyz)
            && positionWS.y >= lo.y + solidBase;
        if (inside) veil = min(veil, lerp(1.0, _HD2D_SeeThroughVeilParams.x, lo.w));
    }
    return veil;
}

#endif
