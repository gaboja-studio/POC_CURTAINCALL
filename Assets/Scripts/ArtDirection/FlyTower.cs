using UnityEngine;
using UnityEngine.Rendering;

namespace CurtainCall.ArtDirection
{
    // The auditorium is wrapped around an industrial lift shaft. The suspended
    // stage and the rows of theatre boxes share the same lifting frames.
    internal sealed class FlyTower : MonoBehaviour
    {
        Mesh structure;
        Material paint;
        StageFitting bezel, drive, pelmet;
        const int Black = 0x10191F, Recess = 0x17232B, Frame = 0x34474A, Steel = 0x546565;
        const int Brass = 0xB48448, Patina = 0x79583A, Velvet = 0x9B1F30, Seam = 0x531425;
        const int Ice = 0x86D4BE, Hot = 0xFFD590;

        internal static Vector3 LensCenter(bool cannon) =>
            new Vector3(0, 11.85f + (cannon ? 6.2f : 0f), cannon ? 187.25f : 176.6f);

        internal static Transform Build(Transform parent, bool cannon)
        {
            var shader = Resources.Load<Shader>("ArtDirection/FlyTower");
            if (!shader || !shader.isSupported) return null;
            var root = new GameObject("Stage lifts and inspection gallery") { layer = 2 };
            root.transform.SetParent(parent, false);
            var owner = root.AddComponent<FlyTower>();
            owner.paint = new Material(shader) { name = "Fly tower enamel and velvet" };
            owner.paint.SetVector("_LensCenter", LensCenter(cannon));
            owner.bezel = new StageFitting(root.transform, "Bezel", "Observation bezel", 1.94f);
            owner.drive = new StageFitting(root.transform, "Gearbox", "Lift drive", 1.35f);
            owner.pelmet = new StageFitting(root.transform, "Pelmet", "Rail valance", 1.63f);
            owner.structure = new Structure(cannon, owner).Make();
            root.AddComponent<MeshFilter>().sharedMesh = owner.structure;
            var view = root.AddComponent<MeshRenderer>();
            view.sharedMaterial = owner.paint;
            view.shadowCastingMode = ShadowCastingMode.Off;
            view.receiveShadows = false;
            view.lightProbeUsage = LightProbeUsage.Off;
            view.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return root.transform;
        }

        void OnDestroy()
        {
            bezel?.Release();
            drive?.Release();
            pelmet?.Release();
            if (structure) Destroy(structure);
            if (paint) Destroy(paint);
        }

        sealed class Structure
        {
            readonly HallMesh mesh = new();
            static readonly Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            readonly float wing, lintel, deck, end;
            readonly bool cannon;
            readonly FlyTower tower;
            public Structure(bool flight, FlyTower tower)
            {
                this.tower = tower;
                cannon = flight;
                wing = flight ? 26.4f : 15.45f;
                lintel = flight ? 25.5f : 14.6f;
                deck = flight ? 6.2f : 0;
                end = LensCenter(flight).z;
            }

            void Box(Vector3 p, float x, float y, float z, int tint, float glow=0) =>
                mesh.Box(p, new Vector3(x,y,z), Quaternion.identity, tint, glow);

            void Beam(Vector3 a, Vector3 b, float w, float d, int tint)
            {
                var dir = b-a;
                var up = Mathf.Abs(dir.normalized.y) > .99f ? Z : Y;
                mesh.Box((a+b)*.5f, new Vector3(w,d,dir.magnitude), Quaternion.LookRotation(dir,up), tint);
            }

            // Move the whole bay (including its curtain) clear of the first gate at z=47.
            float LiftZ(int index) => cannon && index == 1 ? 40.5f : 11 + 32 * index;

