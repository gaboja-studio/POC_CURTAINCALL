Shader "Hidden/CurtainCall/SilhouetteOutline"
{
    Properties
    {
        _SilhouetteColor ("Color", Color) = (0,1,1,1)
        _SurfaceTint ("Visible interaction surface tint", Range(0,.12)) = 0
        _SilhouettePixels ("Width", Float) = 3
        _SilhouetteOccludedOnly ("Mode (0 visible outline, 1 occluded fill, 2 outline through walls)", Float) = 0
        _SilhouetteTimer ("Remaining ratio (<0 off)", Float) = -1
        _SilhouetteTimerRange ("Timer bottom Y, height (world)", Vector) = (0,1.8,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Union mask"
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _SilhouetteColor;
                float _SilhouettePixels;
                float _SilhouetteOccludedOnly;
                float _SilhouetteTimer;
                float4 _SilhouetteTimerRange;
                float _SurfaceTint;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS:SV_POSITION; float eye:TEXCOORD0; float worldY:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes input)
            {
                Varyings o;UNITY_SETUP_INSTANCE_ID(input);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world=TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS=TransformWorldToHClip(world);o.eye=-TransformWorldToView(world).z;
                o.worldY=world.y;return o;
            }
            struct Output { float4 color:SV_Target0;float4 info:SV_Target1; };
            Output Frag(Varyings i)
            {
                Output o;o.color=_SilhouetteColor;
                // 남은 시간: 발끝부터 남은 비율 높이까지만 선명하고 그 위는 흐리게(시간이 줄면 머리부터 흐려짐, 2026-11-26 M3).
                if(_SilhouetteTimer>=0)
                {
                    float level=(i.worldY-_SilhouetteTimerRange.x)/max(.01,_SilhouetteTimerRange.y);
                    if(level>saturate(_SilhouetteTimer))o.color.a*=.22;
                }
                // RGBA16F. Zero is empty, one is the original mask. Optional tint needs no extra target.
                o.info=float4(_SilhouettePixels,i.eye,_SilhouetteOccludedOnly,1+saturate(_SurfaceTint));return o;
            }
            ENDHLSL
        }
        Pass
        {
            Name "Depth-aware composite"
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D_X(_SilhouetteMask);
            TEXTURE2D_X(_SilhouetteInfo);
            TEXTURE2D_X_FLOAT(_SilhouetteSceneDepth);
            float4 _SilhouetteTexel;
            float4 _SilhouetteBounds;
            float _SilhouetteHasExterior;
            struct Varyings { float4 positionCS:SV_POSITION;float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(uint id:SV_VertexID)
            {
                Varyings o;UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS=GetFullScreenTriangleVertexPosition(id);o.uv=GetFullScreenTriangleTexCoord(id);return o;
            }
            float EyeDepth(float2 uv)
            {
                float raw=SAMPLE_TEXTURE2D_X(_SilhouetteSceneDepth,sampler_PointClamp,uv).r;
                if(unity_OrthoParams.w>.5)
                {
                    #if UNITY_REVERSED_Z
                    raw=1-raw;
                    #endif
                    return lerp(_ProjectionParams.y,_ProjectionParams.z,raw);
                }
                return LinearEyeDepth(raw,_ZBufferParams);
            }
            half4 Frag(Varyings i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if(any(i.uv<_SilhouetteBounds.xy-9*_SilhouetteTexel.xy)||any(i.uv>_SilhouetteBounds.zw+9*_SilhouetteTexel.xy))return 0;
                float4 center = SAMPLE_TEXTURE2D_X(_SilhouetteInfo,sampler_PointClamp,i.uv);
                if(center.a>.5)
                {
                    if(center.z<.5 && center.a>1)
                    {
                        // Only the visible part of a usable object. Never fill behind a wall or a player.
                        if(center.y>EyeDepth(i.uv)+max(.01,center.y*.0005))return 0;
                        float4 tint=SAMPLE_TEXTURE2D_X(_SilhouetteMask,sampler_PointClamp,i.uv);
                        tint.a*=min(.12,center.a-1);
                        return tint;
                    }
                    // The frontmost model surface prevents drawing its own hidden backs or seams.
                    // Mode 2 (outline through walls) never fills the body; only mode 1 fills hidden pixels.
                    if(center.z<.5 || center.z>1.5 || center.y<=EyeDepth(i.uv)+max(.04,center.y*.002))return 0;
                    return SAMPLE_TEXTURE2D_X(_SilhouetteMask,sampler_PointClamp,i.uv);
                }
                if(_SilhouetteHasExterior<.5)return 0;
                float4 best=0;float bestDistance=100;
                float sceneAtPixel=EyeDepth(i.uv);
                [loop] for(int radius=1;radius<=8;radius++)
                {
                    [unroll] for(int direction=0;direction<8;direction++)
                    {
                        float angle=direction*.785398163;
                        float2 uv=i.uv+float2(cos(angle),sin(angle))*radius*_SilhouetteTexel.xy;
                        if(any(uv<0)||any(uv>1))continue;
                        float4 info=SAMPLE_TEXTURE2D_X(_SilhouetteInfo,sampler_PointClamp,uv);
                        if(info.a<.5||(info.z>.5&&info.z<1.5)||radius>info.x+.5||radius>=bestDistance)continue;
                        float tolerance=max(.025,info.y*.001);
                        // Mode 2 draws the contour even when walls hide the body or the contour pixel.
                        if(info.z<.5&&(info.y>EyeDepth(uv)+tolerance||info.y>sceneAtPixel+tolerance))continue;
                        best=SAMPLE_TEXTURE2D_X(_SilhouetteMask,sampler_PointClamp,uv);
                        bestDistance=radius;
                    }
                    if(bestDistance<100)break;
                }
                return best;
            }
            ENDHLSL
        }
    }
}
