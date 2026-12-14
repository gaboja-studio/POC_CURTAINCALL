Shader "CurtainCall/Venue/StageFloor"
{
    Properties
    {
        [MainTexture] _BaseMap("Concrete", 2D) = "white" {}
        [MainColor] _BaseColor("Paint", Color) = (1,1,1,1)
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
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment Floor
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            float Coverage(float dist, float width, float aa)
            {
                return saturate(.5+(width-abs(dist))/aa)*saturate(2*width/aa);
            }
            half4 Floor(Varyings input):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p=input.positionWS.xz;
                float2 aa=max(.002,fwidth(p));
                // Continuous joints and recessed crane rails, shared by slabs of different sizes.
                float2 tile=float2(3.6,2.25);
                float2 uv=(p+float2(1.8,.375))/tile;
                float2 joint=abs(frac(uv+.5)-.5)*tile;
                float gap=max(Coverage(joint.x,.032,aa.x),Coverage(joint.y,.025,aa.y));
                float rim=max(Coverage(joint.x-.061,.013,aa.x),Coverage(joint.y-.053,.011,aa.y));
                float tracks=abs(abs(p.x)-17.95);
                float sleeper=abs(frac((p.y-11)/32+.5)-.5)*32;
                float rail=Coverage(tracks,.36,aa.x);
                float brass=Coverage(tracks-.274,.036,aa.x);
                float well=Coverage(sleeper,.46,aa.y);
                float slot=Coverage(abs(frac(p.x/.29)-.5)*.29,.077,aa.x);
                float rivet=Coverage(length(joint-.15),.051,max(aa.x,aa.y));
                float tint=frac(dot(floor(uv),float2(.317,.518)));
                float3 body=lerp(float3(.119,.158,.162),float3(.173,.197,.188),tint);
                body*=1-.57*gap+.25*rim-.51*rivet;
                body*=1-.31*well-.49*slot*well;
                body=lerp(body,float3(.042,.064,.068),rail);
                body=lerp(body,float3(.29,.161,.056),brass);
                float foot=1-smoothstep(0,8,sleeper);
                float side=smoothstep(8,21,abs(p.x));
                body*=1-.28*side;
                float3 top=lerp(float3(.04,.07,.08),body,saturate(input.normalWS.y));
                SurfaceData data=(SurfaceData)0;
                data.albedo=top;
                data.normalTS=half3(0,0,1);
                data.metallic=.2+.28*rail;
                data.smoothness=.19+.12*(1-gap)+.1*rail;
                data.alpha=1;
                data.occlusion=1;
                data.emission=top*float3(.035,.065,.077)+float3(.004,.023,.021)*side*foot;
                InputData light;
                InitializeInputData(input,data.normalTS,light);
                InitializeBakedGIData(input,light);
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