            public Mesh Make()
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    // Continuous service floors, outside the deck and below the lowest
                    // approach. Leave the western side route clear at z=63..66.
                    for (int row=0; row<2; row++) Gallery(s, -7.75f-row*10.6f);
                    for (int i=0; i<6; i++)
                    {
                        float z = LiftZ(i);
                        Lift(s, z, i);
                        Wing(s, z);
                    }
                    for (int i=0; i<5; i++)
                    {
                        // Return the outboard end of each axle to a load-bearing frame.
                        var axle = Understage.HoistCenter(i, s, cannon, out float radius);
                        float z = axle.z;
                        var drum = axle + X * (s * (cannon ? 1.55f : 1.2f));
                        // Match the cannon wheel diameter and leave the balcony speakers clear.
                        var motor = tower.drive.Mount(axle + X * (s * radius * .94f),
                            Quaternion.LookRotation(-s * X), radius * (cannon ? 2.05f : 2.65f));
                        if (!motor) Box(drum + X*s*1.2f, 3.4f,.78f,.78f,Patina);
                        else Beam(axle + X * (s * radius * .24f), drum + X * (s * 1.25f), .78f, .78f, Patina);
                        for (int k=-1; k<=1; k+=2)
                        {
                            var foot = new Vector3(s*(wing+1.24f),-7.55f,z+k*8);
                            Beam(drum+X*s*1.25f,foot,.68f,.44f,Steel);
                            // Offset hoists still return to the two neighbouring lift frames.
                            float anchor = LiftZ(k < 0 ? i : i+1) - k*2;
                            Beam(drum+X*s*1.25f,new Vector3(wing*s,lintel-1,anchor),.22f,.24f,Frame);
                        }
                    }
                }
                Proscenium();
                return mesh.Finish("Fly floors, curtain and observation shutter");
            }

            // Catwalks link six lift shafts. Pools of work light in deep recesses
            // alternate with dark, closed landings underneath the upholstered tiers.
            void Gallery(int s, float h)
            {
                float x=wing + 2.5f;
                var deckCenter = new Vector3(x*s,h,86);
                Box(deckCenter,6,.77f,186,Frame);
                Box(deckCenter-X*s*2.85f-Y*.34f,.48f,.83f,186,Black);
                Box(deckCenter-X*s*2.91f+Y*.24f,.31f,.16f,186,Patina);
                Box(deckCenter-X*s*2.8f+Y*1.48f,.105f,.11f,186,Steel);
                Box(deckCenter-X*s*2.8f+Y*.92f,.07f,.065f,186,Frame);
                for(int i=0; i<46; i++)
                    Box(new Vector3(s*(x-2.8f),h+.91f,-6+i*4),.105f,1.21f,.105f,Steel);
                for (int i=0;i<5;i++)
                {
                    float z=27+i*32;
                    var p = new Vector3((x+2.6f)*s,h,z);
                    Box(p+Y*3.25f,.55f,7,25,Black);
                    Box(p+Y*6.8f-X*s*1.55f,3.75f,.54f,25,Frame);
                    for (int k=-1;k<=1;k+=2)
                    {
                        var a=p+Z*k*7-X*s*.39f;
                        Box(a+Y*2.54f,.26f,4.55f,4.05f,Frame);
                        Box(a+Y*2.29f-X*s*.16f,.16f,4.14f,3.48f,Recess);
                        var tint = (i+k+(h<-10?1:0))%3==0 ? 0xB36430 : 0x33716C;
                        Box(a+Y*3.25f-X*s*.26f,.12f,1.49f,3.24f,tint,.64f);
                        for(int n=-2;n<=2;n++) Box(a+Y*3.25f-X*s*.36f+Z*n*.63f,.1f,1.51f,.079f,Black);
                        Box(a+Y*4.93f-X*s*.36f,.65f,.16f,2.38f,tint==0xB36430?Hot:Ice,.97f);
                        Beam(p+Z*12*k-X*s*2.3f,p+Z*8*k+Y*6.46f-X*s*2.3f,.43f,.46f,Frame);
                        Box(p+Z*12*k-X*s*1.5f+Y*2.94f,.93f,7.6f,1.04f,Recess);
                    }
                }
            }

