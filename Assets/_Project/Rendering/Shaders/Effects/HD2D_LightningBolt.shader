// 闪电网格（LightningBoltView 生成）：不受光、叠加发光，顶点透明度区分白色主芯和外面的冷色光晕，顶点 r 是横截面上的边缘淡出。
Shader "HD2D/LightningBolt"
{
    Properties
    {
        _Core ("Core", Color) = (1, 1, 1, 1)
        _Glow ("Glow", Color) = (.45, .62, 1, 1)
        _Brightness ("Brightness", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        ZWrite Off
        Cull Off
        Blend One One

        Pass
        {
            Name "Forward"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Core;
                half4 _Glow;
                float _Brightness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // color.r：横截面上中间 1、边上 0。主芯收得快、边缘窄，光晕按平方淡出
                half edge = input.color.r;
                half3 color = input.color.a > .5 ? _Core.rgb * 2.5 * saturate(edge * 2.5) : _Glow.rgb * .55 * edge * edge;
                return half4(color * _Brightness, 1);
            }
            ENDHLSL
        }
    }
}
