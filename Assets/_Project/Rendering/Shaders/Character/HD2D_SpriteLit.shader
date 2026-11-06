// 精灵：像素贴图的面片，平滑像素采样（像素内部锐利、交界处在约 1 个屏幕像素内混合），
// 轮廓用透明度转覆盖（配合 MSAA）抗锯齿；阴影、深度通道仍按 _Cutoff 硬裁切。
// _BaseColor 可由 StaticShadowProbe 经 MaterialPropertyBlock 改为影子色；翻转由 PlayerVisual 改 _BaseMap 的缩放与偏移。
// 受光：主光源按包裹漫反射计算（面片始终朝向相机，逆光时不致全黑），实时阴影在精灵中心取一次、整只同明同暗；
// 小光源（点光源、聚光灯，含 Forward+）逐美术像素计算：取光的位置吸附到 1/32 米网格，光斑边缘按像素整格。
// 轮廓高光只来自小光源：在其范围内按每个美术像素到光源的距离衰减，太阳不产生。
Shader "HD2D/SpriteLit"
{
    Properties
    {
        _BaseMap ("Sprite", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        _PixelEdgeWidth ("Pixel Edge Width (screen px)", Range(0, 2)) = 1
        _LightWrap ("Light Wrap", Range(0, 1)) = 0.5
        _PixelsPerUnit ("Lighting Pixels Per Unit", Float) = 32
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../Includes/HD2D_PixelSampling.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            float4 _BaseColor;
            float _Cutoff;
            float _PixelEdgeWidth;
            float _LightWrap;
            float _PixelsPerUnit;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
        };

        half4 SampleSprite(float2 uv)
        {
            float2 st = TRANSFORM_TEX(uv, _BaseMap);
            return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, HD2DPixelUV(st, _BaseMap_TexelSize, _PixelEdgeWidth));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Stencil { Ref 1 WriteMask 1 Comp Always Pass Replace }   // 游玩平面标记：挡在前面的房屋在角色上改为半透明
            AlphaToMask On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.uv = input.uv;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            // 包裹漫反射：w = 0 为普通 Lambert，w = 1 时背光一侧仍有一半亮度
            half Wrap(float3 normalWS, float3 lightDirection)
            {
                return saturate((dot(normalWS, lightDirection) + _LightWrap) / (1 + _LightWrap));
            }

            half3 AdditionalLight(Light light, float3 normalWS)
            {
                return light.color * (light.distanceAttenuation * light.shadowAttenuation) * Wrap(normalWS, light.direction);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 sprite = SampleSprite(input.uv);
                // 透明度在阈值附近收窄到约 1 个屏幕像素宽，交给 MSAA 覆盖率形成平滑轮廓
                half alpha = saturate((sprite.a - _Cutoff) / max(fwidth(sprite.a), 1e-4) + 0.5);
                float3 normalWS = normalize(input.normalWS);
                half3 albedo = sprite.rgb * _BaseColor.rgb;

                // 主光源：阴影在精灵中心（沿光线方向略抬起，避开自身投影）取一次
                float3 centerWS = TransformObjectToWorld(float3(0, 0, 0));
                Light mainLight = GetMainLight();
                float4 shadowCoord = TransformWorldToShadowCoord(centerWS + mainLight.direction * 0.3);
                half mainShadow = MainLightRealtimeShadow(shadowCoord);
                half3 lighting = SampleSH(normalWS) + mainLight.color * Wrap(normalWS, mainLight.direction) * mainShadow;

                // 小光源：在吸附到美术像素网格的位置上取光
                float3 pixelWS = (floor(input.positionWS * _PixelsPerUnit) + 0.5) / _PixelsPerUnit;
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = pixelWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    #if USE_CLUSTER_LIGHT_LOOP
                        for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                            lighting += AdditionalLight(GetAdditionalLight(lightIndex, pixelWS), normalWS);
                    #endif
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light punctual = GetAdditionalLight(lightIndex, pixelWS);
                        lighting += AdditionalLight(punctual, normalWS);
                    LIGHT_LOOP_END
                #endif

                half3 color = MixFog(albedo * lighting, input.fogFactor);
                return half4(color, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            ShadowVaryings ShadowVert(Attributes input)
            {
                ShadowVaryings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirection = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirection = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = positionCS;
                output.uv = input.uv;
                return output;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                clip(SampleSprite(input.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            DepthVaryings DepthVert(Attributes input)
            {
                DepthVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half DepthFrag(DepthVaryings input) : SV_Target
            {
                clip(SampleSprite(input.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex NormalsVert
            #pragma fragment NormalsFrag

            struct NormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            NormalsVaryings NormalsVert(Attributes input)
            {
                NormalsVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 NormalsFrag(NormalsVaryings input) : SV_Target
            {
                clip(SampleSprite(input.uv).a - _Cutoff);
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
