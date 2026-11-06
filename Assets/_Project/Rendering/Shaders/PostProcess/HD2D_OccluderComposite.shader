// 遮挡物图层的合成（由 OccluderLayerFeature 绘制）：图层为预乘颜色 + 不透明度，另一张存线性深度与覆盖（多重采样解析后相除）。
// 场景表面比图层更近处不叠；第二层乘 _HD2D_OccluderLayerScale；其余按模板分两次：盖在透视标记（模板第 0 位为 1：猫、猫所在房屋的正面墙）上时不透明度不超过给定值，其它地方原样叠上。
Shader "HD2D/OccluderComposite"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend One OneMinusSrcAlpha

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        TEXTURE2D(_HD2D_OccluderColor);
        TEXTURE2D(_HD2D_OccluderDepth);
        float _HD2D_OccluderOverPlayPlane;
        float _HD2D_OccluderLayerScale;   // 第二层叠回时的不透明度倍率（第一层为 1）

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
        };

        Varyings Vert(uint vertexID : SV_VertexID)
        {
            Varyings output;
            output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
            return output;
        }

        half4 Layer(float4 positionCS, float opacity)
        {
            int2 pixel = int2(positionCS.xy);
            half4 layer = LOAD_TEXTURE2D(_HD2D_OccluderColor, pixel);
            clip(layer.a - 0.001);
            float2 depth = LOAD_TEXTURE2D(_HD2D_OccluderDepth, pixel).rg;
            float layerDepth = depth.r / max(depth.g, 1e-4);
            float sceneDepth = LinearEyeDepth(SampleSceneDepth(positionCS.xy / _ScaledScreenParams.xy), _ZBufferParams);
            clip(sceneDepth - layerDepth + 0.05);   // 场景表面在前
            return layer * min(1.0, opacity / layer.a) * _HD2D_OccluderLayerScale;   // 不透明度不超过给定值；图层里已半透明的部分不再叠乘
        }
        ENDHLSL

        Pass
        {
            Name "OverPlayPlane"
            Stencil { Ref 1 ReadMask 1 Comp Equal }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varyings input) : SV_Target
            {
                return Layer(input.positionCS, _HD2D_OccluderOverPlayPlane);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Elsewhere"
            Stencil { Ref 1 ReadMask 1 Comp NotEqual }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            half4 Frag(Varyings input) : SV_Target
            {
                return Layer(input.positionCS, 1.0);
            }
            ENDHLSL
        }

        // 前景模糊（ForegroundBlur）：一个方向的高斯，叠回之前对预乘的颜色图层横竖各做一遍
        Pass
        {
            Name "Blur"
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_HD2D_OccluderBlurSource);
            float4 _HD2D_OccluderBlurStep;   // xy 方向，z 半径（像素）

            half4 Frag(Varyings input) : SV_Target
            {
                int2 pixel = int2(input.positionCS.xy);
                int2 last = int2(_ScaledScreenParams.xy) - 1;
                int2 direction = int2(_HD2D_OccluderBlurStep.xy);
                float radius = _HD2D_OccluderBlurStep.z;
                float sigma = max(radius * .5, .5);
                int reach = min((int)ceil(radius), 16);
                half4 sum = 0;
                float total = 0;
                for (int i = -reach; i <= reach; i++)
                {
                    float weight = exp(-.5 * i * i / (sigma * sigma));
                    sum += LOAD_TEXTURE2D(_HD2D_OccluderBlurSource, clamp(pixel + direction * i, int2(0, 0), last)) * weight;   // 画面边缘不透出空白
                    total += weight;
                }
                return sum / total;
            }
            ENDHLSL
        }
    }
}
