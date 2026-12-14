Shader "CurtainCall/Venue/Followspot"
{
    Properties { _Pin ("Light",Float)=1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend One One
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _Pin;
            struct Input {float4 p:POSITION;float2 uv:TEXCOORD0;};
            struct Output {float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
            Output Vert(Input i)
            {
                Output o;o.p=TransformObjectToHClip(i.p.xyz);o.uv=i.uv;return o;
            }
            half4 Frag(Output i):SV_Target
            {
                float2 p=i.uv;
                if(p.y>1.5)
                {
                    float2 offset=p-float2(0,3);
                    float radius=dot(offset,offset);
                    return half4(half3(.51,.053,.018)*(exp2(-radius*22)+.14*exp2(-radius*7))*_Pin,0);
                }
                float v=saturate(p.y);
                float transverse=abs(p.x)/lerp(.09,1.46,v);
                float soft=1-smoothstep(.18,1,transverse);
                float inner=1-smoothstep(.62,.87,transverse);
                float dust=.92+.06*sin(17*p.x+_Time.y*.11)+.035*cos(37*p.x-_Time.y*.19);
                float strength=(.104*soft+.022*inner)*lerp(1,.23,sqrt(v))*dust*(1-smoothstep(.86,1,v));
                float3 hue=lerp(float3(.80,.85,.62),float3(.41,.97,.90),v);
                return half4(hue*strength*_Pin,0);
            }
            ENDHLSL
        }
    }
}
