// HD2D/EnvLit 受光通道（ForwardLit 与 SeeThroughFront）共用的顶点与着色。
// 须在 Shader 的 HLSLINCLUDE（_BaseMap、UnityPerMaterial、Attributes）之后包含。
#ifndef HD2D_ENVLIT_LIT_INCLUDED
#define HD2D_ENVLIT_LIT_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "../Includes/HD2D_PixelSampling.hlsl"
#include "../Includes/HD2D_AreaLights.hlsl"

#define HD2D_TEXELS_PER_METER 32.0

TEXTURE2D(_HD2D_StaticShadowAtlas);
float4 _HD2D_StaticShadowParams;   // x 是否已烘焙，y 光源由 A 转向 B 的进度（0–1），z 碎点扩散范围（占过渡的比例）
float4 _HD2D_ShadowColor;          // 影子中相对受光的颜色倍率
TEXTURE2D(_HD2D_LocalLightAtlas);  // 局部光源烘焙：RGB 入射光（RGB9E5），左下角 (2..4, 0..2) 为黑色
float4 _HD2D_LocalLightParams;     // x 是否有烘焙
float _HD2D_LightsSpritesOnly;     // 1：实时局部光源只照精灵，环境只受盒状面光（第 2 章）

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 uv : TEXCOORD0;
    float2 shadowUV : TEXCOORD1;
    float3 positionWS : TEXCOORD2;
    float3 normalWS : TEXCOORD3;
    float fogFactor : TEXCOORD4;
    float2 bakeUV : TEXCOORD5;
};

Varyings Vert(Attributes input)
{
    Varyings output;
    VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
    output.positionCS = position.positionCS;
    output.positionWS = position.positionWS;
    output.normalWS = TransformObjectToWorldNormal(input.normalOS);
    output.uv = input.uv;
    output.shadowUV = input.shadowUV;
    output.bakeUV = input.bakeUV;
    output.fogFactor = ComputeFogFactor(position.positionCS.z);
    return output;
}

float TexelNoise(int2 texel)
{
    return frac(sin(dot(float2(texel), float2(12.9898, 78.233))) * 43758.5453);
}

// 单个图集纹素：1 为受光，0 为在影子中。
// 编码：最高位为光源方向 A 时是否受光，低 7 位为光源由 A 转向 B 时进出影子的时刻（0–126），127 表示不变。
// 影子随光源转动逐像素扫过；每个像素的翻转时刻再与随机时刻按碎点范围混合，扫动的前沿带着一圈碎点。
// 混合后的时刻仍均匀分布在 [0, 1] 内，不会在过渡开头或结尾堆积成一次性翻转，两端状态保持准确
float StaticTexel(int2 texel)
{
    float value = round(LOAD_TEXTURE2D(_HD2D_StaticShadowAtlas, texel).r * 255.0);
    float litA = step(127.5, value);
    float code = value - litA * 128.0;
    float time = lerp(code / 126.0, TexelNoise(texel), _HD2D_StaticShadowParams.z);
    float switched = step(code, 126.5) * step(time, _HD2D_StaticShadowParams.y);
    return abs(litA - switched);
}

// 相邻 2×2 纹素按交界权重混合；烘焙时每个面外围留有 1 格复制边，交界处不会混入其他面
float StaticVisibility(float2 shadowUV)
{
    if (_HD2D_StaticShadowParams.x < 0.5 || shadowUV.x < 0.0) return 1.0;
    int2 t; float2 w;
    HD2DTexelBlend(shadowUV, _PixelEdgeWidth, t, w);
    float bottom = lerp(StaticTexel(t), StaticTexel(t + int2(1, 0)), w.x);
    float top = lerp(StaticTexel(t + int2(0, 1)), StaticTexel(t + int2(1, 1)), w.x);
    return lerp(bottom, top, w.y);
}

