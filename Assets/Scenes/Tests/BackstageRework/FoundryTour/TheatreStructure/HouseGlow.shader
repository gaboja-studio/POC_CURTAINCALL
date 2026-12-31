Shader "CurtainCall/FoundryTour/AuditoriumGlow" {
 Properties { _TourOriginY ("Scene origin Y", Float) = 0 }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
  Pass {
   Tags { "LightMode"="SRPDefaultUnlit" }
   Blend One One
   ZWrite Off
   Cull Off
   HLSLPROGRAM
   // Keep tour lights in map space when the scene is raised above the fall limit.
   float _TourOriginY;
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct A {float3 pos:POSITION;float4 glow:COLOR;float2 uv:TEXCOORD0;};
   struct V {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float4 col:TEXCOORD1;};
            float3 HousePosition(float3 world)
            {
                float3 a=world-float3(36.19,_TourOriginY-20,-70.22);
                return float3(-.965925826*a.x-.258819045*a.z,a.y,.258819045*a.x-.965925826*a.z+46.5);
            }
   V vert(A v) {
    V o;
    float3 w=TransformObjectToWorld(v.pos);
    float3 a=TransformWorldToView(w);
    float d=length(a);
    float k=min(v.glow.w,520.*max(0.01,-a.z)/(_ScreenParams.y*abs(UNITY_MATRIX_P._m11)));
    a.xy+=v.uv*k;
    a.z+=min(v.glow.w*.083,.027*d);
    o.pos=mul(UNITY_MATRIX_P,float4(a,1.));
    o.uv=v.uv;
    w=HousePosition(w);
    float arch=step(96.,w.z)*(1.-step(100.,w.z))*(1.-step(17.,abs(w.x)));
    float rim=step(14.,length(w.xz-float2(0.,46.5)))*(1.-step(15.4,length(w.xz-float2(0.,46.5))))*step(-29.,w.y)*(1.-step(-21.,w.y));
    float3 rgb=lerp(v.glow.rgb*.74,float3(1.,.61,.24),max(arch,rim));
    float strength=max(.33,exp(-.007*d))*(.62+arch*.48+rim*.32);
    if(arch>.5&&sin(w.x*.75+w.y*.64)>.69)strength=0.;
    o.col=float4(rgb,strength);return o;
   }
   half4 frag(V i):SV_Target{
    float k=length(i.uv)*2.;
    float a=max(0.,exp(-k*7.6)+.14*exp(-k*3.57)-.005);
    float3 rgb=i.col.rgb*i.col.w*a;
    #if !defined(UNITY_COLORSPACE_GAMMA)
     rgb=rgb*(.21+rgb*.94);
    #endif
    return half4(rgb,0);
   }
   ENDHLSL
  }
 }
}
