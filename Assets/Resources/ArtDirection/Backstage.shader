Shader "CurtainCall/Venue/Backstage"
{
    Properties
    {
        [MainTexture] _BaseMap("Surface", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Normal scale", Float) = .1
        _Smoothness("Smoothness", Float) = .15
        _Metallic("Metallic", Float) = 0
        [HideInInspector] _IsFloor("Floor", Float) = 0
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _ZWrite("Depth write", Float) = 1
        [HideInInspector] _Surface("Surface", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment Finish
            #pragma shader_feature_local _NORMALMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            float _IsFloor;
            // Keep joint widths consistent across separate meshes and fade subpixel detail.
            half Line(float d, float r, float aa)
            {
                return saturate(.5+(r-abs(d))/aa)*saturate(2*r/aa);
            }
            half4 Finish(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SurfaceData data;
                InitializeStandardLitSurfaceData(input.uv,data);
                InputData light;
                InitializeInputData(input,data.normalTS,light);
                InitializeBakedGIData(input,light);
                float3 p=input.positionWS;
                float3 aa=max(fwidth(p),.002);
                half3 concrete=data.albedo;
                if(_IsFloor>.5 && input.normalWS.y>.7)
                {
                    float2 span = float2(2.8,1.8);
                    float2 cell = (p.xz + float2(.5,.28))/span;
                    float2 dist = (frac(cell+.5)-.5)*span;
                    float2 fw=aa.xz;
                    half seam=max(Line(dist.x,.019,fw.x),Line(dist.y,.019,fw.y));
                    half lip=max(Line(dist.x-.032,.013,fw.x),Line(dist.y-.032,.013,fw.y));
                    half stud=Line(length(abs(dist)-.098),.034,max(fw.x,fw.y));
                    float2 id=floor(cell);
                    half variation=frac(dot(id,float2(.618,.382)));
                    half3 plate = lerp(concrete*half3(.68,.87,.99),half3(.069,.084,.088),.42);
                    plate *= .87+.24*variation;
                    plate *= 1-.74*seam+.36*lip;
                    data.albedo=lerp(plate,half3(.17,.115,.072),stud);
                    data.metallic=.23+.28*stud;
                    data.smoothness=.24+.11*variation-.14*seam;
                }
                else if(_IsFloor<.5 && abs(input.normalWS.y)<.35)
                {
                    float height=p.y;
                    float u = abs(input.normalWS.x)>.7?p.z:p.x;
                    float dw=max(fwidth(u),.002);
                    float joint=(frac(u/2.4+.5)-.5)*2.4;
                    half band=1-smoothstep(1.44-aa.y,1.44+aa.y,height);
                    half kick=1-smoothstep(.16-aa.y,.16+aa.y,height);
                    half reveal=Line(height-1.46,.082,aa.y);
                    half gilt=Line(height-1.51,.023,aa.y);
                    half cut=Line(joint,.018,dw);
                    half mould=Line(height-.26,.022,aa.y);
                    half3 enamel=lerp(concrete*half3(.39,.83,.88),half3(.034,.093,.087),.53);
                    half3 body=lerp(concrete*half3(1.12,1.02,.93),enamel,band);
                    body*=1-.60*cut*band-.54*kick-.5*reveal;
                    data.albedo=lerp(body,half3(.26,.147,.058),max(gilt,mould*.48));
                    data.metallic=.15*band+.35*gilt;
                    data.smoothness=.078+.16*band+.24*gilt;
                }
                half4 color=UniversalFragmentPBR(light,data);
                color.rgb=MixFog(color.rgb,light.fogCoord);
                return color;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
