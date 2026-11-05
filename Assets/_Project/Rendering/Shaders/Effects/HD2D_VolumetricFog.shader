// 分层像素体积雾（由 VolumetricFogFeature 绘制，不用于材质）。
// 通道 0 生成雾图：每个纹素是某一雾层上的一个世界像素（默认 1/32 米），按贴地高度与噪声得出浓度，分档后以有序抖动过渡；
//   光束取烘焙数据中相邻 2×2 格的受光状态插值后，同样按雾像素抖动出整格的边缘。输出预乘颜色与不透明度。
// 通道 1 合成：逐屏幕像素求视线与各雾层的交点，只累计场景表面之前的层，由近到远叠加；雾图以平滑像素采样读取。
Shader "HD2D/VolumetricFog"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        #define HD2D_FOG_MAX_SLICES 8

        // 每相机（MaterialPropertyBlock）
        float4 _HD2D_FogSlices[HD2D_FOG_MAX_SLICES];      // 窗口起点纹素 x、y，层 z，雾图中的起始行
        float4 _HD2D_FogSliceBands[HD2D_FOG_MAX_SLICES];  // x 烘焙数据中的层序号（-1 为未烘焙），y 这一层的不透明度，z 下沿离地高度
        float4 _HD2D_FogAtlasSize;                        // 1/宽、1/高、宽、高
        float4 _HD2D_FogLayout;                           // 层数、每层行数、雾像素密度、交界宽度（屏幕像素）
        float4 _HD2D_FogToLight;

        // 全局（VolumetricFog / StaticShadowBake）
        float4 _HD2D_FogParams;         // 单层不透明度、分档数、淡出高度、雾像素密度
        float4 _HD2D_FogNoise;          // 1/雾团大小、起伏强度、前向散射、按世界 y 淡出的高度（0 为用烘焙的贴地高度）
        float4 _HD2D_FogWind;           // 风速（纹素/秒）xy、步进帧率、下沿摆动幅度
        float4 _HD2D_FogLitColor;
        float4 _HD2D_FogShadowColor;
        float4 _HD2D_FogShaftParams;    // 烘焙区域起点（米）xy、烘焙密度、是否有效
        float4 _HD2D_FogShaftSize;      // 每层宽、高（纹素），高度层序号，下沿渐变高度
        float4 _HD2D_StaticShadowParams;
        float _HD2D_FogDepthFade;       // 雾层按深度渐入的距离（米）
        TEXTURE2D(_HD2D_FogShaftAtlas);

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
        ENDHLSL

        Pass
        {
            Name "Generate"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), u.x),
                            lerp(Hash21(i + float2(0, 1)), Hash21(i + 1.0), u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float value = 0.0, amplitude = 0.5;
                [unroll] for (int octave = 0; octave < 3; octave++)
                {
                    value += amplitude * ValueNoise(p);
                    p = p * 2.03 + 17.1;
                    amplitude *= 0.5;
                }
                return value / 0.875;
            }

            float Bayer4(int2 texel)
            {
                static const float matrix4[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
                int2 i = texel & 3;
                return (matrix4[i.y * 4 + i.x] + 0.5) / 16.0;
            }

            float TexelNoise(int2 texel)
            {
                return frac(sin(dot(float2(texel), float2(12.9898, 78.233))) * 43758.5453);
            }

            bool InShaftRegion(int2 t)
            {
                return all(t >= 0) && t.x < (int)_HD2D_FogShaftSize.x && t.y < (int)_HD2D_FogShaftSize.y;
            }

            // 烘焙格的受光状态：编码与 StaticShadowBake 相同，扫动进度与碎点范围共用静态阴影的参数
            float ShaftTexel(int2 t, int band)
            {
                if (band < 0 || !InShaftRegion(t)) return 1.0;
                int2 p = int2(t.x, t.y + band * (int)_HD2D_FogShaftSize.y);
                float value = round(LOAD_TEXTURE2D(_HD2D_FogShaftAtlas, p).r * 255.0);
                float litA = step(127.5, value);
                float code = value - litA * 128.0;
                float time = lerp(code / 126.0, TexelNoise(p), _HD2D_StaticShadowParams.z);
                float switched = step(code, 126.5) * step(time, _HD2D_StaticShadowParams.y);
                return abs(litA - switched);
            }

            // 离最近的地面（上表面）的高度，米；0–254 对应 0–8 米，255 为附近没有地面
            float HeightTexel(int2 t)
            {
                if (!InShaftRegion(t)) return 8.0;
                int2 p = int2(t.x, t.y + (int)_HD2D_FogShaftSize.z * (int)_HD2D_FogShaftSize.y);
                float value = round(LOAD_TEXTURE2D(_HD2D_FogShaftAtlas, p).r * 255.0);
                return value > 254.5 ? 8.0 : value / 254.0 * 8.0;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                int2 pixel = int2(input.positionCS.xy);
                int rows = (int)_HD2D_FogLayout.y;
                int slot = pixel.y / rows;
                if (slot >= (int)_HD2D_FogLayout.x) return 0;
                float4 slice = _HD2D_FogSlices[slot];
                int band = (int)_HD2D_FogSliceBands[slot].x;
                float texelsPerMeter = _HD2D_FogParams.w;
                int2 worldTexel = int2(slice.xy) + int2(pixel.x, pixel.y - slot * rows);
                float2 position = (float2(worldTexel) + 0.5) / texelsPerMeter;

                // 烘焙数据：相邻 2×2 格插值
                float baked = _HD2D_FogShaftParams.w;
                float2 shaft = (position - _HD2D_FogShaftParams.xy) * _HD2D_FogShaftParams.z - 0.5;
                int2 s = int2(floor(shaft));
                float2 f = shaft - s;
                float height = 0.0, visible = 1.0;
                if (baked > 0.5)
                {
                    height = lerp(lerp(HeightTexel(s), HeightTexel(s + int2(1, 0)), f.x),
                                  lerp(HeightTexel(s + int2(0, 1)), HeightTexel(s + int2(1, 1)), f.x), f.y);
                    visible = lerp(lerp(ShaftTexel(s, band), ShaftTexel(s + int2(1, 0), band), f.x),
                                   lerp(ShaftTexel(s + int2(0, 1), band), ShaftTexel(s + int2(1, 1), band), f.x), f.y);
                }

                // 浓度：贴地淡出 × 噪声。流动按步进帧率整格平移
                float stepIndex = floor(_Time.y * _HD2D_FogWind.z);
                int2 drift = int2(round(_HD2D_FogWind.xy * stepIndex / _HD2D_FogWind.z));
                float2 noisePosition = (float2(worldTexel - drift) + 0.5) / texelsPerMeter * _HD2D_FogNoise.x;
                float noise = Fbm(noisePosition * float2(1.0, 2.2) + slice.z * 3.7);
                float heightFade = _HD2D_FogNoise.w > 0.0 ? 1.0 - smoothstep(0.0, _HD2D_FogNoise.w, position.y) : 1.0 - smoothstep(0.0, _HD2D_FogParams.z, height);
                // 离地的雾层：下沿高度随机摆动（随风平移、缓慢起伏），下沿往上渐变到全浓，贴地的层（高度 0）不处理
                float lift = _HD2D_FogSliceBands[slot].z;
                if (lift > 0.0)
                {
                    float swayX = (float(worldTexel.x - drift.x) + 0.5) / texelsPerMeter * 0.22;
                    float swayTime = stepIndex / _HD2D_FogWind.z * 0.12;
                    float sway = (Fbm(float2(swayX, slice.z * 1.7 + swayTime)) - 0.5) * 2.0;
                    float bottom = lift + sway * min(_HD2D_FogWind.w, lift);
                    heightFade *= smoothstep(bottom, bottom + _HD2D_FogShaftSize.w, position.y);
                }
                float density = heightFade * saturate(lerp(1.0, noise * 1.6, _HD2D_FogNoise.y));

                float levels = _HD2D_FogParams.y;
                float level = min(floor(saturate(density) * levels + Bayer4(worldTexel)), levels) / levels;
                float alpha = level * _HD2D_FogSliceBands[slot].y;

                // 光束：插值后的受光程度按雾像素抖动成整格
                float lit = step(Bayer4(worldTexel + int2(2, 1)), visible);
                float3 view = normalize(float3(position, slice.z) - _WorldSpaceCameraPos);
                float g = _HD2D_FogNoise.z;
                float cosine = dot(view, _HD2D_FogToLight.xyz);
                // Henyey-Greenstein 相函数，以垂直于光线方向时为 1
                float phase = pow((1.0 + g * g) / max(1.0 + g * g - 2.0 * g * cosine, 1e-4), 1.5);
                float3 color = lerp(_HD2D_FogShadowColor.rgb, _HD2D_FogLitColor.rgb * clamp(phase, 0.5, 2.0), lit);
                return half4(color * alpha, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Composite"
            Blend One SrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../Includes/HD2D_PixelSampling.hlsl"

            TEXTURE2D(_HD2D_FogAtlas);
            SAMPLER(sampler_HD2D_FogAtlas);

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.positionCS.xy / _ScaledScreenParams.xy;
                float depth = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                float3 scene = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 camera = _WorldSpaceCameraPos;
                float3 ray = scene - camera;
                float sceneDistance = length(ray);
                float3 direction = ray / max(sceneDistance, 1e-5);
                float dz = abs(direction.z) < 1e-4 ? 1e-4 : direction.z;

                float3 inscatter = 0.0;
                float transmittance = 1.0;
                [unroll] for (int k = 0; k < HD2D_FOG_MAX_SLICES; k++)
                {
                    float4 slice = _HD2D_FogSlices[k];
                    float t = clamp((slice.z - camera.z) / dz, -1e4, 1e4);
                    float valid = step(k + 0.5, _HD2D_FogLayout.x) * step(0.0, t) * step(t, sceneDistance);
                    float2 hit = camera.xy + direction.xy * t;
                    float2 texel = hit * _HD2D_FogLayout.z - slice.xy + float2(0.0, slice.w);
                    float2 atlasUV = HD2DPixelUV(texel * _HD2D_FogAtlasSize.xy, _HD2D_FogAtlasSize, _HD2D_FogLayout.w);
                    // 表面刚过雾层时只吃一点雾，到雾层后 _HD2D_FogDepthFade 米才吃满：凸出的水管、线脚和身后的墙雾量接近，不会显出线来
                    float depthFade = saturate((scene.z - slice.z) / max(_HD2D_FogDepthFade, 1e-3));
                    float4 fog = SAMPLE_TEXTURE2D_LOD(_HD2D_FogAtlas, sampler_HD2D_FogAtlas, atlasUV, 0) * valid * depthFade;
                    inscatter += transmittance * fog.rgb;
                    transmittance *= 1.0 - fog.a;
                }
                return half4(inscatter, transmittance);
            }
            ENDHLSL
        }
    }
}
