// 远景物体：远处的建筑、云山、地块。简单漫反射加雾，越贴近地平线越融入地平线雾气，底部不必真正落在地面上。
// 参与深度（眩光遮挡、景深需要），但不投射阴影：远景距离方向光阴影范围之外，投影只会在近处留下错误的大块阴影。
// 勾选 Alpha Clip（关键字 _ALPHATEST_ON）时按贴图透明度在 _Cutoff 处裁切（各通道一致），远景剪影贴图（天际线、房屋群、墓园门）用它；
// _Unlit 为 1 时照贴图原色画（剪影），_Atmosphere 按比例混向地平线雾色（远处更淡）。
Shader "HD2D/FarProp"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (0.55, 0.5, 0.56, 1)
        _PixelEdgeWidth ("Pixel Edge Width (screen px)", Range(0, 2)) = 1
        _HazeAngle ("Horizon Haze (deg)", Float) = 5
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        _Unlit ("Unlit (keep texture colors)", Range(0, 1)) = 0
        _Atmosphere ("Blend To Horizon Haze", Range(0, 1)) = 0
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
            float _HazeAngle;
            float _PixelEdgeWidth;
            float _Cutoff;
            float _Unlit;
            float _Atmosphere;
        CBUFFER_END

        void AlphaClip(float2 uv)
        {
            #if defined(_ALPHATEST_ON)
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a - _Cutoff);
            #endif
        }

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
        };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma shader_feature_local _ALPHATEST_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Includes/HD2D_Horizon.hlsl"
            #include "Assets/_Project/Rendering/Shaders/Includes/HD2D_PixelSampling.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                AlphaClip(input.uv);
                half3 albedo = HD2D_SAMPLE_PIXEL(_BaseMap, sampler_BaseMap, input.uv, _PixelEdgeWidth).rgb * _BaseColor.rgb;
                float3 normalWS = normalize(input.normalWS);
                Light light = GetMainLight();
                half3 color = albedo * (light.color * saturate(dot(normalWS, light.direction)) + SampleSH(normalWS));
                color = lerp(color, albedo, _Unlit);   // 剪影贴图：照原色画，不受昏暗的场景光影响
                color = lerp(color, HorizonHazeColor(normalize(input.positionWS - _WorldSpaceCameraPos)), _Atmosphere);   // 越远越接近地平线雾色
                color = MixFog(color, input.fogFactor);
                color = ApplyHorizonHaze(color, input.positionWS, radians(_HazeAngle));
                return half4(color, 1.0);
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
            #pragma shader_feature_local _ALPHATEST_ON

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            DepthVaryings DepthVert(Attributes input)
            {
                DepthVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half DepthFrag(DepthVaryings input) : SV_Target
            {
                AlphaClip(input.uv);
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
            #pragma shader_feature_local _ALPHATEST_ON

            struct NormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
            };

            NormalsVaryings NormalsVert(Attributes input)
            {
                NormalsVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 NormalsFrag(NormalsVaryings input) : SV_Target
            {
                AlphaClip(input.uv);
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
