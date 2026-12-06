using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CurtainCall.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CurtainCall.CharacterArt.Editor
{
    public static class PerformerPrefabBuilder
    {
        const string Raw = "Assets/_ThirdParty/CharacterArt/ModularPerformers/Game/";
        public const string Prefabs = "Assets/Resources/Prefabs/Characters/Players/";
        public static readonly string[] Bodies = { "Starling", "Wanderer2", "Page", "Wanderer" };
        static readonly string[] Names = { "노랑 단원", "초록 단원", "파랑 단원", "분홍 단원" };

        [MenuItem("CurtainCall/Characters/Build modular performer prefabs")]
        public static void Build()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<PlayerAppearanceCatalog>("Assets/Resources/Settings/PlayerAppearanceCatalog.asset");
            var controller = PerformerJumpClips.For(catalog.models[0].prefab.GetComponent<HumanoidModel>().Animator.runtimeAnimatorController, Raw);
            var narrowIdle = BuildNarrowIdle((AnimatorOverrideController)controller);
            var options = catalog.models.ToList();
            var built = new GameObject[4];
            for (int i = 0; i < Bodies.Length; i++)
            {
                var body = (PerformerBody)i;
                built[i] = BuildBody(i, body is PerformerBody.Moss or PerformerBody.Rose ? narrowIdle : controller);
                int index = options.FindIndex(x => x.prefab == built[i]);
                var option = new PlayerAppearanceCatalog.ModelOption {name = Names[i], prefab = built[i], outfitPrefabs = Array.Empty<GameObject>()};
                if (index < 0) { index = options.Count; options.Add(option); } else options[index] = option;
                catalog.defaults[i].model = index;
            }
            catalog.models = options.ToArray();
            EditorUtility.SetDirty(catalog);
            string path = Prefabs+"Player.prefab";
            using (var edit = new PrefabUtility.EditPrefabContentsScope(path))
            {
                var so = new SerializedObject(edit.prefabContentsRoot.GetComponent<PlayerModelSlot>());
                so.FindProperty("modelPrefab").objectReferenceValue = built[0];
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.SaveAssets();
        }

        public static AnimatorOverrideController BuildNarrowIdle(AnimatorOverrideController shared)
        {
            // Preserve the shoulder's breathing and asymmetry across the entire idle loop.
            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            shared.GetOverrides(overrides);
            int index = overrides.FindIndex(pair => pair.Key.name == "Idle");
            var source = overrides[index].Value ?? overrides[index].Key;
            const string clipPath = Raw + "PerformerNarrowIdle.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (!clip)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, clipPath);
            }
            EditorUtility.CopySerialized(source, clip);
            clip.name = "PerformerNarrowIdle";
            foreach (var binding in AnimationUtility.GetCurveBindings(source))
            {
                if (binding.propertyName is not ("Left Arm Down-Up" or "Right Arm Down-Up")) continue;
                var curve = AnimationUtility.GetEditorCurve(source, binding);
                var keys = curve.keys;
                for (int k = 0; k < keys.Length; k++) keys[k].value -= .075f;
                curve.keys = keys;
                AnimationUtility.SetEditorCurve(clip, binding, curve);
            }
            const string path = Raw + "PerformerNarrowIdle.overrideController";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(path);
            if (!controller)
            {
                controller = new AnimatorOverrideController(shared.runtimeAnimatorController);
                AssetDatabase.CreateAsset(controller, path);
            }
            controller.runtimeAnimatorController = shared.runtimeAnimatorController;
            overrides[index] = new KeyValuePair<AnimationClip, AnimationClip>(overrides[index].Key, clip);
            controller.ApplyOverrides(overrides);
            EditorUtility.SetDirty(clip);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        static GameObject BuildBody(int id, RuntimeAnimatorController controller)
        {
            string name = Bodies[id], path = Raw+name+".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (!importer.isReadable || importer.meshCompression != ModelImporterMeshCompression.Off || importer.importAnimation)
            {
                importer.isReadable = true;
                importer.importAnimation = false;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.SaveAndReimport();
            }
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            go.name = name;
            try
            {
                var all = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r => r.name);
                var bones = go.GetComponentsInChildren<Transform>(true).Where(t => !t.GetComponent<Renderer>()).ToArray();
                var pelvis = bones.First(b => b.name == "pelvis");
                var root = pelvis.parent;
                if (!go.TryGetComponent<Animator>(out var animator)) animator = go.AddComponent<Animator>();
                animator.avatar = AvatarFor(go, name, bones);
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                var h = go.AddComponent<HumanoidModel>();
                h.Animator = animator; h.CrawlHeightOffset = -.05f;h.PlayerTintMaterialSlots = new[]{-1};
                var a = go.AddComponent<PerformerWardrobe>();
                a.body = (PerformerBody)id;a.mask=(PerformerMask)(id+1);a.model=h;a.skeleton=bones;
                foreach (var skin in all.Values)
                {
                    skin.rootBone=root; skin.updateWhenOffscreen=false;
                    skin.localBounds = new Bounds(root.InverseTransformPoint(go.transform.position+Vector3.up*.95f),
                        new Vector3(3,3,3)/Mathf.Max(.0001f,Mathf.Abs(root.lossyScale.x)));
                    skin.sharedMaterials=skin.sharedMaterials.Select(m=>MaterialFor(m.name)).ToArray();
                }
                SkinnedMeshRenderer Skin(string key) => all[key];
                h.Original=Skin("Stage0");h.Bodies=Enumerable.Range(1,4).Select(i=>Skin("Stage"+i)).ToArray();
                foreach(var s in h.Bodies.Append(h.Original)){s.forceRenderingOff=true;s.enabled=s==h.Original;}
                a.torso=Skin("Torso");
                a.humanHead=Skin("HumanHead");a.humanHead.enabled=false;
                a.masks=Enumerable.Range(0,4).Select(i=>(Renderer)Skin("Mask"+i)).ToArray();
                a.tails=id==3?Enumerable.Range(0,4).Select(i=>(Renderer)Skin("Tail"+i)).ToArray():Array.Empty<Renderer>();
                for(int i=0;i<4;i++){a.masks[i].enabled=i==id;if(id==3)a.tails[i].enabled=i==id;}
                a.sleeves=Enumerable.Range(0,4).Select(i=>Skin("Upper"+i)).ToArray();
                a.ends=Enumerable.Range(0,4).Select(i=>Skin("End"+i)).ToArray();
                a.midEnds=Enumerable.Range(0,4).Select(i=>Skin("MidEnd"+i)).ToArray();
                foreach(var s in a.sleeves.Concat(a.ends).Concat(a.midEnds))s.enabled=false;
                a.grafts=new PerformerWardrobe.Skin[32];a.loose=new PerformerWardrobe.Skin[32];
                a.segments=new SkinnedMeshRenderer[4];h.Limbs=new SkinnedMeshRenderer[4];
                for(int limb=0;limb<4;limb++)for(int depth=0;depth<2;depth++)for(int donor=0;donor<4;donor++)
                {
                    string key=$"{limb}_{depth}_{donor}";
                    var skin=Skin("Graft"+key);var dropped=Skin("Loose"+key);
                    PerformerWardrobe.Skin Data(SkinnedMeshRenderer s)=> new() { mesh=s.sharedMesh,materials=s.sharedMaterials,bones=s.bones.Select(b=>Array.IndexOf(bones,b)).ToArray() };
                    int slot=(limb*2+depth)*4+donor;
                    a.grafts[slot]=Data(skin);a.loose[slot]=Data(dropped);
                    if(a.grafts[slot].bones.Contains(-1)||a.loose[slot].bones.Contains(-1))throw new InvalidOperationException("Missing skin bone "+key);
                    if(depth==0&&donor==id){a.segments[limb]=skin;h.Limbs[limb]=dropped;dropped.enabled=false;}
                    else {Object.DestroyImmediate(skin.gameObject);Object.DestroyImmediate(dropped.gameObject);}
                }
                a.InitialiseDonors();
                var box=go.AddComponent<BoxCollider>();box.enabled=false;
                go.transform.localScale*=HeightScale((PerformerBody)id);
                return PrefabUtility.SaveAsPrefabAsset(go,Prefabs+name+".prefab");
            }
            finally{Object.DestroyImmediate(go);}
        }

        public static float HeightScale(PerformerBody body) => body switch
        {
            PerformerBody.Moss => .975f,
            PerformerBody.Blue => 1.012f,
            PerformerBody.Rose => .953f,
            _ => 1f
        };

        static Material MaterialFor(string input)
        {
            string key=input.Replace("CC_","");string path=Raw+key+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(m){SetPalette(m,key);return m;}
            var shader=Shader.Find("CurtainCall/Characters/Modular cloth");
            if(!shader)throw new InvalidOperationException("Missing performer shader");
            m=new Material(shader);
            var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(Raw+key+".png");
            if(tex)m.SetTexture("_BaseMap",tex);
            else if(key=="Lining"||key=="Stitch")m.SetColor("_ClothColor",key=="Stitch"?new Color(.35f,.225f,.15f):new Color(.30f,.13f,.085f));
            else throw new InvalidOperationException("Missing atlas "+input);
            SetPalette(m,key);
            AssetDatabase.CreateAsset(m,path);
            return m;
        }

        static void SetPalette(Material material,string key)
        {
            int i=Array.IndexOf(Bodies,key);
            material.SetFloat("_Cull", (float)(i >= 0 ? UnityEngine.Rendering.CullMode.Back : UnityEngine.Rendering.CullMode.Off));
            var hues=new[]{new Vector4(38,10,.29f,.946f),new Vector4(49,11,.31f,1.003f),
                new Vector4(268,37,.065f,1.016f),new Vector4(12,11,.215f,1.025f)};
            if(i>=0)material.SetVector("_Vest",hues[i]);
            else
            {
                i=Array.IndexOf(new[]{"Bunny","Bear","Monkey","Pup"},key);
                if(i>=0)
                {
                    var zone=AssetDatabase.LoadAssetAtPath<Texture2D>(Raw+key+"-stain-zone.png");
                    if(!zone)throw new InvalidOperationException("Missing mask stain atlas "+key);
                    material.SetTexture("_MaskWoundZone",zone);
                    material.SetFloat("_MaskSurface",1);
                }
            }
            if(i>=0)material.SetFloat("_NativeOutfit",new[]{2,3,1,0}[i]);
            EditorUtility.SetDirty(material);
        }

        static Avatar AvatarFor(GameObject go,string id,Transform[] bones)
        {
            var map=new Dictionary<string,string>{{"Hips","pelvis"},{"Spine","spine_01"},{"Chest","spine_02"},{"UpperChest","spine_03"},{"Neck","neck_01"},{"Head","Head"}};
            foreach(bool left in new[]{true,false})
            {
                string side=left?"Left":"Right",s=left?"_l":"_r";
                foreach(var pair in new[]{("Shoulder","clavicle"),("UpperArm","upperarm"),("LowerArm","lowerarm"),("Hand","hand"),("UpperLeg","thigh"),("LowerLeg","calf"),("Foot","foot"),("Toes","ball")})map[side+pair.Item1]=pair.Item2+s;
            }
            var rotations=bones.Select(b=>b.localRotation).ToArray();
            try
            {
                foreach(bool left in new[]{true,false})
                {
                    string s=left?"_l":"_r";Vector3 axis=left?Vector3.left:Vector3.right;
                    var a=bones.First(t=>t.name=="upperarm"+s);var b=bones.First(t=>t.name=="lowerarm"+s);var c=bones.First(t=>t.name=="hand"+s);
                    a.rotation=Quaternion.FromToRotation(b.position-a.position,axis)*a.rotation;
                    b.rotation=Quaternion.FromToRotation(c.position-b.position,axis)*b.rotation;
                }
                var hd=new HumanDescription{human=map.Select(k=>new HumanBone{humanName=k.Key,boneName=k.Value,limit=new HumanLimit{useDefaultValues=true}}).ToArray(),
                    skeleton=bones.Select(t=>new SkeletonBone{name=t.name,position=t.localPosition,rotation=t.localRotation,scale=t.localScale}).ToArray(),upperArmTwist=.5f,lowerArmTwist=.5f,upperLegTwist=.5f,lowerLegTwist=.5f,armStretch=.05f,legStretch=.05f};
                var avatar=AvatarBuilder.BuildHumanAvatar(go,hd);
                if(!avatar||!avatar.isHuman||!avatar.isValid)throw new InvalidOperationException("Invalid avatar "+id);
                avatar.name=id+" Avatar";
                var path=Raw+id+"-avatar.asset";var old=AssetDatabase.LoadAssetAtPath<Avatar>(path);
                if(old){EditorUtility.CopySerialized(avatar,old);Object.DestroyImmediate(avatar);EditorUtility.SetDirty(old);return old;}
                AssetDatabase.CreateAsset(avatar,path);return avatar;
            }
            finally{for(int i=0;i<bones.Length;i++)bones[i].localRotation=rotations[i];}
        }
    }
}

