Shader "CurtainCall/Living9/Laboratory" {
 SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
 Pass {
 Cull Off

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
  o.positionCS=TransformWorldToHClip(o.world);
  return o;
 }
 float Wrap9(float x,float y){return x-y*floor(x/y);}
 float3 Local9(float3 v) {
 return float3((v.x+v.z+45.6)*.70710678+25,v.y+65.804,(v.z+45.6-v.x)*.70710678+50.27);
 }
 float sq(float k){return k*k;}
float rnd(float2 d){
 float3 h=frac(d.xyx*.1031);
 h+=dot(h,h.yzx+33.33);
 return frac((h.x+h.y)*h.z);
}
float Patina9(float2 q){
 float2 h=floor(q), v=frac(q);
 v=v*v*(3.-2.*v);
 return lerp(lerp(rnd(h),rnd(h+float2(1.,0.)),v.x),lerp(rnd(h+float2(0.,1.)),rnd(h+1.),v.x),v.y);
}
float pool(float3 p,float r){return r*r/(r*r+dot(p,p));}

 float4 Frag(Inter i):SV_Target {
 float3 eye=Local9(_WorldSpaceCameraPos.xyz);
 float3 world=Local9(i.world);
 float3 original=i.attr.xyz;
 float tag=i.attr.w;
 float part=i.uv.x;
 float2 dims=_ScaledScreenParams.xy;
 float clockT=4.1,shade=1.03,remade=1.,reveal=1.;
 float3 p=world,a=original;
 float2 res=dims;
 float t=clockT,depth=length(world-eye),ev=0.,nightMode=0.,openPlan=0.;

 if(openPlan>.5&&p.y>4.25)discard;
 if(i.world.z> -45.60 && i.world.x> -15.5)discard;
 float2 uv=i.positionCS.xy/res-.5;
 float v=length(uv);
 float grain=rnd(i.positionCS.xy)-.5;
 float2 q=p.xz+p.y*float2(.32,.91);
 float d=length(p.xz);
 float waste=smoothstep(21.8,27.9,p.z);
 float hearth=abs(p.x-15.86*floor(p.x/15.86+.5));
 float kiln=p.x>8.?0.:1.;
 float h=p.x< -8.?-3.1:1.72;
 float pulse=.86+.093*sin(6.3*t)+.08*sin(13.1*t+1.8);
 float fire=kiln*pool(float3(hearth*1.29,p.y-h,(p.z-65.)*.49),6.)*pulse;
 float cold=pool((p-float3(22.,1.,50.27))*float3(.6,1.,1.),4.2);
 float shadow=clamp(.49+p.y*.056,.1,1.);
 float lamp=pool(float3(max(d-2.8,0.),(p.y-2.3)*1.5,0.),5.);
 float tanks=pool( float3(d-15.,p.y-1.64,0.),2.5);
 float3 light=float3(.097,.157,.192)+float3(.53,.92,.86)*lamp+float3(.115,.332,.364)*tanks;
 float radius=length(p.xz);
 float pend=pow(max(0.,1.-abs(radius-1.2)*.2),3.4);
 light+=float3(.89,.58,.37)*pool(p-float3(1.5,2.9,4.78),3.32);
 light+=float3(1.71,.397,.089)*pool(p-float3(9.3,7.61,16.54),5.85);
 light+=float3(1.54,.295,.072)*pool(p-float3(15.54,3.14,4.74),4.94);
 light+=float3(.31,.9,1.08)*pool(p-float3(11.46,2.,5.78),3.44);
 light+=float3(.08,.57,.62)*pool(p-float3(6.12,1.,-3.09),2.15);
 light+=float3(.88,.29,.14)*pool(p-float3(15.8,6.61,13.32),5.06);
 light+=float3(.56,.88,.8)*pend*clamp(1.-abs(p.y-1.8)*.23,0.,1.);
 float away=abs(atan2(p.x,p.z)*1.2732395);
 float2 xy=p.xz;
 float halo=pool(float3(radius-9.38,(p.y-1.21)*1.8,0.),2.1)*smoothstep(.2,.8,abs(p.x)*.14);
 light+=float3(.29,.4,.39)*halo;
 light+=float3(.89,.124,.054)*pool(float3(d-8.9,p.y-14.5,0.),4.3);
 light+=float3(.4,.8,.81)*pool(float3(d-20.,p.y-10.,0.),2.67);
 light+=float3(.56,.69,.63)*pool(float3(p.x+1.6,(p.y-1.)*2.,p.z+10.8),2.1);
 light+=float3(.81,.08,.038)*pool((p-float3(0.,2.,24.))*float3(.72,1.,.66),3.);
 float3 heat=float3(.142,.116,.169)*(.44+shadow)+float3(1.91,.474,.102)*fire+float3(.42,1.07,1.36)*cold;
 heat+=float3(.83,.17,.04)*pool(p-float3(-.6,1.,29.),5.8)+float3(.154,.36,.38)*pool(p-float3(-6.,2.,42.),3.9);
 heat+=float3(.57,.13,.037)*pool(p-float3(-14.,-1.,47.),9.7);
 heat+=float3(.06,.185,.263)*pool(p-float3(16.,-3.,59.),7.68);
 heat+=float3(.134,.233,.275)*pool(p-float3(-5.,10.,41.),5.62);
 heat+=float3(.66,.12,.034)*pool(p-float3(8.3,1.7,52.62),3.7);
 heat+=float3(.13,.2,.26)*smoothstep(4.,17.,p.y);
 light+=float3(.65,.97,.9)*pool((p-float3(-18.,2.96,0.))*float3(1.,1.,.63),3.51);
 light+=float3(.92,.062,.046)*pool(p-float3(-19.,2.,3.85),2.);
 light+=float3(.83,.128,.07)*pool(p-float3(-12.8,2.14,13.8),2.9);
 light+=float3(.16,.68,.82)*pool(p-float3(6.45,.65,-4.14),1.64);
 light+=float3(.42,.79,.94)*pool((p-float3(0.,2.66,-17.9))*float3(.55,1.,1.),3.4);
 heat+=float3(.36,.71,.74)*pool(p-float3(9.57,2.8,29.2),3.62);
 heat+=float3(.97,.412,.122)*pool(p-float3(17.5,2.7,29.3),4.);
 heat+=float3(.21,.61,.71)*pool(p-float3(8.51,2.26,45.96),2.12);
 if(d>6.92&&d<8.41)light*=.61;
  if(p.x>12.4&&p.z>2.6&&p.z<19.9)light*=float3(.69,.47,.47);
 light=lerp(light,heat,waste)+.205*openPlan+(ev*.39).xxx;
 float3 col=a*light;
 float pat=Patina9(q*.72)*.48+Patina9(q*3.8)*.32+Patina9(q*17.)*.2;
 float leak=Patina9(float2(p.x+p.z,p.y*.14)*3.);
 float fade=clamp(1.21-depth*.025,.24,1.);
 col*=.8+.224*smoothstep(.18,.53,leak+pat*.41);
 if(abs(p.y)<.047&&tag<1.5){
  float ao=1.;
  if(waste<.5){
   ao*=.31+.69*smoothstep(4.58,5.74,d);
   ao*=.4+.6*smoothstep(.134,1.44,min(distance(p.xz,float2(-2.87,-10.61)),distance(p.xz,float2(.67,-10.76))));
   ao*=1.-.57*halo;
   ao*=.39+.61*smoothstep(0.,.86,abs(d-15.38));
   ao*=.25+.75*smoothstep(0.,3.1,22.98-d+13.*(1.-smoothstep(2.4,5.,abs(p.x))));
   ao*=.56+.44*smoothstep(.25,1.53,abs(p.x)+6.*(1.-smoothstep(5.,8.,p.z)));
  }else{
   ao*=.32+.68*smoothstep(2.09,3.27,abs(p.x));
   ao*=.26+.74*smoothstep(2.13,3.94,abs(p.x+6.23)+max(0.,abs(p.z-44.)-4.));
   ao*=.32+.68*smoothstep(.04,.98,abs(p.x-9.83)+max(0.,abs(p.z-50.27)-8.));
  }
  col*=ao;
 }
 if(tag>.5&&tag<1.5){
  float3 g=abs(frac(p*1.25+.017)-.5);
  float k=max(g.x,max(g.y,g.z));
  if(abs(p.y)<.004)k=max(g.x,g.z);
  col*=.46+.7*pat+.082*rnd(floor(q*1.25))-.26*smoothstep(.476,.5,k)*clamp(1.4-depth*.034,.05,1.);
  col+=float3(.054,.106,.105)*pow(max(0.,1.-abs(dot(normalize(eye-p),normalize(float3(0.,1.,.01))))),5.)*pat;
 }else col*=.58+pat*.71;
 if(tag>1.5&&tag<2.5)col=a*1.29+.085;
 if(tag>2.5&&tag<3.5)col=col*1.09+float3(.029,.004,.006);
 if(tag>3.5&&tag<4.5){
  col=a*float3(1.09,.56,.56)*(.43+.57*light.r)*(.34+.88*pat);
  col+=float3(.43,.31,.24)*smoothstep(.56,.77,pat)*.6;
 }
 if(tag>4.5&&tag<5.5){
  float f=Patina9(float2(p.x*1.65,p.y*.63-2.3*t))*.6+Patina9(p.xy*3.7-float2(0.,1.93*t))*.33;
  col=float3(1.66,.11+f*.88,sq(f)*.42)*pulse;
 }
 float fog=(1.-exp(-max(depth-2.,0.)*(.0185-waste*.006)))*(1.-openPlan*.99);
 float3 air=lerp(float3(.049,.126,.15),float3(.10,.039,.056),waste);
 air+=float3(.43,.106,.027)*fire+float3(.057,.226,.32)*cold;
 col=lerp(col,air,clamp(fog*(1.-ev*.36),0.,.81));
 col+=float3(.24,.048,.007)*fire+float3(.006,.059,.079)*cold;
 col+=float3(.016,.049,.058)*lamp*.58;
 if(openPlan<.5){
  float3 forward=normalize(p-eye);
  float dist=length(p-eye);
  float k=clamp(dot(float3(0.,4.,0.)-eye,forward),0.,dist);
  float3 mist=eye+forward*k;
  float beam=exp(-dot(mist.xz,mist.xz)*.036)*smoothstep(.01,2.,k)*smoothstep(.0,2.,mist.y)*(1.-smoothstep(5.8,7.8,mist.y));
  col+=float3(.032,.117,.124)*beam;
  k=clamp(dot(float3(-4.,4.,41.)-eye,forward),0.,dist);
  mist=eye+forward*k;
  float2 dx=mist.xz-float2(-5.,41.)-float2(1.,.21)*(7.-mist.y)*.32;
  col+=float3(.052,.113,.15)*exp(-dot(dx,dx)*.046)*smoothstep(.01,6.,k)*smoothstep(-3.,10.,mist.y);
  float ash=Patina9(uv*float2(3.,6.)+t*float2(.028,.022));
  col+=float3(.045,.027,.019)*ash*fire;
 }
 col*=1.15+.039*nightMode;
 col=col/(.94+.36*col);
 col=pow(max(float3(0,0,0),col),(.92+.04*nightMode).xxx);
 col=(col-.25)*1.08+.25;
 col*=1.096-1.08*v*v;

 float3 color=col+grain*.018;
 #if !defined(UNITY_COLORSPACE_GAMMA)
  color=SRGBToLinear(saturate(color));
 #endif
 return float4(color,1.);
 }
 ENDHLSL
 }
 }
 Fallback Off
}
