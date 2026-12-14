using System.Collections.Generic;
using CurtainCall.StartLobby;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CurtainCall.ArtDirection
{
    // Only the Start stage owns these objects. Keep its existing clickable folds, sign and chair.
    internal sealed class CallboardStage : MonoBehaviour
    {
        readonly List<Object> owned = new();
        const int Brass=0xC8995F, Trim=0x795435, Iron=0x253336, Edge=0x415755, Velvet=0x862636;
        static readonly Vector3 X=Vector3.right, Y=Vector3.up, Z=Vector3.forward;
        readonly Quaternion upright=Quaternion.identity;
        readonly Vector3 seat=new(2.4f,.6f,3.6f);
        StartMenu menu;
        Transform chair;
        Light pin;
        Image shade;
        float strength;
        Material planks, air, velvet, porcelain;
        static readonly int SeatId = Shader.PropertyToID("_Seat");
        static readonly int PinId = Shader.PropertyToID("_Pin");

        Material Paint(Shader shader, float mode=0)
        {
            var material=new Material(shader) { hideFlags=HideFlags.DontSave };
            if(material.HasProperty("_Mode"))material.SetFloat("_Mode",mode);
            owned.Add(material);
            return material;
        }

        void Mount(Transform parent, Mesh mesh, Material paint, Vector3 position)
        {
            var item=new GameObject(mesh.name) { layer=2 };
            item.transform.position=position;
            item.transform.SetParent(parent,true);
            item.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=paint;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            owned.Add(item);owned.Add(mesh);
        }

        internal void Dress(StartMenu owner, Camera view, Transform prop, Light lightSource)
        {
            var shader=Resources.Load<Shader>("ArtDirection/Prologue");
            if(!shader||!shader.isSupported){enabled=false;return;}
            menu=owner;chair=prop;pin=lightSource;strength=Mathf.Max(.01f,pin.intensity);
            view.transform.SetPositionAndRotation(new Vector3(-1.26f,2.43f,-5.21f),Quaternion.Euler(3.2f,7.3f,0));
            view.fieldOfView=39.5f;
            view.backgroundColor=new Color(.012f,.018f,.025f);
            view.clearFlags=CameraClearFlags.SolidColor;
            var metal=Paint(shader);
            velvet=Paint(shader,1);
            planks=Paint(shader,2);
            var upholstery=Paint(shader,3);
            var bulbs=Paint(shader,4);
            foreach(Transform child in transform)
            {
                if(child.name=="Stage Floor" || child.name=="Stage Lip")Coat(child,planks);
                else if(child.name=="Back Curtain" || child.name.StartsWith("Drape ") || child.name=="Valance")Coat(child,velvet);
                else if(child.name=="Footlight")Coat(child,bulbs);
                else if(child.name.StartsWith("SM_Prop_FlagLine")) child.gameObject.SetActive(false);
            }
            Coat(prop,upholstery);
            var set=new HallMesh();
            Proscenium(set);
            Lamp(set);
            Mount(transform,set.Finish("Show rig"),metal,Vector3.zero);
            SeatCatMask(prop);
            StyleMenu();
        }

        static void Coat(Transform root, Material paint)
        {
            foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var slots=renderer.sharedMaterials;
                for(int i=0;i<slots.Length;i++)slots[i]=paint;
                renderer.sharedMaterials=slots;
            }
        }

        void Proscenium(HallMesh set)
        {
            // A repeated enamel moulding with the same chamfered brass edges as the house PA.
            foreach(float x in new[]{.36f,6.26f})
            {
                const float z=5.96f;
                var p=new Vector3(x,.60f,z);
                set.Box(p+Y*3f,new Vector3(.42f,6f,.34f),upright,Iron);
                foreach(int s in new[]{-1,1})
                {
                    set.Box(p+Y*3+X*(.182f*s)-Z*.179f,new Vector3(.054f,6,.05f),upright,Edge);
                    set.Rod(p+X*(s*.117f)-Z*.204f,p+X*(s*.117f)-Z*.204f+Y*5.85f,.016f,Brass);
                }
                for(int j=0;j<4;j++)
                {
                    var joint=p+Y*(.27f+j*1.74f);
                    set.Box(joint,new Vector3(.535f,.21f,.465f),upright,Trim);
                    set.Box(joint+Y*.091f,new Vector3(.54f,.026f,.48f),upright,Brass);
                    set.Box(joint-Z*.245f,new Vector3(.114f,.114f,.027f),Quaternion.Euler(0,0,45),Brass);
                    set.Rod(joint-Z*.259f,joint-Z*.278f,.04f,Iron);
                }
                set.Box(p+Y*.13f,new Vector3(.74f,.26f,.70f),upright,Iron);
            }
            for(int k=0;k<3;k++)
            {
                Vector3 a=new(.36f,6.4f+.27f*k,5.5f-.13f*k),b=new(6.26f,6.33f,5.5f-.13f*k);
                Cable(set,a,b,1.21f+k*.28f,k==1?.016f:.041f,k==1?Brass:Iron);
            }
            // Recessed fascia and footlight sockets. The bulbs already belong to Start.
            for(int i=0;i<17;i++)
            {
                float x=-4.8f+.85f*i;
                var p=new Vector3(x,.345f,.229f);
                set.Box(p,new Vector3(.83f,.43f,.045f),upright,0x172628);
                set.Box(p-Z*.029f,new Vector3(.675f,.295f,.03f),upright,0x202125);
                set.Box(p-Z*.052f,new Vector3(.115f,.115f,.036f),Quaternion.Euler(0,0,45),Trim);
                set.Rod(p-Z*.076f,p-Z*.071f,.037f,0xE5A45C,8,.38f);
                set.Rod(new Vector3(x,.587f,.42f),new Vector3(x,.642f,.42f),.108f,Brass,10);
            }
            for(int i=0;i<2;i++)
                set.Box(new Vector3(2,.105f+i*.487f,.175f),new Vector3(15,.038f,.063f),upright,Brass);
        }

        static void Cable(HallMesh set,Vector3 a,Vector3 b,float sag,float r,int dye)
        {
            var last=a;
            for(int i=1;i<=18;i++)
            {
                float t=i/18f;
                var end=Vector3.Lerp(a,b,t)-Y*(4*sag*t*(1-t));
                set.Rod(last,end,r,dye,6);
                if(i%5==0)set.Rod(last,Vector3.Lerp(last,end,.21f),r*1.39f,Brass);
                last=end;
            }
        }

        void Lamp(HallMesh set)
        {
            var model=Resources.Load<GameObject>("Venue/HouseSpeaker");
            var paint=Resources.Load<Shader>("ArtDirection/Speaker");
            var lens=new Vector3(3.53f,4.18f,3.22f);
            var aim=Quaternion.LookRotation(new Vector3(-.49f,-.46f,-1));
            var axis=aim*Z;
            var origin=lens-axis*1.15f;
            if(model&&paint)
            {
                var g=Instantiate(model,origin,aim,transform);
                owned.Add(g);
                g.transform.localScale=Vector3.one*1.38f;
                var enamel=Paint(paint);
                enamel.mainTexture=Resources.Load<Texture2D>("Venue/SpeakerAlbedo");
                Coat(g.transform,enamel);
            }
            foreach(float side in new[]{-.72f,.72f})
            {
                var a=origin+axis*.55f+(aim*X)*side;
                set.Rod(a,a+Y*4,.044f,Iron);
                set.Rod(a+Y*.11f,a+Y*.20f,.077f,Brass);
                set.Rod(a-(aim*X)*.16f,a+(aim*X)*.16f,.124f,Brass,10);
                Cable(set,a+Y*.98f,a+Y*2f+X*2.65f,.65f,.043f,Iron);
            }
            set.Rod(lens-axis*.086f,lens,.156f,0x651716,12);
            set.Ball(lens,new Vector3(.19f,.19f,.16f),aim,0xFF4924,1);
            set.Ball(lens+axis*.066f,Vector3.one*.092f,aim,0xFFF6CE,1);
            var beam=Resources.Load<Shader>("ArtDirection/Followspot");
            if(!beam||!beam.isSupported)return;
            air=Paint(beam);
            var foot=seat-Z*.57f;
            var across=Vector3.Cross(foot-lens,Z).normalized;
            var cone=new Mesh{name="Followspot haze"};
            cone.vertices=new[]{lens-across*.09f,lens+across*.09f,foot-across*1.46f,foot+across*1.46f};
            // Interpolate the lateral distance in metres to avoid a visible diagonal across the haze.
            cone.uv=new[]{new Vector2(-.09f,0),new Vector2(.09f,0),new Vector2(-1.46f,1),new Vector2(1.46f,1)};
            cone.triangles=new[]{0,2,1,2,3,1};
            Mount(transform,cone,air,Vector3.zero);
            var halo=new Mesh{name="Indicator glass"};
            Vector3 center=lens-Z*.19f;
            halo.vertices=new[]{center-(X+Y)*.72f,center+(X-Y)*.72f,center+(-X+Y)*.72f,center+(X+Y)*.72f};
            halo.uv=new[]{new Vector2(-1,2),new Vector2(1,2),new Vector2(-1,4),new Vector2(1,4)};
            halo.triangles=cone.triangles;
            Mount(transform,halo,air,Vector3.zero);
        }

        static Texture CatAtlas()
        {
            // Stage0 of the current Cat and the title prop share the Atelier UVs.
            // Read the original atlas, without instantiating a player or staining its material.
            var catalog=CharacterArt.PlayerAppearanceCatalog.Current;
            if(!catalog || catalog.models==null)return null;
            var actor=System.Array.Find(catalog.models,m=>m.prefab && m.prefab.name=="Cat").prefab;
            if(!actor)return null;
            var player=actor.GetComponent<CurtainCall.Player.HumanoidModel>();
            if(!player||!player.Original)return null;
            var costume=player.Original.sharedMaterial;
            return costume && costume.HasProperty("_BaseMap") ? costume.GetTexture("_BaseMap") : null;
        }

        void SeatCatMask(Transform prop)
        {
            var model=Resources.Load<GameObject>("Venue/AtelierCatMask");
            var shader=Resources.Load<Shader>("ArtDirection/Porcelain");
            if(!model||!shader||!shader.isSupported)return;
            var atlas=CatAtlas();
            if(!atlas)return;
            porcelain=Paint(shader);
            porcelain.mainTexture=atlas;
            var face=Instantiate(model,prop.position+new Vector3(-.054f,.924f,-.15f),Quaternion.Euler(10,19,-8));
            face.transform.localScale*=1.32f;
            face.transform.SetParent(prop,true);
            owned.Add(face);
            Coat(face.transform,porcelain);
            foreach(var renderer in face.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.gameObject.layer=2;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false;
            }
        }


        void StyleMenu()
        {
            shade=menu.transform.Find("BackgroundShade")?.GetComponent<Image>();
            var main=(RectTransform)menu.mainPage.transform;
            main.anchoredPosition+=Vector2.up*23;
            foreach(var button in main.GetComponentsInChildren<Button>(true))
            {
                var colors=button.colors;
                colors.normalColor=new Color(.125f,.10f,.102f,0);
                colors.highlightedColor=new Color(.49f,.20f,.12f,.50f);
                colors.selectedColor=new Color(.32f,.12f,.11f,.61f);
                colors.pressedColor=new Color(.53f,.29f,.13f,.81f);
                colors.fadeDuration=.12f;
                button.colors=colors;
                var label=button.GetComponentInChildren<TMPro.TMP_Text>();
                if(label)label.characterSpacing=2;
            }
            // A theatre programme rule. All ornaments ignore raycasts and have no selectable state.
            void Gilt(float x,float y,float w,float h,float angle,float alpha)
            {
                var r=(RectTransform)new GameObject("Programme inlay",typeof(RectTransform),typeof(Image)).transform;
                r.SetParent(main,false);
                r.anchorMin=r.anchorMax=new Vector2(.5f,1);
                r.anchoredPosition=new Vector2(x,y);r.sizeDelta=new Vector2(w,h);
                r.localRotation=Quaternion.Euler(0,0,angle);
                var image=r.GetComponent<Image>();image.raycastTarget=false;
                image.color=new Color(.91f,.712f,.414f,alpha);
                owned.Add(r.gameObject);
            }
            foreach(float y in new[]{19f,-208f,-435f})
            {
                Gilt(0,y,8,8,45,.9f);
                foreach(int s in new[]{-1,1})
                {
                    Gilt(s*16,y,4,4,45,.66f);
                    Gilt(s*95,y,140,1.2f,0,.58f);
                    Gilt(s*171,y,4,4,45,.8f);
                }
            }
        }

        void LateUpdate()
        {
            if(!chair||!menu||!pin)return;
            var level=pin.intensity/strength;
            planks.SetVector(SeatId,chair.position);
            planks.SetFloat(PinId,level);
            if(air)air.SetFloat(PinId,level);
            if(porcelain)porcelain.SetFloat(PinId,level);
            if(shade)shade.color=new Color(.012f,.019f,.027f,menu.Current==StartMenu.Page.Main?.043f:.63f);
        }
        void OnDestroy()
        {
            foreach(var item in owned)if(item)Destroy(item);
        }
    }
}
