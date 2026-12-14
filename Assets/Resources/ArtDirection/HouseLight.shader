Shader "CurtainCall/Venue/HouseLight"
{
 SubShader
 {
  Tags {"RenderType"="Transparent" "Queue"="Transparent-20" "RenderPipeline"="UniversalPipeline"}
  Pass
  {
   Blend One One
   ZWrite Off
   ZTest LEqual
   Cull Off
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   float _CCCheer, _CCLive, _CCRing, _CCStageLight;
   float4 _CCEyePose;
   struct Input
   {
     float4 position:POSITION;
     float3 axis:NORMAL;
     float4 coord:TEXCOORD0;
     float4 tint:COLOR;
   };
   struct Output
   {
     float4 position:SV_POSITION;
     float3 coord:TEXCOORD0;
     half3 light:COLOR;
   };
   Output Vert(Input v)
   {
     Output o;
     if(v.coord.w < -1.5) v.position.xy += _CCEyePose.xy;
     float3 p=TransformObjectToWorld(v.position.xyz);
     float3 view=_WorldSpaceCameraPos-p;
     float dist=length(view);
     float on=smoothstep(v.coord.w,min(1,v.coord.w+.34),_CCCheer)*_CCLive;
     if(v.coord.w<0)on=_CCStageLight*(1+.24*_CCCheer*_CCLive);
     float3 side=cross(TransformObjectToWorldDir(v.axis, false),view);
     side*=rsqrt(max(.00001,dot(side,side)));
     float glow=step(dot(v.axis,v.axis),.01);
     if(glow>.5)
       p+=v.coord.z*(v.coord.x*UNITY_MATRIX_V[0].xyz+v.coord.y*UNITY_MATRIX_V[1].xyz);
     else p+=v.coord.x*side*v.coord.z;
     o.position=TransformWorldToHClip(p);
     o.coord=float3(v.coord.xy,glow);
     o.light=v.tint.rgb*v.tint.a*on*smoothstep(2,7,dist)*(1-.85*smoothstep(50,160,dist));
     return o;
   }
   half4 Frag(Output i):SV_Target
   {
     half2 uv=i.coord.xy;
     half falloff=saturate(1-dot(uv,uv));
     half flare=falloff*falloff*falloff;
     half edge=saturate(1-uv.x*uv.x);
     half beam=edge*edge*(1-uv.y)*(1-uv.y);
     return half4(i.light*lerp(beam,flare,i.coord.z),0);
   }
   ENDHLSL
  }
 }
}