// 会动物体的实时阴影：在相邻 2×2 表面像素中心各取一次，按同样的权重混合
float DynamicVisibility(float3 positionWS, float2 uv)
{
    #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
        float2 texel = uv * HD2D_TEXELS_PER_METER;
        float3 dPdu, dPdv;
        HD2DSurfaceTexelBasis(positionWS, texel, dPdu, dPdv);
        int2 t; float2 w;
        HD2DTexelBlend(texel, _PixelEdgeWidth, t, w);
        float2 corner = float2(t) + 0.5 - texel;   // 左下像素中心相对当前片元的纹素偏移
        float v[4];
        [unroll] for (int i = 0; i < 4; i++)
        {
            float2 o = corner + float2(i & 1, i >> 1);
            float3 p = positionWS + dPdu * o.x + dPdv * o.y;
            v[i] = step(0.5, MainLightRealtimeShadow(TransformWorldToShadowCoord(p)));
        }
        return lerp(lerp(v[0], v[1], w.x), lerp(v[2], v[3], w.x), w.y);
    #else
        return 1.0;
    #endif
}

// 局部光源（街灯、室内灯等点光源；Forward+ 按分簇遍历）：不投影，按法线朝向衰减
half3 AdditionalLighting(Varyings input, float3 normalWS)
{
    half3 sum = 0;
    if (_HD2D_LightsSpritesOnly > 0.5) return sum;
    #if defined(_ADDITIONAL_LIGHTS) || defined(_CLUSTER_LIGHT_LOOP)
        InputData inputData = (InputData)0;
        inputData.positionWS = input.positionWS;
        inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
        uint count = GetAdditionalLightsCount();
        LIGHT_LOOP_BEGIN(count)
            Light l = GetAdditionalLight(lightIndex, input.positionWS);
            sum += l.color * (l.distanceAttenuation * saturate(dot(normalWS, l.direction)));
        LIGHT_LOOP_END
    #endif
    return sum;
}

// 烘焙的局部光源：每个美术像素一个纹素，像素交界处按 2×2 混合（与静态阴影相同）；烘焙器在每块外围留了 1 格延伸的边
half4 BakedTexel(int2 texel)
{
    return LOAD_TEXTURE2D(_HD2D_LocalLightAtlas, texel);
}

half3 LocalLighting(Varyings input, float3 normalWS)
{
    // 没有第三套 UV 的网格（TexelBlock 等）读到 0：仍按实时光源算
    if (_HD2D_LocalLightParams.x > 0.5 && any(input.bakeUV >= 1.0))
    {
        {
            int2 t; float2 w;
            HD2DTexelBlend(input.bakeUV, _PixelEdgeWidth, t, w);
            half3 bottom = lerp(BakedTexel(t).rgb, BakedTexel(t + int2(1, 0)).rgb, w.x);
            half3 top = lerp(BakedTexel(t + int2(0, 1)).rgb, BakedTexel(t + int2(1, 1)).rgb, w.x);
            return lerp(bottom, top, w.y);
        }
    }
    return AdditionalLighting(input, normalWS);
}

// 湿润闪点（勾选 Wet Sparkle）：遮罩里的像素只在局部光源照到时闪，每个像素各自的节奏，整格亮灭
half3 Sparkle(float2 uv, half3 local)
{
    #if defined(_SPARKLE_ON)
        int2 texel = int2(uv * _SparkleMap_TexelSize.zw);
        float mask = LOAD_TEXTURE2D(_SparkleMap, texel).r;
        float phase = TexelNoise(texel + 17);
        float twinkle = pow(saturate(sin(_Time.y * (1.2 + phase * 2.3) + phase * 6.2831)), 6.0);
        return local * (mask * twinkle * _SparkleStrength);
    #else
        return 0;
    #endif
}

half3 EnvLitShade(Varyings input)
{
    float2 uv = TRANSFORM_TEX(WindWaveUV(input.uv), _BaseMap);
    half3 albedo = HD2D_SAMPLE_PIXEL(_BaseMap, sampler_BaseMap, uv, _PixelEdgeWidth).rgb * _BaseColor.rgb * WindWaveShade(input.uv);

    float3 normalWS = normalize(input.normalWS);
    Light light = GetMainLight();
    float facing = dot(normalWS, light.direction);
    float visible = step(1e-3, facing) * StaticVisibility(input.shadowUV) * DynamicVisibility(input.positionWS, input.uv);

    half3 lit = albedo * (SampleSH(normalWS) + light.color * saturate(facing));
    half3 color = lit * lerp(_HD2D_ShadowColor.rgb, 1.0, visible);
    half3 local = (LocalLighting(input, normalWS) + AreaLighting(input.positionWS, normalWS)) * (1.0 - _NoLocalLight);
    color += albedo * local + Sparkle(input.uv, local);
    return MixFog(color, input.fogFactor);
}

#endif
