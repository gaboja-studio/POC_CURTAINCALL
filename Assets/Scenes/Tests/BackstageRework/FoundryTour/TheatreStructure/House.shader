Shader "CurtainCall/FoundryTour/Auditorium"
{
    Properties { _TourOriginY ("Scene origin Y", Float) = 0 }
 SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off

            HLSLPROGRAM
   // Keep tour lights in map space when the scene is raised above the fall limit.
   float _TourOriginY;
            #pragma target 3.5
            #pragma vertex RouteVertex
            #pragma fragment RouteFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            struct RouteAttributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct RouteVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 tint : TEXCOORD1;
                float tag : TEXCOORD2;
            };

            RouteVaryings RouteVertex(RouteAttributes v)
            {
                RouteVaryings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.tint = v.color.rgb;
                o.tag = v.uv.x;
                return o;
            }

            float3 HousePosition(float3 world)
            {
                float3 a=world-float3(36.19,_TourOriginY-20,-70.22);
                return float3(-.965925826*a.x-.258819045*a.z,a.y,.258819045*a.x-.965925826*a.z+46.5);
            }
            static const float3 StageCenter = float3(0, -22.75, 46.5);

            float RouteHash(float2 p)
            {
                float3 t = frac(p.xyx * float3(.1031, .1077, .1099));
                t += dot(t, t.yzx + 33.33);
                return frac((t.x + t.y) * t.z);
            }

            float RouteNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(RouteHash(i), RouteHash(i + float2(1, 0)), f.x),
                            lerp(RouteHash(i + float2(0, 1)), RouteHash(i + 1), f.x), f.y);
            }

            float LampFall(float3 q)
            {
                return rcp(1 + dot(q, q));
            }

            // Closest approach of the eye-to-fragment segment to a sloping shaft of light.
            float Shaft(float3 d, float3 origin, float2 slope, float radius)
            {
                float3 eye = HousePosition(GetCameraPositionWS());
                float2 a = eye.xz - origin.xz - slope * (eye.y - origin.y);
                float2 b = d.xz - slope * d.y;
                float k = saturate(-dot(a, b) / max(.01, dot(b, b)));
                float2 m = (a + k * b) / radius;
                float h = eye.y + d.y * k;
                return exp(-dot(m, m)) * smoothstep(-38, -14, h) * (1 - smoothstep(8, 26, h))
                     * (1 - exp(-.091 * length(d))) * smoothstep(-.11, .06, k) * (1 - smoothstep(.81, 1.25, k));
            }

            // Tag 8 paints the ring, brass star, radial stripes and worn planks.
            float3 RouteMaterial(float3 p, float3 original, float tag, float grain, float grain2)
            {
                float3 albedo = original;
                if (abs(tag-8.0)<.01)
                {
                    float2 a = p.xz-float2(0.0, 46.5);
                    float rr = length(a), theta = atan2(a.y, a.x);
                    float v = frac(theta*5.09296);
                    float u = abs(frac(theta*1.27324+.50)-.50)*2.0;
                    float rad = 1.0/lerp(.169, .40, u);
                    float rings = abs(rr-14.52);
                    float stripes = smoothstep(.1, .95, v)*.29;
                    albedo = lerp(float3(.40, .17, .13), float3(.78, .41, .19), stripes+step(.52, v)*.44);
                    if (rr<8.1) albedo = float3(.42, .155, .104);
                    if (rr>14.98)
                    {
                        albedo = float3(.31, .20, .176)+.036*cos(p.z*2.91);
                        if (abs(p.x)<6.0) albedo = float3(.445, .14, .14);
                        if (abs(abs(p.x)-6.0)<.105 || abs(abs(p.x)-6.39)<.047) albedo = float3(.91, .63, .29);
                        if (frac(p.z*.4)<.024 || frac(p.x*.23)<.009) albedo *= .57;
                    }
                    if (rr<rad || rings<.16 || abs(rr-14.04)<.054 || abs(rr-8.1)<.116 || abs(rr-6.72)<.044) albedo = float3(1.04, .71, .29);
                    if (abs(rr-14.55)<.3 && abs(frac(theta*11.459)-.5)<.07) albedo = float3(1.14, .81, .46);
                    if (rr<rad) albedo = float3(.86, .58, .265)*(.88+.13*step(.48, frac(theta*1.27324)));
                    albedo *= .87+.17*grain2;
                    if (frac(p.x*1.74)<.034) albedo *= .72;
                    if (p.y<-26.18) albedo *= float3(.83, .78, .75);
                    albedo *= 1 - .52*smoothstep(.948, 1.0, cos(rr*5.2))*.04;
                    albedo *= float3(1, .92, .83);
                }
                if (tag<9.5) albedo *= 1.0-(.15+.26*grain2)*(1.0-smoothstep(-23.0, 20.0, p.x));
                float blot = RouteNoise(p.xz*.72+p.y*.39)*.55+RouteNoise(p.zx*.232+p.y*.143)*.45;
                float chip = RouteNoise(float2(p.x+p.z*.77, p.z+p.y)*7.23);
                float decay = smoothstep(.39, .75, blot-.13*grain+.09*chip);
                albedo = lerp(albedo, float3(.325, .153, .086)*(.41+grain+.22*grain2), decay*.41);
                albedo *= 1.03-.19*chip-.28*smoothstep(.61, .84, grain2);
                if (abs(tag-8.0)<.01) albedo *= .94-.37*decay;
                if (abs(tag-5.0)<.01) albedo *= float3(1.04, .81, .91);
                return albedo;
            }

            // World-space falloff for the stage, aisles and lower galleries.
            float3 HouseLamps(float3 p)
            {
                float dz = frac((p.z-10.0-step(70.0, p.z)*15.0)/12.0)*12.0-6.0;
                float3 L;
                if (p.y < -27.14)
                {
                    L = float3(1.08, .48, .15) * LampFall((p-float3(-3.0, -32.0, 44.0))/float3(4.8, 5.7, 4.55));
                    L += float3(.23, .66, .98) * LampFall((p-float3(-9.3, -32.0, 45.5))/float3(4.0, 4.0, 5.0));
                    L += float3(.21, .76, .95) * LampFall((p-float3(5.3, -32.0, 49.0))/float3(3.0, 3.0, 5.0));
                }
                else
                {
                    L = float3(.84, .41, .15) * LampFall((p-StageCenter-float3(-2.0, 3.0, -1.0))/float3(12.0, 5.0, 12.0));
                    L += float3(1.03, .45, .24) * LampFall((p-float3(1.0, -9.0, 98.0))/float3(11.0, 14.0, 10.0));
                    L += float3(.46, .49, .57) * LampFall((p-float3(-8.0, -11.0, 29.0))/float3(11.0, 7.0, 7.0));
                    L += float3(.97, .53, .24) * LampFall((p-float3(1.0, 1.0, 3.0))/float3(4.0, 3.0, 6.0));
                    L += float3(.85, .38, .17) * LampFall((p-float3(21.0, -17.0, 49.0))/float3(9.0, 10.0, 9.0));
                    L += float3(.55, .75, 1.0) * LampFall((p-float3(4.0, -6.0, 63.0))/float3(9.0, 18.0, 6.0));
                    L += float3(.77, .52, .26) * LampFall(float3((abs(p.x)-22.0)/4.0, (p.y+11.0)/7.0, dz/3.0));
                    L += float3(1.0, .42, .18) * LampFall(float3((abs(p.x)-28.0)/3.0, (p.y+22.0)/4.0, dz/4.0));
                    L += float3(.77, .38, .16) * LampFall((p-float3(6.0, -31.0, 48.0))/float3(6.0, 4.0, 7.0));
                    L += float3(.59, .91, .94) * LampFall((p-float3(22.0, -37.0, 48.0))/float3(9.0, 4.0, 8.0));
                    L += float3(.43, .72, .74) * LampFall((p-float3(17.0, -42.0, 59.0))/float3(11.0, 6.0, 11.0));
                    L += float3(.77, .05, .01) * LampFall((p-float3(25.0, -41.0, 70.0))/float3(5.0, 4.0, 6.0));
                }
                L += float3(0.72, .36, .125) * LampFall((p-float3(-2.0, -21.0, 96.0))/float3(11.0, 8.0, 4.1));
                L += float3(.35, .63, .71) * LampFall((p-float3(4.0, -19.0, 112.0))/float3(11.0, 12.0, 5.1));
                L += float3(.81, .34, .15) * LampFall((p-float3(0.0, -15.0, 12.0))/float3(11.0, 12.0, 5.1));
                L += float3(.64, .44, .17) * LampFall((p-float3(.5, 10.8, 45.0))/float3(14.0, 7.0, 14.0));
                L += float3(.57, .27, .127) * LampFall(float3((abs(p.x)-25.0)/4.5, (p.y+16.0)/9.0, dz/4.1));
                L += float3(.29, .44, .51) * LampFall(float3((abs(p.x)-28.0)/4.0, (p.y+3.0)/9.0, dz/5.1));
                L *= .32;
                L += float3(.26, .61, .8) * LampFall((p-float3(-15.0, -16.0, 46.0))/float3(7.0, 17.0, 13.0));
                L += float3(1.02, .41, .19) * LampFall((p-float3(-10.4, -21.7, 50.0))/float3(6.7, 7.6, 10.2));
                L += float3(.95, .48, .22) * LampFall((p-float3(2.0, -7.0, 98.0))/float3(11.0, 14.0, 6.0));
                L += float3(.43, .2, .1) * LampFall((p-float3(2.0, -23.0, 46.0))/float3(7.0, 4.0, 6.0));
                L += float3(.26, .75, .9) * LampFall((p-float3(-11.0, -37.0, 47.0))/float3(7.0, 6.0, 6.0));
                L += float3(.09, .39, .56) * LampFall((p-float3(-28.0, -9.0, 46.0))/float3(5.0, 10.0, 7.0));
                L += float3(.41, .19, .06) * LampFall((p-float3(0.0, -14.0, 98.0))/float3(11.0, 12.0, 5.0));
                L *= .75;
                L += float3(.73, .26, .104) * LampFall((p-float3(1.0, -24.0, 44.0))/float3(9.0, 3.0, 9.0));
                L += float3(.74, .28, .127) * LampFall((p-float3(2.0, -9.0, 97.0))/float3(14.0, 17.0, 7.0));
                L += float3(.29, .81, 1.28) * LampFall((p-float3(-5.0, -39.0, 73.0))/float3(10.0, 9.0, 10.0));
                L += float3(.33, .78, .98) * LampFall((p-float3(-16.0, -37.0, 46.0))/float3(9.0, 10.0, 6.0));
                L += float3(1.1, .43, .11) * LampFall((p-float3(29.6, -24.6, 51.0))/float3(3.9, 2.4, 7.0));
                L += float3(.93, .47, .19) * LampFall((p-float3(-31.0, -24.0, 31.0))/float3(4.0, 3.0, 5.0));
                L += float3(.43, .99, 1.04) * LampFall((p-float3(-4.0, -32.0, 109.0))/float3(9.0, 6.0, 5.0));
                L += float3(.95, .42, .17) * LampFall((p-float3(10.0, -21.0, 109.0))/float3(8.0, 9.0, 6.0));
                L += float3(.87, .22, .11) * LampFall((p-float3(-10.0, -14.0, 108.0))/float3(10.0, 9.0, 9.0));
                L += float3(.34, .55, .82) * LampFall((p-float3(-20.0, -16.0, 34.0))/float3(8.0, 7.0, 6.0));
                L += float3(.86, .32, .17) * LampFall((p-float3(-4.0, -34.0, 44.0))/float3(5.0, 4.0, 5.0));
                float cover = 1.0-smoothstep(-26.8, -24.0, p.y);
                if (abs(p.x)>24.0) L *= 1.0-.24*cover;
                L += float3(.24, .36, .41) * LampFall((p-float3(-6.0, -29.0, 64.0))/float3(8.0, 9.0, 7.0));
                L += float3(.34, .63, .73) * LampFall((p-float3(-11.0, -30.0, 72.0))/float3(7.0, 6.0, 6.0));
                L += float3(.85, .32, .13) * LampFall((p-float3(-12.0, -26.0, 71.4))/float3(8.0, 5.0, 6.0));
                L += float3(.53, .39, .28) * LampFall((p-float3(1.0, -27.0, 46.5))/float3(14.0, 4.0, 12.0));
                L += float3(.31, .52, .67) * LampFall((p-float3(21.0, -23.0, 57.0))/float3(8.0, 6.0, 15.0));
                L += float3(.38, .48, .6) * LampFall((p-float3(2.0, -26.0, 27.0))/float3(10.0, 4.0, 10.0));
                L += float3(.64, .24, .105) * LampFall((p-float3(1.0, -21.0, 46.0))/float3(12.0, 4.0, 12.0));
                L += float3(.94, .33, .105) * LampFall((p-float3(21.4, -20.0, 47.0))/float3(4.8, 3.6, 10.0));
                L += float3(.41, .93, 1.28) * LampFall((p-float3(12.6, -27.0, 49.0))/float3(6.0, 5.0, 8.0));
                L += float3(.34, .81, 1.12) * LampFall((p-float3(-17.0, -33.0, 46.0))/float3(5.0, 7.0, 10.0));
                return L;
            }

            float3 ScatteredLight(float3 p, float3 d, float dist, float3 albedo, float tag, float age, float upper, float vignette)
            {
                float t = smoothstep(-46.0, -12.0, p.y);
                float heightFade = smoothstep(-50.0, -25.0, p.y);
                float3 fill = lerp(float3(.10, .166, .19), float3(.33, .41, .50), t)+float3(.1, .12, .21)*upper;
                fill *= .82*float3(.86, .92, .94);
                float3 L = HouseLamps(p);
                float3 col = albedo*(fill+L)*age;
                if (tag<1.0 && abs(p.x)>18.0) col *= float3(.79, .78, .89);
                col *= lerp(.21, 1.0, smoothstep(-54.0, -31.0, p.y));
                float3 fog = lerp(float3(.009, .02, .031), float3(.051, .142, .218), upper*.93+heightFade*.06);
                float haze = 1.0-exp(-.0051*dist);
                col = lerp(col, fog, haze);
                float rays = .63*Shaft(d, StageCenter, float2(-.46, .21), 6.1)
                    + .44*Shaft(d, float3(14.0, -29.0, 58.0), float2(-.41, .21), 2.9)
                    + .3*Shaft(d, float3(-17.0, -18.0, 39.0), float2(-.46, .21), 3.1);
                rays += .86*Shaft(d, float3(-5.0, -27.0, 48.2), float2(-.44, .12), 4.2)
                    + .44*Shaft(d, float3(-8.0, -24.0, 53.0), float2(-.44, .12), 1.9);
                col += float3(.055, .171, .24)*rays+float3(.024, .065, .081) * LampFall((p-float3(19.0, -37.0, 46.0))/float3(9.0, 4.0, 7.0));
                col += float3(.089, .027, .004)*.33 * LampFall((p-StageCenter)/9.0);
                col += float3(.075, .027, .008)*.61 * LampFall((p-float3(1.0, -7.0, 99.0))/9.0);
                col += float3(.067, .144, .189)*(.68*Shaft(d, float3(-2.0, -32.0, 69.0), float2(.38, -.21), 4.3)
                    + .58*Shaft(d, float3(6.0, -21.0, 88.0), float2(-.48, -.16), 3.0));
                col += float3(.037, .107, .138) * LampFall((p-float3(-4.0, -38.0, 69.0))/float3(12.0, 10.0, 11.0));
                col *= lerp(.71, 1.0, smoothstep(-45.0, -24.0, p.y));
                if (tag<1.5)
                {
                    float underSeats = smoothstep(9.0, 13.0, abs(p.x))*(1.0-smoothstep(22.3, 24.5, abs(p.x)))
                        * smoothstep(16.0, 24.0, p.z)*(1.0-smoothstep(60.0, 68.0, p.z));
                    float shadeDepth = 1.0-smoothstep(-32.5, -24.0, p.y);
                    col *= lerp(float3(1, 1, 1), float3(.23, .36, .47), underSeats*shadeDepth);
                    if (p.x>12.7 && p.x<23.9 && p.y< -27.19 && p.z<42.4) col *= .49;
                    col += underSeats*shadeDepth*float3(.018, .051, .067)*(.47+.47*RouteNoise(p.xz*.48));
                }
                return col*(1.0-.64*vignette);
            }

            float4 RouteFragment(RouteVaryings i) : SV_Target
            {
                float3 p = HousePosition(i.positionWS);
                float3 original = i.tint;
                float tag = i.tag;
                float3 d = p-HousePosition(GetCameraPositionWS());
                float dist = length(d);
                float2 screenOffset = GetNormalizedScreenSpaceUV(i.positionCS.xy)-.5;
                float vignette = dot(screenOffset, screenOffset);
                float grain = RouteNoise(float2(p.x+.42*p.z, .55*p.y+.71*p.z)*1.52);
                float grain2 = RouteNoise(float2(p.y+p.z, p.x-p.y*.62)*.31);
                float age = 0.78+grain*.28+.12*grain2;
                float upper = smoothstep(-22.0, 30.0, p.y);
                float3 albedo = RouteMaterial(p, original, tag, grain, grain2);

                // Dusk lighting for the stage, curtain arch and open shaft below the seats.
                float3 rel = p-StageCenter;
                float sceneDepth = smoothstep(-38.0, -20.0, p.y);
                float attic = 1.0-smoothstep(-4.0, 20.0, p.y);
                float nearEdge = exp(-.074*dist);
                float showFloor = 1.0-smoothstep(14.4, 15.35, length(rel.xz));
                float stageMask = showFloor*(1.0-smoothstep(2.1, 6.0, abs(rel.y)));
                float stageLight = LampFall((rel-float3(-.85, .1, .93))/float3(5.5, 3.4, 5.9));
                float lintel = LampFall((p-float3(.6, 8.2, 97.0))/float3(9.0, 5.0, 3.1));
                float archBay = LampFall((p-float3(-2.0, -5.8, 98.2))/float3(16.0, 17.0, 5.4));
                float axisLight = LampFall((p-float3(-.25, -32.4, 45.9))/float3(5.7, 6.0, 5.2));
                float rib = LampFall((p-float3(-13.0, -18.0, 49.0))/float3(6.6, 13.0, 9.9));
                float lip = LampFall((p-float3(20.0, -22.35, 47.6))/float3(2.8, 2.0, 7.6));
                float rear = LampFall((p-float3(-4.0, -29.0, 108.0))/float3(8.0, 7.0, 8.0));
                float underLight = (1.0-smoothstep(-32.0, -24.0, p.y))*smoothstep(-50.0, -30.0, p.y);
                float wearMask = smoothstep(.06, .93, grain2+.18*grain);
                float3 fogLight = float3(.046, .088, .131);
                float3 worn = lerp(albedo, dot(albedo, float3(.24, .59, .17)).xxx, .35+.15*wearMask);
                float3 moon = float3(.095, .16, .22)*(.45+.53*attic)*(.48+.52*sceneDepth);
                float3 bounce = float3(.19, .23, .28)*nearEdge*(.48+.52*attic);
                float3 pools = stageLight*float3(.29, .33, .39)+axisLight*float3(.25, .24, .23)+rib*float3(.06, .16, .24)
                    +lintel*float3(.68, .43, .21)+archBay*float3(.13, .073, .036)+lip*float3(.20, .105, .061)
                    +rear*float3(.04, .18, .23)+underLight*float3(.031, .074, .09);
                float wornTone = .65+.3*wearMask+.09*grain;
                float3 surface = worn*(moon+bounce+pools)*age*wornTone;
                surface = lerp(surface, surface*float3(.75, .82, .94), stageMask);
                surface += albedo*float3(.041, .012, .008)*attic;
                if (abs(tag-5.0)<.01) surface *= float3(.86, .46, .48);
                if (tag<1.0 && abs(p.x)>20.0) surface *= float3(.84, .77, .82);
                if (abs(tag-8.0)<.01)
                {
                    float distEdge = length(rel.xz);
                    float edge = 1.0-smoothstep(.02, .2, abs(distEdge-14.48));
                    float patina = .39+.36*grain2+.22*grain;
                    surface = lerp(surface, float3(.12, .094, .089)*patina*(.45+.62*stageLight+.69*nearEdge)+surface*.36, .54*stageMask);
                    surface += float3(.115, .061, .024)*edge*patina;
                }
                if (tag>1.5 && tag<2.5)
                {
                    if (p.z>96.0 && p.z<100.0 && abs(p.x)<17.0) surface = float3(.86, .64, .37);
                    else surface = original*(.34+.24*nearEdge);
                }
                if (tag >= 11.0) surface = original*(.72+.13*nearEdge);
                float gulf = smoothstep(9.2, 14.9, abs(p.x))*(1.0-smoothstep(22.0, 24.5, abs(p.x)))
                        * smoothstep(19.0, 31.0, p.z)*(1.0-smoothstep(59.0, 69.0, p.z));
                if (tag<1.5) surface *= 1.0-.77*gulf*(1.0-smoothstep(-32.0, -25.0, p.y));
                surface *= .08+.92*smoothstep(-46.0, -27.0, p.y);

                float distanceFade = 1.0-exp(-.0087*dist);
                float3 mist = fogLight*(.22+.64*sceneDepth+.15*upper);
                mist += float3(.026, .052, .069)*archBay;
                float3 mood = lerp(surface, mist, distanceFade*.84);
                float cold = Shaft(d, float3(-1.7, -23.1, 47.3), float2(-.39, .16), 4.35);
                float narrow = Shaft(d, float3(-4.0, -24.0, 46.5), float2(-.39, .16), 1.42);
                float curtain = Shaft(d, float3(-1.2, -25.0, 96.0), float2(.24, -.11), 3.7);
                float fogbeam = .64*cold+.39*narrow+.56*curtain;
                mood += float3(.051, .100, .153)*fogbeam;

                float stain = clamp((1.0-abs(grain2-.43))*.85+.13*grain, .15, 1.0);
                float accent = 1.0-smoothstep(5.0, 12.0, length(rel.xz));
                float gilt = 1.0-smoothstep(0.0, .15, abs(tag-8.0));
                float brassStar = gilt*accent*smoothstep(.205, .35, albedo.g);
                float curtainLit = smoothstep(89.0, 98.0, p.z)*(1.0-smoothstep(101.0, 108.0, p.z));
                if (tag<10.0 && abs(tag-2.0)>.5)
                {
                    float3 col = ScatteredLight(p, d, dist, albedo, tag, age, upper, vignette);
                    float3 former = min(col, float3(.57, .77, .83));
                    float warmTop = 1.0-smoothstep(-24.0, -4.0, p.y);
                    float3 scattered = lerp(float3(.152, .186, .218), float3(.215, .19, .17), warmTop);
                    scattered *= .57+.43*stain;
                    scattered *= 1.0-.48*nearEdge;
                    mood += former*scattered*(1.0-.4*stageMask);
                    mood += float3(.154, .106, .052)*brassStar*stain;
                    mood += float3(.108, .074, .03)*brassStar*stain*smoothstep(9.0, 34.0, dist);
                    mood += float3(.027, .022, .016)*stageMask*gilt*smoothstep(14.0, 40.0, dist);
                    mood += float3(.042, .049, .063)*stageMask*(.4+.6*stageLight);
                    mood += float3(.035, .049, .069)*rib*(.3+.69*wearMask);
                    mood += albedo*float3(.093, .083, .062)*curtainLit;
                    mood += float3(.017, .023, .035)*smoothstep(14.0, 27.0, abs(p.x))*sceneDepth*attic;
                    mood += float3(.035, .042, .056)*rear;
                    mood += float3(.018, .018, .026)*axisLight;
                }
                mood += float3(.01, .018, .029)*(.45+.55*attic);
                mood *= 1.0-.93*vignette;
                if (p.x>18.5 && p.y< -30.5 && p.z>41.5 && p.z<52.8) mood += albedo*float3(.085, .119, .146);

                // The WebGL palette is display-referred. Convert it once at the render target.
                mood += (RouteHash(i.positionCS.xy)-.5)*.012;
                float3 rgb = saturate(pow(max(0.0, mood), .92)*1.03);
                #if !defined(UNITY_COLORSPACE_GAMMA)
                rgb = SRGBToLinear(rgb);
                #endif
                return float4(rgb, 1);
            }
            ENDHLSL
        }
    }
}
