// 精灵：像素贴图的面片，平滑像素采样（像素内部锐利、交界处在约 1 个屏幕像素内混合），
// 轮廓用透明度转覆盖（配合 MSAA）抗锯齿；阴影、深度通道仍按 _Cutoff 硬裁切。
// _BaseColor 可由 StaticShadowProbe 经 MaterialPropertyBlock 改为影子色；翻转由 PlayerVisual 改 _BaseMap 的缩放与偏移。
// 受光：主光源按包裹漫反射计算（面片始终朝向相机，逆光时不致全黑），实时阴影在精灵中心取一次、整只同明同暗；
// 小光源（点光源、聚光灯，含 Forward+）逐美术像素计算：取光的位置吸附到 1/32 米网格，光斑边缘按像素整格。
// 轮廓高光只来自小光源：在其范围内按每个美术像素到光源的距离衰减，太阳不产生。
Shader "HD2D/SpriteLit"
{
    Properties
    {
        _BaseMap ("Sprite", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _WetResponse ("Wet Response (cat only)", Range(0, 1)) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        _PixelEdgeWidth ("Pixel Edge Width (screen px)", Range(0, 2)) = 1
        _LightWrap ("Light Wrap", Range(0, 1)) = 0.5
        _PixelsPerUnit ("Lighting Pixels Per Unit", Float) = 32
        [Header(Rim Highlight)]
        _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        _RimIntensity ("Rim Intensity", Range(0, 4)) = 1
        _RimWidth ("Rim Width (art px)", Range(1, 3)) = 3
        _RimThreshold ("Rim Light Side Threshold", Range(0, 1)) = 0
        _RimAlbedo ("Rim Albedo Tint", Range(0, 1)) = 0.5
        _RimFalloff ("Rim Distance Falloff", Range(0.25, 4)) = 1
        _LocalLightMax ("Local Light Limit", Range(0.1, 4)) = 0.75
        _RimMax ("Rim Limit", Range(0, 1)) = 0.4
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../Includes/HD2D_PixelSampling.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            float4 _BaseColor;
            float _Cutoff;
            float _PixelEdgeWidth;
            float _LightWrap;
            float _PixelsPerUnit;
            float4 _RimColor;
            float _RimIntensity;
            float _RimWidth;
            float _RimThreshold;
            float _RimAlbedo;
            float _RimFalloff;
            float _LocalLightMax;
            float _RimMax;
            float _WetResponse;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
        };

        half4 SampleSprite(float2 uv)
        {
            float2 st = TRANSFORM_TEX(uv, _BaseMap);
            return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, HD2DPixelUV(st, _BaseMap_TexelSize, _PixelEdgeWidth));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Stencil { Ref 1 WriteMask 1 Comp Always Pass Replace }   // 游玩平面标记：挡在前面的房屋在角色上改为半透明
            AlphaToMask On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.uv = input.uv;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                return output;
            }

            // 包裹漫反射：w = 0 为普通 Lambert，w = 1 时背光一侧仍有一半亮度
            half Wrap(float3 normalWS, float3 lightDirection)
            {
                return saturate((dot(normalWS, lightDirection) + _LightWrap) / (1 + _LightWrap));
            }

            half3 AdditionalLight(Light light, float3 normalWS)
            {
                return light.color * (light.distanceAttenuation * light.shadowAttenuation) * Wrap(normalWS, light.direction);
            }

            // 轮廓高光：把指向光源的方向投到面片平面上，沿该方向按整美术像素向外查 _RimWidth 格，
            // 遇到透明像素即为朝光一侧的轮廓边。光源几乎正对或正背面片（平面内分量小于 _RimThreshold）时不亮。
            struct RimFrame
            {
                float2 texel;   // 当前美术像素中心（贴图坐标）
                float3 right, up;
                float2 flip;    // _BaseMap 缩放的符号：翻转后贴图方向与世界方向相反
            };

            half SpriteAlphaAt(float2 st)
            {
                if (any(st < 0) || any(st > 1)) return 0;
                return SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, st, 0).a;
            }

            half RimMask(RimFrame frame, float3 lightDirection)
            {
                float2 d = float2(dot(lightDirection, frame.right), dot(lightDirection, frame.up));
                float planar = length(d);
                if (planar < max(_RimThreshold, 1e-3)) return 0;
                d = d * frame.flip / max(abs(d.x), abs(d.y));   // 切比雪夫单位步长：每步正好跨一格（斜向跨对角格）
                // 离轮廓越近越亮：第 1 格遇到透明为满亮，往里每深一格减一档
                half edge = 0;
                int width = (int)round(_RimWidth);
                [unroll] for (int k = 3; k >= 1; k--)
                    if (k <= width && SpriteAlphaAt(frame.texel + round(d * k) * _BaseMap_TexelSize.xy) < _Cutoff)
                        edge = (half)(width - k + 1) / width;
                return edge * saturate((planar - _RimThreshold) / max(1 - _RimThreshold, 1e-3) * 2);
            }

            // 点光源与聚光灯的轮廓高光按每个美术像素到光源的距离衰减：(1 - 距离 / 范围) ^ _RimFalloff。
            // 不用 URP 的平方反比衰减：靠近光源时会远大于 1，整条轮廓同时饱和成白色。
            half RimDistanceFalloff(uint loopIndex, float3 pixelWS)
            {
                #if USE_CLUSTER_LIGHT_LOOP
                    int index = loopIndex;
                #else
                    int index = GetPerObjectLightIndex(loopIndex);
                #endif
                #if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
                    float4 lightPosition = _AdditionalLightsBuffer[index].position;
                    float rangeTerm = _AdditionalLightsBuffer[index].attenuation.x;
                #else
                    float4 lightPosition = _AdditionalLightsPosition[index];
                    float rangeTerm = _AdditionalLightsAttenuation[index].x;
                #endif
                if (lightPosition.w == 0) return 0;   // 平行光不产生轮廓高光
                float range = rsqrt(max(rangeTerm, 1e-6));   // attenuation.x = 1 / 范围²
                return pow(saturate(1 - distance(lightPosition.xyz, pixelWS) / range), _RimFalloff);
            }

            float _HD2D_CatWet;   // CatWetness 写，没有这个组件的章节是 0

            half4 Frag(Varyings input) : SV_Target
            {
                half4 sprite = SampleSprite(input.uv);
                // 透明度在阈值附近收窄到约 1 个屏幕像素宽，交给 MSAA 覆盖率形成平滑轮廓
                half alpha = saturate((sprite.a - _Cutoff) / max(fwidth(sprite.a), 1e-4) + 0.5);
                float3 normalWS = normalize(input.normalWS);
                half3 albedo = sprite.rgb * _BaseColor.rgb;
                // 淋湿：毛色压暗、偏冷、饱和度降低，毛贴成一缕一缕（竖着的暗条）；水光在最后按自发光加，不看光源
                // 猫贴图是 5 倍图（PPU 160），1 美术像素 = 5 纹素
                half wet = _HD2D_CatWet * _WetResponse * (1 - smoothstep(.1, .25, sprite.r - sprite.b));   // 毛是黑白灰，彩色的眼睛不算毛
                float2 wetCell = floor(TRANSFORM_TEX(input.uv, _BaseMap) * _BaseMap_TexelSize.zw / 5);
                float wetColumn = frac(sin(wetCell.x * 12.9898) * 43758.5453);
                half wetStrand = step(.45, wetColumn) * step(.3, frac((wetCell.y + wetColumn * 23) / (3 + floor(wetColumn * 5))));
                albedo = lerp(albedo, dot(albedo, half3(.3, .59, .11)) * half3(.62, .68, .78), wet * .75);
                albedo *= 1 - wet * wetStrand * .4;

                // 主光源：阴影在精灵中心（沿光线方向略抬起，避开自身投影）取一次
                float3 centerWS = TransformObjectToWorld(float3(0, 0, 0));
                Light mainLight = GetMainLight();
                float4 shadowCoord = TransformWorldToShadowCoord(centerWS + mainLight.direction * 0.3);
                half mainShadow = MainLightRealtimeShadow(shadowCoord);
                half3 lighting = SampleSH(normalWS) + mainLight.color * Wrap(normalWS, mainLight.direction) * mainShadow;

                RimFrame rim;
                float2 st = TRANSFORM_TEX(input.uv, _BaseMap);
                rim.texel = (floor(st * _BaseMap_TexelSize.zw) + 0.5) * _BaseMap_TexelSize.xy;
                rim.right = normalize(TransformObjectToWorldDir(float3(1, 0, 0)));
                rim.up = normalize(TransformObjectToWorldDir(float3(0, 1, 0)));
                rim.flip = sign(_BaseMap_ST.xy);
                half3 localLight = 0;   // 小光源的漫反射，单独累计后再限亮
                half3 rimLight = 0;   // 轮廓高光只来自小光源，且只在其范围内（太阳与其他平行光不产生）

                // 小光源：在吸附到美术像素网格的位置上取光
                float3 pixelWS = (floor(input.positionWS * _PixelsPerUnit) + 0.5) / _PixelsPerUnit;
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = pixelWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    #if USE_CLUSTER_LIGHT_LOOP
                        for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                            localLight += AdditionalLight(GetAdditionalLight(lightIndex, pixelWS), normalWS);
                    #endif
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light punctual = GetAdditionalLight(lightIndex, pixelWS);
                        localLight += AdditionalLight(punctual, normalWS);
                        rimLight += punctual.color * punctual.shadowAttenuation * RimDistanceFalloff(lightIndex, pixelWS) * RimMask(rim, punctual.direction);
                    LIGHT_LOOP_END
                #endif

                // 柔和饱和：强光下趋近 1 而不是直接截断，近处与远处仍分得出明暗
                // 限亮：离灯再近也只到上限，猫不会像镜子一样发白；上限内仍随距离变化
                lighting += _LocalLightMax * (1 - exp(-localLight / _LocalLightMax));
                half3 rimColor = _RimMax * (1 - exp(-rimLight * _RimIntensity)) * _RimColor.rgb * lerp(1, albedo, _RimAlbedo);
                rimColor *= 1 - wet * lerp(.55, .9, wetStrand);   // 湿了之后灯的轮廓光退下去，并跟着毛缕断开
                half3 color = MixFog(albedo * lighting + rimColor, input.fogFactor);
                if (wet > 0)
                {
                    // 水痕：暗淡的竖条沿毛缕慢慢往下流，按美术像素走（每秒 3 步）
                    float runColumn = frac(sin((wetCell.x + 17) * 12.9898) * 43758.5453);
                    half run = step(.4, runColumn) * step(frac((wetCell.y + floor(_Time.y * 3) + runColumn * 31) / 7), .55);
                    color += half3(.3, .38, .5) * wet * run * .11;
                }
                return half4(color, alpha);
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
                output.uv = input.uv;
                return output;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                clip(SampleSprite(input.uv).a - _Cutoff);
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

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            DepthVaryings DepthVert(Attributes input)
            {
                DepthVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half DepthFrag(DepthVaryings input) : SV_Target
            {
                clip(SampleSprite(input.uv).a - _Cutoff);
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

            struct NormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            NormalsVaryings NormalsVert(Attributes input)
            {
                NormalsVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 NormalsFrag(NormalsVaryings input) : SV_Target
            {
                clip(SampleSprite(input.uv).a - _Cutoff);
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
