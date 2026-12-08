Shader "Hidden/CurtainCall/Scene palette dither"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Palette
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            static const uint Bayer[16] = {0,8,2,10,12,4,14,6,3,11,1,9,15,7,13,5};
            float _PaletteSteps, _PixelSize;
            half4 Palette(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord);
                float3 rgb = color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb = LinearToSRGB(rgb);
                #endif
                uint2 pixel = (uint2)(input.positionCS.xy / _PixelSize) & 3u;
                float threshold = (Bayer[pixel.y * 4u + pixel.x] + .5) / 16.;
                rgb = floor(saturate(rgb) * _PaletteSteps + threshold) / _PaletteSteps;
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb = SRGBToLinear(rgb);
                #endif
                return half4(rgb, color.a);
            }
            ENDHLSL
        }
    }
}
