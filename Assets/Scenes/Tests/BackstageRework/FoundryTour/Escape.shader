Shader "CurtainCall/Living9/Escape" {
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
 float3 b=(v-float3(23.2,-66.464,-71.2))/1.6;
 return float3(b.z,b.y-saturate((b.y-6)/39.54)*24.54,-b.x);
 }
 float Grain9(float2 p){float3 t=frac(p.xyx*float3(.1031,.1077,.1099));t+=dot(t,t.yzx+33.33);return frac((t.x+t.y)*t.z);}
float Patina9(float2 p){float2 i=floor(p),f=frac(p); f=f*f*(3.-2.*f);return lerp(lerp(Grain9(i),Grain9(i+float2(1,0)),f.x),lerp(Grain9(i+float2(0,1)),Grain9(i+1.),f.x),f.y);}
float lampFall(float3 q){return 1./(1.+dot(q,q));}
float Edge9(float2 v,float2 u){return length(v-u*clamp(dot(v,u)/dot(u,u),0.,1.));}
float Ray9(float3 eye,float3 d,float3 o,float2 slope,float r){
 float2 a=eye.xz-o.xz-slope*(eye.y-o.y);
 float2 b=d.xz-slope*d.y;
 float k=clamp(-dot(a,b)/max(.01,dot(b,b)),0.,1.);
 float2 m=(a+k*b)/r;float h=eye.y+d.y*k;
 return exp(-dot(m,m))*smoothstep(-13.,9.,h)*(1.-smoothstep(26.,41.,h))*(1.-exp(-.091*length(d)))*smoothstep(-.11,.06,k)*(1.-smoothstep(.81,1.25,k));
}

 float4 Frag(Inter i):SV_Target {
 float3 eye=Local9(_WorldSpaceCameraPos.xyz);
 float3 world=Local9(i.world);
 float3 original=i.attr.xyz;
 float tag=i.attr.w;
 float part=i.uv.x;
 float2 dims=_ScaledScreenParams.xy;
 float clockT=4.1,shade=1.03,remade=1.,reveal=0.;



 float3 p=world,d=world-eye;
 float dist=length(d);float2 uv=i.positionCS.xy/dims;
 float2 g=float2(p.x*.83+p.z*.71+sin(p.z*.55)*.035,p.y+p.x*.08-p.z*.17);if(abs(tag-1.)<.37)g=p.xz;
 float coarse=Patina9(g*.915);
 float grain=Patina9(g*3.93)*.37+Patina9(g*14.7)*.23+coarse*.40;
 float fine=Grain9(i.positionCS.xy);
 float old=1.,stage=1.;
 float rust=smoothstep(.595,.85,grain+.055*fine+.048*old+.011*stage);
 float3 color=original*(.53+.63*grain+.055*fine);
 if(tag<.44||abs(tag-4.)<.3){
  color=lerp(color,float3(.535,.182,.052)*(.48+.77*coarse),rust*(.29+.24*old)*(1.-.71*smoothstep(15.7,17.5,p.y)*smoothstep(30.,33.,p.x)));
  color*=.75+.26*Patina9(float2(dot(p.xz,float2(5.84,5.649)),p.y*.19))+.012*fine;
 }
 if(abs(tag-1.)<.38){
  float2 gr=(p.xz+float2(.1,.65))/float2(2.43,1.78);
  float2 f=min(frac(gr),1.-frac(gr))*float2(2.43,1.78);
  float edge=min(f.x,f.y);
  color*=.71+Grain9(floor(gr))*.29+.18*grain;
  color*=.39+.61*smoothstep(.002,.019,edge);
  color+=float3(.106,.062,.031)*(1.-smoothstep(0.,.007,abs(edge-.018)));
  float2 pin=f-float2(.087,.087);
  color*=.45+.55*smoothstep(.02,.031,length(pin));
  color+=.15*(1.-smoothstep(.008,.021,length(pin+float2(.006,.004))));
 }
 float3 warm=float3(.92,.343,.094), cool=float3(.23,.604,.755);
 float hz=.81+.1*sin(clockT*1.03)+.059*cos(clockT*3.07);
 float3 f=p;float2 dv=p.xz;
 float wing=smoothstep(9.6,13.,f.z)*(1.-smoothstep(6.18,7.25,abs(f.x)));
 float test=1.-smoothstep(10.31,11.45,length(dv));
 float deep=1.-smoothstep(7.,13.,p.y);
 float left=lampFall((p-float3(7.21,1.1,14.54))*float3(.55,.52,.73));
 float ledge=lampFall((p-float3(17.87,1.06,15.95))*float3(.43,.56,.48));
 float lift=lampFall((p-float3(22.46,1.,14.5))*float3(.22,.28,.24));
 float tower=lampFall((p-float3(22.48,15.,19.7))*float3(.14,.134,.24));
 float upper=lampFall((p-float3(30.92,18.01,14.5))*float3(.32,.52,.51));
 float tent=lampFall((p-float3(39.,18.21,14.5))*float3(.16,.35,.16));
 float control=lampFall((p-float3(34.9,1.16,18.65))*float3(.44,.54,.47));
 float launch=lampFall((p-float3(39.,-2.49,14.5))*float3(.31,.59,.43));
 float end1=lampFall((p-float3(47.,-2.97,14.4))*float3(.38,.73,.45));
 float end2=lampFall((p-float3(54.,-2.21,14.5))*float3(.26,.59,.28));
 float gate=lampFall(float3(p.x-60.62,p.y*.36-.4,abs(p.z-14.5)-5.47)*.48);
 float seam=lampFall((p-float3(61.65,-1.3,14.5))*float3(.42,.27,.68));
 float edgeHeat=lampFall((p-float3(61.,-3.,14.5))*float3(.53,.76,.16));
 float shadeDeep=smoothstep(-15.,-1.5,p.y);
 float below=1.-smoothstep(-14.,-5.,p.y);
 float room=smoothstep(15.6,17.6,p.y)*(1.-smoothstep(7.3,8.9,length(p.xz-float2(39.5,14.5))))*(1.-smoothstep(25.,28.,p.y));
 color*=lerp(float3(.32,.35,.4),float3(.725,.8,.885),shadeDeep);
 color*=float3(.77,.85,.9)+float3(.21,.09,.02)*smoothstep(46.,62.,p.x);
 color+=cool*(left*.26+lift*.08+tower*.079+launch*.23+end2*.22);
 color+=warm*(.24*ledge+.16*lift+.117*tower+.32*upper+.23*tent+.21*control+.26*end1);
 color+=float3(.64,.114,.03)*(gate*.53+seam*.51+edgeHeat*.56)*(.89+.09*hz);
 color+=float3(.13,.021,.011)*below*(.42+.38*coarse);
 color+=float3(.117,.22,.26)*smoothstep(1.,24.,p.y)*(.14+.52*coarse);
 if(abs(tag-5.)<.41)color=original*float3(1.05,.931,.94)*(.57+.59*grain)+float3(.11,.027,.012)*tower;
 if(abs(tag-3.)<.34)color=original*.86+warm*.07;
 color=lerp(color,color*float3(1.14,1.06,.84)+float3(.101,.024,.003)+warm*.17*lampFall((p-float3(39.5,18.,7.52))*.49),room);
 if(abs(tag-1.)<.32){
   float sd=remade<.25?min(Edge9(p.xz-float2(38.84,13.),float2(1.21,-.43)),Edge9(p.xz-float2(34.06,18.13),float2(-1.1,.38))):1.;
   if(remade>1.5)sd=min(sd,min(Edge9(p.xz-float2(54.36,13.04),float2(-1.36,-.63)),Edge9(p.xz-float2(55.05,15.48),float2(-1.31,.32))));
   if(remade>1.5)sd=min(sd,Edge9(p.xz-float2(56.73,15.04),float2(-1.21,-.23)));
   color*=.38+.62*smoothstep(.07,.32,sd);
 }
 float ember=1.-smoothstep(.08,.37,abs(tag-2.));
 if(ember>.51)color=float3(1.94,1.23,.55);
 if(tag>5.51)color=original*float3(1.27,1.14,1.);
 if(tag>7.57&&tag<9.)color=original*float3(1.56,.96,.68);
 float tube=max(0.,1.-abs(length(dv)-4.12)*.4);
 float scl=1.-smoothstep(9.,10.,tag);
 float2 tile=abs(f.y+.11)<.036?p.xz/.492:float2(atan2(dv.x,dv.y)*10.48,p.y)/.512;
 float2 edge=min(frac(tile),1.-frac(tile));
 if(tag>9.5)color=original*(.38+.39*grain)*(.52+.48*smoothstep(.009,.038,min(edge.x,edge.y)));
 float3 green=float3(.43,.85,.86);
 if(tag<5.51&&abs(tag-2.)>.25||tag>9.5){
  float3 bio=original*(.37+.45*grain)*float3(.58,.83,.93)+green*(.05+.12*tube);
  bio+=float3(.61,.068,.02)*(hz*.52)*lampFall(float3((length(dv)-2.98)*1.15,(f.y-1.87)*1.65,0.));
  float shine=lampFall(float3(length(dv)-9.81,.86*(f.y-3.62),0.));
  bio+=green*.34*shine;
  if(tag>9.5)bio*=.53+.47*smoothstep(.008,.027,min(edge.x,edge.y));
  if(f.y<.03)bio*=.38+.46*smoothstep(.35,.69,abs(length(dv)-3.42));
  color=lerp(color,bio,test*deep*.89);
  float3 furnace=original*float3(.7,.47,.35)*(.48+.6*grain);
  furnace+=float3(.61,.145,.018)*lampFall((f-float3(0.,1.,20.13))*float3(.32,.54,.39))*(.82+.09*sin(clockT*4.1));
  furnace+=float3(.39,.061,.021)*lampFall((f-float3(0.,3.3,10.11))*.62);
  furnace+=float3(.03,.079,.1)*lampFall(float3(f.x*.28,(f.y-2.)*.25,(f.z-13.)*.4));
  color=lerp(color,furnace,deep*max(wing,smoothstep(7.,10.1,f.z)*(1.-smoothstep(1.,3.,abs(f.x)))));
  color+=cool*.31*left;
 }
 if(tag>10.5)color=original;
 float3 fog=lerp(float3(.034,.087,.136),float3(.1,.349,.464),smoothstep(-5.,26.,p.y));
 fog=lerp(fog,float3(.154,.023,.023),below);
 fog=lerp(fog,float3(.035,.116,.13),test*deep);fog=lerp(fog,float3(.091,.027,.021),wing*deep);
 float q=1.-exp(-max(0.,dist-2.5)*(.0186+.006*below));
 q*=1.-.78*reveal;
 color=lerp(color,fog,q*(1.-.74*ember));
 float shaft=Ray9(eye,d,float3(15.,0.,15.),float2(.31,-.16),2.16);
 shaft+=.57*Ray9(eye,d,float3(17.,0.,16.2),float2(.31,-.16),.67);
 shaft+=.61*Ray9(eye,d,float3(10.32,0.,13.71),float2(.31,-.16),1.07);
 shaft+=.48*Ray9(eye,d,float3(40.,1.,9.),float2(.27,.04),1.37);
 shaft+=.52*Ray9(eye,d,float3(53.,1.,14.),float2(.27,-.1),1.41);
 color+=float3(.113,.228,.311)*shaft*(1.-.95*reveal);
 color*=1.-.64*dot(uv-.5,uv-.5);
 color+=((fine-.5)*.022).xxx;
 color=pow(max(color,float3(0,0,0)),float3(.939,.939,.939))*shade;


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
