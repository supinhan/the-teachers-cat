// 遮挡物灰盒：猫可穿过的房屋以外的房子。不进主场景（没有 UniversalForward、DepthOnly、DepthNormals 通道，深度图与 SSAO 中也没有它们），
// 由 OccluderLayerFeature 画进两层遮挡物图层，再像后处理一样叠回画面（见 7.8）；照常投射阴影。
// - "HD2DOccluder"：第一层，每个像素最前面的表面。
// - "HD2DOccluderPeel"：后面的层，前一层半透明处、再往后属于另一栋房子的最前面的表面（同一栋的内部不画），前面那栋半透明时透出后面那栋。
// 图层输出：预乘颜色 + 不透明度（镜头进入该栋时按淡出程度降低，挡住猫时离地 2 米以上整面半透明），
// 以及线性深度、覆盖、所属房子（物体原点的 x、z；墙体与屋顶共用同一中心）。
// 勾选 Alpha Clip（关键字 _ALPHATEST_ON）时按贴图透明度在 _Cutoff 处裁切（图层与阴影一致），前景房子立面上的裁切薄片用它，随房子一起淡出。
Shader "HD2D/GrayboxOccluder"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _PixelEdgeWidth ("Pixel Edge Width (screen px)", Range(0, 2)) = 1
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../Includes/HD2D_PixelSampling.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            float4 _BaseColor;
            float _PixelEdgeWidth;
            float _AlphaClip;
            float _Cutoff;
        CBUFFER_END

        void AlphaClip(float2 rawUV)
        {
            #if defined(_ALPHATEST_ON)
                clip(HD2D_SAMPLE_PIXEL(_BaseMap, sampler_BaseMap, TRANSFORM_TEX(rawUV, _BaseMap), _PixelEdgeWidth).a - _Cutoff);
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
            Name "OccluderLayer"
            Tags { "LightMode" = "HD2DOccluder" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #pragma shader_feature_local _ALPHATEST_ON
            #include "HD2D_GrayboxOccluder_Layer.hlsl"

            Output Frag(Varyings input) { return Layer(input); }
            ENDHLSL
        }

        Pass
        {
            Name "OccluderPeel"
            Tags { "LightMode" = "HD2DOccluderPeel" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog
            #pragma shader_feature_local _ALPHATEST_ON
            #include "HD2D_GrayboxOccluder_Layer.hlsl"

            TEXTURE2D(_HD2D_OccluderPeelDepth);   // 前一层的深度、覆盖与所属房子
            TEXTURE2D(_HD2D_OccluderPeelColor);   // 前一层的预乘颜色与不透明度

            Output Frag(Varyings input)
            {
                float4 front = LOAD_TEXTURE2D(_HD2D_OccluderPeelDepth, int2(input.positionCS.xy));
                clip(front.g - 0.001);   // 前一层这里没有房子，也就没有被它挡住的
                clip(0.999 - LOAD_TEXTURE2D(_HD2D_OccluderPeelColor, int2(input.positionCS.xy)).a);   // 前一层不透明，看不到后面
                float depth = -TransformWorldToView(input.positionWS).z;
                clip(depth - front.r / front.g - 0.05);   // 只画前一层之后的表面
                clip(distance(float2(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m23), front.ba / front.g) - 0.05);   // 不画前一层那栋自己的内部
                return Layer(input);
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
            #pragma shader_feature_local _ALPHATEST_ON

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
                output.uv = input.uv;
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
                return output;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                AlphaClip(input.uv);
                return 0;
            }
            ENDHLSL
        }
    }
}
