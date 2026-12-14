Shader "CurtainCall/Venue/SafeDeck"
{
    Properties { _Bounds("Centre and half extents", Vector) = (0,0,10,3) }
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

            CBUFFER_START(UnityPerMaterial)
            float4 _Bounds;
            CBUFFER_END
            float4 _CCFeet[4];
            float _CCStageLight, _CCRing, _CCCheer, _CCLive;

            struct Output { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; };
            Output Vert(float4 p : POSITION)
            {
                Output o;
                o.world = TransformObjectToWorld(p.xyz);
                o.positionCS = TransformWorldToHClip(o.world);
                return o;
            }

            // Approximate line coverage so the seams do not widen as the platform recedes.
            float Stripe(float d, float radius, float aa)
            {
                return saturate((radius - abs(d)) / aa + .5) * saturate(2 * radius / aa);
            }

            float3 Enamel(float2 p, float2 pixel)
            {
                const float2 pitch = float2(1.95, .69);
                float2 panel = p / pitch;
                panel.x += .5 * fmod(abs(floor(panel.y)), 2);
                float2 cell = floor(panel);
                float2 uv = frac(panel);
                // One colour per board, with a broad, angled paint pass on part of the face.
                float tone = frac(dot(cell, float2(.38197, .75488)));
                float2 brush = abs(uv - float2(.24 + .50 * tone, .62 - .24 * tone));
                float stroke = 1 - smoothstep(.68, 1.0, brush.x * 1.87 + brush.y * 3.5);
                float face = saturate(.58 + .57 * (uv.x - uv.y) + .27 * (tone - .5));
                float3 paint = lerp(float3(.142,.239,.269), float3(.182,.307,.317), tone);
                paint *= .915 + .14 * face + .068 * stroke;

                // Recess the joint, catch light on the upper lip and shade the return.
                float2 a = uv * pitch, b = pitch - a;
                float2 gap = min(a, b);
                float joint = max(Stripe(gap.x, .006, pixel.x), Stripe(gap.y, .006, pixel.y));
                float lip = max(Stripe(a.x-.017, .009, pixel.x), Stripe(b.y-.017, .009, pixel.y));
                float back = max(Stripe(b.x-.021, .014, pixel.x), Stripe(a.y-.021, .014, pixel.y));
                float wear = saturate(.21 + tone * .43 + .32 * uv.x);
                paint += float3(.073,.084,.081) * lip * wear;
                paint *= 1 - .25 * back;
                return lerp(paint, float3(.062,.090,.112), joint * .87);
            }

            half4 Frag(Output i) : SV_Target
            {
                float2 p = i.world.xz, offset = p - _Bounds.xy;
                float2 toEdge = _Bounds.zw - abs(offset);
                float edge = min(toEdge.x, toEdge.y);
                float2 pixel = max(fwidth(p), .001);
                float aa = max(fwidth(edge), .001);
                float u = toEdge.x < toEdge.y ? offset.y : offset.x;
                float along = toEdge.x < toEdge.y ? pixel.y : pixel.x;
                float2 rivet = float2(frac(u*2)*.5-.25, edge-.175);
                float bolt = length(rivet);
                float3 c = Enamel(p, pixel);
                float interior = smoothstep(.29, .41, edge);
                // Matte champagne rails over a recessed wine-red strip, shared by both acts.
                float patina = .88 + .12 * frac(floor(u*2) * .618);
                float3 brass = float3(.795,.623,.404) * patina;
                float3 wine = lerp(float3(.263,.083,.115), float3(.464,.136,.176),
                                   saturate((edge-.086) * 5.7));
                float3 frame = lerp(float3(.087,.084,.103), wine, Stripe(edge-.17,.085,aa));
                float lining = max(Stripe(edge-.06,.030,aa), Stripe(edge-.294,.018,aa));
                float rim = max(Stripe(edge-.082,.007,aa), Stripe(edge-.306,.006,aa));
                frame = lerp(frame, brass, lining);
                frame += float3(.125,.108,.082) * rim;
                frame *= 1 - .44 * Stripe(bolt-.033,.009,max(aa,along));
                frame = lerp(frame, brass * (.84 + .18 * saturate(.5 + rivet.y * 21)),
                             Stripe(bolt,.028,max(aa,along)));
                c *= .74 + .26 * smoothstep(.32,.48,edge);
                c = lerp(frame, c, smoothstep(.32-.5*aa, .32+.5*aa, edge));
                c += float3(.049,.061,.060) * Stripe(edge-.40,.012,aa);

                // Stationary crosslight. A soft ivory wash lets the panel relief show through.
                float contact = 0, beam = 0, shade = 0;
                const float2 axis = float2(.86824,-.49614);
                [unroll] for(int k=0; k<4; k++)
                {
                    float3 diff = i.world - _CCFeet[k].xyz;
                    float proximity = (1-smoothstep(.25,1.6,abs(diff.y))) * _CCFeet[k].w;
                    float d = length(diff.xz);
                    float2 q = float2(dot(diff.xz,axis),dot(diff.xz,float2(-axis.y,axis.x)));
                    float2 ellipse = q * float2(.34,.79);
                    float pool = 1 - smoothstep(.025,1.02,dot(ellipse,ellipse));
                    beam = max(beam,proximity * pool);
                    float2 cast = (q-float2(.51,0)) * float2(1.23,3.7);
                    shade = max(shade,proximity * (1-smoothstep(.30,1.12,dot(cast,cast))));
                    contact = max(contact,proximity * (1-smoothstep(.12,.49,d)));
                }
                float wash = .5 + .5 * cos(p.x*.87 + p.y*.42);
                float lit = beam * _CCStageLight * (.44 + .56 * interior);
                c *= lerp(.84,.67 + wash*.20,_CCStageLight);
                c += lit * (float3(.242,.171,.118) + c * float3(.84,.72,.55));
                float footlights = Stripe(edge-.175,.062,aa) * (1-smoothstep(.065,.097,abs(rivet.x)));
                if (_CCRing > .5)
                {
                    // Preserve the aerial act's twin scallops and diamond insets.
                    float pace = abs(frac((u+.75)/1.50)-.5)*2;
                    float arc = length(float2(pace*.74,edge-.24));
                    float fillet = max(aa, along);
                    float braid = Stripe(arc-.585,.012,fillet) + Stripe(arc-.52,.008,fillet);
                    float diamond = abs(pace-.72)*.58 + abs(edge-.54);
                    float seamGold = max(braid,Stripe(diamond-.085,.014,fillet)) * interior;
                    float gilded = saturate(seamGold) * (1-.63*shade);
                    float sidewash = exp2(-max(0,edge-.31)*3);
                    c += float3(.100,.023,.015) * sidewash * interior;
                    c = lerp(c, brass, gilded * .91);
                    c += float3(.135,.092,.057) * footlights;
                    c += float3(.035,.037,.044) * lit * interior;
                    c += float3(.018,.036,.074) * shade;
                }
                c *= 1 - (.80-.11*_CCRing) * shade * _CCStageLight;
                c *= 1 - contact * .74;
                float peak = smoothstep(.55,.98,_CCCheer) * _CCLive;
                c += peak * float3(.58,.36,.118) * (footlights + .43*lining + .14*(1-smoothstep(.23,.82,edge)));
                #ifndef UNITY_COLORSPACE_GAMMA
                    c = SRGBToLinear(c);
                #endif
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
