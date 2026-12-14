Shader "CurtainCall/Venue/Prologue"
{
    Properties
    {
        _Mode("Paint", Float) = 0
        _Pin("House light", Float) = 1
        _Seat("Chair", Vector) = (2.4,.6,3.6,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Seat;
                float _Pin;
                float _Mode;
            CBUFFER_END
            struct In {float4 p:POSITION; float3 n:NORMAL; float4 c:COLOR; float2 uv:TEXCOORD0;};
            struct Out {float4 p:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;float4 dye:TEXCOORD2;};
            Out Vert(In i)
            {
                Out o;
                o.w=TransformObjectToWorld(i.p.xyz);o.p=TransformWorldToHClip(o.w);
                o.n=TransformObjectToWorldNormal(i.n);o.dye=float4(i.c.rgb,i.uv.x);
                return o;
            }
            float stroke(float d,float w) {return 1-smoothstep(w,w+max(.001,fwidth(d)),abs(d));}
            half4 Frag(Out i):SV_Target
            {
                float3 w=i.w,n=normalize(i.n),v=GetWorldSpaceNormalizeViewDir(w);
                n*=dot(v,n)<0?-1:1;
                float rim=pow(1-saturate(dot(n,v)),2);
                float key=saturate(dot(n,normalize(float3(.42,.75,-.49))));
                float3 c=i.dye.rgb;
                float2 p=w.xz-float2(2.4,3.6);
                float r=length(p);
                float light=exp2(-.87*r*r)*_Pin;
                float2 screen=GetNormalizedScreenSpaceUV(i.p);
                float left=smoothstep(.28,.70,screen.x);
                if(_Mode<.5)
                {
                    float spec=pow(saturate(dot(n,normalize(v+normalize(float3(.42,.75,-.49))))),14);
                    c*=.54+.36*key+.14*rim;
                    c+=float3(.19,.15,.08)*spec;
                    c+=float3(.025,.072,.083)*rim;
                    c=lerp(c,i.dye.rgb*(1.0+.10*_Pin),saturate(i.dye.w));
                }
                else if(_Mode<1.5)
                {
                    // Paired velvet folds take warm reflected light near the hem and cool light on their far lip.
                    float leaf=saturate((w.z>6?7.53:4.81)-w.z);
                    float crest=.24+.68*key+.21*rim;
                    float amber=exp2(-.42*abs(w.x-1.9)-.56*max(0,w.y-.65));
                    float fall=.47+.53*smoothstep(.5,3.4,w.y);
                    float vertical=saturate(1-abs(w.x-3.35)*.32);
                    c=float3(.41,.055,.095)*crest*(.59+.58*vertical)*fall;
                    c+=float3(.37,.115,.044)*amber*crest+leaf*float3(.14,.057,.046);
                    c+=float3(.073,.14,.14)*smoothstep(2.3,4.8,w.y)*rim;
                    c*=.72+.28*exp2(-.54*abs(w.x-2.4));
                    c*=.62+.38*smoothstep(.61,1.01,w.y);
                    float piping=stroke(w.y-.79,.025)+stroke(w.y-.88,.008);
                    c=lerp(c,float3(.56,.386,.202)*(.51+.38*key),saturate(piping));
                    // Through the back seam one more recording lamp is just visible.
                    if(w.z>6.8)
                    {
                        float2 q=w.xy-float2(2.07,2.68);
                        float seam=q.x+.008*q.y-.018*sin(1.36*q.y);
                        float gap=abs(seam)-(.154-.041*q.y-.005*q.y*q.y);
                        float glint=exp2(-28*abs(gap));
                        float uplight=exp2(-.34*abs(q.x-1.62)-.82*abs(q.y+1.39));
                        c*=.52+.78*uplight;
                        c+=float3(.035,.083,.096)*rim*smoothstep(-1.8,1.1,q.y);
                        c+=glint*float3(.07,.149,.172)*saturate(.85-.12*q.y);
                        float d=length(q-float2(.073,0));
                        float3 inside=float3(.012,.023,.027)+float3(.76,.08,.05)*exp2(-23*d);
                        inside+=float3(.66,.22,.093)*(1-smoothstep(.019,.031,d));
                        inside+=float3(.18,.06,.04)*stroke(d-.065,.003);
                        c=lerp(inside,c,smoothstep(-.007,.007,gap));
                    }
                }
                else if(_Mode<2.5)
                {
                    float2 planks=float2(w.x*1.20,w.z*1.37);
                    planks.x+=floor(planks.y)*.46;
                    float2 edge=abs(frac(planks)-.5);
                    float inset=max(edge.x,edge.y);
                    float variation=sin(dot(floor(planks),float2(2.16,4.392)));
                    float board=.72+.09*variation+.04*sin(w.z*10+w.x*1.7);
                    c=float3(.19,.245,.24)*board*(.5+.5*left);
                    c+=float3(.045,.058,.05)*stroke(inset-.467,.006);
                    c*=1-.61*stroke(inset-.5,.009);
                    float band=smoothstep(1.29,1.32,r)*(1-smoothstep(1.81,1.84,r));
                    c=lerp(c,float3(.31,.056,.065)*board,band*.91);
                    float trim=stroke(r-1.27,.019)+stroke(r-1.39,.009)+stroke(r-1.77,.012)+stroke(r-1.88,.024);
                    float teeth=abs(frac(atan2(p.y,p.x)*5.093+.5)-.5);
                    trim+=band*stroke((r-1.58)+(.5-teeth)*.49-.12,.022);
                    c=lerp(c,float3(.58,.412,.23)*(.59+.41*left),saturate(trim));
                    c+=float3(.48,.457,.33)*light*(.97+.10*variation);
                    c+=float3(.122,.206,.213)*exp2(-1.1*abs(p.x-1.65))*.72;
                    c*=.68+.32*saturate(light);
                    float slit=w.x-2.07+.083*(7.4-w.z);
                    c+=float3(.088,.245,.252)*smoothstep(3.6,7.4,w.z)*exp2(-7*abs(slit));
                    float2 edgeWash=(p-float2(1.33,.93))*float2(.87,1.3);
                    c+=float3(.043,.128,.124)*exp2(-dot(edgeWash,edgeWash));
                    float2 s=w.xz-_Seat.xz;
                    float contact=exp2(-5.3*dot(s,s));
                    float2 sh=float2(s.x+.56,s.y-.16+s.x*.14);
                    float cast=1-smoothstep(.47,1.13,length(sh*float2(.94,2.38)));
                    c*=1-.73*max(.72*cast,contact)*saturate(1.4-abs(_Seat.y-.60));
                    if(n.y<.5)c=float3(.065,.1,.118)*(.72+.1*variation);
                }
                else if(_Mode<3.5)
                {
                    float up=saturate(w.y-.6);
                    float3 enamel=lerp(float3(.14,.228,.219),float3(.58,.124,.115),smoothstep(.37,.53,up));
                    c=enamel*(.46+.54*key+.26*rim);
                    c+=float3(.21,.166,.076)*pow(key,4)*_Pin;
                    c+=float3(.084,.172,.177)*rim;
                }
                else c=float3(1,.77,.42)*(.45+.65*left);
                c*=lerp(.22,1.0,left);
                c*=1-.42*smoothstep(.24,.54,dot(screen-.5,screen-.5));
                #ifndef UNITY_COLORSPACE_GAMMA
                    c=SRGBToLinear(saturate(c));
                #endif
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