            void Lift(int s, float z, int index)
            {
                var p = new Vector3(s*wing,0,z);
                var outboard = X*s;
                float height = ((index+(s<0?1:0))%3) switch
                {
                    0 => -18.4f,
                    1 => -7.55f,
                    _ => cannon ? 3.1f : -.48f
                };
                // Dark shaft, counterweight tracks, independent car on each side.
                const float bottom = -34.5f;
                float rise = lintel-bottom;
                Box(p+outboard*3.84f+Y*(bottom+rise*.5f),.58f,rise,8.35f,Black);
                Box(p+outboard*2f+Y*lintel,4.9f,1.7f,8.7f,Frame);
                Box(p+outboard*1.48f+Y*(lintel-.74f),3.55f,.82f,8.78f,Black);
                float cableBottom=height+5.4f;
                for (int k=-1;k<=1;k+=2)
                {
                    var edge=p+Z*(k*3.58f);
                    var spine=edge+Y*(bottom+rise*.5f);
                    Box(spine,1.13f,rise,.86f,Frame);
                    Box(spine-outboard*.55f,.19f,rise,.32f,Steel);
                    Box(spine-Z*(.57f*k),.22f,rise,.18f,Patina);
                    for(int j=-3;j<=1;j++)
                        Box(edge+Y*(j*9.7f),1.51f,.48f,1.22f,Patina);
                    Box(p+outboard*1.25f+Z*1.11f*k+Y*((cableBottom+lintel)*.5f),
                        .14f,lintel-cableBottom,.16f,Steel);
                    Box(edge+outboard*1.06f+Y*(height+2.55f)-Z*(k*.88f),2.69f,5.73f,.38f,Recess);
                }
                var cab = p+Y*height+outboard*1.25f;
                Box(cab,3.9f,.62f,6.05f,Black);
                Box(cab+Y*5.13f,3.76f,.67f,6.14f,Frame);
                Box(cab+outboard*.92f+Y*2.57f,.22f,4.74f,5.52f,0x337572,.7f);
                Box(cab-outboard*1.08f+Y*4.62f,.84f,.22f,4.4f,Ice,1);
                Box(cab-outboard*1.76f+Y*.24f,.15f,.21f,5.65f,Brass);
                for(int j=-4;j<=4;j++)
                    Box(cab-outboard*1.34f+Z*(j*.603f)+Y*2.55f,.15f,4.93f,j==0?.18f:.105f,Recess);
                Box(cab-outboard*1.44f+Y*1.84f,.15f,.13f,5.32f,Steel);
                Box(cab-outboard*1.44f+Y*5.52f,.24f,.26f,.42f,0xEF5332,1);
                for(int k=0;k<3;k++)
                {
                    float y=-10.63f*k-7.7f;
                    Box(p+Y*y+outboard*1.2f,4,.69f,7.16f,Frame);
                    Box(p+Y*(y-.46f)-outboard*.36f,.24f,.12f,4.6f,Ice,.65f);
                }
            }

            void Wing(int s,float z)
            {
                var foot = new Vector3(s*wing,lintel,z);
                var apex = new Vector3(0,lintel+6.2f,z);
                Beam(foot,apex,1.85f,1.3f,Frame);
                Beam(foot-Y*.82f,apex-Y*.82f,1.1f,.2f,Patina);
                Beam(foot+Y*2.06f,apex+Y*2.06f,1.2f,.77f,Black);
                for(int i=0;i<6;i++)
                {
                    var low=Vector3.Lerp(foot,apex,i/6f);
                    var high=Vector3.Lerp(foot,apex,(i+1)/6f);
                    Beam(low,high+Y*2.1f,.27f,.32f,Steel);
                    Box(low,.77f,1.88f,2.06f,Black);
                    Box(low-Y*1.07f,.60f,.19f,.84f,Hot,.68f);
                }
                // The valance faces the performers and bridges both curtain attachment points.
                var valance = tower.pelmet.Mount(foot - X * (s * 3.02f) - Y * .50f,
                    Quaternion.LookRotation(-s * X), 9.55f);
                if (!valance)
                {
                    Box(foot,3.5f,2.3f,4.9f,Frame);
                    Box(foot-Y*1.26f,3.7f,.24f,5.12f,Patina);
                }
                Box(foot-X*s*.63f,5.7f,.58f,9.35f,Black);
                var edge=foot-X*s*.6f;
                // Cloth travels from the same rail that carries the working cage.
                Curtain(edge-Z*4.16f, s, cannon?22:16, cannon?6:4.9f);
                Curtain(edge+Z*4.16f,-s, cannon?22:16, cannon?6:4.9f);
            }

