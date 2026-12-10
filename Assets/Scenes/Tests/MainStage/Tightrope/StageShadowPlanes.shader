Shader "Hidden/CurtainCall/Tightrope/Stage Shadow Planes"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment StageColor
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _PaletteSteps;

            half4 StageColor(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 source = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, input.texcoord);
                float3 rgb = source.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    rgb = LinearToSRGB(rgb);
                #endif
                float value = max(rgb.r, max(rgb.g, rgb.b));
                float level = value * _PaletteSteps;
                float band = (floor(level) + smoothstep(0.32, 0.68, frac(level))) / _PaletteSteps;
                float3 hue = rgb / max(value, 0.001);
                float3 ink = float3(0.046, 0.021, 0.055);
                float3 color = ink * (1.0 - smoothstep(0.0, 0.34, value)) + hue * lerp(value, band, 0.6);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = SRGBToLinear(color);
                #endif
                return half4(color, source.a);
            }
            ENDHLSL
        }
    }
}
