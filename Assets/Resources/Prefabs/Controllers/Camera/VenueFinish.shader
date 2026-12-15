Shader "Hidden/CurtainCall/VenueFinish"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        HLSLINCLUDE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            float4 _TargetSize;
            static const float3 weights=float3(.264,.671,.065);
            float3 raw(float2 p){return SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,p).rgb;}
            float3 decode(float3 c)
            {
                #if UNITY_COLORSPACE_GAMMA
                return saturate(c);
                #else
                return LinearToSRGB(saturate(c));
                #endif
            }
            float3 readColour(float2 p){return decode(raw(p));}
            float Y(float3 c){return dot(c,weights);}
            float3 filtered(float2 uv,float height)
            {
                float2 n=max(1,_TargetSize.xy*min(1,height/max(_TargetSize.y,1)));
                float2 v=(floor(uv*n)+.5)/n;
                float2 d=.255/n;
                float3 c=raw(v+d)+raw(v-d);
                d.x=-d.x;
                return decode((c+raw(v+d)+raw(v-d))*.25);
            }
            float3 lamp(float2 p)
            {
                float3 c=raw(p);
                // Keep white interaction strokes sharp. Only coloured stage lights get a broad halo.
                float hi=max(c.r,max(c.g,c.b));
                float chroma=hi-min(c.r,min(c.g,c.b));
                return c*smoothstep(.28,.86,hi)*smoothstep(.07,.34,chroma);
            }
            float3 scatter(float2 uv,float2 d)
            {
                float3 a=lamp(uv+float2(d.x,0))+lamp(uv-float2(d.x,0));
                a+=lamp(uv+float2(0,d.y))+lamp(uv-float2(0,d.y));
                d*=2.2;
                float3 b=lamp(uv+d)+lamp(uv-d);
                d.x=-d.x;
                b+=lamp(uv+d)+lamp(uv-d);
                return a*.175+b*.075;
            }

            half4 BackstageColour(Varyings v, bool nativeResolution)
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
                float2 uv=v.texcoord;
                float4 original=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv);
                float3 c=decode(original.rgb);
                float2 texel=1/max(_TargetSize.xy,1);
                float2 d=texel*clamp(_TargetSize.y/768,1,1.8);
                float a=Y(readColour(uv+float2(d.x,0)));
                float b=Y(readColour(uv-float2(d.x,0)));
                float e=Y(readColour(uv+float2(0,d.y)));
                float f=Y(readColour(uv-float2(0,d.y)));
                float low=min(min(a,b),min(e,f)),high=max(max(a,b),max(e,f));
                float edge=smoothstep(.032,.156,high-low);
                float2 pos=uv*2-1;
                float surround=smoothstep(.36,1.78,dot(pos,pos));

                float2 stepUV=max(texel,rcp(max(_TargetSize.xy,1))*(_TargetSize.y/389.0));
                // Keep the same stroke width, but never snap or average waiting-room pixels.
                float2 p=nativeResolution ? uv : (floor(uv/stepUV)+.5)*stepUV;
                float3 cell=nativeResolution ? c : filtered(uv,389);
                float l=Y(cell);
                float nx=Y(readColour(p+float2(stepUV.x,0)));
                float px=Y(readColour(p-float2(stepUV.x,0)));
                float ny=Y(readColour(p+float2(0,stepUV.y)));
                float py=Y(readColour(p-float2(0,stepUV.y)));
                float stroke=smoothstep(.096,.29,max(max(nx,px),max(ny,py))-l);
                // Fixed luminance bands only, with no spatial or temporal perturbation.
                float q=l*8;
                float tone=lerp(l,(floor(q)+smoothstep(.25,.75,frac(q)))/8,.47);
                float3 steel=lerp(float3(.007,.010,.018),float3(.55,.61,.578),saturate(1.46*tone-.014));
                steel+=max(0,l-.58)*.98;
                float warm=smoothstep(.065,.33,cell.r-cell.b);
                // Preserve costume dyes, brass and the cyan focus cue in low light.
                float dye = smoothstep(.038,.175,max(cell.r,max(cell.g,cell.b))-min(cell.r,min(cell.g,cell.b)));
                float3 pigment=(cell-l)*lerp(.51,1.17,max(warm,dye));
                float3 printCol=steel+pigment;
                // Lift only the shadow shoulder. Near-black and full black are still distinct.
                float shoulder=smoothstep(.018,.122,l)*(1-smoothstep(.15,.41,l));
                printCol+=float3(.030,.043,.041)*shoulder;
                printCol+=float3(.038,.010,.003)*dye*warm*smoothstep(.065,.27,l);
                printCol=lerp(printCol,float3(.014,.017,.021),stroke*.83);
                float thin=smoothstep(.13,.4,c.r-c.b)*edge;
                float3 outColor=lerp(printCol,c,.05+.44*thin);
                // Smoothly cool the lower floor as the camera descends. Keep warm signals distinct.
                float lower=smoothstep(0,3.2,-_WorldSpaceCameraPos.y);
                outColor*=lerp(1.0.xxx,float3(.915,.986,1.06),lower*(1-warm));
                outColor*=1-.24*surround;
                // Keep the intended black level during the pursuer's blackout.
                outColor*=smoothstep(0,.035,l);
                outColor=saturate(outColor);
                #ifndef UNITY_COLORSPACE_GAMMA
                outColor=SRGBToLinear(outColor);
                #endif
                return half4(outColor,original.a);
            }

            half4 Backstage(Varyings v):SV_Target
            {
                return BackstageColour(v,false);
            }

            half4 WaitingRoom(Varyings v):SV_Target
            {
                return BackstageColour(v,true);
            }

            half4 StageColour(Varyings v, float2 glowRadii)
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(v);
                float2 uv=v.texcoord;
                float4 original=SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,uv);
                float3 c=decode(original.rgb);
                float y=Y(c);
                float2 texel=1/max(_TargetSize.xy,1);
                float2 d=texel*clamp(_TargetSize.y/768,1,1.8);
                float a=Y(readColour(uv+float2(d.x,0)));
                float b=Y(readColour(uv-float2(d.x,0)));
                float e=Y(readColour(uv+float2(0,d.y)));
                float f=Y(readColour(uv-float2(0,d.y)));
                float2 pos=uv*2-1;
                float surround=smoothstep(.36,1.78,dot(pos,pos));

                // E. Soft occlusion on the dark side of a join, coloured glints and a
                // broader glow. Preserve large flat faces and the original performer hues.
                float3 smallGlow=scatter(uv,d*glowRadii.x);
                float3 spread=scatter(uv,d*glowRadii.y);
                float3 halo=.64*smallGlow+.36*spread;
                float basin=saturate(((a+b+e+f)*.25-y)*5);
                float weight=smoothstep(.06,.45,y);
                float3 cool=c*float3(.76,.83,.98)+float3(.006,.013,.017);
                float3 bright=c*float3(1.025,1.045,1.073);
                float3 jewel=lerp(cool,bright,weight);
                jewel=lerp(Y(jewel).xxx,jewel,1.13);
                jewel*=.69+.39*smoothstep(.075,.315,y);
                jewel*=1-.46*basin;
                float shine=smoothstep(.40,.82,y);
                jewel+=float3(.076,.09,.106)*shine*shine;
                float3 bloom=(sqrt(saturate(halo)+.0016)-.04)*float3(.285,.258,.29);
                float3 outColor=jewel+bloom*(1-.97*y);
                outColor-=max(0,outColor-.79)*.37;
                outColor+=float3(.012,.044,.046)*smoothstep(.02,.20,c.g-c.r);
                outColor*=1-.34*surround;
                outColor=saturate(outColor);
                #ifndef UNITY_COLORSPACE_GAMMA
                outColor=SRGBToLinear(outColor);
                #endif
                return half4(outColor,original.a);
            }

            half4 Performance(Varyings v):SV_Target
            {
                return StageColour(v,float2(2.8,8.6));
            }
            half4 TitleStage(Varyings v):SV_Target
            {
                // The closer composition has single exposed bulbs and fine whiskers.
                return StageColour(v,float2(.46,1.24));
            }
        ENDHLSL
        Pass
        {
            Name "Backstage"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Backstage
            ENDHLSL
        }
        Pass
        {
            Name "Performance"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Performance
            ENDHLSL
        }
        Pass
        {
            Name "TitleStage"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment TitleStage
            ENDHLSL
        }
        Pass
        {
            Name "WaitingRoom"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment WaitingRoom
            ENDHLSL
        }
    }
}
