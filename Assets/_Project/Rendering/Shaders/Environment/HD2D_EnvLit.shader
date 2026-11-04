// 场景主材质：贴图按世界尺寸平铺（TexelBlock 第一套 UV，1 单位 = 1 米），受光与影子两种明暗。
// 影子以表面像素（1/32 米）为单位整格变暗：静态遮挡来自烘焙图集（第二套 UV，见 StaticShadowBake），
// 会动物体投下的实时阴影也在像素中心取样，二者使用同一影子色；背对光源的面同样视为在影子中。
// 抗锯齿：贴图与影子都只在美术像素交界处约 _PixelEdgeWidth 个屏幕像素内混合，像素内部保持单色；物体轮廓交给 MSAA。
// 勾选 See Through 时与 HD2D/Graybox 的正面墙相同（见 HD2D_SeeThrough.hlsl）：目标所在房屋 x 范围内、最下面一排以上朝前后的面
// 在主场景与深度图里剔除，由 "SeeThroughFront" 通道（OccluderLayerFeature 绘制）半透明画回，并在模板第 0 位写 1。
// 只给可穿过房屋立面正面的部件用（生成器的 *_ST 材质）。
Shader "HD2D/EnvLit"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _PixelEdgeWidth ("Pixel Edge Width (screen px)", Range(0, 2)) = 1
        [Toggle] _SeeThrough ("See Through", Float) = 0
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
            float2 shadowUV : TEXCOORD1;
        };

        // 片元在目标所在房屋的 x 范围内（朝左右的面不算）
        bool InSeeThroughHouse(float3 positionWS, float3 normalWS)
        {
            return _SeeThrough > 0.5 && abs(normalWS.x) < 0.5 && HD2DInSeeThroughHouse(positionWS);
        }

        // 片元属于半透明的部分（最下面一排以上）
        bool InSeeThroughFront(float3 positionWS, float3 normalWS)
        {
            return _SeeThrough > 0.5 && abs(normalWS.x) < 0.5 && HD2DInSeeThroughFront(positionWS);
        }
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

            #include "HD2D_EnvLit_Lit.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                clip(InSeeThroughFront(input.positionWS, input.normalWS) ? -1 : 1);
                return half4(EnvLitShade(input), 1.0);
            }
            ENDHLSL
        }

        // 透视：目标所在房屋 x 范围内的面半透明画回（最下面一排不透，只为写模板）；未勾选 See Through 时全部剔除
        Pass
        {
            Name "SeeThroughFront"
            Tags { "LightMode" = "HD2DSeeThrough" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Stencil { Ref 1 WriteMask 1 Comp Always Pass Replace }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FrontFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog

            #include "HD2D_EnvLit_Lit.hlsl"

            half4 FrontFrag(Varyings input) : SV_Target
            {
                clip(InSeeThroughHouse(input.positionWS, input.normalWS) ? 1 : -1);
                float alpha = InSeeThroughFront(input.positionWS, input.normalWS) ? 1.0 - HD2DSeeThroughAmount(input.positionWS, true) : 1.0;
                return half4(EnvLitShade(input), alpha);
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
