// 音符：不受光的硬边贴图，只由 NoteOverlayFeature 在后处理之后画，不受景深和泛光影响。
// 不进深度：自己比场景深度（挡在前面的平台、猫盖住它），再按前景房子的不透明度盖住（房子半透明时透出来）。
Shader "HD2D/NoteSprite"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "AfterPost"
            Tags { "LightMode" = "HD2DAfterPost" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap);   // sampler_PointClamp 由 Core.hlsl 提供
            TEXTURE2D(_HD2D_OccluderFront);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_PointClamp, input.uv, 0);
                clip(color.a - .5);
                float2 uv = input.positionCS.xy / _ScaledScreenParams.xy;
                float scene = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                clip(scene - LinearEyeDepth(input.positionCS.z, _ZBufferParams) + .05);
                half occluder = LOAD_TEXTURE2D(_HD2D_OccluderFront, int2(input.positionCS.xy)).a;
                return half4(color.rgb * _BaseColor.rgb, 1 - occluder);
            }
            ENDHLSL
        }

        // 音符在后处理之后才画，暴雨的散射看不到它：单独画进散射的亮部图（StormRainFeature），和灯一样化开。目标是 1/2 分辨率，屏幕坐标从裁剪坐标算
        Pass
        {
            Name "ScatterSource"
            Tags { "LightMode" = "HD2DScatterSource" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend One One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_BaseMap);
            TEXTURE2D(_HD2D_OccluderFront);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 screen : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.screen = ComputeScreenPos(output.positionCS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_LinearClamp, input.uv, 0);
                clip(color.a - .5);
                float2 uv = input.screen.xy / input.screen.w;
                clip(LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams) - input.screen.w + .05);
                half occluder = SAMPLE_TEXTURE2D_LOD(_HD2D_OccluderFront, sampler_PointClamp, uv, 0).a;
                return half4(color.rgb * _BaseColor.rgb * (1 - occluder) * 1.6, 1);
            }
            ENDHLSL
        }
    }
}
