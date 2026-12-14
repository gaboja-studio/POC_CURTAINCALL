Shader "CurtainCall/Venue/Gallery"
{
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
  Pass
  {
   Cull Off
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
   float _CCCheer, _CCLive, _CCStageLight, _CCRing;
   struct Input { float4 vertex:POSITION; float3 normalOS:NORMAL; float4 paint:COLOR; float4 gesture:TEXCOORD0; };
   struct Output { float4 positionCS:SV_POSITION; half3 rgb:COLOR; float2 projection:TEXCOORD0; };
   Output Vert(Input v)
   {
    Output o;
    o.projection=0;
    float3 world=TransformObjectToWorld(v.vertex.xyz);
    float3 c=v.paint.rgb;
    float tag=round(v.paint.a*4);
    float room=saturate(_CCCheer);
    // Light the boxes first, then the proscenium. Hold a steady level at full house.
    float house=smoothstep(.08,.74,room)*_CCLive;
    float encore=smoothstep(.62,.98,room)*_CCLive;
    float farFade=smoothstep(18,175,distance(_WorldSpaceCameraPos,world));
    float under=1-smoothstep(-30,-4,world.y);
    if(tag==4)
    {
      // BoxAudience. A mechanical beat and a short hold at palm contact.
      // Only sleeves and hands move. No temporal noise or blinking eye lights.
      float beat=1-smoothstep(.045,.88,.5+.5*cos(_Time.y*8.18));
      world+=v.gesture.xyz*beat*smoothstep(.12,.66,room)*_CCLive;
      // Each row of projected patrons rises from a line of identical emitters.
      // Keep the eye sockets dark even when the whole house applauds.
      float value=dot(c,float3(.26,.65,.09));
      float3 glaze=lerp(float3(.008,.022,.038),float3(.47,.87,.81),saturate(value*1.34));
      glaze*=.72+.21*house+.065*encore;
      float3 bulb=float3(.35,.88,.85)*(.69+.28*house);
      o.projection=float2(world.y,(1-v.gesture.w)*(1-farFade));
      o.rgb=SRGBToLinear(lerp(lerp(glaze,bulb,v.gesture.w),float3(.045,.062,.061),farFade*.84));
      o.positionCS=TransformWorldToHClip(world);
      return o;
    }
    // The unmodified FBX carries a second crowd and their old visor strips.
    // Omit just those faces, signs and the existing uneven balcony bulbs.
    float endOffset=max(0,abs(world.z-80)-75);
    float radiusSq=world.x*world.x+endOffset*endOffset;
    bool oldBox=radiusSq>33*33 && radiusSq<37*37 && world.y>1.29 && world.y<13.05;
    if(tag==2 || ((tag==3 || tag==1) && oldBox))
    {
      o.rgb=0;
      o.positionCS=float4(0,0,-1,1);
      return o;
    }
    float3 haze=lerp(float3(.033,.049,.049),float3(.033,.077,.077),under);
    float3 lamp=lerp(float3(1,.37,.20),float3(1,.94,.72),room);
    bool gilt=c.r>.18 && c.g>c.r*.48 && c.r>c.b*1.6;
    bool velvet=c.r>c.g*1.8 && c.g<c.r*.4;
    if(tag==1)
    {
      // The work lights below the tightropes stay cool and dim at the peak.
      float service=1-smoothstep(-8,-2,world.y);
      c*=lerp(lamp*(.61+.64*room+encore*.42),float3(.35,.64,.60)*(.34+.53*room),service);
    }
    else if(tag==3)
    {
      float3 glow=c.b>.5 ? float3(.30,.55,.52) : float3(.77,.53,.30);
      c=lerp(c*.29,glow,house);
    }
    else
    {
      // The source has split normals on the pleats and eight-sided posts.
      // Keep two-sided sheets readable and shade the relief in the same
      // inward, warm key as the speaker housings. No per-pixel noise.
      float3 n=TransformObjectToWorldNormal(v.normalOS);
      float3 view=GetWorldSpaceNormalizeViewDir(world);
      n*=dot(n,view)<0?-1:1;
      float3 key=normalize(float3(-sign(world.x)*.72,.80,-.54));
      float light=saturate(dot(n,key));
      float edge=1-saturate(dot(n,view));
      float relief=pow(saturate(dot(n,SafeNormalize(key+view))),9);
      float upper=smoothstep(-10,3,world.y);
      float wash=lerp(.76,.53+.38*upper,_CCStageLight);
      float3 basePaint=c;
      if(gilt)
      {
        // Champagne brass: broad satin highlight, modest even at full cheer.
        float3 brass=lerp(c,float3(1,.78,.50)*c.r,.72);
        c=brass*(.47+.25*light+.09*edge)*wash;
        c+=float3(.094,.078,.054)*relief*upper;
        c*=1+upper*(.21*house+.26*encore);
      }
      else if(velvet)
      {
        float foot=1-smoothstep(1.4,8,world.y);
        float3 wine=lerp(c,float3(1,.30,.37)*c.r,.48);
        // Rich folds, dark hem and a weak soft nap along the grazing facets.
        c=wine*(.44+.16*light+.06*edge*edge)*wash;
        c*=1+upper*(house*.17+encore*(.11+.13*foot));
        c+=float3(.033,.008,.010)*upper*encore;
      }
      else
      {
        // Compress saturated blue truss paint while keeping the original
        // face-to-face contrast; the darkest cavities stay recessed.
        float value=dot(basePaint,float3(.23,.61,.16));
        float3 enamel=lerp(c,value*float3(.83,1.08,1.01),.85);
        c=enamel*float3(1.06,1.04,.88)*(.48+.31*light+.13*edge*edge)*wash;
        c+=smoothstep(.06,.29,value)*float3(.046,.063,.052)*relief;
        c+=float3(.016,.041,.036)*encore*(1-under*.78);
      }
    }
    if(_CCRing>.5)
    {
      float flood=.5+.5*cos(world.z*.34-.73);
      if(!velvet && !gilt && tag==0)c+=float3(.007,.023,.018)*flood;
      float mist=smoothstep(22,92,distance(_WorldSpaceCameraPos,world));
      c+=float3(.018,.039,.033)*mist*(1-under);
    }
    float density=saturate(farFade*.90+under*.65);
    c=lerp(c,haze,density*((tag==1||tag==3)?.57:1)*(1-.40*encore));
    o.rgb=SRGBToLinear(max(c,0));
    o.positionCS=TransformWorldToHClip(world);
    return o;
   }
   half4 Frag(Output i):SV_Target
   {
     // Broad stationary bands, filtered out at distance to avoid shimmer.
     float phase=i.projection.x*3.2;
     float visible=i.projection.y*(1-smoothstep(.14,.42,fwidth(phase)));
     float band=.5-.5*cos(phase*6.283185);
     return half4(i.rgb*(1-.46*visible*band),1);
   }
   ENDHLSL
  }
 }
}