            void Curtain(Vector3 origin,int s,float height,float width)
            {
                // Drawn-back velvet is narrow at the tie, with the hem bellied outward.
                const int folds=14;
                Vector3 Fold(int u,float v)
                {
                    float t=(float)u/folds;
                    float top=Mathf.Pow(Mathf.Clamp01(1-v/.67f),2.5f);
                    float tail=Mathf.Max(0,(v-.67f)*3f);
                    float breadth=.22f+.81f*top+.49f*tail;
                    float pleat=(u%2==0?-.23f:.23f)*(.46f+breadth);
                    float x=(.38f+.23f*tail-.26f*top+(t-.5f)*breadth)*width;
                    return origin + X*(s*x) - Y*(height*v-.75f*tail*(1-t)) + Z*(pleat-.43f*top);
                }
                float[] v={0,.15f,.35f,.53f,.65f,.69f,.83f,.965f,.979f,1};
                for(int j=0;j<v.Length-1;j++)
                for(int i=0;i<folds;i++)
                {
                    int tint = j==4||j==7 ? Brass : i%2==0 ? Velvet : Seam;
                    mesh.Quad(Fold(i,v[j]),Fold(i+1,v[j]),Fold(i+1,v[j+1]),Fold(i,v[j+1]),tint);
                }
                Vector3 tie=Fold(0,.67f)-Z*.34f;
                mesh.Rod(tie,tie-Y*1.42f+X*s*.25f,.074f,Brass,6);
                mesh.Ball(tie-Y*1.52f+X*s*.25f,new Vector3(.37f,.71f,.37f),Quaternion.identity,Brass);
            }

            // A triangulated cradle carries the destination above the shaft.
            // Stop under the existing floor. Never extend the playable landing area.
            void LandingTruss()
            {
                float halfWidth=cannon?13:9.5f, front=cannon?174.33f:165;
                var nose=new Vector3(0,deck-.68f,front+.4f);
                var wall=new Vector3(0,deck-.68f,end);
                Box(nose,halfWidth*2,.74f,.8f,Frame);
                Box(nose-Y*.41f,halfWidth*2,.16f,.81f,Patina);
                Box(wall-Y*17+Z*.33f,halfWidth*2+2,34,1.2f,Black);
                for(int s=-1;s<=1;s+=2)
                {
                    var post=wall+X*s*(halfWidth-1.3f)-Z*1.66f;
                    Box(post-Y*16.15f,1.78f,33.3f,2.47f,Frame);
                    Box(post-Y*16.15f-Z*1.26f,.45f,33.3f,.18f,Patina);
                    for(int k=0;k<4;k++)
                    {
                        var floor=post-Y*(2+k*8);
                        Box(floor,2.32f,.97f,2.85f,Steel);
                        Box(floor-Z*1.48f,1.71f,.17f,.12f,Ice,.85f);
                        if(s>0) Box(floor-X*(halfWidth-1.3f)+Z*1.3f,halfWidth*2,.87f,1.08f,Frame);
                    }
                    var head=nose+X*s*(halfWidth-1.3f);
                    Beam(head,post,.96f,.71f,Frame);
                    Beam(head-Y*.36f,post-Y*10.24f,.86f,1.12f,Steel);
                    Beam(head+Z*4,post-Y*4.16f,.48f,.46f,Patina);
                    for(int j=0;j<4;j++)
                    {
                        var a=nose+X*s*(j*halfWidth*.25f);
                        var b=a+X*s*(halfWidth*.25f);
                        var middle=(a+b)*.5f-Y*1.51f;
                        Beam(a,middle,.2f,.23f,Steel);
                        Beam(middle,b,.2f,.23f,Steel);
                    }
                }
                Box(nose-Y*1.55f,halfWidth*2,.25f,.55f,Recess);
            }

