Shader "Hidden/CurtainCall/Scene palette dither"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        static const uint Bayer[16] = {0,8,2,10,12,4,14,6,3,11,1,9,15,7,13,5};
        float _PaletteSteps, _PixelSize;
        // Screen texture (Task-231). Zero keeps the original full-resolution palette dither.
        // _ScreenTexture: x = virtual height, y = target aspect, z = grain, w = vignette.
        float4 _ScreenTexture;
        float4 _TargetSize; // xy = target pixels
        float _GrainSeed, _ScreenTime;
        // 0 keeps the full Bayer pattern; 1 rounds to the nearest step with no pattern.
        float _DitherSoften;

        float Hash(float2 p)
        {
            p = frac(p * float2(.1031, .1030));
            p += dot(p, p.yx + 33.33);
            return frac((p.x + p.y) * p.x);
        }

        float BayerThreshold(uint2 cell) { return (Bayer[(cell.y & 3u) * 4u + (cell.x & 3u)] + .5) / 16.; }

        // Corner distance is 1 at any aspect; the falloff starts a third of the way out.
        float Vignette(float2 uv)
        {
            float aspect = max(_ScreenTexture.y, 1e-3);
            float edge = length((uv - .5) * float2(aspect, 1)) * 2 / sqrt(aspect * aspect + 1);
            return 1 - _ScreenTexture.w * smoothstep(.35, 1.1, edge);
        }

        // Point-sample one texel per virtual pixel when a virtual height is set.
        half4 SampleScreen(float2 uv, float2 pixel, out uint2 cell)
        {
            float2 size = max(float2(round(_ScreenTexture.x * _ScreenTexture.y), _ScreenTexture.x), 1);
            float2 block = floor(uv * size);
            cell = (uint2)(_ScreenTexture.x > 0 ? block : pixel);
            return _ScreenTexture.x > 0
                ? SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, (block + .5) / size)
                : SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
        }

        float3 ToDisplay(float3 rgb)
        {
            #ifndef UNITY_COLORSPACE_GAMMA
                rgb = LinearToSRGB(max(rgb, 0));
            #endif
            return rgb;
        }

        float3 FromDisplay(float3 rgb)
        {
            #ifndef UNITY_COLORSPACE_GAMMA
                rgb = SRGBToLinear(rgb);
            #endif
            return rgb;
        }
        ENDHLSL

        // 0: low-resolution channel palette (Lethal Company / R.E.P.O. feel).
        Pass
        {
            Name "LowFi"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Palette
            half4 Palette(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                uint2 cell;
                half4 color = SampleScreen(uv, input.positionCS.xy / _PixelSize, cell);
                float3 rgb = ToDisplay(color.rgb);
                rgb *= Vignette(uv);
                rgb += (Hash(float2(cell) + _GrainSeed * 17.31) - .5) * _ScreenTexture.z;
                float threshold = lerp(BayerThreshold(cell), .5, _DitherSoften);
                rgb = floor(saturate(rgb) * _PaletteSteps + threshold) / _PaletteSteps;
                return half4(FromDisplay(rgb), color.a);
            }
            ENDHLSL
        }

        // 1: surveillance broadcast. Curved screen, chroma split, scanlines, tape tracking.
        Pass
        {
            Name "Broadcast"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Broadcast
            // x = curvature, y = chroma pixels, z = scanlines, w = saturation
            float4 _Broadcast;
            // x = tracking
            float4 _Broadcast2;

            half4 Broadcast(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 size = max(_TargetSize.xy, 1);
                float2 centered = input.texcoord * 2 - 1;
                float2 bent = centered * (1 + _Broadcast.x * dot(centered, centered));
                float2 uv = bent * .5 + .5;
                // Feathered black outside the curved glass.
                float2 inside = smoothstep(0, 2 / size, uv) * smoothstep(0, 2 / size, 1 - uv);
                float mask = inside.x * inside.y;

                // A soft band rolls down the screen; lines inside it slip sideways.
                float bandY = 1 - frac(_ScreenTime * .11);
                float band = exp(-pow((uv.y - bandY) * 18, 2));
                float lineJitter = Hash(float2(floor(uv.y * size.y / 3), floor(_ScreenTime * 24))) - .5;
                uv.x += _Broadcast2.x * (band * .012 + lineJitter * .0012);

                float2 chroma = (uv - .5) * 2 * _Broadcast.y / size;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float3 rgb = float3(
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv + chroma).r,
                    color.g,
                    SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv - chroma).b);
                rgb = ToDisplay(rgb);

                float luma = dot(rgb, float3(.299, .587, .114));
                rgb = lerp(luma.xxx, rgb, _Broadcast.w);
                float lines = _ScreenTexture.x > 0 ? _ScreenTexture.x : 480;
                float scan = .5 + .5 * cos(uv.y * lines * 6.2831853);
                rgb *= lerp(1, .55 + .45 * scan, _Broadcast.z) * (1 + _Broadcast.z * .25);
                rgb += band * _Broadcast2.x * .06;
                uint2 cell = (uint2)(input.positionCS.xy / 2);
                rgb += (Hash(float2(cell) + _GrainSeed * 17.31) - .5) * _ScreenTexture.z * 1.5;
                rgb *= Vignette(uv) * mask;
                return half4(FromDisplay(saturate(rgb)), color.a);
            }
            ENDHLSL
        }

        // 2: fixed circus poster palette with ordered two-colour dithering in Oklab.
        Pass
        {
            Name "Poster"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Poster
            float4 _PosterLab[32];  // Oklab
            float4 _PosterRgb[32];  // linear RGB for output
            float _PosterCount, _PosterSpread;

            float3 LinearToOklab(float3 c)
            {
                float3 lms = float3(
                    dot(c, float3(.4122214708, .5363325363, .0514459929)),
                    dot(c, float3(.2119034982, .6806995451, .1073969566)),
                    dot(c, float3(.0883024619, .2817188376, .6299787005)));
                lms = pow(max(lms, 0), 1. / 3.);
                return float3(
                    dot(lms, float3(.2104542553, .7936177850, -.0040720468)),
                    dot(lms, float3(1.9779984951, -2.4285922050, .4505937099)),
                    dot(lms, float3(.0259040371, .7827717662, -.8086757660)));
            }

            half4 Poster(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                uint2 cell;
                half4 color = SampleScreen(uv, input.positionCS.xy / 2, cell);
                float3 rgb = color.rgb;
                #ifdef UNITY_COLORSPACE_GAMMA
                    rgb = SRGBToLinear(rgb);
                #endif
                float3 lab = LinearToOklab(rgb);
                lab.x *= Vignette(uv);
                lab.x += (Hash(float2(cell) + _GrainSeed * 17.31) - .5) * _ScreenTexture.z;

                // Nearest and second-nearest palette colours.
                float d1 = 1e9, d2 = 1e9;
                int i1 = 0, i2 = 0;
                int count = (int)_PosterCount;
                for (int i = 0; i < 32; i++)
                {
                    if (i >= count) break;
                    float3 diff = lab - _PosterLab[i].xyz;
                    float d = dot(diff, diff);
                    if (d < d1) { d2 = d1; i2 = i1; d1 = d; i1 = i; }
                    else if (d < d2) { d2 = d; i2 = i; }
                }
                // Probability of the second colour grows as the pixel sits between the two.
                float a = sqrt(d1), b = sqrt(d2);
                float chance = a / max(a + b, 1e-5) * 2 * _PosterSpread;
                int pick = BayerThreshold(cell) < chance * .5 ? i2 : i1;
                rgb = _PosterRgb[pick].rgb;
                #ifdef UNITY_COLORSPACE_GAMMA
                    rgb = LinearToSRGB(rgb);
                #endif
                return half4(rgb, color.a);
            }
            ENDHLSL
        }

        // 3: the facility's performance recording. Keep fine edges in the luma signal.
        Pass
        {
            Name "PerformanceFeed"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment PerformanceFeed

            float3 AverageCell(float2 uv, float3 source)
            {
                if (_ScreenTexture.x <= 0) return source;

                // Filter a virtual pixel before decimation so a rope crossing its centre
                // cannot switch the whole cell between the rope and the background.
                float2 grid = float2(round(_ScreenTexture.x * _ScreenTexture.y), _ScreenTexture.x);
                float2 centre = (floor(uv * grid) + .5) / grid;
                float2 offset = .25 / grid;
                float3 sum = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, centre - offset).rgb;
                sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, centre + offset).rgb;
                offset.x = -offset.x;
                sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, centre - offset).rgb;
                sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, centre + offset).rgb;
                return ToDisplay(sum * .25);
            }

            float RecordedLuma(float y, float2 pixel, float detail)
            {
                // Static interleaved gradient noise at output resolution. Soften the
                // transitions and keep the pattern off silhouettes and deep blacks.
                float noise = frac(52.982 * frac(dot(pixel, float2(.06711056, .00583715)))) - .5;
                float strength = (1 - _DitherSoften) * smoothstep(.045, .18, y) * (1 - detail);
                float steps = _PaletteSteps * 2;
                float level = y * steps + noise * strength * .45;
                float rounded = floor(level) + smoothstep(.12, .88, frac(level));
                return lerp(y, rounded / steps, .65 * (1 - detail));
            }

            half4 PerformanceFeed(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 sampleColor = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float3 source = ToDisplay(sampleColor.rgb);
                float3 cell = AverageCell(uv, source);
                const float3 luma = float3(.299, .587, .114);
                float fullY = dot(source, luma);
                float cellY = dot(cell, luma);
                float detail = smoothstep(.018, .10, abs(fullY - cellY));

                // Recover narrow edges (mask eyes, teeth and wires), while low-contrast
                // surfaces share a coarser colour signal, as on a compressed recording.
                float y = lerp(cellY, fullY, lerp(.36, 1, detail));
                float3 chroma = lerp(cell - cellY, source - fullY, .16 + .68 * detail);
                y *= lerp(1, Vignette(uv), .76);
                // Gently separate dark tent walls from lit props without crushing the toe.
                y = lerp(y, smoothstep(.03, .81, y), .28);
                y = RecordedLuma(saturate(y), floor(input.positionCS.xy), detail);

                // Cool black level and warm stage highlights. Preserve costume colours.
                float mid = smoothstep(.12, .62, y);
                float3 shadows = float3(.003, .036, .050) * (1 - mid);
                float3 highlights = float3(.057, .012, -.073) * mid;
                float3 rgb = y + shadows + highlights + chroma * lerp(1.08, 1.15, mid);
                return half4(FromDisplay(saturate(rgb)), sampleColor.a);
            }
            ENDHLSL
        }
    }
}
