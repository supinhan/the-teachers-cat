// 暴雨全屏通道（由 StormRainFeature 绘制，不用于材质）。
// 平面光：按深度分几层，越远越多混入雾色，暗部偏冷、亮部偏暖，让前后景像一层层剪影。
// 雨：四层竖直往下的雨丝，每层在自己的距离上跟世界对齐（镜头移动有视差），被比它近的场景挡住；低频噪声让雨丝成片、一阵阵扫过。
// 每层一帧的下落量不到格子高的一半（30 帧也是），否则看着像往上走。
// 雨幕：猫身后两层大片的雨帘（不是一根根雨丝），帘子一阵阵往下掉，里面是往下流的细竖纹，分档成像素。
// 地面水反光：不看光源（自发光）。积水的像素按镜像视线找到身后立面上的那一点，把那里亮的颜色加回来，窗和灯自然倒映在水里，水面有波纹。
// 光源散射：场景里亮的暖色（灯、窗）降采样后两档模糊叠回去，像透过雨雾化开（后面几个 Pass，由 StormRainFeature 按顺序绘制）。
// 雨丝的颜色取它后面的场景颜色，窗光和灯下的雨是暖的；闪光时离落雷越近越亮。
Shader "HD2D/StormRain"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        Pass
        {
            Name "StormRain"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float4 _HD2D_Storm;       // x 雨量，z 时间，w 镜头到猫所在平面的距离
            float4 _HD2D_StormFlash;  // x 落雷闪光，y、z 落雷的世界 x、z，w 远处打闪
            float4 _HD2D_StormHaze;
            float4 _HD2D_StormPlanes; // x 猫所在平面的距离，y 分层范围，z 最远的雾色比例，w 冷暖强度
            TEXTURE2D(_HD2D_OccluderFront);
            TEXTURE2D(_HD2D_SeeThroughNearest);   // 透视立面最前面一层的线性深度 / 1000，没有时是 1

            #define LAYERS 4
            #define PIXEL 2.0   // 雨丝的像素大小（1080p 下的屏幕像素）
            static const float3 FlashColor = float3(.78, .87, 1.0);

            float Hash(float2 p)
            {
                p = frac(p * float2(.1031, .1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            float Noise(float x)
            {
                float i = floor(x), f = frac(x);
                f = f * f * (3 - 2 * f);
                return lerp(Hash(float2(i, 7)), Hash(float2(i + 1, 7)), f);
            }

            float Noise2(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            // 这个距离上的屏幕坐标：跟世界对齐，镜头移动有视差
            float2 WorldAligned(float2 screen, float plane, float pixel)
            {
                float pixelsPerMeter = abs(UNITY_MATRIX_P[1][1]) * 540.0 / plane;   // 画到中间贴图时投影上下翻转，这一项是负的
                float2 p = screen + float2(_WorldSpaceCameraPos.x, _WorldSpaceCameraPos.y) * pixelsPerMeter;
                return floor(p / pixel) * pixel;
            }

            // 一层雨丝：plane 距离（米）、cell 每根雨丝一格的宽高（1080p 像素）、speed 下落（像素/秒）、streak 雨丝占格子高的比例
            float RainLayer(float2 screen, float plane, float2 cell, float speed, float streak, float density, float seed)
            {
                float2 p = WorldAligned(screen, plane, PIXEL);
                float curtain = smoothstep(.2, .75, Noise(p.x / 340.0 + _HD2D_Storm.z * .2 + seed));
                float column = floor(p.x / cell.x);
                float random = Hash(float2(column, seed));
                float v = (p.y + _HD2D_Storm.z * speed * (.85 + .3 * random)) / cell.y + random * 91.0;
                float slot = floor(v);
                float present = step(Hash(float2(column + seed, slot)), density * lerp(.35, 1.0, curtain));
                float f = frac(v);
                float thin = step(frac(p.x / cell.x), PIXEL / cell.x + .001);
                // v 随时间增大，往下落：f 小的一头在下面，是雨滴的头，尾巴往上淡
                return present * thin * step(f, streak) * (1 - f / streak * .75) * lerp(.55, 1.0, curtain);
            }

            // 一层雨帘：0 到 1，分四档
            float Sheet(float2 screen, float plane, float scale, float seed)
            {
                float2 p = WorldAligned(screen, plane, 4.0);
                float t = _HD2D_Storm.z;
                float broad = Noise2(float2(p.x / (420.0 * scale) + t * .05 + seed, (p.y + t * 300.0) / (1500.0 * scale)));
                broad = .6 * broad + .4 * Noise2(float2(p.x / (170.0 * scale) - t * .03 + seed * 3.1, (p.y + t * 520.0) / (800.0 * scale)));
                float sheet = smoothstep(.36, .68, broad);
                float column = floor(p.x / 8.0);
                float random = Hash(float2(column, seed));
                float fine = Noise((p.y + t * (620.0 + 500.0 * random)) / (110.0 + 170.0 * random) + random * 57.0);
                return floor(sheet * (.4 + .6 * fine) * 4.0 + .5) / 4.0;
            }

            // 地面水反光：positionCS 用来读前景房子的覆盖度
            float3 GroundReflection(float2 uv, float3 world, float eye, float4 positionCS)
            {
                float3 normal = normalize(cross(ddx(world), ddy(world)));
                if (abs(normal.y) < .92 || world.y > .5 || eye > _HD2D_Storm.w + 50) return 0;
                float t = _HD2D_Storm.z;
                float2 cell = floor(world.xz * 32) / 32;
                // 积水一片一片：大噪声定位置（约 6 米一片），小噪声抠边；其余地面是干的
                float patch = .7 * Noise2(cell * float2(.16, .32) + 7) + .3 * Noise2(cell * float2(.7, 1.4) + 3);
                float wet = smoothstep(.47, .55, patch);
                if (wet <= 0) return 0;
                // 雨打出来的波纹：反光的横向一格一格抖，每秒 10 步
                float ripple = (Noise2(float2(cell.y * 11, floor(t * 10))) - .5) * lerp(.08, .32, _HD2D_Storm.x);
                float3 ground = float3(cell.x + ripple, world.y, cell.y);
                float3 mirror = _WorldSpaceCameraPos;
                mirror.y = 2 * world.y - mirror.y;
                float3 view = ground - mirror;
                if (view.z <= .01) return 0;
                float wall = max(ground.z + 1, 2.2);   // 倒影里的东西大多在路线后面的立面上
                float3 hit = ground + view * (wall - ground.z) / view.z;
                // 镜头俯角只有 10°，严格镜像时街面只照得到墙根那两米（全是暗的）；竖向拉长，街面才映得到灯和亮窗
                hit.y = world.y + (hit.y - world.y) * 4;
                float4 clip = mul(UNITY_MATRIX_VP, float4(hit, 1));
                float2 target = clip.xy / clip.w * .5 + .5;
                #if UNITY_UV_STARTS_AT_TOP
                target.y = 1 - target.y;
                #endif
                // 映到画面外就没有东西可映：靠近画面边渐隐，不然街面上会切出一条直线
                float inside = smoothstep(0, .12, target.x) * smoothstep(1, .88, target.x) * smoothstep(0, .2, target.y) * smoothstep(1, .8, target.y);
                if (inside <= 0) return 0;
                // 映到的是天空或远景时压暗：积水主要映灯和亮窗，灰白的天空会映成一大块白斑
                float seenEye = LinearEyeDepth(SampleSceneDepth(target), _ZBufferParams);
                inside *= lerp(1, .1, smoothstep(_HD2D_Storm.w + 15, _HD2D_Storm.w + 40, seenEye));
                float3 seen = 0;
                for (int i = -5; i <= 5; i++)
                    seen += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, target + float2(0, i * .008), 0).rgb / 11;
                seen.r = min(seen.r, seen.g * 1.3);   // 只映灯的暖黄：映到亮的瓦和旗帜不要变成红斑
                float occluder = LOAD_TEXTURE2D(_HD2D_OccluderFront, int2(positionCS.xy)).a;
                // 离墙太远的是前景房子的地基，不是街面，不反光
                float street = 1 - smoothstep(6, 11, wall - ground.z);
                return max(seen - .1, 0) * wet * inside * street * (1 - occluder) * 1.5;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float3 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                float rawDepth = SampleSceneDepth(uv);
                float eye = LinearEyeDepth(rawDepth, _ZBufferParams);
                float3 world = ComputeWorldSpacePosition(uv, rawDepth, UNITY_MATRIX_I_VP);

                float rain = _HD2D_Storm.x;
                float flashNear = 0;
                if (_HD2D_StormFlash.x > 0)
                {
                    float dx = (world.x - _HD2D_StormFlash.y) / 16.0;
                    flashNear = exp(-dx * dx);
                }

                // 平面光：四档，档与档之间很窄，形成一层层的平面
                float depth01 = saturate((eye - _HD2D_StormPlanes.x) / _HD2D_StormPlanes.y);
                float step4 = depth01 * 4;
                float band = (floor(step4) + smoothstep(.85, 1.0, frac(step4))) / 4;
                float luminance = dot(color, float3(.2126, .7152, .0722));
                float3 toned = lerp(color * float3(.86, .96, 1.12), color * float3(1.12, 1.0, .86), smoothstep(.06, .5, luminance));
                color = lerp(color, toned, _HD2D_StormPlanes.w);
                float3 haze = _HD2D_StormHaze.rgb * lerp(1.3, .8, saturate(world.y / 20.0));
                // 透视的立面不在深度图里：按它背后的天空算会整片盖成雾色，看着像全透明
                float seeThroughEye = LOAD_TEXTURE2D(_HD2D_SeeThroughNearest, int2(input.positionCS.xy)).r * 1000.0;
                float fogKeep = seeThroughEye < eye ? .3 : 1;
                color = lerp(color, haze, band * fogKeep * _HD2D_StormPlanes.z * smoothstep(0, 1, rain * .5 + .5));

                // 闪光：场景按自己的颜色提亮，离落雷越近越亮；远处打闪整体微亮
                float flash = _HD2D_StormFlash.x * (.35 + 1.65 * flashNear) + _HD2D_StormFlash.w;
                color += FlashColor * (color * flash * 3.0 + band * flash * .25);

                color += GroundReflection(uv, world, eye, input.positionCS);

                float2 screen = uv * _ScreenParams.xy * (1080.0 / _ScreenParams.y);
                // screen.y 在画面上往上增大。投影翻转（画到中间贴图）时 uv.y 0 在画面下面，否则在上面
                screen.y = (UNITY_MATRIX_P[1][1] < 0 ? uv.y : 1 - uv.y) * 1080.0;

                // 雨幕：猫身后的两层雨帘，雨越大越浓；颜色比雾亮，闪光时跟着亮
                float cat = _HD2D_Storm.w;
                float sheets = .3 * Sheet(screen, cat + 34, 1.0, 11) * smoothstep(cat + 30, cat + 36, eye);
                sheets = max(sheets, .4 * Sheet(screen, cat + 11, 1.6, 23) * smoothstep(cat + 7, cat + 13, eye));
                float3 sheetColor = _HD2D_StormHaze.rgb * 1.8 + .04 + FlashColor * flash * 1.2;
                color = lerp(color, sheetColor, sheets * fogKeep * lerp(.35, 1.0, rain));

                // 雨丝：由远到近，猫前面两层，身后两层
                float amount = 0;
                amount += .3 * RainLayer(screen, cat + 22, float2(5, 120), 800, .3, .85 * rain, 1) * smoothstep(cat + 20, cat + 24, eye);
                amount += .46 * RainLayer(screen, cat + 5, float2(8, 170), 1250, .3, .75 * rain, 2) * smoothstep(cat + 3, cat + 7, eye);
                amount += .72 * RainLayer(screen, cat - 13, float2(13, 240), 1900, .32, .7 * rain, 3) * smoothstep(cat - 15, cat - 11, eye);
                amount += .9 * RainLayer(screen, cat - 26, float2(26, 420), 3000, .3, .42 * rain, 4) * smoothstep(cat - 28, cat - 24, eye);

                float3 rainColor = lerp(float3(.2, .24, .3), color * 1.6 + .08, .55);
                rainColor += FlashColor * flash * 1.6;
                color = lerp(color, rainColor, saturate(amount));

                // 屏幕四周的黑色晕影：圆按画面宽高比拉成椭圆，中间不动
                float2 fromCenter = uv * 2 - 1;
                color *= 1 - .6 * smoothstep(.55, 1.45, length(fromCenter * float2(1, .85)));
                return half4(color, 1);
            }
            ENDHLSL
        }

        // 散射：只取亮的暖色（灯和窗），闪电和天空的冷白不算
        Pass
        {
            Name "ScatterBright"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            half4 Frag(Varyings input) : SV_Target
            {
                float3 c = min(SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, input.texcoord, 0).rgb, 4);
                float luminance = dot(c, float3(.2126, .7152, .0722));
                return half4(c * saturate((luminance - .3) / .5) * smoothstep(.02, .12, c.r - c.b), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ScatterH2"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ScatterBlur.hlsl"
            half4 Frag(Varyings input) : SV_Target { return ScatterBlur(input.texcoord, float2(2, 0)); }
            ENDHLSL
        }
        Pass
        {
            Name "ScatterV2"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ScatterBlur.hlsl"
            half4 Frag(Varyings input) : SV_Target { return ScatterBlur(input.texcoord, float2(0, 2)); }
            ENDHLSL
        }
        Pass
        {
            Name "ScatterH4"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ScatterBlur.hlsl"
            half4 Frag(Varyings input) : SV_Target { return ScatterBlur(input.texcoord, float2(4, 0)); }
            ENDHLSL
        }
        Pass
        {
            Name "ScatterV4"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ScatterBlur.hlsl"
            half4 Frag(Varyings input) : SV_Target { return ScatterBlur(input.texcoord, float2(0, 4)); }
            ENDHLSL
        }
        Pass
        {
            Name "ScatterH8"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ScatterBlur.hlsl"
            half4 Frag(Varyings input) : SV_Target { return ScatterBlur(input.texcoord, float2(8, 0)); }
            ENDHLSL
        }
        Pass
        {
            Name "ScatterV8"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ScatterBlur.hlsl"
            half4 Frag(Varyings input) : SV_Target { return ScatterBlur(input.texcoord, float2(0, 8)); }
            ENDHLSL
        }
        Pass
        {
            Name "ScatterH16"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ScatterBlur.hlsl"
            half4 Frag(Varyings input) : SV_Target { return ScatterBlur(input.texcoord, float2(24, 0)); }
            ENDHLSL
        }
        Pass
        {
            Name "ScatterV16"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "ScatterBlur.hlsl"
            half4 Frag(Varyings input) : SV_Target { return ScatterBlur(input.texcoord, float2(0, 24)); }
            ENDHLSL
        }
        Pass
        {
            Name "ScatterAdd"
            Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float4 _HD2D_Storm;
            half4 Frag(Varyings input) : SV_Target
            {
                float3 c = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, input.texcoord, 0).rgb;
                return half4(lerp(c, dot(c, float3(.3, .59, .11)) * float3(.92, .96, 1.08), .25) * (.35 + .35 * _HD2D_Storm.x), 1);
            }
            ENDHLSL
        }
    }
}
