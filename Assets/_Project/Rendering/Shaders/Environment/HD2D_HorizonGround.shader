// 地平线地面：随相机高度移动的远景底面，只提供"地平线下是一片大地"的画面。
// 深度写在远裁剪面前一点：任何物体都画在它前面，天空盒又不会盖住它，远处也不会被远裁剪面切掉。
// 与天空盒一样只是背景，不参与阴影与深度预渲染，因此不含 ShadowCaster / DepthOnly / DepthNormals 通道。
Shader "HD2D/HorizonGround"
{
    Properties
    {
        _BaseMap ("Grid", 2D) = "white" {}
        _BaseColor ("Color", Color) = (0.46, 0.4, 0.42, 1)
        _PixelEdgeWidth ("Pixel Edge Width (screen px)", Range(0, 2)) = 1
        _HazeAngle ("Horizon Haze (deg)", Float) = 6
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../Includes/HD2D_Horizon.hlsl"
            #include "Assets/_Project/Rendering/Shaders/Includes/HD2D_PixelSampling.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseMap_TexelSize;
                float4 _BaseColor;
                float _HazeAngle;
                float _PixelEdgeWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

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
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                output.positionCS = position.positionCS;
                #if UNITY_REVERSED_Z
                    output.positionCS.z = output.positionCS.w * 1e-5;
                #else
                    output.positionCS.z = output.positionCS.w * (1.0 - 1e-5);
                #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 albedo = HD2D_SAMPLE_PIXEL(_BaseMap, sampler_BaseMap, input.uv, _PixelEdgeWidth).rgb * _BaseColor.rgb;
                float3 normalWS = normalize(input.normalWS);
                Light light = GetMainLight();
                half3 color = albedo * (light.color * saturate(dot(normalWS, light.direction)) + SampleSH(normalWS));
                color = MixFog(color, input.fogFactor);
                color = ApplyHorizonHaze(color, input.positionWS, radians(_HazeAngle));
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
