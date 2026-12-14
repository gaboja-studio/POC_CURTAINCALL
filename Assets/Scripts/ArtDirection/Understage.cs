using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CurtainCall.ArtDirection
{
    // Decorative mechanical gallery. The hoists frame the exits without occupying any lanes.
    // The frame and lower wells share a mesh. Wheels and weights each share one finish.
    internal sealed class Understage : MonoBehaviour
    {
        Mesh batch;
        Material paint;
        StageFitting wheel, weight;
        readonly List<(Transform hub, Quaternion facing, float phase)> wheels=new(10);
        readonly List<(Transform rotor, int direction, float phase)> rotors=new(6);
        readonly List<(Transform body, Vector3 center, float phase, int direction)> weights=new(20);

        // The fixed motor and the animated pulley must share a spindle.
        internal static Vector3 HoistCenter(int index, int side, bool cannon, out float radius)
        {
            radius = cannon ? 4.35f : 2.42f;
            // The cannon wheel projects 2.5 m towards the 22 m deck edge. Move the
            // fourth pair along the hall as well, outside the second gate's sweep.
            float z = cannon && index == 3 ? 129.5f : 27 + index * 32;
            return new Vector3(side * (cannon ? 25.15f : 13.9f), cannon ? 5.8f : -4.5f, z);
        }

        internal static void Build(Transform decor, bool cannon)
        {
            var shader=Resources.Load<Shader>("ArtDirection/Understage");
            if(!shader)return;
            var host=new GameObject(cannon ? "Fly loft • counterweights" : "Fly loft • extraction wells"){layer=2};
            host.transform.SetParent(decor,false);
            var owner=host.AddComponent<Understage>();
            owner.wheel = new StageFitting(host.transform, "Wheel", "Hoist wheels");
            owner.weight = new StageFitting(host.transform, "Weight", "Counterweights");
            owner.batch=new Builder(owner).Build(cannon);
            owner.paint=new Material(shader){name="Cold rolled steel • furnace wash"};
            host.AddComponent<MeshFilter>().sharedMesh=owner.batch;
            var r=host.AddComponent<MeshRenderer>();
            r.sharedMaterial=owner.paint;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.receiveShadows=false;
            r.lightProbeUsage=LightProbeUsage.Off;
            r.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }

        bool TryAddWheel(Vector3 center,float radius,int side)
        {
            var facing=Quaternion.LookRotation(-side*Vector3.right,Vector3.up);
            var hub=wheel.Mount(center,facing,2f*radius);
            if (!hub) return false;
            wheels.Add((hub,facing,center.z*.093f));
            return true;
        }

        bool TryAddWeight(Vector3 center,int side,int direction,float axleZ)
        {
            // The diamond is on +Z. Turn it inwards and back towards the entrance.
            var facing=Quaternion.LookRotation(new Vector3(-side,0,-.72f),Vector3.up);
            var body=weight.Mount(center,facing,3.6f);
            if (!body) return false;
            weights.Add((body,center,axleZ*.093f,direction));
            return true;
        }

        bool TryAddRotor(Vector3 center, float radius, int direction)
        {
            var rotor = wheel.Mount(center,Quaternion.LookRotation(Vector3.up,Vector3.forward),2*radius);
            if (!rotor) return false;
            // The well has less clearance than the overhead hoist. Keep the same axle and speed.
            rotor.localScale = new Vector3(2*radius,2*radius,.67f*radius);
            rotors.Add((rotor,direction,center.z*.093f));
            return true;
        }

        void LateUpdate()
        {
            // Match the counterweight cycle in Understage.shader. Local +Z points
            // inwards, so the same angle mirrors the original left/right motion.
            float cycle=Time.time*.51f;
            foreach(var unit in rotors)
                unit.rotor.localRotation=Quaternion.AngleAxis(-unit.direction*(cycle+unit.phase)*Mathf.Rad2Deg,Vector3.up)
                    *Quaternion.LookRotation(Vector3.up,Vector3.forward);
            foreach(var wheel in wheels)
            {
                float angle=.46f*Mathf.Rad2Deg*Mathf.Sin(cycle+wheel.phase);
                wheel.hub.localRotation=wheel.facing*Quaternion.AngleAxis(angle,Vector3.forward);
            }
            foreach(var weight in weights)
                weight.body.localPosition=weight.center+Vector3.up*(weight.direction*1.45f*Mathf.Sin(cycle+weight.phase));
        }

        void OnDestroy()
        {
            if(batch)Destroy(batch);
            if(paint)Destroy(paint);
            wheel?.Release();
            weight?.Release();
        }

        sealed class Builder
        {
            readonly Understage owner;
            internal Builder(Understage owner) => this.owner=owner;
            static readonly Vector3 X=Vector3.right, Y=Vector3.up, Z=Vector3.forward;
            static readonly Color ink=new(.042f,.056f,.066f), steel=new(.157f,.238f,.242f),
                rib=new(.312f,.393f,.386f), copper=new(.59f,.401f,.235f), red=new(.42f,.119f,.126f),
                heat=new(.84f,.316f,.127f), sea=new(.24f,.658f,.61f);
            readonly List<Vector3> points=new(42000);
            readonly List<Color32> colors=new(42000);
            readonly List<Vector4> pivots=new(42000);
            readonly List<int> faces=new(63000);
            Vector4 motion;

            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color paint)
            {
                int i=points.Count;
                points.Add(a);points.Add(b);points.Add(c);points.Add(d);
                for(int k=0;k<4;k++){colors.Add(paint);pivots.Add(motion);}
                faces.Add(i);faces.Add(i+1);faces.Add(i+2);
                faces.Add(i);faces.Add(i+2);faces.Add(i+3);
            }
            void Beam(Vector3 a,Vector3 b,float width,Color paint)
            {
                Vector3 d=(b-a).normalized;
                var u=Vector3.Cross(d,Mathf.Abs(d.y)>.95f ? Z:Y).normalized*(width*.5f);
                var v=Vector3.Cross(u,d);
                Quad(a-u-v,b-u-v,b+u-v,a+u-v,paint*.58f);
                Quad(a-u+v,b-u+v,b+u+v,a+u+v,paint);
                Quad(a-u-v,b-u-v,b-u+v,a-u+v,paint*.74f);
                Quad(a+u-v,b+u-v,b+u+v,a+u+v,paint*.83f);
                Quad(a-u-v,a+u-v,a+u+v,a-u+v,paint*.83f);
                Quad(b-u-v,b+u-v,b+u+v,b-u+v,paint*1.13f);
            }
            // A recessed drum with a pierced annulus, bent vanes, axle and bolted housing.
            void Drum(Vector3 origin,float radius,bool vertical,int side)
            {
                Vector3 u=vertical ? Z:X, v=vertical ? Y:Z, n=vertical ? -side*X:Y;
                Vector3 Point(float angle,float r,float h)=>
                    origin+radius*(r*(u*Mathf.Cos(angle)+v*Mathf.Sin(angle))+h*n);
                const int divisions=32;
                float step=2*Mathf.PI/divisions;
                void Ring(float ri,float hi,float ro,float ho,Color tint,bool vents=false)
                {
                    for(int k=0;k<divisions;k++)
                    {
                        float t=step*k;
                        Color face=vents && k%4==0 ? steel*.72f:tint;
                        if(ri==ro)face*=.7f+.28f*Mathf.Sin(t);
                        Quad(Point(t,ri,hi),Point(t+step,ri,hi),Point(t+step,ro,ho),Point(t,ro,ho),face);
                    }
                }
                Ring(.03f,-.07f,1,-.07f,ink);
                Ring(.48f,-.064f,.76f,-.064f,vertical ? red:heat*.66f,true);
                Ring(.88f,-.06f,.88f,.09f,steel);
                Ring(.88f,.09f,1,.09f,rib);
                Ring(.895f,.094f,.928f,.094f,vertical ? copper:sea*.76f,true);
                Ring(1,.09f,1,-.16f,steel);
                for(int k=0;k<8;k++)
                {
                    Vector3 p=Point(4*k*step,.964f,.09f);
                    Beam(p,p+n*radius*.033f,radius*.06f,ink);
                }
                motion=new Vector4(origin.x,origin.y,origin.z,side*(vertical ? 1:2));
                for(int k=0;k<12;k++)
                {
                    float theta=k*Mathf.PI/6;
                    Vector3 a=Point(theta,.21f,.047f), b=Point(theta+.28f,.84f,.038f);
                    Vector3 c=Point(theta+.51f,.817f,.086f),d=Point(theta+.3f,.2f,.09f);
                    Quad(a,b,c,d,k%2==0 ? steel:steel*.79f);
                    Quad(c,d,Point(theta+.45f,.2f,.06f),Point(theta+.61f,.784f,.057f),rib);
                }
                motion=default;
                Ring(.26f,-.05f,.26f,.145f,ink);
                Ring(.16f,.175f,.26f,.145f,copper);
                Ring(0,.175f,.16f,.175f,steel);
                Ring(.07f,.179f,.12f,.179f,sea);
            }

            void Well(int index)
            {
                // Half-way between the existing transverse bridges at z = 8, 38, 68...
                float z=23+30*index;
                Vector3 center=new(0,index%2==0?-26:-32,z);
                int direction = index%2==0 ? 1:-1;
                if(!owner.TryAddRotor(center,8.6f,direction)) Drum(center,8.6f,false,direction);
                for(int side=-1;side<=1;side+=2)
                {
                    Vector3 p=center+X*(side*10);
                    Beam(p-Z*13,p+Z*13,1.02f,steel);
                    Beam(p-Y*17,p+Y*1.3f,1.35f,steel);
                    Beam(p-Z*13,p-Y*10,.53f,rib);
                    Beam(p+Z*13,p-Y*10,.53f,rib);
                    Beam(p-Y*4,p-Y*3.74f,1.43f,copper);
                    Beam(p-Y*5,p-Y*4.82f,1.43f,heat);
                    Beam(p-Z*9.6f,p-Z*9.6f-X*(side*20),1.22f,steel);
                    for(int k=-1;k<=1;k+=2)
                    {
                        Vector3 q=p+Z*(k*6);
                        Beam(q,q-X*(side*6),.83f,rib);
                        Beam(q+Y*.55f,q+Y*.55f-X*(side*2),.14f,sea);
                        Beam(q,q-Y*(center.y+11)+side*X*5,.145f,steel);
                    }
                }
            }
            void Hoist(int index,int side,bool cannon)
            {
                // Larger counterweight wheels flank the broad upper flight deck. On the rope
                // course these sit below the audience and inboard of the lower service rail.
                Vector3 p = HoistCenter(index, side, cannon, out float radius);
                var outboard=side*X;
                if(!owner.TryAddWheel(p,radius,side))Drum(p,radius,true,side);
                Vector3 spindle=p+outboard*radius*.26f;
                Beam(p-outboard*radius*.07f,spindle,.84f,ink);
                Beam(spindle-Y*radius*1.56f,spindle+Y*radius*.65f,.84f,steel);
                foreach(int direction in new[]{-1,1})
                {
                    var mount=spindle+Z*(direction*radius*1.15f);
                    Beam(spindle+Y*.4f,mount-Y*radius*1.35f,.62f,steel);
                    Beam(mount-Y*radius*1.35f,mount-Y*radius*1.35f+outboard*2.4f,.78f,rib);
                    var foot=mount-Y*radius*1.35f;
                    Beam(foot,foot-Y*13,.55f,steel);
                    Beam(foot-Y*.44f,foot-Y*.2f,.79f,copper);
                    var line=p+Z*radius*direction-outboard*radius*.044f;
                    Beam(line,line-16*Y,.145f,copper);
                    // The counterweight runs between two stops. Only its casing moves.
                    var load=line-Y*(radius+4.3f);
                    if(owner.TryAddWeight(load,side,direction,p.z))continue;
                    motion=new Vector4(p.x,p.y,p.z,3*direction);
                    Beam(load-Y*1.76f,load+Y*1.76f,1.23f,red);
                    Beam(load-Y*1.8f,load-Y*1.4f,1.48f,steel);
                    Beam(load+Y*1.42f,load+Y*1.8f,1.48f,copper);
                    for(int i=0;i<3;i++)
                    {
                        Vector3 slot=load+Y*(i*.48f-.48f)-outboard*.65f;
                        Beam(slot-Z*.43f,slot+Z*.43f,.16f,heat);
                    }
                    motion=default;
                }
                Vector3 basePoint=spindle-Y*(radius*1.35f);
                Beam(basePoint-Z*radius*1.4f,basePoint+Z*radius*1.4f,.85f,steel);
            }
            public Mesh Build(bool cannon)
            {
                for(int i=0;i<6;i++)Well(i);
                for(int i=0;i<5;i++)
                {
                    Hoist(i,1,cannon);
                    Hoist(i,-1,cannon);
                }
                var mesh=new Mesh{name="Fly loft • one batch"};
                if(points.Count>65535)mesh.indexFormat=IndexFormat.UInt32;
                mesh.SetVertices(points);mesh.SetColors(colors);mesh.SetUVs(0,pivots);mesh.SetTriangles(faces,0);
                var bounds=mesh.bounds;bounds.Expand(5);mesh.bounds=bounds;
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
