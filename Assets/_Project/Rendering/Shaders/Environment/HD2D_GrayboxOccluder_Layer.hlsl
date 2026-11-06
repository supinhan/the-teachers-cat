// HD2D/GrayboxOccluder 两层图层通道共用：受光着色、淡出与整面半透明、图层输出
#ifndef HD2D_GRAYBOX_OCCLUDER_LAYER_INCLUDED
#define HD2D_GRAYBOX_OCCLUDER_LAYER_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "../Includes/HD2D_PixelSampling.hlsl"
#include "../Includes/HD2D_SeeThrough.hlsl"

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 positionWS : TEXCOORD1;
    float3 normalWS : TEXCOORD2;
    float fogFactor : TEXCOORD3;
};

struct Output
{
    half4 color : SV_Target0;
    float4 depth : SV_Target1;
};

Varyings Vert(Attributes input)
{
    Varyings output;
    VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
    output.positionCS = position.positionCS;
    output.positionWS = position.positionWS;
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.uv = input.uv;
    output.fogFactor = ComputeFogFactor(position.positionCS.z);
    return output;
}

Output Layer(Varyings input)
{
    AlphaClip(input.uv);   // 裁切薄片（见 Shader 的 Alpha Clip）
    float veil = HD2DOccluderVeil(input.positionWS, input.normalWS);
    float opacity = HD2DOccluderVisibility() * veil;
    if (HD2DOpeningCut(input.positionWS) > 0.001) opacity = min(opacity, _HD2D_SeeThroughVeilParams.x);   // 挡住可穿过的洞口的那一块
    clip(opacity - 0.001);   // 完全淡出的房子不挡后面的房子
    float2 uv = TRANSFORM_TEX(input.uv, _BaseMap);
    half3 albedo = HD2D_SAMPLE_PIXEL(_BaseMap, sampler_BaseMap, uv, _PixelEdgeWidth).rgb * _BaseColor.rgb;
    float3 normalWS = normalize(input.normalWS);
    Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
    // 半透明时去掉太阳：太阳只照到朝向它的侧面和屋顶，照亮的面在暗处即使同样透明也显得实，整栋要透得一样
    float sunKeep = saturate((veil - _HD2D_SeeThroughVeilParams.x) / max(1.0 - _HD2D_SeeThroughVeilParams.x, 1e-3));
    half3 color = albedo * (SampleSH(normalWS) + light.color * saturate(dot(normalWS, light.direction)) * light.shadowAttenuation * sunKeep);
    color = MixFog(color, input.fogFactor);

    Output output;
    output.color = half4(color * opacity, opacity);
    output.depth = float4(-TransformWorldToView(input.positionWS).z, 1, UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m23);
    return output;
}

#endif
