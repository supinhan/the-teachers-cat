// 像素抗锯齿：美术像素内部保持单一颜色，只在像素交界处约 edgeWidth 个屏幕像素宽的范围内与相邻像素混合。
// 贴图须为双线性过滤；场景贴图另开多级渐远，并用原始 UV 的导数选层，近处始终取最高精度，远处取平均以免闪烁。
#ifndef HD2D_PIXEL_SAMPLING_INCLUDED
#define HD2D_PIXEL_SAMPLING_INCLUDED

// texelSize 为 Unity 自动提供的 _<Tex>_TexelSize：xy = 1/宽高，zw = 宽高。
// 一个美术像素小于屏幕像素时（width ≥ 1）不再收窄，直接交给多级渐远处理
float2 HD2DPixelUV(float2 uv, float4 texelSize, float edgeWidth)
{
    float2 texel = uv * texelSize.zw;
    float2 center = floor(texel + 0.5);
    float2 width = clamp(fwidth(texel) * edgeWidth, 1e-5, 1.0);
    texel = center + clamp((texel - center) / width, -0.5, 0.5);
    return texel * texelSize.xy;
}

// 平滑像素采样：交界处混合，层级由原始 UV 决定
#define HD2D_SAMPLE_PIXEL(tex, samp, uv, edgeWidth) \
    SAMPLE_TEXTURE2D_GRAD(tex, samp, HD2DPixelUV(uv, tex##_TexelSize, edgeWidth), ddx(uv), ddy(uv))

// 以纹素为单位的坐标 texel（像素中心在 +0.5）附近的交界：左下格序号与指向右上格的混合权重。
// 与平滑像素采样相同，权重只在交界两侧 edgeWidth 个屏幕像素内由 0 过渡到 1
void HD2DTexelBlend(float2 texel, float edgeWidth, out int2 lowerLeft, out float2 weight)
{
    float2 edge = round(texel);
    float2 width = max(fwidth(texel) * edgeWidth, 1e-5);
    weight = saturate((texel - edge) / width + 0.5);
    lowerLeft = int2(edge) - 1;
}

// 表面像素网格中，某个纹素坐标对应的世界位置：用屏幕导数把纹素偏移换算为位置偏移。
// texel 为当前片元的纹素坐标（如 TexelBlock 第一套 UV × 32）
void HD2DSurfaceTexelBasis(float3 positionWS, float2 texel, out float3 dPdu, out float3 dPdv)
{
    float2 uvX = ddx(texel), uvY = ddy(texel);
    float3 posX = ddx(positionWS), posY = ddy(positionWS);
    float det = uvX.x * uvY.y - uvX.y * uvY.x;
    if (abs(det) < 1e-10) { dPdu = 0; dPdv = 0; return; }
    dPdu = (uvY.y * posX - uvX.y * posY) / det;
    dPdv = (uvX.x * posY - uvY.x * posX) / det;
}

#endif
