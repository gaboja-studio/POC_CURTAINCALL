Shader "CurtainCall/Venue/HouseSpeaker"
{
    Properties
    {
        [MainTexture] _BaseMap ("Enamel", 2D) = "white" {}
        _Brightness ("Brightness", Range(0,2)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float _Brightness;
            CBUFFER_END
            float _CCCheer, _CCLive;
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 wash : TEXCOORD1;
            };
            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(input.normalOS);
                float3 v = GetWorldSpaceNormalizeViewDir(world);
                float edge = pow(1 - saturate(dot(n, v)), 3);
                float key = saturate(dot(n, normalize(float3(-sign(world.x), .75, -.5))));
                o.wash = lerp(half3(.07,.10,.15), half3(.49,.39,.30), key);
                o.wash += edge * half3(.06,.12,.16);
                o.wash *= (.7 + .36 * _CCCheer * _CCLive) * _Brightness;
                // The same painted parts deep in the shaft catch the cold service lamps.
                o.wash *= lerp(half3(1,1,1), half3(.16,.44,.56), smoothstep(9,25,-world.y));
                o.positionCS = TransformWorldToHClip(world);
                o.uv = input.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                return half4(SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb * i.wash,1);
            }
            ENDHLSL
        }
    }
}
