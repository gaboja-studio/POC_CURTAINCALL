Shader "CurtainCall/FoundryTour/SteelStage" {
SubShader{
 Tags{"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass{
 Tags{"LightMode"="SRPDefaultUnlit"}
 Cull Off
 HLSLPROGRAM
 #pragma target 3.5
 #pragma vertex V
 #pragma fragment F
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

 struct A{float3 v:POSITION;float4 c:COLOR;};
 struct B{float4 v:SV_POSITION;float3 p:TEXCOORD0;float3 c:COLOR;};
 B V(A a){B o;o.p=TransformObjectToWorld(a.v);o.v=TransformWorldToHClip(o.p);o.c=a.c.rgb;return o;}
 float lamp(float3 p){return rcp(1+dot(p,p));}
 float hash(float2 p){float3 a=frac(float3(p.x,p.y,p.x)*float3(.1031,.1030,.0973));a+=dot(a,a.yzx+33.33);return frac((a.x+a.y)*a.z);}
 float noise(float2 p){float2 i=floor(p);float2 v=frac(p);v=v*v*(3.-2.*v);return lerp(lerp(hash(i),hash(i+float2(1,0)),v.x),lerp(hash(i+float2(0,1)),hash(i+1),v.x),v.y);}
 half4 F(B i):SV_Target{
 float3 d=i.p-_WorldSpaceCameraPos;
 float3 p=i.p-float3(24.155,-20,-25.304);
 p.xz=float2(-.965926*p.x-.258819*p.z,.258819*p.x-.965926*p.z);
 float3 n=normalize(cross(ddy(i.p),ddx(i.p))+1e-9);
 float up=abs(n.y);
 float3 gold=float3(.98,.49,.21),blue=float3(.15,.48,.62);
 float deep=saturate((-p.y-24.)*.072);
 float3 L=float3(.065,.11,.16)*(.62+.38*up);
 L+=gold*(.36*lamp((p-float3(0,-18,82))*float3(.08,.10,.08))+.36*lamp((p-float3(0,6,137))*.076)+.22*lamp((p-float3(1,3,0))*.12)+.24*lamp((p-float3(25,-6,64))*.123)+.26*lamp((p-float3(8,-33,45))*.18));
 L+=blue*(.38*lamp((p-float3(32,9,71))*.082)+.37*lamp((p-float3(-25,9,49))*.09)+.4*lamp((p-float3(-6,-28,82))*.116)+.34*lamp((p-float3(13,-43,60))*.19));
 float2 u=up>.62?p.xz:float2(dot(p.xz,abs(n.xz).yx),p.y);
 float2 g=u*.73;
 float wear=noise(g*.93)*.44+noise(g*4.2)*.35+noise(g*14.1)*.21;
 float mottled=noise(g*float2(6.43,.47));
 float grit=hash(floor(u*105));
 float3 base=i.c;
 float3 v=normalize(d);
 float facing=pow(saturate(1.-abs(dot(v,n))),3.);
 float trim=smoothstep(.33,.73,base.r)*smoothstep(.09,.22,base.g-base.b);
 float red=smoothstep(.065,.22,base.r-base.g)*(1.-trim);
 float steel=1.-max(trim,red);
 base=lerp(base,base*float3(.82,.85,.95),red);
 base=lerp(base,float3(.45,.158,.057),steel*smoothstep(.632,.89,wear+.065*mottled+.035*grit)*.7);
 float pattern=.67+.41*wear+.15*mottled+.074*grit;
 if(up>.91 && steel>.42){
   float2 cell=u/float2(2.1,1.25);
   float2 edge=min(frac(cell),1.-frac(cell))*float2(2.1,1.25);
   float a=min(edge.x,edge.y);
   float aa=max(.004,fwidth(a)*.61);
   float seams=.42*(1.-smoothstep(.001,.011+aa,a))+.37*(1.-smoothstep(.018,.03+aa,length(edge-.078)));
   pattern*=1.-seams*saturate(.023/aa);
   pattern*=.88+.17*hash(floor(cell));
 }
 if(up>.94&&red>.39&&p.y> -27&&p.y< -22&&length(p.xz-float2(0,82.5))<16.){
  float2 delta=p.xz-float2(0,82.5);float r=length(delta);
  float stripes=step(.5,frac(atan2(delta.y,delta.x)*2.54648));
  base*=lerp(float3(.61,.5,.66),float3(1.11,.85,.88),stripes);
  float rim=min(abs(r-8.74),abs(r-9.09));
  base=lerp(base,float3(.71,.4,.13),.71*(1.-smoothstep(.022,.065,rim)));
 }
 float key=up*.21+abs(dot(n,normalize(float3(-.6,.63,.48))))*.19;
 float3 lum=L*float3(.95,1.06,1.25);
 float3 c=base*(.294+key+lum*1.10)*pattern+lum*(.115+.144*up);
 c+=float3(.17,.31,.415)*facing*(.28+.39*steel)*(.26+wear);
 c+=float3(.36,.165,.046)*trim*(.065+.54*wear*wear);
 c*=lerp(float3(1.,1.,1.),float3(.54,.70,.83),steel*exp(-length(p*float3(.10,.26,.10))*.64));
 float hot=step(.91,i.c.r)*step(.56,i.c.g);
 c=lerp(c,i.c*float3(.97,.94,.9),hot);
 c=lerp(c,lerp(float3(.045,.092,.151),float3(.031,.058,.082),deep),1-exp(-length(d)*.0085));
 #if !defined(UNITY_COLORSPACE_GAMMA)
 c=pow(max(.001,c),2.12);
 #endif
 return half4(c,1);
 }
 ENDHLSL
 }
}
}
