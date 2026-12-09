Shader "Hidden/CurtainCall/FixedPerformerInk"
{
    Properties
    {
        [HideInInspector] _PerformerInkId ("Performer", Vector) = (0,0,0,0)
        [HideInInspector] _CreaseActor ("Facet ink actor", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Performer body mask"
            Cull Off ZTest LEqual ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _PerformerInkId;
                float _CreaseActor;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 viewPos : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.viewPos = p.positionVS;
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                if (_CreaseActor <= 0) return float4(_PerformerInkId.xyz, -i.viewPos.z);
                float3 normal = SafeNormalize(cross(ddx(i.viewPos), ddy(i.viewPos)));
                if (dot(normal, i.viewPos) > 0) normal = -normal;
                return float4(-_CreaseActor, PackNormalOctQuadEncode(normal), -i.viewPos.z);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Exterior ink"
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha, Zero One
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D_X(_SilhouetteMask);
            TEXTURE2D_X_FLOAT(_SilhouetteSceneDepth);
            float4 _SilhouetteTexel, _SilhouetteBounds;
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = GetFullScreenTriangleVertexPosition(id);
                o.uv = GetFullScreenTriangleTexCoord(id);
                return o;
            }
            float EyeDepth(float2 uv)
            {
                float raw = SAMPLE_TEXTURE2D_X_LOD(_SilhouetteSceneDepth, sampler_PointClamp, uv, 0).r;
                if (unity_OrthoParams.w > .5)
                {
                    #if UNITY_REVERSED_Z
                        raw = 1 - raw;
                    #endif
                    return lerp(_ProjectionParams.y, _ProjectionParams.z, raw);
                }
                return LinearEyeDepth(raw, _ZBufferParams);
            }
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float width = _SilhouetteTexel.z;
                int radius = (int)ceil(width);
                float2 border = radius * _SilhouetteTexel.xy;
                if (any(i.uv < _SilhouetteBounds.xy - border) || any(i.uv > _SilhouetteBounds.zw + border)) discard;

                float4 center = SAMPLE_TEXTURE2D_X_LOD(_SilhouetteMask, sampler_PointClamp, i.uv, 0);
                float scene = EyeDepth(i.uv);
                float nearest = width + 1;
                float crease = 0;
                bool visibleFace = center.r < 0 && center.a <= scene + max(.0005, center.a * .00075);
                float3 face = visibleFace ? UnpackNormalOctQuadEncode(center.gb) : 0;
                float creaseWidth = clamp(width * .78, 1, 2.5);
                [loop] for (int y = -radius; y <= radius; ++y)
                {
                    [loop] for (int x = -radius; x <= radius; ++x)
                    {
                        float d = length(float2(x,y));
                        if (d == 0 || (d >= nearest && !visibleFace)) continue;
                        float2 uv = i.uv + float2(x,y) * _SilhouetteTexel.xy;
                        if (any(uv < 0) || any(uv > 1)) continue;
                        float4 seed = SAMPLE_TEXTURE2D_X_LOD(_SilhouetteMask, sampler_PointClamp, uv, 0);
                        if (seed.a <= 0) continue;
                        bool sameActor = center.r < 0 ? center.r == seed.r : all(seed.rgb == center.rgb);
                        if (center.a > 0 && sameActor)
                        {
                            if (visibleFace && d < creaseWidth + .5)
                            {
                                float3 neighbor = UnpackNormalOctQuadEncode(seed.gb);
                                float bend = 1 - dot(face, neighbor);
                                // Ink the receding side only, so a ridge stays thin on a small mask.
                                if (face.z < neighbor.z && bend > .10 && seed.a <= EyeDepth(uv) + max(.0005, seed.a * .00075))
                                    crease = max(crease, smoothstep(.10,.39,bend) * saturate(creaseWidth + .5 - d));
                            }
                            continue;
                        }
                        // The source and destination must both see the seed. The small
                        // bias covers half-float mask depth and resolved depth precision.
                        float bias = max(.0005, seed.a * .00075);
                        if (seed.a > scene + bias || seed.a > EyeDepth(uv) + bias) continue;
                        nearest = min(nearest, d);
                    }
                }
                half coverage = max(saturate(width + 1 - nearest), .71 * crease);
                if (coverage <= 0) discard;
                half3 ink = half3(.004, .003, .005);
                #if defined(UNITY_COLORSPACE_GAMMA)
                    ink = LinearToSRGB(ink);
                #endif
                return half4(ink, coverage);
            }
            ENDHLSL
        }
    }
}
