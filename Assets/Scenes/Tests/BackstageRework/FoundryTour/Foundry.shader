Shader "CurtainCall/Living9/Foundry" {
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
 float Grain9(float2 p){float3 t=frac(p.xyx*float3(.1031,.1077,.1099));t+=dot(t,t.yzx+33.33);return frac((t.x+t.y)*t.z);}
float Patina9(float2 p){float2 i=floor(p),f=frac(p); f=f*f*(3.-2.*f);return lerp(lerp(Grain9(i),Grain9(i+float2(1,0)),f.x),lerp(Grain9(i+float2(0,1)),Grain9(i+1.),f.x),f.y);}
float lampFall(float3 q){return 1./(1.+dot(q,q));}
float Edge9(float2 v,float2 u){return length(v-u*clamp(dot(v,u)/dot(u,u),0.,1.));}

 float4 Frag(Inter i):SV_Target {
 float3 eye=_WorldSpaceCameraPos.xyz;
 float3 world=i.world;
 float3 original=i.attr.xyz;
 float tag=i.attr.w;
 float part=round(i.uv.x);
 float2 dims=_ScaledScreenParams.xy;
 float clockT=4.1,shade=1.03;
 if(part<6. && world.y< -14. && part!=4.)discard;
 if(part==15. && world.y< -13.5 && world.z< -19.)discard;
 if(part==15. && world.z> -49. && world.z< -20.51 && abs(world.x)<11.4 && world.y<20.)discard;

 float3 p=world,d=p-eye;
 float dist=length(d);float2 uv=i.positionCS.xy/dims;
 float3 color=original;
 float2 g=p.xz+float2(.513,.89)*p.y;
 float mottled=Patina9(g*.74)*.45+Patina9(g*3.22)*.32+Patina9(g*15.)*.23;
 float fine=Grain9(i.positionCS.xy);
 float ground=1.-smoothstep(1.,1.48,abs(tag-1.)*4.);
 float ember=1.-smoothstep(.1,.46,abs(tag-2.));
 float human=1.-smoothstep(.1,.46,abs(tag-3.));
 float tower=1.-smoothstep(.1,.46,abs(tag-4.));
 float old=1.-smoothstep(-27.,-7.,p.y);
 float roof=smoothstep(12.,59.,p.y);
 color*=.76+.34*mottled+.08*fine;
 if(tag<.5||tower>.5){
 float fleck=smoothstep(.64,.79,mottled+.085*fine);
 color=lerp(color,float3(.54,.214,.07),fleck*(.41+.4*tower));
 color*=.91+.11*Patina9(float2(g.x*6.,g.y*.39));
 }
 if(ground>.5){
 float2 gr=(p.xz+float2(.1,.65))/float2(2.43,1.78);
 float2 f=min(frac(gr),1.-frac(gr))*float2(2.43,1.78);
 float edge=min(f.x,f.y);
 color*=.81+Grain9(floor(gr))*.28+.14*mottled;
 color*=.45+.55*smoothstep(.002,.018,edge);
 color+=float3(.13,.079,.04)*(1.-smoothstep(0.,.007,abs(edge-.018)));
 float2 pin=f-float2(.087,.087);
 color*=.43+.57*smoothstep(.02,.031,length(pin));
 color+=.16*(1.-smoothstep(.008,.021,length(pin+float2(.006,.004))));
 color*=1.-.53*(1.-smoothstep(.025,.37,Edge9(p.xz-float2(-2.84,-6.58),float2(2.35,-.73))));
 color*=1.-.31*(1.-smoothstep(.18,.59,length((p.xz-float2(-2.84,-6.58))*float2(.61,1.))));
 color*=.56+.44*smoothstep(0.,.73,abs(p.z-4.24));
 }
 float3 warm=float3(1.,.439,.105);
 float silk=lampFall((p-float3(-10.83,2.6,-8.))*float3(.54,.37,.13))*.7+lampFall((p-float3(-1.32,2.77,3.19))*.79)*.74;
 float pools=lampFall(float3(Wrap9(p.x+.82,2.916)-1.46,p.y-1.39,p.z-3.83)*float3(1.58,1.2,1.24))*step(-.93,p.x)*step(p.x,5.);
 float small=lampFall((p-float3(26.54,5.84,27.48))*.88);
 float pools2=lampFall((p-float3(31.9,2.,-8.))*.204);
 float heat=lampFall((p-float3(30.,-25.,-5.))*.28);
 color*=float3(.71,.82,.95)-float3(.17,.22,.23)*roof;
 color*=1.-.39*old;
 color+=float3(.58,.216,.054)*lampFall((p-float3(0.,1.,-8.))*.235)*(.35+ground*.38);
 color+=heat*float3(.62,.105,.019);
 color+=float3(.41,.081,.013)*lampFall((p-float3(5.28,1.8,68.8))*float3(.102,.38,.095));
 color+=float3(.09,.18,.22)*lampFall((p-float3(-6.5,3.1,76.))*float3(.14,.22,.146));
 if(p.y<0. && p.x>13.){
  float pitLight=lampFall((p-float3(29.74,-10.4,1.2))*float3(.16,.2,.26));
  float shaft=lampFall((p-float3(40.+.4*(p.y+14.),-12.,-6.8))*float3(.18,.1,.19));
  color+=float3(.018,.236,.353)*shaft+float3(.27,.103,.015)*pitLight;
  color+=float3(.49,.054,.008)*lampFall((p-float3(23.94,-16.2,-14.2))*float3(.21,.23,.24));
 }
 color+=float3(.87,.262,.037)*lampFall((p-float3(25.,-10.,-22.))*.51);
 float jamb=lampFall(float3(p.x-11.32,p.y-2.34,abs(p.z+8.)-4.41)*float3(.63,.78,.76));
 float top=lampFall(float3(p.x-31.9,p.y-13.31,abs(p.z+8.)-11.51)*float3(.53,1.22,.68));
 color+=float3(.96,.439,.09)*(jamb+.52*top);
 color+=float3(.079,.18,.23)*smoothstep(13.,38.,p.x)*smoothstep(-7.,14.,p.y);
 color+=float3(.081,.01,.002)*old*lampFall((p-float3(31.,-17.,-11.))*.14);
 color+=warm*(silk+small*1.15+pools*.98+pools2*.78)*(.7+color.r*.68);
 color+=float3(.29,.134,.031)*ground*lampFall((p-float3(-2.,0.,-8.))*.26);
 float fire=lampFall((p-float3(5.28,2.36,58.63))*float3(.19,.24,.15));
 float die=lampFall((p-float3(-16.5,1.41,45.2))*float3(.28,.36,.27));
 float flicker=.865+.07*sin(clockT*4.6)+.04*sin(clockT*13.24);
 color+=float3(1.27,.294,.044)*(fire*1.32+die*.83)*flicker;
 color*=1.-.69*(1.-smoothstep(-8.,-5.15,p.y))*(1.-smoothstep(1.31,2.41,abs(p.z-14.48)))*smoothstep(-12.,-7.6,p.x);color+=float3(.62,.158,.024)*lampFall((p-float3(-7.22,-9.24,14.43))*1.08);
 if(p.y<5.1&&p.z>10.){
 color+=float3(.33,.152,.049)*lampFall((p-float3(12.00,2.00,45.00))*float3(.242,.329,.255));
 color+=float3(.082,.236,.26)*lampFall((p-float3(16.40,2.00,51.00))*float3(.242,.329,.255));
 color+=float3(.082,.236,.26)*lampFall((p-float3(5.10,2.80,85.60))*float3(.242,.329,.255));
 color+=float3(.33,.152,.049)*lampFall((p-float3(-14.20,1.50,65.00))*float3(.242,.329,.255));
 color+=float3(.33,.152,.049)*lampFall((p-float3(-14.60,2.40,55.50))*float3(.242,.329,.255));
 color+=float3(.082,.236,.26)*lampFall((p-float3(-15.00,2.00,61.00))*float3(.242,.329,.255));
 color+=float3(.082,.236,.26)*lampFall((p-float3(3.00,2.00,29.00))*float3(.242,.329,.255));
 color+=float3(.33,.152,.049)*lampFall((p-float3(4.00,2.00,35.00))*float3(.242,.329,.255));
 color+=float3(.33,.152,.049)*lampFall((p-float3(-21.90,2.00,35.00))*float3(.242,.329,.255));
 color+=float3(.082,.236,.26)*lampFall((p-float3(-19.90,-4.60,13.45))*float3(.242,.329,.255));
 }
 float3 pit=p-float3(-16.4,-6.6,21.32);
 color+=float3(.274,.078,.013)*lampFall(pit*.261)*(.76+.12*sin(clockT*8.));
 float cool=lampFall((p-float3(0.,9.,37.5))*float3(.056,.135,.095));
 color+=float3(.075,.165,.194)*cool;
 color+=float3(.016,.18,.226)*lampFall((p-float3(8.81,-10.22,16.9))*.45);
 color+=float3(.52,.11,.018)*lampFall((p-float3(6.,-15.19,14.42))*.45);
 if(p.y< -1. && p.x>14. && tag<5.5){
  float dust=sin((p.x+.32*p.y-p.z*.13)*1.31)*.5+.5;
  float k=smoothstep(1.,9.,-p.y);
  float bounce=lampFall((p-float3(33.15,-6.2,-8.))*float3(.14,.21,.13));
  color=lerp(color,color*float3(.46,.66,.84)+float3(.026,.28,.39)*bounce*(.74+.79*dust),k);
  color+=float3(.56,.205,.019)*lampFall((p-float3(28.8,-15.,1.6))*float3(.41,.27,.32));
  color+=float3(.15,.026,.004)*lampFall((p-float3(22.4,-18.,-13.8))*.42);
 }
 if(ground>.5){color*=1.-.64*(1.-smoothstep(.03,.45,Edge9(p.xz-float2(1.36,34.27),float2(.76,-2.09))));}
 if(human>.5){color=original*.94+float3(.21,.09,.032)*smoothstep(1.58,1.88,Wrap9(p.y+21.,3.));
 color+=float3(.63,.243,.053)*smoothstep(.19,.32,p.z+6.58)*(1.-smoothstep(.35,.62,abs(p.z+6.58)));}
 if(tag>4.5&&tag<5.5)color=original*float3(1.17,.99,.91)+warm*(.24*jamb+.14*silk);
 if(ember>.5)color=float3(1.9,1.23,.46);
 if(tag>5.5&&tag<6.5)color=original*1.88;if(tag>6.5)color=original;
 if(tag>7.5)color*=float3(1.59,1.03,.69)*flicker+(.24*mottled).xxx;
 if(tag>8.5)color=float3(2.75,1.04,.24)*flicker;
 if(part==21.||part==22.||part==23.||part==24.){
  float u=(p.x-p.z-8.)*.70710678;float v=(p.x+p.z+8.)*.70710678-12.;
  if(part==21.){
   float3 f=float3(u,p.y-.97,Wrap9(v+.03,5.2)-2.6);
   color*=float3(.86,.73,.63)+lampFall(f*.38)*float3(.85,.62,.37);
   float torch=lampFall(float3((abs(u)-3.92)*.72,(p.y-2.29)*.68,(Wrap9(v-.76,5.05)-2.52)*.62));
   color+=torch*float3(.285,.127,.031);
   color+=float3(.04,.14,.21)*lampFall(float3((u+4.4)*.53,(p.y-3.35)*.79,(v-8.6)*.44));
   color*=1.-.55*ground*smoothstep(2.7,3.6,abs(u));
  }else if(part==22.){
   color*=float3(.73,.965,1.01);color+=float3(.065,.203,.22)*lampFall(float3((u+3.44)*.166,(p.y-3.55)*.41,(v-19.3)*.389));
   color*=.5+.5*smoothstep(.04,1.48,abs(20.12-v)+p.y*.61);
   if(ground>.5){float2 tile=abs(frac(float2(u,v)*1.58)-.5);color*=.5+.5*smoothstep(.005,.042,.5-max(tile.x,tile.y));}
  }else if(part==23.){
   color*=float3(.29,.4,.49);
   float leak=lampFall(float3((u-4.)*.47,(p.y-1.32)*.34,(v-17.)*.35));
   color+=leak*float3(.036,.116,.142)*(.57+.43*sin(6.*u-4.*v+p.y));
   color+=float3(.534,.241,.071)*lampFall((p-float3(19.66,.86,9.13))*.84);
   color+=float3(.39,.102,.024)*lampFall(float3(min(abs(u+4.82),abs(u-1.67)),p.y-1.8,v-24.18)*1.45);
  }else{
   float doorX=abs(p.z+8.);float rise=lampFall(float3((doorX-6.61)*.68,(p.y-1.)*.44,(p.x+16.3)*.45));
   color+=float3(.566,.236,.031)*rise;
   color+=float3(.275,.108,.035)*lampFall((p-float3(-20.01,0.,-8.))*float3(.49,.55,.119));
   color*=float3(1.,.845,.76);
   if(ground>.5)color*=1.-.5*smoothstep(4.31,8.22,doorX);
   if(tag>4.5&&tag<5.5)color*=.72+.3*cos((p.z+8.)*.98)*cos(.21*p.y);
  }
 }
 float sun=p.x-p.y*.53+p.z*.06;
 float shaft=pow(max(0.,sin(sun*.22+.56)),4.)*.48+pow(max(0.,sin(sun*.69-1.)),6.)*.1+.06;
 float volume=(1.-exp(-.027*dist))*smoothstep(-23.,23.,p.y)*smoothstep(-25.,15.,p.z);
 float3 fog=lerp(float3(.044,.157,.199),float3(.119,.422,.495),smoothstep(12.,118.,dist));
 fog=lerp(fog,float3(.034,.114,.151),roof*.96);
 fog=lerp(fog,float3(.092,.036,.053),old*.89);
 fog+=float3(.225,.014,-.017)*smoothstep(32.,65.,p.z)*(1.-smoothstep(11.,33.,abs(p.x-5.)))*smoothstep(35.,70.,p.z)*(1.-roof);
 float density=.0139+old*.0066;
 float hazy=1.-exp(-max(0.,dist-5.)*density);
 color=lerp(color,fog,hazy*(1.-.64*ember));
 color+=float3(.115,.405,.48)*shaft*volume*.23*(1.-.84*roof);
 float cx=(d.x-.53*d.y)/max(.01,abs(d.z));
 float wind=exp(-pow(abs((cx-.155)*6.),2.))+.31*exp(-pow(abs((cx+.21)*7.),2.));
 float mist=wind*(.63+.21*sin(cx*46.)+.13*cos(cx*78.))*(1.-exp(-.036*dist))*smoothstep(-.07,.42,d.y/dist);
 color+=float3(.19,.394,.45)*mist*(1.-old)*step(.001,d.z);
 float rc=(d.z+.38*d.y)/max(.15,d.x);
 color+=float3(.12,.31,.39)*exp(-pow((abs(rc-.04)*8.),2.))*(.84+.15*cos(rc*138.))*smoothstep(.05,.47,d.y/dist)*smoothstep(24.,64.,p.x)*(1.-old);
 if(eye.y< -3. && eye.x>12.)color+=float3(.044,.181,.252)*pow(max(0.,sin(1.5*p.x+.46*p.y+.22*p.z)),4.)*smoothstep(9.,32.,dist)*smoothstep(-.23,.43,d.y/dist);
 color+=float3(.01,.076,.112)*smoothstep(0.,35.,p.z)*smoothstep(0.,26.,dist)*(1.-old);
 color*=1.-.52*dot(uv-.5,uv-.5);
 color+=((fine-.5)*.019).xxx;
 color=pow(max(color,float3(0.,0.,0.)),float3(.959,.959,.959))*shade;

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
