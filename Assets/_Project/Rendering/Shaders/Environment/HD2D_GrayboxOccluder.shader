// 遮挡物灰盒：猫可穿过的房屋以外的房子。不进主场景（没有 UniversalForward、DepthOnly、DepthNormals 通道，深度图与 SSAO 中也没有它们），
// 由 OccluderLayerFeature 画进两层遮挡物图层，再像后处理一样叠回画面（见 7.8）；照常投射阴影。
// - "HD2DOccluder"：第一层，每个像素最前面的表面。
// - "HD2DOccluderPeel"：第二层，第一层之后、属于另一栋房子的最前面的表面（同一栋的内部不画），前面那栋半透明时透出后面那栋。
// 图层输出：预乘颜色 + 不透明度（镜头进入该栋时按淡出程度降低，挡住猫时离地 2 米以上整面半透明），
// 以及线性深度、覆盖、所属房子（物体原点的 x、z；墙体与屋顶共用同一中心）。
Shader "HD2D/GrayboxOccluder"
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
            #include "HD2D_GrayboxOccluder_Layer.hlsl"

            TEXTURE2D(_HD2D_OccluderPeelDepth);   // 第一层的深度、覆盖与所属房子

            Output Frag(Varyings input)
            {
                float4 front = LOAD_TEXTURE2D(_HD2D_OccluderPeelDepth, int2(input.positionCS.xy));
                clip(front.g - 0.001);   // 第一层这里没有房子，也就没有被它挡住的
                float depth = -TransformWorldToView(input.positionWS).z;
                clip(depth - front.r / front.g - 0.05);   // 只画第一层之后的表面
                clip(distance(float2(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m23), front.ba / front.g) - 0.05);   // 不画第一层那栋自己的内部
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
    }
}
