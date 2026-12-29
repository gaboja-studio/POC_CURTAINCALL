Shader "CurtainCall/Living9/Stage" {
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
 return float3(b.x*.965925826+b.z*.258819045+18,b.y-43.8,-b.x*.258819045+b.z*.965925826-46.49);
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
 return exp(-dot(m,m))*smoothstep(-38.,-14.,h)*(1.-smoothstep(0.,11.,h))*(1.-exp(-.091*length(d)))*smoothstep(-.11,.06,k)*(1.-smoothstep(.81,1.25,k));
}

 float4 Frag(Inter i):SV_Target {
 float3 eye=Local9(_WorldSpaceCameraPos.xyz);
 float3 world=Local9(i.world);
 float3 original=i.attr.xyz;
 float tag=i.attr.w;
 float part=i.uv.x;
 float2 dims=_ScaledScreenParams.xy;
 float clockT=4.1,shade=1.03,remade=1.,reveal=0.;


 float3 p=world,d=p-eye;
 float dist=length(d);float2 uv=i.positionCS.xy/dims;
 float2 g=p.xz+float2(.433,.859)*p.y;
 float coarse=Patina9(g*.915);
 float grain=Patina9(g*3.93)*.37+Patina9(g*14.7)*.23+coarse*.40;
 float fine=Grain9(i.positionCS.xy);
 float old=smoothstep(-6.,13.,p.x)*(1.-smoothstep(-9.,1.,p.y));
 float stage=1.-smoothstep(-16.,-10.,p.z);
 float under=1.-smoothstep(-47.,-30.,p.y);
 float nearPit=lampFall((p-float3(-16.6,-6.61,21.1))*.237);
 float light=lampFall((p-float3(-7.22,-9.24,14.43))*1.08);
 float rust=smoothstep(.586,.83,grain+.058*fine+.051*old+.021*stage);
 float3 color=original*(.53+.63*grain+.055*fine);
 if(tag<.44||abs(tag-4.)<.3){
  color=lerp(color,float3(.535,.182,.052)*(.48+.77*coarse),rust*(.39+.24*old));
  color*=.78+.27*Patina9(g*float2(6.51,.164))+.012*fine;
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
 float2 ring=p.xz-float2(26.,-48.);
 float r=length(ring);
 float portal=lampFall(float3(abs(ring.x)-9.67,p.y+20.,p.z+69.41)*float3(.29,.118,.29));
 float centre=lampFall((p-float3(27.,-29.26,-48.26))*float3(.106,.26,.104));
 float west=lampFall((p-float3(22.,-13.7,-4.6))*float3(.152,.29,.161));
 float leak=lampFall((p-float3(23.06,-1.,-.56))*float3(.23,.26,.21));
 float mouth=lampFall((p-float3(25.,-12.34,-11.1))*.43);
 float curtain=1.-smoothstep(.1,.45,abs(tag-5.));
 float lab=lampFall((p-float3(18.,-42.,-46.49))*float3(.151,.271,.139));
 float oldlip=lampFall((p-float3(23.,-13.,-22.))*.27);
 float fire=lampFall((p-float3(3.73,-9.74,14.71))*.69);
 float mechanics=lampFall((p-float3(21.4,-14.2,15.3))*.146);
 float heat=lampFall((p-float3(26.,-14.1,-68.93))*float3(.11,.161,.28));
 float underlight=lampFall((p-float3(30.,-38.,-54.))*.137);
 color*=lerp(float3(.81,.88,.94),float3(.51,.56,.61),old*.93);
 color*=1.-under*.55;
 color*=1.-.71*(1.-smoothstep(-8.,-5.15,p.y))*(1.-smoothstep(1.31,2.41,abs(p.z-14.48)))*smoothstep(-12.,-7.6,p.x);
 color+=float3(.62,.158,.024)*light+float3(.274,.078,.013)*nearPit*(.76+.12*sin(clockT*8.));
 color+=float3(.11,.053,.024)*fire;
 color+=cool*(.38*leak+.101*west+.16*mechanics);
 color+=warm*(mouth*.23+west*.133+oldlip*.22+mechanics*.16);
 color+=float3(.68,.128,.021)*heat*.413+warm*.346*portal;
 color+=float3(.178,.156,.139)*centre;
 float hz=.81+.1*sin(clockT*1.03)+.059*cos(clockT*3.07);
 color+=float3(.342,.027,.012)*lab*hz+float3(.13,.014,.008)*underlight;
 float annulus=1.-smoothstep(.08,2.74,abs(r-17.));
 color+=float3(.117,.039,.017)*annulus*(1.-smoothstep(-26.,-22.,p.y))*stage;
 float v1=smoothstep(-20.,-3.,p.y);
 color+=cool*(.087*v1+.041)*old;
 if(curtain>.5)color=original*float3(1.19,.91,.86)*(.59+.64*grain)+float3(.281,.071,.027)*(heat+mouth+.45*oldlip);
 if(abs(tag-3.)<.48)color=original*.9+float3(.176,.069,.022)*centre;
 if(abs(tag-1.)<.48){
  float sd=min(Edge9(p.xz-lerp(float2(23.28,-21.42),float2(23.64,-22.04),remade),float2(1.05,1.74)),Edge9(p.xz-float2(32.46,-42.84),float2(1.61,.91)*(1.-.46*remade)));
  sd=min(sd,Edge9(p.xz-float2(24.36,6.32),float2(.94,1.81)));
  color*=.34+.66*smoothstep(.08,.43,sd);
 }
 color*=1.-.75*smoothstep(70.,80.,-p.z)*(1.-smoothstep(4.1,8.8,abs(p.x-26.)));
 float ember=1.-smoothstep(.08,.37,abs(tag-2.));
 if(ember>.51)color=float3(1.94,1.23,.55);
 if(tag>5.51)color=original*float3(1.27,1.14,1.);
 if(tag>7.57&&tag<9.)color=original*float3(1.56,.96,.68);
 float deep=(1.-smoothstep(-42.,-34.,p.y))*remade;
 float2 dv=p.xz-float2(18.,-46.49);
 float3 f=float3(.258819*dv.x+.965926*dv.y,p.y+43.8,-.965926*dv.x+.258819*dv.y);
 float wing=smoothstep(9.6,13.,f.z)*(1.-smoothstep(7.,8.,abs(f.x)));
 float test=1.-smoothstep(10.31,11.45,length(dv));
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
  color+=float3(.11,.04,.008)*lampFall((p-float3(43.,-27.,-34.))*.16)*remade;
  color+=float3(.091,.201,.291)*lampFall((p-float3(47.01,-15.2,-38.9))*.125)*remade;
  color+=float3(.038,.13,.17)*lampFall((p-float3(7.,-19.,-42.))*.094)*remade;
 }
 float farDown=1.-smoothstep(-54.,-31.,p.y);
 float3 fog=lerp(float3(.037,.121,.186),float3(.133,.37,.451),smoothstep(-14.,28.,p.y));
 fog=lerp(fog,float3(.172,.044,.037),farDown);
 fog*=1.-.69*(1.-smoothstep(-44.,-24.,p.y))*old;
 float q=1.-exp(-max(0.,dist-3.)*(.014+.004*stage+.006*farDown));
 fog=lerp(fog,lerp(float3(.039,.137,.159),float3(.098,.032,.018),wing),deep);q*=1.-.56*min(1.,reveal);
 color=lerp(color,fog,q*(1.-.63*ember));
 float shaft=Ray9(eye,d,float3(34.2,0.,-44.9),float2(.315,-.156),3.13);
 shaft+=.68*Ray9(eye,d,float3(31.,0.,-46.46),float2(.305,-.161),.79);
 shaft+=.35*Ray9(eye,d,float3(37.32,0.,-44.48),float2(.323,-.157),1.01);
 shaft+=.36*Ray9(eye,d,float3(11.,0.,-49.87),float2(.28,-.17),3.3);
 float thin=Ray9(eye,d,float3(23.06,-1.,-.56),float2(-.24,-.14),2.38);
 color+=float3(.154,.298,.41)*(shaft*.68+thin*.92)*(1.-.9*min(1.,reveal));
 color+=float3(.07,.16,.21)*smoothstep(-22.,2.,p.y)*(1.-exp(-.03*dist))*(.52+.48*pow(abs(cos(.27*(p.x-p.y*.3))),6.));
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
