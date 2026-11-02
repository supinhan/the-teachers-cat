// 地平线：天空、地平线地面与远景共用的地平线坐标和地平线雾气。
// 地平线仰角由 SkyController 每帧写入 _HD2D_SkyParams.x（取自地平线地面的轮廓）。
#ifndef HD2D_HORIZON_INCLUDED
#define HD2D_HORIZON_INCLUDED

float4 _HD2D_SunDir;      // xyz 指向太阳，w 可见度
float4 _HD2D_SkyHorizon;
float4 _HD2D_SunGlow;     // rgb 光晕颜色，a 强度
float4 _HD2D_SkyParams;   // x 地平线仰角（弧度），y 星空强度

// 绕世界 x 轴（相机右轴）把下沉的地平线抬到水平：地平线在画面中成为直线，与地面的轮廓重合
float3 TiltToHorizon(float3 d)
{
    float s, c;
    sincos(-_HD2D_SkyParams.x, s, c);
    return float3(d.x, d.y * c + d.z * s, d.z * c - d.y * s);
}

// 视线高出地平线的角度（弧度），地平线以下为负
float HorizonAngle(float3 viewDir)
{
    return asin(clamp(TiltToHorizon(viewDir).y, -1.0, 1.0));
}

// 地平线雾气：天空的地平线色，朝太阳一侧偏向夕阳光晕色
float3 HorizonHazeColor(float3 viewDir)
{
    float3 sun = _HD2D_SunDir.xyz;
    float toward = saturate(dot(normalize(viewDir.xz + 1e-4), normalize(sun.xz + 1e-4)));
    float warm = pow(toward, 8.0) * _HD2D_SunGlow.a * _HD2D_SunDir.w;
    return lerp(_HD2D_SkyHorizon.rgb, _HD2D_SunGlow.rgb, saturate(warm * 0.6));
}

// 越贴近地平线越融入雾气（上下两侧都是）；离地平线 hazeAngle（弧度）以外完全清晰
float3 ApplyHorizonHaze(float3 color, float3 positionWS, float hazeAngle)
{
    float3 viewDir = normalize(positionWS - _WorldSpaceCameraPos);
    float haze = 1.0 - smoothstep(0.0, hazeAngle, abs(HorizonAngle(viewDir)));
    return lerp(color, HorizonHazeColor(viewDir), haze);
}

#endif
