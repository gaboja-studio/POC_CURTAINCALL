Shader "CurtainCall/Venue/RingBalcony"
{
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
  Pass
  {
   Tags { "LightMode"="UniversalForwardOnly" }
   Cull Off
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
   float _CCStageLight, _CCLive, _CCCheer;
   struct Attributes {float3 p:POSITION;float3 n:NORMAL;half4 color:COLOR;float2 uv:TEXCOORD0;};
   struct Varyings {float4 clip:SV_POSITION;float3 p:TEXCOORD0;half3 color:COLOR;};
   Varyings Vert(Attributes i)
   {
    Varyings o;
    o.p=TransformObjectToWorld(i.p);
    o.clip=TransformWorldToHClip(o.p);
    float3 n=TransformObjectToWorldNormal(i.n);
    float3 v=GetWorldSpaceNormalizeViewDir(o.p);
    n*=dot(n,v)<0?-1:1;
    bool lens=abs(o.p.x)<26;
    float3 l=normalize(float3(lens?.45:-.72*sign(o.p.x),.77,-.68));
    float shine=saturate(dot(n,l));
    float polished=pow(saturate(dot(n,SafeNormalize(l+v))),lens?18:9);
    float cheer=saturate(_CCCheer)*_CCLive;
    float3 color=SRGBToLinear(i.color.rgb);
    float3 light=float3(.34,.40,.47)+float3(.68,.55,.40)*shine;
    float3 surface=color*lerp(.63.xxx,light,_CCStageLight);
    if(lens)
    {
     float metal=smoothstep(.13,.37,i.color.g);
     surface+=float3(.20,.157,.103)*polished*metal;
     surface+=float3(.012,.028,.038)*pow(saturate(1-abs(dot(n,v))),3);
    }
    else
    {
     // Railing, drapery and fittings share one draw. Only the gilt edge
     // catches a broad warm reflection; the velvet stays matte in the folds.
     bool velvet=i.color.r>2.25*i.color.g;
     bool brass=!velvet && i.color.r>i.color.b*1.5;
     float edge=1-saturate(dot(n,v));
     float tier=o.p.y>4?1.24+6.5:1.24;
     float drop=saturate((tier-o.p.y)/2.6);
     if(velvet)
     {
      float nap=.32+.18*shine+.08*edge*edge;
      surface=color*float3(1,.89,.85)*nap*(.75+.31*drop);
      surface*=1+.42*cheer;
     }
     else if(brass)
     {
      surface=color*(.23+.24*shine+.15*polished);
      surface+=float3(.024,.019,.011)*polished;
      surface*=1+.46*cheer;
     }
     else
     {
      surface=color*float3(.81,1,.84)*(.36+.46*shine+.15*edge);
      surface+=float3(.008,.014,.012)*polished;
      surface*=1+.24*cheer;
     }
     surface=lerp(color*.41,surface,_CCStageLight);
    }
    float emission=lens?i.uv.x:.32+.53*cheer;
    surface=lerp(surface,color*emission,saturate(i.uv.x));
    float fade=smoothstep(26,138,distance(o.p,_WorldSpaceCameraPos));
    o.color=lerp(surface,float3(.004,.008,.007),fade*.88);
    return o;
   }
   half4 Frag(Varyings i):SV_Target
   {
    return half4(i.color,1);
   }
   ENDHLSL
  }
 }
}
