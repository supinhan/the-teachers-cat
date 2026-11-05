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
    }
}
