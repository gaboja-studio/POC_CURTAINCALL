Shader "CurtainCall/Venue/FlyTower"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            float _CCCheer, _CCLive;
            float4 _CCEyePose;
            float3 _LensCenter;
            struct Input { float4 p:POSITION; float3 n:NORMAL; float4 c:COLOR; float2 uv:TEXCOORD0; };
            struct Output { float4 p:SV_POSITION; float3 world:TEXCOORD0; half3 n:TEXCOORD1; half4 paint:TEXCOORD2; };
            Output Vert(Input i)
            {
                Output o;
                o.world = TransformObjectToWorld(i.p.xyz);
                if (i.uv.y > .5)
                {
                    float2 rel = o.world.xy - _LensCenter.xy;
                    float inner = 1 - smoothstep(1.9, 5.5, length(rel));
                    o.world.xy += inner * (_CCEyePose.xy + rel * _CCEyePose.z);
                }
                o.p = TransformWorldToHClip(o.world);
                o.n = TransformObjectToWorldNormal(i.n);
                o.paint = half4(i.c.rgb, i.uv.x);
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                float3 w = i.world;
                float3 v = GetWorldSpaceNormalizeViewDir(w);
                float3 n = i.n * (dot(i.n,v) < 0 ? -1 : 1);
                float3 key = normalize(float3(-.6 * sign(w.x), .7, -.38));
                float light = saturate(dot(n,key));
                float edge = 1-saturate(dot(n,v));
                float service = 1-smoothstep(-14,2,w.y);
                float3 base = i.paint.rgb;
                float house = _CCLive*saturate(_CCCheer);
                float curtain = step(base.g*2.4,base.r)*step(base.g*.93,base.b);
                float3 tint = base*(.53+.37*light+.095*edge*edge);
                float metal = pow(saturate(dot(n,SafeNormalize(key+v))),14);
                tint += float3(.12,.091,.05)*metal*(1-curtain);
                tint *= lerp(float3(1.07,.97,.88),float3(.48,.82,.88),service);
                // The inactive machinery only catches light from the work floors below.
                float bay = .5+.5*cos((w.z-11)*.19634954);
                tint += float3(.012,.074,.078)*bay*(.38+.62*service);
                // Light dies away under the lintels. Grazing footlight on the folds
                // makes each stage opening distinct from its dark service shaft.
                float height = w.y - 2.0*smoothstep(163,176,w.z);
                float foot = exp2(-abs(height-3.0)*.17);
                float well = exp2(-abs(w.y+7.2)*.29);
                tint *= .76+.24*foot+.11*well;
                tint += float3(.17,.045,.018)*curtain*foot*(.32+.68*light);
                tint += float3(.014,.066,.068)*well*bay*(1-curtain);
                tint += float3(.092,.041,.012)*smoothstep(-6,6,w.y)*house;
                tint = lerp(tint,base*(.86+.12*house),saturate(i.paint.a));
                float depth = smoothstep(24,176,distance(_WorldSpaceCameraPos,w));
                float3 mist = lerp(float3(.048,.087,.104),float3(.041,.178,.18),service);
                float loss = saturate(depth*.74+smoothstep(9,38,-w.y)*.57);
                tint = lerp(tint,mist,loss*(1-.68*saturate(i.paint.a)));
                return half4(SRGBToLinear(saturate(tint)),1);
            }
            ENDHLSL
        }
    }
}
