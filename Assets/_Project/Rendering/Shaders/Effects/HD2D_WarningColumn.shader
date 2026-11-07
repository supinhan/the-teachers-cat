// 落雷预警：半透明的像素圆柱，一张面片（UV 拉满）。横向按美术像素分格，中间半透明，往两边过渡到几乎全透；
// 由 NoteOverlayFeature 在后处理之后画，不受景深影响。自己比场景深度，再按前景房子的不透明度盖住。
Shader "HD2D/WarningColumn"
{
    Properties
    {
        _Bright ("Center", Color) = (1, .88, .42, 1)
        _Dark ("Edge", Color) = (1, .98, .9, 1)
        _WidthPixels ("Width (art px)", Float) = 32
        _Opacity ("Center Opacity", Range(0, 1)) = .5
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

            TEXTURE2D(_HD2D_OccluderFront);

            CBUFFER_START(UnityPerMaterial)
                float4 _Bright;
                float4 _Dark;
                float _WidthPixels;
                float _Opacity;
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
                float2 uv = input.positionCS.xy / _ScaledScreenParams.xy;
                float scene = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                clip(scene - LinearEyeDepth(input.positionCS.z, _ZBufferParams));
                float x = (floor(input.uv.x * _WidthPixels) + .5) / _WidthPixels * 2 - 1;
                // 圆柱的厚度：中间最厚。分八档，保持像素感
                float thickness = floor(pow(saturate(1 - x * x), 1.6) * 8 + .5) / 8;
                half occluder = LOAD_TEXTURE2D(_HD2D_OccluderFront, int2(input.positionCS.xy)).a;
                return half4(lerp(_Dark.rgb, _Bright.rgb, thickness), thickness * _Opacity * (1 - occluder));
            }
            ENDHLSL
        }

        // 光柱在后处理之后才画，单独画进暴雨散射的亮部图（StormRainFeature），才有光晕。目标是 1/2 分辨率，屏幕坐标从裁剪坐标算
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

            TEXTURE2D(_HD2D_OccluderFront);

            CBUFFER_START(UnityPerMaterial)
                float4 _Bright;
                float4 _Dark;
                float _WidthPixels;
                float _Opacity;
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
                float2 uv = input.screen.xy / input.screen.w;
                clip(LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams) - input.screen.w);
                float x = input.uv.x * 2 - 1;
                float thickness = pow(saturate(1 - x * x), 1.6);
                half occluder = SAMPLE_TEXTURE2D_LOD(_HD2D_OccluderFront, sampler_PointClamp, uv, 0).a;
                return half4(_Bright.rgb * thickness * _Opacity * (1 - occluder) * 3, 1);
            }
            ENDHLSL
        }
    }
}
