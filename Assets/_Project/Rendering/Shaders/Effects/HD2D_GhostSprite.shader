// 灵魂精灵（第 1 章的老师）：不受光的透明贴图。腿部（贴图下部）越往下越模糊、越淡，看上去没有落地。
// 模糊仍按贴图像素成格，和场景的像素风一致。_BaseColor 的不透明度由 RendererFadeTrack 写入，用来渐显渐隐。
Shader "HD2D/GhostSprite"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _BlurStart ("Blur Start (texture height, 0 is the feet)", Range(0, 1)) = .3
        _BlurRadius ("Blur Radius At Feet (texels)", Range(0, 8)) = 3.5
        _FeetAlpha ("Opacity At Feet", Range(0, 1)) = .15
        _BlurMin ("Blur Radius Everywhere (texels)", Range(0, 4)) = 0
        _Dim ("Brightness", Range(0, 1)) = 1
        _Opacity ("Opacity", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);   // sampler_PointClamp 由 Core.hlsl 提供

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_TexelSize;
                float4 _BaseColor;
                float _BlurStart;
                float _BlurRadius;
                float _FeetAlpha;
                float _BlurMin;
                float _Dim;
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
                // 每个贴图像素只取一个结果，模糊后仍然成格
                float2 uv = (floor(input.uv * _BaseMap_TexelSize.zw) + .5) * _BaseMap_TexelSize.xy;
                float t = saturate((_BlurStart - uv.y) / max(_BlurStart, 1e-3));
                float2 radius = (_BlurMin + t * _BlurRadius) * _BaseMap_TexelSize.xy;
                half4 center = SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_PointClamp, uv, 0);
                float3 sum = center.rgb * center.a;
                float alpha = center.a, weight = 1;
                if (t > 0 || _BlurMin > 0)
                {
                    // 两圈各 8 个方向取样，颜色按不透明度加权，透明处的黑色不会混进来
                    [unroll] for (int i = 0; i < 16; i++)
                    {
                        float angle = i * 3.14159265 / 8;
                        float ring = (i & 1) == 0 ? 1.0 : .5;
                        half4 c = SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_PointClamp, uv + float2(cos(angle), sin(angle)) * radius * ring, 0);
                        sum += c.rgb * c.a;
                        alpha += c.a;
                        weight += 1;
                    }
                }
                float3 color = sum / max(alpha, 1e-3);
                float a = alpha / weight * lerp(1, _FeetAlpha, t) * _BaseColor.a * _Opacity;
                clip(a - .004);
                return half4(color * _BaseColor.rgb * _Dim, a);
            }
            ENDHLSL
        }
    }
}
