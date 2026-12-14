Shader "CurtainCall/Venue/Porcelain"
{
    Properties
    {
        [MainTexture] _BaseMap ("Atelier cat atlas", 2D) = "white" {}
        _Pin ("House light", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float _Pin;
            CBUFFER_END
            struct In { float4 p:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; };
            struct Out
            {
                float4 p:SV_POSITION;
                float3 world:TEXCOORD0;
                float3 local:TEXCOORD1;
                float3 normal:TEXCOORD2;
                float2 uv:TEXCOORD3;
            };
            Out Vert(In i)
            {
                Out o;
                o.local = i.p.xyz;
                o.world = TransformObjectToWorld(i.p.xyz);
                o.p = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(i.n);
                o.uv = i.uv;
                return o;
            }

            // Object space, anchored to the lower rim of the left eye in Stage0.
            float Stain(float3 p)
            {
                float2 q = float2(p.x + .124, -p.y - .014);
                float t = saturate(q.y / .172);
                float x = q.x - .054*t + .004*sin(q.y*79);
                float aa = clamp(fwidth(x)*.62,.001,.009);
                float width = lerp(.023,.006,t) + .003*sin(q.y*149);
                float trail = (1-smoothstep(width-aa,width+aa,abs(x))) *
                              (1-smoothstep(.158,.18,q.y));
                float edge = length(float2(q.x*.75, q.y*1.32-.01));
                float blot = 1-smoothstep(.023,.048+.006*sin(134*q.x),edge);
                float trace = (1-smoothstep(.002,.009,abs(x+.028))) *
                              (1-smoothstep(.034,.067,q.y));
                float drop = 1-smoothstep(.006,.013,length(float2(x,(q.y-.161)*.76)));
                float fleck = 1-smoothstep(.003,.009,length(q-float2(-.044,.046)));
                fleck += 1-smoothstep(.002,.006,length(q-float2(-.031,.078)));
                float ink = max(max(trail,drop),max(blot,max(fleck,.87*trace)));
                return ink * smoothstep(-.023,.005,q.y) * smoothstep(.095,.154,-p.z);
            }

            half4 Frag(Out i):SV_Target
            {
                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    albedo = LinearToSRGB(albedo);
                #endif
                float3 n = normalize(i.normal);
                float3 v = GetWorldSpaceNormalizeViewDir(i.world);
                float3 key = normalize(float3(.42,.75,-.49));
                float light = saturate(dot(n,key));
                float rim = 1-saturate(dot(n,v));
                float stain = Stain(i.local);
                float3 dried = lerp(float3(.65,.062,.031),float3(.51,.014,.023),stain);
                albedo = lerp(albedo,dried,stain*.94);
                float3 wash = float3(.43,.45,.49) + float3(.72,.58,.42)*light*_Pin;
                float3 c = albedo * wash;
                c.r+=.098*stain;
                c += float3(.075,.117,.13)*rim*rim;
                c += float3(.114,.085,.067)*pow(saturate(dot(n,normalize(v+key))),18)
                     * _Pin * (1-stain);
                #ifndef UNITY_COLORSPACE_GAMMA
                    c = SRGBToLinear(saturate(c));
                #endif
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
