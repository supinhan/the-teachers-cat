// 灰盒材质：网格贴图按世界尺寸平铺（TexelBlock 第一套 UV），主光源漫反射加实时阴影，不进静态阴影图集。
// 勾选 See Through 时为猫可穿过房屋的正面墙与屋顶（朝左右的侧面除外）：猫进入该栋后，最下面一排以上的部分不进主场景与深度图，
// 改由 "SeeThroughFront" 通道（OccluderLayerFeature 绘制）半透明画回；该通道也重画不透的最下面一排，整面正面墙在模板写入标记 1（见 HD2D_SeeThrough.hlsl）。
// Stencil Ref 为 1 时在模板缓冲写入标记，挡在前面的房屋（HD2D/GrayboxOccluder）在这些像素上改为半透明。
Shader "HD2D/Graybox"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _PixelEdgeWidth ("Pixel Edge Width (screen px)", Range(0, 2)) = 1
        [Toggle] _SeeThrough ("See Through", Float) = 0
        [IntRange] _StencilRef ("Stencil Ref (1 = see-through mark)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../Includes/HD2D_SeeThrough.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            float4 _BaseColor;
            float _PixelEdgeWidth;
            float _SeeThrough;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
        };

        // 片元属于猫所在房屋的正面墙或屋顶；朝左右的面（墙与屋顶的侧面）不算
        bool InSeeThroughHouse(float3 positionWS, float3 normalWS)
        {
            return _SeeThrough > 0.5 && abs(normalWS.x) < 0.5 && HD2DInSeeThroughHouse(positionWS);
        }

        // 片元属于猫所在房屋正面墙与屋顶的半透明部分
        bool InSeeThroughFront(float3 positionWS, float3 normalWS)
        {
            return _SeeThrough > 0.5 && abs(normalWS.x) < 0.5 && HD2DInSeeThroughFront(positionWS);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Stencil { Ref [_StencilRef] WriteMask 1 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #include "HD2D_Graybox_Lit.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                clip(InSeeThroughFront(input.positionWS, input.normalWS) ? -1 : 1);
                return half4(Shade(input), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "SeeThroughFront"
            Tags { "LightMode" = "HD2DSeeThrough" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Stencil { Ref 1 WriteMask 1 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #include "HD2D_Graybox_Lit.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                clip(InSeeThroughHouse(input.positionWS, input.normalWS) ? 1 : -1);
                float alpha = InSeeThroughFront(input.positionWS, input.normalWS) ? 1.0 - HD2DSeeThroughAmount(input.positionWS, true) : 1.0;   // 最下面一排不透，只为写模板
                return half4(Shade(input), alpha);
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

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            DepthVaryings DepthVert(Attributes input)
            {
                DepthVaryings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half DepthFrag(DepthVaryings input) : SV_Target
            {
                clip(InSeeThroughFront(input.positionWS, input.normalWS) ? -1 : 1);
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
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            NormalsVaryings NormalsVert(Attributes input)
            {
                NormalsVaryings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 NormalsFrag(NormalsVaryings input) : SV_Target
            {
                clip(InSeeThroughFront(input.positionWS, input.normalWS) ? -1 : 1);
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
