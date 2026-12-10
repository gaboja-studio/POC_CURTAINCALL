Shader "CurtainCall/Characters/Modular cloth"
{
 Properties {
  [MainTexture] _BaseMap("Atlas",2D)="white"{}
  [NoScaleOffset] _MaskWoundZone("Mask wound distances (left, right, height)",2D)="white"{}
  _ClothColor("Cloth",Color)=(1,1,1,1)
  [Enum(UnityEngine.Rendering.CullMode)] _Cull("Visible fabric sides",Float)=0
  _Accent("Accent",Color)=(1,1,1,1)
  _Pattern("Pattern",Float)=0
  _Look("Tint strength",Float)=0
  _Outfit("Selected palette",Float)=-1
  _NativeOutfit("Original palette",Float)=-2
  [Enum(Smooth,0,Cartoon,1,Unlit,2)] _FixedToon("Character lighting",Float)=0
  [HideInInspector] _FlatFaces("Use triangle face normals",Float)=0
  _Vest("Source hue in degrees, tolerance, minimum saturation, hem height",Vector)=(0,0,0,0)
  _LegCuts("Hip L/R, knee L/R",Vector)=(0,0,0,0)
  _ArmCuts("Shoulder L/R, elbow L/R",Vector)=(0,0,0,0)
  [HideInInspector] _MaskSurface("Mask surface", Float)=0
  [HideInInspector] _CutFace("Exposed lining", Float)=0
  [HideInInspector] _SectionLayers("Layered section atlas", Float)=0
 }
 SubShader {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
  Pass {
   Tags {"LightMode"="UniversalForward"}
   Cull [_Cull]
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
   #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
   #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
   #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
   #pragma multi_compile_fog
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
   TEXTURE2D(_MaskWoundZone); SAMPLER(sampler_MaskWoundZone);
   CBUFFER_START(UnityPerMaterial)
   float4 _ClothColor,_Accent,_LegCuts,_ArmCuts,_Vest;float _Look,_Pattern,_Outfit,_NativeOutfit,_MaskSurface,_CutFace,_FixedToon,_SectionLayers,_FlatFaces;
   CBUFFER_END
   float _CurtainCallCharacterLighting;
   struct In {float4 p:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;float4 key:TEXCOORD1;float2 hip:TEXCOORD2;float2 knee:TEXCOORD3;float2 shoulder:TEXCOORD4;float2 elbow:TEXCOORD5;};
   struct Out {float4 p:SV_POSITION;float3 pos:TEXCOORD0;float3 normal:TEXCOORD1;float2 uv:TEXCOORD2;float3 effect:TEXCOORD3;float fog:TEXCOORD4;float2 maskPlane:TEXCOORD5;};
   Out Vert(In v){
    Out o;o.pos=TransformObjectToWorld(v.p.xyz);o.p=TransformWorldToHClip(o.pos);o.normal=TransformObjectToWorldNormal(v.normal);
    o.uv=v.uv;o.effect.x=v.key.x;o.effect.z=v.key.y;o.maskPlane=v.key.zw;
    float4 l=lerp(-2.0,_LegCuts+.075*_MaskSurface-max(0,float4(v.hip,v.knee)),step(.001,_LegCuts));
    float4 a=lerp(-2.0,_ArmCuts-max(0,float4(v.shoulder,v.elbow)),step(.001,_ArmCuts));
    float4 coverage=max(l,a);o.effect.y=max(max(coverage.x,coverage.y),max(coverage.z,coverage.w));o.fog=ComputeFogFactor(o.p.z);return o;
   }
   float stainHash(float2 p){
    float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
    q+=dot(q,q.yzx+33.33);
    return frac((q.x+q.y)*q.z);
   }
   float stainNoise(float2 p){
    float2 cell=floor(p),f=frac(p); f=f*f*(3-2*f);
    return lerp(lerp(stainHash(cell),stainHash(cell+float2(1,0)),f.x),
                lerp(stainHash(cell+float2(0,1)),stainHash(cell+1),f.x),f.y);
   }
   half3 LocalCartoonLighting(Out i, half3 normalWS){
    float3 irradiance=0;
    #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
     InputData inputData=(InputData)0;
     inputData.positionWS=i.pos;
     inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.p);
     uint lightCount=GetAdditionalLightsCount();
     LIGHT_LOOP_BEGIN(lightCount)
      Light lamp=GetAdditionalLight(lightIndex,i.pos,half4(1,1,1,1));
      half facing=saturate((dot(normalWS,lamp.direction)+.30)/1.30);
      // Broad transitions keep flat faces legible as the performer crosses a beam.
      half band=.24*smoothstep(0,.22,facing)+.38*smoothstep(.27,.39,facing)+.38*smoothstep(.66,.78,facing);
      irradiance+=lamp.color*(band*lamp.distanceAttenuation*lamp.shadowAttenuation);
     LIGHT_LOOP_END
    #endif
    // Compress overlapping lamps together to retain their hue on pale masks.
    float peak=max(irradiance.r,max(irradiance.g,irradiance.b));
    return irradiance/(.16+.95*peak);
   }
   half4 Frag(Out i):SV_Target{
    half3 base=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb*_ClothColor.rgb;
    float2 p=i.uv*70;float stripe=step(.60,frac(p.x+p.y));float motif=_Pattern<.5?step(.65,abs(frac(p.x)-.5)+abs(frac(p.y)-.5)):_Pattern<1.5?stripe:_Pattern<2.5?step(length(frac(p)-.5),.23):max(step(.84,frac(p.x)),step(.84,frac(p.y)));
    float region=saturate(i.effect.x);
    if(_Vest.y>0){
     float3 rgb=base;
     #if !defined(UNITY_COLORSPACE_GAMMA)
      rgb=LinearToSRGB(rgb);
     #endif
     float hi=max(rgb.r,max(rgb.g,rgb.b)),lo=min(rgb.r,min(rgb.g,rgb.b)),chroma=max(.00001,hi-lo);
     float hue=60*(hi==rgb.r?(rgb.g-rgb.b)/chroma:hi==rgb.g?2+(rgb.b-rgb.r)/chroma:4+(rgb.r-rgb.g)/chroma);
     float delta=abs(frac((hue-_Vest.x)/360+.5)-.5)*360;
     region=(1-smoothstep(_Vest.y-3,_Vest.y,delta))*smoothstep(_Vest.z,_Vest.z+.035,chroma/max(.001,hi));
     float vestHeight=smoothstep(_Vest.w,_Vest.w+.012,i.effect.z)*(1-smoothstep(1.465,1.50,i.effect.z));
     region*=max(vestHeight,step(1.5,i.effect.x));
    }
    float native=1-step(.25,abs(_Outfit-_NativeOutfit));
    float strength=saturate(_Look*region);
    half3 dyed=_Accent.rgb*(Luminance(base)/max(.045,Luminance(_Accent.rgb)));
    base=lerp(base,dyed,strength*(1-native)*.82);
    base*=1-.13*motif*strength*(1-native*(1-step(.5,_Pattern)));
    // Atlas blocks 8..10 belong to the striped trousers and 12..14 to the sailor sleeves.
    float cutAbsorption=1;
    if(_SectionLayers>.5 && i.uv.x>=8){
        bool sailor=i.uv.x>=12;
        float regionId=floor(i.uv.x)-(sailor?12:8);
        half3 fabric=sailor?half3(.042,.078,.18):half3(.092,.13,.16);
        half3 thread=sailor?half3(.44,.43,.35):half3(.22,.27,.27);
        float weave=step(.77,frac((frac(i.uv.x)+i.uv.y)*29));
        half3 lining=lerp(fabric*.55,thread*.47,.16+.22*weave);
        float grain=stainNoise(float2(frac(i.uv.x),i.uv.y)*10);
        half3 core=lerp(half3(.33,.19,.145),half3(.53,.34,.24),smoothstep(.34,.66,grain));
        base=regionId<.5?lerp(fabric,thread,.48+.22*weave):regionId<1.5?lining:core;
        cutAbsorption=regionId<.5?.36+.23*grain:regionId<1.5?.61+.17*grain:.81+.15*grain;
    }
    float reach=i.effect.y;
    float maskLimit=1;
    if(_MaskSurface>.5 && reach>-.15){
     // Bound the stain in the face atlas even on draws with missing skin UV streams.
     float3 zone=SAMPLE_TEXTURE2D(_MaskWoundZone,sampler_MaskWoundZone,i.uv).rgb;
     float2 arm=max(_ArmCuts.xy,_ArmCuts.zw-.095);
     float2 leg=max(_LegCuts.xy-.15,_LegCuts.zw-.22);
     float2 spread=max(arm,leg)-zone.rg;
     reach=min(reach,max(spread.x,spread.y));
     maskLimit=1-smoothstep(.56,.89,zone.b);
    }
    if(reach>-.15 || _CutFace>.5){
     float2 grain=_MaskSurface>.5 ? float2(i.maskPlane.x+.56*i.maskPlane.y,i.effect.z+.32*i.maskPlane.y)*34 : i.uv*46;
     float patch=stainNoise(grain),flecks=stainNoise(grain*3.81+13.7);
     float coverage=smoothstep(.012,.23,reach+.15*(patch-.5)+.09*(flecks-.5));
     float stain=cutAbsorption*max(coverage*lerp(.95,.76,_MaskSurface)*maskLimit,_CutFace*(1-_MaskSurface)*.97);
     half3 absorbed=base*exp2(-stain*half3(1.15,5.3,5.8));
     half3 pigment=half3(.16,.012,.009)*(.57+.56*patch);
     base=lerp(absorbed,pigment,stain*.54);
    }
    float lighting = (_FixedToon > .5 && _CurtainCallCharacterLighting > .5) ? _CurtainCallCharacterLighting : _FixedToon;
    if (lighting > 1.5)
        return half4(MixFog(base,i.fog),1);
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.pos));half3 n=normalize(i.normal);
    if (_FlatFaces > .5) {
        // World-position derivatives follow the triangle after skinning.
        float3 face = cross(ddx(i.pos), ddy(i.pos));
        float lengthSquared = dot(face, face);
        if (lengthSquared > 1e-20)
            n = face * rsqrt(lengthSquared) * (dot(face, n) < 0 ? -1.0 : 1.0);
    }
    half diffuse=saturate(dot(n,sun.direction));
    // Soften only the silhouette of each lighting band over roughly one screen pixel.
    if (lighting>.5) {
        half width=max(fwidth(diffuse),.008);
        diffuse=.16+.41*smoothstep(.32-width,.32+width,diffuse)+.43*smoothstep(.72-width,.72+width,diffuse);
    }
    half3 lit=SampleSH(n)+sun.color*(diffuse*.8+.13)*sun.shadowAttenuation;
    lit=max(lit,.13);
    if (lighting>.5) lit+=LocalCartoonLighting(i,n);
    if (_FlatFaces > .5) {
        // A broad stage key keeps the mask and costume planes readable under overlapping spots.
        half facing=dot(n,normalize(float3(-.62,.75,-.48)));
        half mid=smoothstep(-.20,-.13,facing);
        half light=smoothstep(.40,.48,facing);
        half3 planes=lerp(half3(.39,.40,.53),half3(.87,.85,.88),mid);
        planes=lerp(planes,half3(1.52,1.41,1.23),light);
        lit=lit*planes;
    }
    return half4(MixFog(base*lit,i.fog),1);
   }
   ENDHLSL
  }
  UsePass "Universal Render Pipeline/Lit/ShadowCaster"
  UsePass "Universal Render Pipeline/Lit/DepthOnly"
 }
}
