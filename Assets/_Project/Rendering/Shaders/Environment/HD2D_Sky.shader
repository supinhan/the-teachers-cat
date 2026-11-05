// 像素天空：分档渐变、夕阳光晕、星空与飘动的云层。
// 颜色与太阳方向由 SkyController 写入 _HD2D_ 全局参数；本材质只保存像素化相关的常量。
// 天空盒不参与阴影与深度，因此不含 ShadowCaster / DepthOnly / DepthNormals 通道。
Shader "HD2D/Sky"
{
    Properties
    {
        _PixelRows ("Art Pixel Rows On Screen", Float) = 360
        _Bands ("Gradient Bands", Float) = 12
        _SunRadius ("Sun Radius (deg)", Float) = 1.4
        _StarDensity ("Star Density", Float) = 650
        _CloudCoverage ("Cloud Coverage", Range(0, 1)) = 0.5
        _CirrusAmount ("Cirrus Amount", Range(0, 1)) = 0.6
        _CloudScale ("Cloud Scale", Float) = 1.4
        _CloudSpeed ("Cloud Drift Speed", Float) = 0.02
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Includes/HD2D_Horizon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _PixelRows;
                float _Bands;
                float _SunRadius;
                float _StarDensity;
                float _CloudCoverage;
                float _CirrusAmount;
                float _CloudScale;
                float _CloudSpeed;
            CBUFFER_END

            float4 _HD2D_SkyZenith;
            float4 _HD2D_SkyAbyss;
            float4 _HD2D_SunColor;    // 日轮，HDR

            static const float kBayer4[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
            static const float kCloudHorizonLift = 0.1;   // 云平面投影的仰角下限偏移（约 6°）

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            float Bayer(float2 cell)
            {
                uint2 p = (uint2)cell & 3;
                return (kBayer4[p.y * 4 + p.x] + 0.5) / 16.0;
            }

            // 有序抖动的分档：档与档之间以 Bayer 点阵过渡
            float Band(float x, float bands, float dither)
            {
                return saturate(floor(x * bands + dither) / bands);
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float AngleDeg(float3 a, float3 b)
            {
                return degrees(acos(clamp(dot(a, b), -1.0, 1.0)));
            }

            // 椭圆距离：水平方向拉宽，光晕沿地平线铺开
            float GlowDistance(float3 dir, float3 body)
            {
                float dElev = degrees(asin(clamp(dir.y, -1.0, 1.0)) - asin(clamp(body.y, -1.0, 1.0)));
                float dAz = degrees(atan2(dir.x, dir.z) - atan2(body.x, body.z));
                dAz = dAz - 360.0 * round(dAz / 360.0);
                return length(float2(dAz * 0.55, dElev));
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // 各倍频以不同速度漂移，云形在飘动中缓慢变化。
            // footprint 为一个美术像素在噪声坐标中跨过的长度：某一倍频的起伏小于像素时会变成随机噪点，
            // 因此按其频率逐渐换成平均值 0.5（越近地平线，保留的倍频越少）
            float CloudFbm(float2 p, float time, float footprint)
            {
                float sum = 0.0;
                float amp = 0.5;
                float frequency = 1.0;
                for (int i = 0; i < 4; i++)
                {
                    float keep = 1.0 - smoothstep(0.25, 0.6, footprint * frequency);
                    sum += lerp(0.5, ValueNoise(p + float2(time * (1.0 + i * 0.6), time * 0.15 * i)), keep) * amp;
                    p = p * 2.03 + float2(17.1, 9.7);
                    amp *= 0.5;
                    frequency *= 2.03;
                }
                return sum;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // 以美术像素为单位取样：同一像素块内方向相同
                float block = max(1.0, round(_ScreenParams.y / _PixelRows));
                float2 cell = floor(input.positionCS.xy / block);
                float2 uv = (cell + 0.5) * block / _ScreenParams.xy;
                float3 world = ComputeWorldSpacePosition(uv, 0.5, UNITY_MATRIX_I_VP);
                float3 dir = normalize(world - _WorldSpaceCameraPos);
                float dither = Bayer(cell);

                float3 tilted = TiltToHorizon(dir);
                float rel = asin(clamp(tilted.y, -1.0, 1.0));
                float above = Band(saturate(rel / radians(28.0)), _Bands, dither);
                float below = Band(saturate(-rel / radians(18.0)), _Bands * 0.5, dither);
                float3 color = rel >= 0.0
                    ? lerp(_HD2D_SkyHorizon.rgb, _HD2D_SkyZenith.rgb, sqrt(above))
                    : lerp(_HD2D_SkyHorizon.rgb, _HD2D_SkyAbyss.rgb, below);

                float3 sun = _HD2D_SunDir.xyz;
                float sunVis = _HD2D_SunDir.w;

                // 夕阳：宽光晕 + 贴近地平线的暖带
                float sunGlowDist = GlowDistance(dir, sun);
                float sunGlow = exp(-sunGlowDist / 9.0) * 0.75 + exp(-sunGlowDist / 2.6) * 0.6;
                float dAzSun = abs(degrees(atan2(dir.x, dir.z) - atan2(sun.x, sun.z)));
                sunGlow += exp(-abs(degrees(rel)) / 3.0) * exp(-dAzSun / 45.0) * 0.5;
                sunGlow = Band(saturate(sunGlow * _HD2D_SunGlow.a * sunVis), _Bands, dither);
                color = lerp(color, _HD2D_SunGlow.rgb, sunGlow);

                // 星空：方向网格上的稀疏亮点，夜晚且在地平线以上才出现
                float3 starCell = floor(dir * _StarDensity);
                float star = step(0.9965, Hash(starCell));
                float twinkle = 0.6 + 0.4 * sin(_Time.y * (2.0 + Hash(starCell + 7.0) * 3.0) + Hash(starCell + 3.0) * 6.28);
                star *= twinkle * saturate(rel / radians(3.0)) * _HD2D_SkyParams.y;
                color += star * float3(0.78, 0.96, 1.0);   // 偏青的星光

                // 日轮
                float sunAngle = AngleDeg(dir, sun);
                color = lerp(color, _HD2D_SunColor.rgb, step(sunAngle, _SunRadius) * sunVis);

                // 云层：地平线上方单位高度的平面，取视线与平面的交点，远处按透视压缩并汇聚到地平线；
                // 贴近地平线处距离趋于无穷，逐渐淡入地平线的雾气，避免噪声挤成闪烁的细纹。
                // 地平线仰角随镜头升降每帧变化，平面坐标对仰角的变化率为 1/h²：h 加一段下限偏移，贴近地平线的云不会随镜头移动大幅滑动
                float h = max(tilted.y, 0.0) + kCloudHorizonLift;
                float2 plane = tilted.xz / h;
                float time = _Time.y * _CloudSpeed;
                float horizonFade = smoothstep(0.0, 0.05, tilted.y);

                // 一个美术像素的视角（弧度）在云平面上对应的长度：平面坐标对仰角的导数为 1/sin²
                float blockAngle = 2.0 * atan(1.0 / UNITY_MATRIX_P._m11) * block / _ScreenParams.y;
                float footprint = blockAngle / max(h * h, 1e-5) * _CloudScale;
                float cirrusFootprint = footprint * 1.32;
                // 连最大的云团都小于几个像素时只剩噪点，整体淡出到天空
                float cumulusLod = 1.0 - smoothstep(0.3, 0.8, footprint);
                float cirrusLod = 1.0 - smoothstep(0.3, 0.8, cirrusFootprint);

                // 太阳在云平面上的水平方向：朝光一侧的边缘被照亮
                float2 toSun = normalize(TiltToHorizon(sun).xz + 1e-4);

                float2 cumulusUV = plane * _CloudScale;
                float cumulus = CloudFbm(cumulusUV, time, footprint);
                float cumulusAlpha = saturate((cumulus - (1.0 - _CloudCoverage) * 0.75) * 3.2);
                float cumulusLight = saturate((cumulus - CloudFbm(cumulusUV + toSun * 0.12, time, footprint)) * 6.0 + 0.45);

                float2 cirrusUV = plane * _CloudScale * float2(0.35, 2.2) * 0.6 + 31.0;
                float cirrus = CloudFbm(cirrusUV, time * 0.5, cirrusFootprint);
                float cirrusAlpha = saturate((cirrus - 0.55) * 2.5) * _CirrusAmount * 0.6;

                float3 shadowColor = lerp(_HD2D_SkyZenith.rgb, _HD2D_SkyAbyss.rgb, 0.55) * 0.85;
                float3 litColor = lerp(_HD2D_SkyHorizon.rgb, _HD2D_SkyZenith.rgb, 0.25) * 1.05;
                float sunNear = exp(-sunGlowDist / 14.0);
                litColor += _HD2D_SunGlow.rgb * _HD2D_SunGlow.a * sunVis * (0.25 + 1.4 * sunNear);

                float cumulusShade = Band(cumulusLight, 4.0, dither);
                float3 cumulusColor = lerp(shadowColor, litColor, cumulusShade);
                // 薄边透光：靠近太阳的云边泛亮
                cumulusColor += litColor * (1.0 - cumulusAlpha) * sunNear * sunVis * 0.6;
                float3 cirrusColor = lerp(litColor, shadowColor, 0.25);

                color = lerp(color, cirrusColor, Band(cirrusAlpha * horizonFade * cirrusLod, 4.0, dither));
                color = lerp(color, cumulusColor, Band(cumulusAlpha * horizonFade * cumulusLod, 4.0, dither));

                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