            // At the far end the theatre arch itself is the shutter of the observation box.
            void Proscenium()
            {
                LandingTruss();
                Vector3 wall=new Vector3(0,deck,end);
                Vector3 center=LensCenter(cannon);
                Box(center+Z*2.3f,48,35,2.6f,Recess);
                Box(wall+Y*2.55f,11,5.9f,1.3f,Black);
                Box(wall+Y*5.38f-Z*.88f,6.5f,.19f,.22f,Ice,.79f);
                Box(wall-Y*.45f,32,.85f,2.9f,Frame);
                for(int s=-1;s<=1;s+=2)
                {
                    for (int j=0;j<5;j++)
                        Box(wall+X*2.19f*s+Y*(.56f+j*1.02f)-Z*.53f,4.29f,.94f,.49f,Frame);
                    Box(wall+X*4.73f*s+Y*2.49f-Z*.72f,.46f,5.64f,.54f,Patina);
                    for(int i=0;i<18;i++)
                    {
                        var panel=wall+X*(s*(7.4f+.85f*i))+Y*11.8f;
                        Box(panel,1.16f,29,i%2==0?1.2f:2.32f,i%2==0?Seam:Velvet);
                    }
                    Curtain(wall+X*5.9f*s+Y*24-Z*1.45f,s,25,14.8f);
                    tower.pelmet.Mount(wall + X * (s * 14.3f) + Y * 24.1f - Z * 3.17f,
                        Quaternion.LookRotation(-Z), 16.7f);
                    // Pair the sliding door guides with the same drives as the side hoists.
                    var seat = wall + X * (s * 9.75f) - Z * 2.44f;
                    if (tower.drive.Mount(seat + Y * 3.05f, Quaternion.LookRotation(-Z), 4.5f))
                    {
                        Box(seat + Y * .32f + Z * .63f, 3.46f, .81f, 3.74f, Black);
                        Box(seat + Y * .73f + Z * .58f, 3.61f, .19f, 3.8f, Patina);
                        Box(seat + Y * 3.2f + Z * 1.64f, 3.08f, 5.16f, 1.23f, Frame);
                    }
                    for(int j=0;j<3;j++)
                    {
                        float x=8.4f+.82f*j;
                        Box(wall+X*(s*x)+Y*5.3f-Z*1.1f,.45f,10.65f,.74f,j==1?Brass:Black);
                        Box(wall+X*(s*x)+Y*5.3f-Z*1.5f,.092f,9.72f,.06f,Hot,.92f);
                    }
                }

                Vector3 At(int step,float radius,float depth)
                {
                    float a=step*Mathf.PI/24;
                    return center+new Vector3(radius*Mathf.Cos(a),radius*Mathf.Sin(a),-depth);
                }
                void Ring(float r0,float d0,float r1,float d1,int tint,float glow=0)
                {
                    for(int j=0;j<48;j++)
                        mesh.Quad(At(j,r0,d0),At(j+1,r0,d0),At(j+1,r1,d1),At(j,r1,d1),tint,glow);
                }
                Ring(.05f,1.18f,7.4f,1.18f,Black);
                Ring(5.67f,1.41f,5.84f,1.41f,Ice,.92f);
                // Only the inner blades use the tracking shader. The rim has its own UVs.
                var rim = tower.bezel.Mount(center - Z * 1.39f, Quaternion.LookRotation(-Z), 17.2f);
                if (rim)
                {
                    Ring(5.84f,1.41f,6.66f,1.37f,Black);
                    Ring(8.17f,.77f,8.75f,.73f,Patina);
                    Ring(8.52f,.79f,8.66f,.79f,Hot,.89f);
                }
                else
                {
                    Ring(7.4f,1.18f,8.6f,.69f,Patina);
                    Ring(7.78f,1.21f,7.96f,1.21f,Hot,.9f);
                    Ring(6.6f,1.85f,7.32f,1.47f,Steel);
                    Ring(6.35f,1.82f,6.65f,1.88f,Brass);
                    Ring(5.85f,1.40f,6.35f,1.82f,Black);
                    for(int j=0;j<48;j+=4)
                    {
                        var keeper=At(j,7.19f,1.74f);
                        mesh.Box(keeper,new Vector3(1.14f,.62f,.54f),Quaternion.Euler(0,0,j*7.5f),Brass);
                    }
                }
                // Tag the iris separately. Its outer rim stays fixed to the brickwork.
                int iris=mesh.VertexCount;
                for(int j=0;j<48;j++)
                {
                    int angle=j/4*4+6, next=angle+4;
                    var a=Vector3.Lerp(At(angle,1.67f,1.53f),At(next,1.67f,1.53f),(j%4)*.25f);
                    var b=Vector3.Lerp(At(angle,1.67f,1.53f),At(next,1.67f,1.53f),(1+j%4)*.25f);
                    mesh.Quad(At(j,5.64f,1.45f),At(j+1,5.64f,1.45f),b,a,(j/4)%2==0?Frame:Recess);
                    if(j%4==0)mesh.Rod(At(j,5.64f,1.5f),a,.083f,Black,5);
                }
                Ring(1.56f,1.68f,1.79f,1.56f,Black);
                Ring(1.42f,1.72f,1.56f,1.68f,Patina);
                Ring(1.19f,1.78f,1.42f,1.72f,0x7B131A,.91f);
                Ring(1.09f,1.81f,1.19f,1.78f,0xFF633B,1);
                Ring(.44f,1.93f,1.09f,1.81f,0xF02A1D,1);
                Ring(0,1.96f,.44f,1.93f,0xFFE5B5,1);
                mesh.TagFrom(iris,1);
            }
        }
    }
}
