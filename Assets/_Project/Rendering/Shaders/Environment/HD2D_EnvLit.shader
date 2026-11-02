// 场景主材质：贴图按世界尺寸平铺（TexelBlock 第一套 UV，1 单位 = 1 米），受光与影子两种明暗。
// 影子以表面像素（1/32 米）为单位整格变暗：静态遮挡来自烘焙图集（第二套 UV，见 StaticShadowBake），
// 会动物体投下的实时阴影也在像素中心取样，二者使用同一影子色；背对光源的面同样视为在影子中。
// 抗锯齿：贴图与影子都只在美术像素交界处约 _PixelEdgeWidth 个屏幕像素内混合，像素内部保持单色；物体轮廓交给 MSAA。
Shader "HD2D/EnvLit"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _PixelEdgeWidth ("Pixel Edge Width (screen px)", Range(0, 2)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            float4 _BaseColor;
            float _PixelEdgeWidth;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            float2 shadowUV : TEXCOORD1;
        };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Includes/HD2D_PixelSampling.hlsl"

            #define HD2D_TEXELS_PER_METER 32.0

            TEXTURE2D(_HD2D_StaticShadowAtlas);
            float4 _HD2D_StaticShadowParams;   // x 是否已烘焙，y 光源由 A 转向 B 的进度（0–1），z 碎点扩散范围（占过渡的比例）
            float4 _HD2D_ShadowColor;          // 影子中相对受光的颜色倍率

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 shadowUV : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float3 normalWS : TEXCOORD3;
                float fogFactor : TEXCOORD4;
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

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = TRANSFORM_TEX(input.uv, _BaseMap);
                half3 albedo = HD2D_SAMPLE_PIXEL(_BaseMap, sampler_BaseMap, uv, _PixelEdgeWidth).rgb * _BaseColor.rgb;

                float3 normalWS = normalize(input.normalWS);
                Light light = GetMainLight();
                float facing = dot(normalWS, light.direction);
                float visible = step(1e-3, facing) * StaticVisibility(input.shadowUV) * DynamicVisibility(input.positionWS, input.uv);

                half3 lit = albedo * (SampleSH(normalWS) + light.color * saturate(facing));
                half3 color = lit * lerp(_HD2D_ShadowColor.rgb, 1.0, visible);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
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

            float4 ShadowVert(Attributes input) : SV_POSITION
            {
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
                return positionCS;
            }

            half4 ShadowFrag() : SV_Target
            {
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

            float4 DepthVert(Attributes input) : SV_POSITION
            {
                return TransformObjectToHClip(input.positionOS.xyz);
            }

            half DepthFrag() : SV_Target
            {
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
                float3 normalWS : TEXCOORD0;
            };

            NormalsVaryings NormalsVert(Attributes input)
            {
                NormalsVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 NormalsFrag(NormalsVaryings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
