// 场景主材质：贴图按世界尺寸平铺（TexelBlock 第一套 UV，1 单位 = 1 米），受光与影子两种明暗。
// 影子以表面像素（1/32 米）为单位整格变暗：静态遮挡来自烘焙图集（第二套 UV，见 StaticShadowBake），
// 会动物体投下的实时阴影也在像素中心取样，二者使用同一影子色；背对光源的面同样视为在影子中。
// 抗锯齿：贴图与影子都只在美术像素交界处约 _PixelEdgeWidth 个屏幕像素内混合，像素内部保持单色；物体轮廓交给 MSAA。
// 勾选 See Through 时与 HD2D/Graybox 的正面墙相同（见 HD2D_SeeThrough.hlsl）：目标所在房屋 x 范围内、最下面一排以上朝前后的面
// 在主场景与深度图里剔除，由 "SeeThroughFront" 通道（OccluderLayerFeature 绘制）半透明画回，并在模板第 0 位写 1。
// 只给可穿过房屋立面正面的部件用（生成器的 *_ST 材质）。
// 勾选 Alpha Clip（关键字 _ALPHATEST_ON）时按贴图透明度在 _Cutoff 处裁切，所有通道（受光、透视、阴影、深度）一致：
// 环境里的裁切薄片（衣物、叶团、树、百叶窗、阳台等）用它，受光、透视与静态阴影与墙面相同，不写游玩平面模板。
// 受局部光源（点光源，Forward+ 分簇）照亮；勾选 Wet Sparkle 时 _SparkleMap 标出的像素在局部光源照到处闪烁（湿润砖路的闪点）。
Shader "HD2D/EnvLit"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _PixelEdgeWidth ("Pixel Edge Width (screen px)", Range(0, 2)) = 1
        [Toggle] _SeeThrough ("See Through", Float) = 0
        _SeeThroughMaxZ ("See Through Max World Z", Float) = 100000
        _SeeThroughOpacity ("See Through Min Opacity", Range(0, 1)) = 0
        _Wave ("Wind Wave (banner)", Float) = 0
        [Toggle] _NoLocalLight ("Ignore Local Lights", Float) = 0
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [Toggle(_SPARKLE_ON)] _Sparkle ("Wet Sparkle", Float) = 0
        _SparkleMap ("Sparkle Mask (R, same UV as Texture)", 2D) = "black" {}
        _SparkleStrength ("Sparkle Strength", Float) = 2.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../Includes/HD2D_SeeThrough.hlsl"
        #include "../Includes/HD2D_PixelSampling.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_SparkleMap);
        TEXTURE2D(_HD2D_SeeThroughNearest);   // 每个屏幕像素最前面那层立面的线性深度 / 1000，见 "SeeThroughDepth" 通道

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            float4 _BaseColor;
            float _PixelEdgeWidth;
            float _SeeThrough;
            float _SeeThroughMaxZ;
            float _SeeThroughOpacity;
            float _Wave;
            float _NoLocalLight;
            float _AlphaClip;
            float _Cutoff;
            float _Sparkle;
            float4 _SparkleMap_TexelSize;
            float _SparkleStrength;
        CBUFFER_END

        // 旗帜被风吹：面片不动，贴图按正弦左右摆，顶上挂住不动、越往下摆得越大。按行取整（贴图的一行），保持像素感。
        // 贴图左右各让出一点给摆动
        float2 WindWaveUV(float2 uv)
        {
            #if defined(_ALPHATEST_ON)
            if (_Wave > 0)
            {
                float row = floor(uv.y * _BaseMap_TexelSize.w) * _BaseMap_TexelSize.y;
                float hang = 1 - row;
                float swing = sin(row * 11.0 - _Time.y * 2.6) * .55 + sin(row * 23.0 - _Time.y * 4.1) * .25;
                uv.x = (uv.x - .5) * 1.14 + .5 + swing * .07 * hang * _Wave;
            }
            #endif
            return uv;
        }

        // 旗面的褶皱：竖着的明暗条跟着风走
        half WindWaveShade(float2 uv)
        {
            #if defined(_ALPHATEST_ON)
            if (_Wave > 0)
                return 1 + .16 * _Wave * sin(uv.x * 15.0 + uv.y * 5.0 - _Time.y * 2.6) * (1.15 - uv.y);
            #endif
            return 1;
        }

        // 裁切：与受光同样的平滑像素采样取透明度，轮廓落在美术像素交界上
        void AlphaClip(float2 rawUV)
        {
            #if defined(_ALPHATEST_ON)
                float2 uv = WindWaveUV(rawUV);
                clip(min(uv.x, 1 - uv.x) + (_Wave > 0 ? 0 : 1));   // 飘动的旗帜摆出贴图的部分裁掉，轮廓才跟着摆
                clip(HD2D_SAMPLE_PIXEL(_BaseMap, sampler_BaseMap, TRANSFORM_TEX(uv, _BaseMap), _PixelEdgeWidth).a - _Cutoff);
            #endif
        }

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            float2 shadowUV : TEXCOORD1;
            float2 bakeUV : TEXCOORD2;     // 局部光源烘焙图集的纹素坐标（LocalLightBake）；没有这套 UV 的网格读到 0，按实时光源计算
        };

        // 片元在目标所在房屋的 x 范围内。只有立面部件用这个材质，壁柱、线脚等凸出结构朝左右的面也一起透
        // 挡在镜头和洞口之间的片元不管勾没勾 See Through 都透
        bool InSeeThroughHouse(float3 positionWS, float3 normalWS)
        {
            return (_SeeThrough > 0.5 && positionWS.z < _SeeThroughMaxZ && HD2DInSeeThroughHouse(positionWS)) || HD2DOpeningCut(positionWS) > 0.001;
        }

        // 片元属于半透明的部分（最下面一排以上）
        bool InSeeThroughFront(float3 positionWS, float3 normalWS)
        {
            return (_SeeThrough > 0.5 && positionWS.z < _SeeThroughMaxZ && HD2DInSeeThroughFront(positionWS)) || HD2DOpeningCut(positionWS) > 0.001;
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
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma shader_feature_local_fragment _SPARKLE_ON

            #include "HD2D_EnvLit_Lit.hlsl"

            half4 Frag(Varyings input) : SV_Target
            {
                AlphaClip(input.uv);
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
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma shader_feature_local_fragment _SPARKLE_ON

            #include "HD2D_EnvLit_Lit.hlsl"

            half4 FrontFrag(Varyings input) : SV_Target
            {
                AlphaClip(input.uv);
                clip(InSeeThroughHouse(input.positionWS, input.normalWS) ? 1 : -1);
                // 只画最前面一层：凸出结构和身后的墙不叠加，整面透明度一致
                float nearest = LOAD_TEXTURE2D(_HD2D_SeeThroughNearest, int2(input.positionCS.xy)).r;
                clip(nearest + 0.00003 - LinearEyeDepth(input.positionCS.z, _ZBufferParams) / 1000.0);
                float amount = max(_SeeThrough > 0.5 && input.positionWS.z < _SeeThroughMaxZ ? HD2DSeeThroughAmount(input.positionWS, true) : 0.0, HD2DOpeningCut(input.positionWS));
                return half4(EnvLitShade(input), max(1.0 - amount, _SeeThroughOpacity));
            }
            ENDHLSL
        }

        // 透视的最前面一层：写进单独的图，不碰场景深度，半透明通道据此只画每个像素最前面的那层
        Pass
        {
            Name "SeeThroughDepth"
            Tags { "LightMode" = "HD2DSeeThroughDepth" }
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex NearestVert
            #pragma fragment NearestFrag
            #pragma shader_feature_local _ALPHATEST_ON

            struct NearestVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            NearestVaryings NearestVert(Attributes input)
            {
                NearestVaryings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            float NearestFrag(NearestVaryings input) : SV_Target
            {
                AlphaClip(input.uv);
                clip(InSeeThroughHouse(input.positionWS, input.normalWS) ? 1 : -1);
                return LinearEyeDepth(input.positionCS.z, _ZBufferParams) / 1000.0;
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
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            DepthVaryings DepthVert(Attributes input)
            {
                DepthVaryings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half DepthFrag(DepthVaryings input) : SV_Target
            {
                AlphaClip(input.uv);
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
            #pragma shader_feature_local _ALPHATEST_ON

            struct NormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            NormalsVaryings NormalsVert(Attributes input)
            {
                NormalsVaryings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 NormalsFrag(NormalsVaryings input) : SV_Target
            {
                AlphaClip(input.uv);
                clip(InSeeThroughFront(input.positionWS, input.normalWS) ? -1 : 1);
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
