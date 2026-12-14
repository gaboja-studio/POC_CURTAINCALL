using UnityEngine;
using UnityEngine.Rendering;

namespace CurtainCall.ArtDirection
{
    // The cloth follows the straight boxes in House.fbx. The existing row of
    // porcelain masks and footlights stays above the new brass rail.
    internal sealed class RingBalcony : MonoBehaviour
    {
        static readonly Vector3 Y=Vector3.up, Z=Vector3.forward;
        const int Iron=0x283E3D, Gilt=0xAD8656, Bronze=0x715139;
        const int Rim=0xC9A873, Wine=0x792936, Fold=0x521A27;
        Mesh mesh;
        Material paint;

        internal static void Build(Transform parent)
        {
            var shader=Resources.Load<Shader>("ArtDirection/RingBalcony");
            if(!shader || !shader.isSupported)return;
            var batch=new HallMesh();
            for(int side=-1;side<=1;side+=2)
                for(int tier=0;tier<2;tier++)
                    for(int bay=0;bay<12;bay++)
                        Swag(batch,new Vector3(side*33.92f,1.24f+6.5f*tier,5+bay*12.5f),-side*Vector3.right);
            var root=new GameObject("Velvet balcony rails"){layer=2};
            root.transform.SetParent(parent,false);
            var owner=root.AddComponent<RingBalcony>();
            owner.mesh=batch.Finish("Gilt valances");
            owner.paint=new Material(shader){name="Oxidized brass and velvet"};
            root.AddComponent<MeshFilter>().sharedMesh=owner.mesh;
            var r=root.AddComponent<MeshRenderer>();
            r.sharedMaterial=owner.paint;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.receiveShadows=false;
            r.lightProbeUsage=LightProbeUsage.Off;
            r.reflectionProbeUsage=ReflectionProbeUsage.Off;
        }

        void OnDestroy()
        {
            if(mesh)Destroy(mesh);
            if(paint)Destroy(paint);
        }

        static void Swag(HallMesh m,Vector3 start,Vector3 inward)
        {
            // One deep drape with flat pleats and two inlaid bands per box.
            Vector3 P(int step,float drop,float inset=0)
            {
                float t=step/24f;
                float sag=4*t*(1-t);
                float pleat=(step%2==0?.045f:.265f)*(.65f+.35f*sag);
                return start+Z*(12.5f*t)+inward*(.16f+sag*.36f+pleat-inset)-Y*(drop*(.72f+1.89f*sag));
            }
            for(int j=0;j<24;j++)
            {
                void Stripe(float hi,float lo,int color,float amount=0)
                    =>m.Quad(P(j,hi),P(j+1,hi),P(j+1,lo),P(j,lo),color,amount);
                Stripe(0,.76f,j%2==0?Wine:Fold);
                Stripe(.76f,.79f,Bronze);
                Stripe(.79f,.94f,j%2==0?0x682230:0x451723);
                // A narrow raised welt with a bevel on each side. Keep the
                // return in shadow instead of doubling the width of the gold.
                m.Quad(P(j,.94f),P(j+1,.94f),P(j+1,.958f,-.035f),P(j,.958f,-.035f),Rim);
                m.Quad(P(j,.958f,-.035f),P(j+1,.958f,-.035f),P(j+1,.99f,-.035f),P(j,.99f,-.035f),Gilt);
                m.Quad(P(j,.99f,-.035f),P(j+1,.99f,-.035f),P(j+1,1,.24f),P(j,1,.24f),Bronze);
            }
            var rail=start+Z*6.25f+inward*.55f;
            m.Box(rail-Y*.11f,new Vector3(.85f,.22f,12.5f),Quaternion.identity,Iron);
            var lip=rail+inward*.425f;
            void Moulding(Vector3 top,Vector3 bottom,int tint)
                =>m.Quad(top-Z*6.25f,top+Z*6.25f,bottom+Z*6.25f,bottom-Z*6.25f,tint);
            var crown=lip+inward*.055f-Y*.038f;
            Moulding(lip,crown,Rim);
            Moulding(crown,crown-Y*.06f,Gilt);
            Moulding(crown-Y*.06f,lip-Y*.136f,Bronze);
            var pin=start+inward*.58f-Y*.29f;
            m.Quad(pin+Y*.27f,pin+Z*.46f,pin-Y*.74f,pin-Z*.46f,Bronze);
            var face=pin+inward*.025f;
            var crest=face+inward*.14f-Y*.08f;
            m.Tri(face+Y*.21f,face+Z*.32f,crest,Rim);
            m.Tri(face+Z*.32f,face-Y*.58f,crest,Bronze);
            m.Tri(face-Y*.58f,face-Z*.32f,crest,Gilt);
            m.Tri(face-Z*.32f,face+Y*.21f,crest,Gilt);
            m.Rod(pin-Y*.25f,pin-Y*1.69f,.078f,Bronze,5);
            m.Rod(pin-Y*1.47f,pin-Y*1.99f,.137f,Gilt,6);
            // Sparse warm studs sit above the lower hem, in counterpoint to the straight footlights.
            for(int j=3;j<24;j+=3)
            {
                var p=P(j,.862f)+inward*.043f;
                m.Quad(p+Y*.108f,p+Z*.099f,p-Y*.108f,p-Z*.099f,0xE0BC84,1);
            }
        }
    }
}
