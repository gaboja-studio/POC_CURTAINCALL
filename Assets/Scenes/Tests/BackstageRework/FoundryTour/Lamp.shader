Shader "CurtainCall/Living9/Lamp" {
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
 Pass {
 Cull Off
 Blend One One
 ZWrite Off
 HLSLPROGRAM
 #pragma target 3.5
 #pragma vertex Vert
 #pragma fragment Frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
 struct Attr {float3 positionOS:POSITION; float4 attr:TEXCOORD0; float2 uv:TEXCOORD1;};
 struct Inter {float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; float4 attr:TEXCOORD1; float2 uv:TEXCOORD2;};
 Inter Vert(Attr v){
  Inter o;
  o.world=TransformObjectToWorld(v.positionOS);
  o.uv=v.uv;
  o.attr=v.attr;
  float3 view=TransformWorldToView(o.world);
  view.xy+=v.uv*v.attr.w*.5;
  o.positionCS=mul(UNITY_MATRIX_P,float4(view,1.));
  return o;
 }
 float4 Frag(Inter i):SV_Target{
  float k=length(i.uv);
  float a=max(0.,exp(-k*5.5)+.12*exp(-k*2.)-.017)*max(.22,exp(-.008*distance(_WorldSpaceCameraPos,i.world)));
  #if !defined(UNITY_COLORSPACE_GAMMA)
    a*=.55;
  #endif
  return float4(i.attr.rgb*a*1.38,1.);
 }
 ENDHLSL
 }
 }
 Fallback Off
}
