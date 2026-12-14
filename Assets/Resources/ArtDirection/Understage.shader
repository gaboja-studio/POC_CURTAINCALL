Shader "CurtainCall/Venue/Understage"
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            float _CCCheer, _CCLive, _CCStageLight, _CCRing;
            struct Input { float4 vertex:POSITION; float4 paint:COLOR; float4 pivot:TEXCOORD0; };
            struct Output { float4 positionCS:SV_POSITION; half3 rgb:COLOR; };
            Output Vert(Input v)
            {
                Output o;
                float3 p=v.vertex.xyz;
                float kind=abs(v.pivot.w);
                float dir=sign(v.pivot.w);
                float cycle=_Time.y*.51+v.pivot.z*.093;
                if(kind==3)
                    p.y+=dir*1.45*sin(cycle);
                else if(kind!=0)
                {
                    float3 local=p-v.pivot.xyz;
                    float2 plane=kind==1 ? local.zy : local.xz;
                    float sine,cosine;
                    sincos(kind==1 ? dir*.46*sin(cycle) : dir*cycle,sine,cosine);
                    plane=float2(dot(plane,float2(cosine,-sine)),dot(plane,float2(sine,cosine)));
                    if(kind==1)local.zy=plane;
                    else local.xz=plane;
                    p=local+v.pivot.xyz;
                }
                float3 world=TransformObjectToWorld(p);
                float3 tint=v.paint.rgb;
                float well=1-smoothstep(-37,-5,world.y);
                float depth=smoothstep(26,145,distance(world,_WorldSpaceCameraPos));
                float signal=saturate(_CCCheer)*_CCLive;
                // Low service lamps are deliberately quieter than the gold obstacle lanes.
                float practical=step(.64,tint.g)+step(.52,tint.r)*step(tint.g,.312);
                tint*=lerp(.91,.7,well);
                tint*=lerp(.79,1+.06*signal,_CCStageLight);
                tint+=float3(.09,.029,.012)*smoothstep(-9,-3,world.y)*signal*(1-practical);
                tint=lerp(tint,float3(.026,.087,.121),saturate(well*.33+depth*.83)*(1-.28*practical));
                if(_CCRing>.5)
                {
                    float floorDepth=saturate((-world.y-1)*.055);
                    float pool=.5+.5*cos(world.z*.33+world.x*.1);
                    float3 fog=float3(.045,.129,.143)*(.56+.44*pool);
                    tint*=lerp(float3(1.26,1.08,.88),float3(.75,1.12,1.07),floorDepth);
                    tint+=fog*(.13+.68*floorDepth);
                    tint+=float3(.025,.082,.083)*(1-pool)*smoothstep(-19,-5,world.y);
                    tint+=practical*float3(.07,.036,.006);
                }
                o.positionCS=TransformWorldToHClip(world);
                o.rgb=SRGBToLinear(tint);
                return o;
            }
            half4 Frag(Output i):SV_Target { return half4(i.rgb,1); }
            ENDHLSL
        }
    }
}
