// 暴雨散射的一维高斯（9 个样本）。pixels：相邻样本之间的距离（1080p 像素），和目标分辨率无关。
#ifndef HD2D_SCATTER_BLUR
#define HD2D_SCATTER_BLUR
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

half4 ScatterBlur(float2 uv, float2 pixels)
{
    static const float weights[5] = { .227, .194, .121, .054, .016 };
    float2 step = pixels / float2(1080.0 * _ScreenParams.x / _ScreenParams.y, 1080.0);
    float3 sum = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb * weights[0];
    for (int i = 1; i < 5; i++)
    {
        sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv + step * i, 0).rgb * weights[i];
        sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv - step * i, 0).rgb * weights[i];
    }
    return half4(sum, 1);
}
#endif
