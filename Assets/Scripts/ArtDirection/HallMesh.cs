using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CurtainCall.ArtDirection
{
    // Build hard-edged, two-sided scenery. RGB is painted albedo, UV.x is self-illumination.
    internal sealed class HallMesh
    {
        readonly List<Vector3> points = new();
        readonly List<Color32> colors = new();
        readonly List<Vector2> emissive = new();
        readonly List<int> indices = new();
        internal int VertexCount => points.Count;
        internal void TagFrom(int first, float value)
        {
            for (int i = first; i < emissive.Count; i++)
                emissive[i] = new Vector2(emissive[i].x, value);
        }
        internal void Tri(Vector3 a,Vector3 b,Vector3 c,int rgb,float glow=0)
        {
            int i=points.Count;
            var col=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
            points.Add(a);points.Add(b);points.Add(c);
            for(int k=0;k<3;k++){colors.Add(col);emissive.Add(new Vector2(glow,0));indices.Add(i+k);}
        }
        internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int rgb,float glow=0)
        {
            Tri(a,b,c,rgb,glow);Tri(a,c,d,rgb,glow);
        }
        internal void Box(Vector3 p,Vector3 size,Quaternion q,int rgb,float glow=0)
        {
            var x=q*Vector3.right*(size.x*.5f);var y=q*Vector3.up*(size.y*.5f);var z=q*Vector3.forward*(size.z*.5f);
            void Pair(Vector3 a,Vector3 b,Vector3 c)
            {
                Quad(p-a-b+c,p+a-b+c,p+a+b+c,p-a+b+c,rgb,glow);
                Quad(p-a-b-c,p-a+b-c,p+a+b-c,p+a-b-c,rgb,glow);
            }
            Pair(x,y,z);Pair(y,z,x);Pair(z,x,y);
        }
        internal void Rod(Vector3 from,Vector3 to,float radius,int rgb,int sides=8,float glow=0)
        {
            Vector3 axis=(to-from).normalized;
            if(axis.sqrMagnitude<.5f)return;
            Vector3 x=Vector3.Cross(axis,Mathf.Abs(axis.y)>.95f?Vector3.forward:Vector3.up).normalized*radius;
            Vector3 y=Vector3.Cross(axis,x);
            Vector3 prev=x;
            for(int j=1;j<=sides;j++)
            {
                float a=j*2*Mathf.PI/sides;
                var next=x*Mathf.Cos(a)+y*Mathf.Sin(a);
                Quad(from+prev,from+next,to+next,to+prev,rgb,glow);
                Tri(from,from+next,from+prev,rgb,glow);Tri(to,to+prev,to+next,rgb,glow);
                prev=next;
            }
        }
        internal void Ball(Vector3 center,Vector3 size,Quaternion rotation,int rgb,float glow=0)
        {
            Vector3 P(int u,int v)
            {
                float a=u*Mathf.PI/4f,b=v*Mathf.PI/5f;
                return center+rotation*Vector3.Scale(size,new Vector3(Mathf.Sin(b)*Mathf.Cos(a),Mathf.Cos(b),Mathf.Sin(b)*Mathf.Sin(a)))*.5f;
            }
            for(int i=0;i<8;i++)for(int v=0;v<5;v++)
            {
                if(v!=0)Tri(P(i,v),P(i+1,v),P(i+1,v+1),rgb,glow);
                if(v!=4)Tri(P(i,v),P(i+1,v+1),P(i,v+1),rgb,glow);
            }
        }
        internal Mesh Finish(string title)
        {
            var mesh=new Mesh{name=title,indexFormat=points.Count>65534?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(points);mesh.SetColors(colors);mesh.SetUVs(0,emissive);mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
