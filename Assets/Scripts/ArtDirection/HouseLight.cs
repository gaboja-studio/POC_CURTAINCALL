using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CurtainCall.ArtDirection
{
    // One additive batch for the practical fittings in House.fbx. No extra shadow maps
    // or particle systems. Each cone is clipped by the existing scene depth.
    internal sealed class HouseLight
    {
        Mesh mesh, seats;
        Material material, watchers;
        MeshRenderer renderer;
        internal Transform Audience { get; private set; }

        public void Install(Transform parent,float stretch,bool hasTower)
        {
            // House.fbx has identical balcony dimensions for both courses.
            var gallery=Resources.Load<Shader>("ArtDirection/Gallery");
            if(gallery)
            {
                seats=BoxAudience.Build(hasTower);
                watchers=new Material(gallery){name="Balcony · porcelain masks"};
                var boxes=new GameObject("Audience · two tiers"){layer=2};
                Audience=boxes.transform;
                boxes.transform.SetParent(parent,false);
                boxes.AddComponent<MeshFilter>().sharedMesh=seats;
                var faces=boxes.AddComponent<MeshRenderer>();
                faces.sharedMaterial=watchers;
                faces.shadowCastingMode=ShadowCastingMode.Off;
                faces.receiveShadows=false;
                faces.lightProbeUsage=LightProbeUsage.Off;
                faces.reflectionProbeUsage=ReflectionProbeUsage.Off;
            }
            var shader=Resources.Load<Shader>("ArtDirection/HouseLight");
            if(!shader)return;
            var go=new GameObject("Balcony lamps"){layer=2};
            go.transform.SetParent(parent,false);
            var positions=new List<Vector3>();
            var axes=new List<Vector3>();
            var uv=new List<Vector4>();
            var colors=new List<Color>();
            var triangles=new List<int>();
            Color amber=new(1,.42f,.105f,.28f), teal=new(.13f,.78f,1,.19f);
            void Quad(Vector3 p,Vector3 q,float a,float b,Color color,float start)
            {
                int first=positions.Count;
                Vector3 axis=(q-p).normalized;
                for(int k=0;k<4;k++)
                {
                    bool far=k>=2;
                    positions.Add(far?q:p);
                    axes.Add(axis);
                    uv.Add(new Vector4((k==0||k==3)?-1:1,far?1:(axis==Vector3.zero?-1:0),far?b:a,start));
                    colors.Add(color);
                }
                triangles.Add(first);triangles.Add(first+1);triangles.Add(first+2);
                triangles.Add(first);triangles.Add(first+2);triangles.Add(first+3);
            }
            void Flare(Vector3 p,float radius,Color color,float threshold)
                => Quad(p,p,radius,radius,color,threshold);
            // Negative threshold denotes the steady house lights on the high wire.
            if(stretch==1)
            {
                // Alternate high spill and cold pit lamps, clear of the route.
                for(int k=0;k<6;k++)
                {
                    float z=10+29*k;
                    int sign=k%2==0?-1:1;
                    var spot=new Vector3(sign*11.8f,6.45f,z);
                    var ice=new Vector3(-sign*13.15f,3.6f,z+11);
                    Quad(spot,new Vector3(sign*4.1f,-6,z+6),.1f,5.2f,new Color(1,.52f,.21f,.108f),-1);
                    Quad(ice,new Vector3(-sign*6.6f,-10,z+8),.12f,4.6f,new Color(.16f,.86f,.92f,.109f),-1);
                    Flare(ice,1.48f,new Color(.20f,.81f,.99f,.32f),-1);
                    var pit=new Vector3(0,-14,z+6);
                    Flare(pit,8.5f,new Color(.1f,.67f,.82f,.123f),-1);
                    for(int side=-1;side<=1;side+=2)
                    {
                        var foot=new Vector3(12.3f*side,-5.6f,z+1);
                        Quad(foot,foot+new Vector3(.23f*side,13,5),.15f,4.78f,new Color(.95f,.073f,.038f,.078f),-1);
                        Flare(foot,1.44f,new Color(1,.17f,.082f,.18f),-1);
                    }
                }
            }
            var eye = FlyTower.LensCenter(stretch>1)-Vector3.forward*2.04f;
            if(hasTower) Flare(eye,4.2f,new Color(1,.036f,.008f,.44f),-2);
            for(int s=-1;s<=1;s+=2)
            {
                // Work lamps on the hoist beams.
                foreach(float z in new[]{11,43,75,107,139,171})
                {
                    float x = stretch>1?26.4f:15.45f;
                    var lamp=new Vector3(s*(x-1.4f),stretch>1?22:12,z);
                    var door=new Vector3(s*(x-.72f),-6.6f,z);
                    Flare(door,4.4f,new Color(.12f,.78f,.7f,.15f),-1);
                    Quad(door,door+new Vector3(-s*2.4f,-13,0),.44f,2.75f,new Color(.14f,.81f,.74f,.12f),-1);
                    float threshold=z<100?.59f:.43f;
                    var foot=new Vector3(s*(stretch>1?24.2f:13.4f),-7,z+10);
                    Quad(lamp,foot,.17f,5.7f,amber,threshold);
                    Flare(lamp,1.48f,amber,threshold);
                    // Up-light the outside of the steel wing, leaving the central lanes clear.
                    var baseLamp=new Vector3(s*15.45f*stretch,-4.2f,z);
                    var high=baseLamp+new Vector3(-s*2,16,5);
                    Quad(baseLamp,high,.32f,4.7f,teal,.64f);
                    Flare(baseLamp,1.24f,teal,.64f);
                }
                for(int j=0;j<12;j++)
                {
                    // Keep the two velvet balconies visually separated from the silhouettes.
                    float z=11.25f+12.5f*j;
                    for(int row=0;row<2;row++)
                    {
                        var p=new Vector3(s*34.3f,1.57f+6.5f*row,z);
                        float threshold=.13f+.21f*row;
                        Flare(p,2.5f,new Color(1,.31f,.065f,.11f),threshold);
                        Quad(p,p+new Vector3(-s*1.9f,3.5f,0),.31f,3.8f,new Color(1,.39f,.12f,.10f),threshold);
                    }
                }
            }
            mesh=new Mesh{name="House light • sight lines"};
            mesh.SetVertices(positions);mesh.SetNormals(axes);mesh.SetUVs(0,uv);
            mesh.SetColors(colors);mesh.SetTriangles(triangles,0);
            var bounds=mesh.bounds; bounds.Expand(12); mesh.bounds=bounds;
            mesh.UploadMeshData(true);
            material=new Material(shader){name="House light • haze"};
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;
            renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }
        public void Show(bool visible)
        {
            if(renderer && renderer.enabled!=visible)renderer.enabled=visible;
        }
        public void Release()
        {
            if(seats)Object.Destroy(seats);
            if(watchers)Object.Destroy(watchers);
            seats=null; watchers=null;
            if(material)Object.Destroy(material);
            if(mesh)Object.Destroy(mesh);
            renderer=null;mesh=null;material=null;
        }
    }
}
