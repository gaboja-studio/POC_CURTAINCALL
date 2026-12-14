using System.Collections.Generic;
using UnityEngine;

namespace CurtainCall.ArtDirection
{
    // A single static draw for the two tiers. UV.xyz stores each vertex's travel
    // from open arms to palm contact. The Gallery shader drives the whole house.
    internal sealed class BoxAudience
    {
        const int Bays=40, Seats=12;
        readonly List<Vector3> positions=new(54000);
        readonly List<Color32> paint=new(54000);
        readonly List<Vector4> travel=new(54000);
        readonly List<int> triangles=new(115200);
        Vector3 origin, across, inward;

        // Match the straight balconies and octagonal returns in House.fbx.
        static Vector3 Corner(int i)
        {
            if(i>=20) return new Vector3(0,0,160)-Corner(i-20);
            if(i<12) return new Vector3(36,0,5+i*12.5f);
            float a=(i-12)*Mathf.PI/8;
            return new Vector3(36*Mathf.Cos(a),0,155+36*Mathf.Sin(a));
        }

        internal static Mesh Build(bool leaveStageOpening)
        {
            var batch=new BoxAudience();
            for(int i=0;i<Bays;i++)
            {
                // The curved upstage boxes would put the last four bays through the drapes.
                if(leaveStageOpening && i>=14 && i<18) continue;
                batch.Bay(Corner(i),Corner((i+1)%Bays));
            }
            var mesh=new Mesh{name="Royal boxes · silent audience"};
            mesh.SetVertices(batch.positions);
            mesh.SetColors(batch.paint);
            mesh.SetUVs(0,batch.travel);
            mesh.SetTriangles(batch.triangles,0);
            mesh.UploadMeshData(true);
            return mesh;
        }

        void Bay(Vector3 a,Vector3 b)
        {
            across=(b-a).normalized;
            inward=Vector3.Cross(across,Vector3.up);
            for(int tier=0;tier<2;tier++)
            {
                var sill=a+Vector3.up*(1.57f+tier*6.5f);
                for(int seat=0;seat<Seats;seat++)
                {
                    // The inner lip of the velvet rail sits 2.08 m in from the box wall.
                    origin=sill+(b-a)*((seat+.5f)/Seats)+inward*2.30f;
                    Figure();
                }
            }
        }

        void Point(float x,float y,float z,int tint,Vector3 motion=default,float lamp=0)
        {
            positions.Add(origin+across*x+Vector3.up*y+inward*z);
            paint.Add(new Color32((byte)(tint>>16),(byte)(tint>>8),(byte)tint,255));
            travel.Add(new Vector4(motion.x,motion.y,motion.z,lamp));
        }

        void Fan(int count,bool closed=false)
        {
            int first=positions.Count-count;
            for(int j=1;j<count-1;j++)
            {
                triangles.Add(first); triangles.Add(first+j); triangles.Add(first+j+1);
            }
            if(!closed)return;
            triangles.Add(first); triangles.Add(positions.Count-1); triangles.Add(first+1);
        }

        void Figure()
        {
            // A stiff black coat. Neither head nor shoulders bob with applause.
            Point(-.43f,-.05f,0,0x080A10); Point(-.43f,.91f,0,0x18232D);
            Point(-.19f,1.15f,0,0x27323C); Point(.19f,1.15f,0,0x212932);
            Point(.43f,.91f,0,0x111C26); Point(.43f,-.05f,0,0x080A10);
            Fan(6);
            // Warm forehead, recessed temples and a narrow shaded jaw.
            Point(0,1.63f,.30f,0xFFE1AE);
            Point(-.16f,2.07f,.08f,0xFFE8C4); Point(.16f,2.07f,.08f,0xF2D7B0);
            Point(.34f,1.90f,.06f,0xD6A16E); Point(.36f,1.61f,.05f,0xAE764C);
            Point(.27f,1.32f,.09f,0xAD744B); Point(.095f,1.11f,.15f,0x8B5940);
            Point(-.095f,1.11f,.15f,0xB78152); Point(-.27f,1.32f,.09f,0xC9915C);
            Point(-.36f,1.61f,.05f,0xD5A875); Point(-.34f,1.90f,.06f,0xF9D5A0);
            Fan(11,true);
            for(int hand=-1;hand<=1;hand+=2)
            {
                // The sockets follow the angle of the cheek planes.
                Point(.047f*hand,1.59f,.286f,0x080609);
                Point(.104f*hand,1.69f,.246f,0x110B0A);
                Point(.244f*hand,1.70f,.15f,0x080609);
                Point(.269f*hand,1.59f,.137f,0x080609);
                Point(.18f*hand,1.50f,.197f,0x080609);
                Point(.083f*hand,1.51f,.26f,0x080609);
                Fan(6);
                Vector3 stroke=-across*(hand*.205f)+Vector3.up*.051f+inward*.09f;
                Point(.443f*hand,.82f,.06f,0x273840);
                Point(.452f*hand,.18f,.09f,0x101620);
                Point(.21f*hand,.36f,.25f,0x172027,stroke);
                Point(.32f*hand,.59f,.23f,0x31434B,stroke);
                Fan(4);
                Point(.21f*hand,.42f,.27f,0x805336,stroke);
                Point(.205f*hand,.85f,.27f,0xCF9361,stroke);
                Point(.268f*hand,.91f,.27f,0xF8CD94,stroke);
                Point(.361f*hand,.80f,.26f,0xD9A06B,stroke);
                Point(.378f*hand,.59f,.26f,0x956543,stroke);
                Point(.315f*hand,.46f,.26f,0x825439,stroke);
                Fan(6);
            }
            // One small, steady footlight on the velvet lip under each seat.
            Point(-.113f,-.13f,.56f,0xFFC46D,lamp:1);
            Point(0,-.014f,.56f,0xFFEBAB,lamp:1);
            Point(.113f,-.13f,.56f,0xFFBD5A,lamp:1);
            Point(0,-.246f,.56f,0xF89133,lamp:1);
            Fan(4);
        }
    }
}
