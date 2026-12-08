using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CurtainCall.Player;
using CurtainCall.Settings;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CurtainCall.CharacterArt.Editor
{
    public static class FixedPerformerBuilder
    {
        internal const string Menu = "CurtainCall/Characters/Fixed performers/";
        internal const string Output = "Assets/_ThirdParty/CharacterArt/FixedPerformers";
        public const string Candidates = Output+"/Candidates";
        const string CatalogPath = "Assets/Resources/Settings/PlayerAppearanceCatalog.asset";
        internal static string Prefab(string folder, string name) => folder + "/" + name + ".prefab";
        static string ModelPath(string name) => FixedPerformerImport.Game + name + ".fbx";
        internal static readonly string[] Labels = { "펭귄", "물개", "고양이", "원숭이" };
        const string Lining = "CutLining";

        [MenuItem(Menu + "Install production outlines on four candidates")]
        public static void InstallOutlines()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Install performer outlines in Edit Mode.");
            var paths = FixedPerformerImport.Names.Select(name => Prefab(Candidates, name)).ToArray();
            foreach (string path in paths)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!asset || !asset.TryGetComponent<PerformerWardrobe>(out var wardrobe) || !wardrobe.fixedCostume)
                    throw new InvalidOperationException("Expected a fixed performer at " + path);
            }
            int changed = 0;
            foreach (string path in paths)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (root.TryGetComponent<FixedPerformerOutline>(out var outline) && outline.enabled) continue;
                    if (outline) outline.enabled = true;
                    else root.AddComponent<FixedPerformerOutline>();
                    if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new IOException("Failed to save " + path);
                    changed++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            SceneView.RepaintAll();
            Debug.Log($"Fixed performer outlines installed on {paths.Length} candidates ({changed} changed).");
        }

        [MenuItem(Menu + "1. Inspect imported models")]
        public static string Inspect()
        {
            var rows = new List<string>();
            foreach (var name in FixedPerformerImport.Names)
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(name));
                if (!source) throw new InvalidOperationException("Missing " + ModelPath(name));
                var animator = source.GetComponent<Animator>();
                if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman)
                    throw new InvalidOperationException(name + ": invalid Humanoid Avatar");
                var skins = Skins(source);
                var expected = new List<string> { "Torso" };
                expected.AddRange(Enumerable.Range(0,5).Select(i => "Stage"+i));
                foreach (string part in new[]{"Upper","Lower","End","MidEnd","Loose","Tip"})
                    expected.AddRange(Enumerable.Range(0,4).Select(i => part+i));
                if (skins.Count != expected.Count) throw new InvalidOperationException(name + ": expected 30 skinned meshes, found " + skins.Count);
                foreach (string key in expected)
                {
                    var skin = skins[key];
                    var mesh = skin.sharedMesh;
                    string label = name + "/" + key;
                    if (!mesh || !mesh.isReadable || mesh.vertexCount == 0 || mesh.boneWeights.Length != mesh.vertexCount ||
                        mesh.bindposes.Length != skin.bones.Length || skin.bones.Any(t => !t) ||
                        mesh.subMeshCount != skin.sharedMaterials.Length) throw new InvalidOperationException(label + ": incomplete skin");
                    for (int i = 0; i < 6; i++)
                    {
                        var uv = new List<Vector4>();
                        mesh.GetUVs(i,uv);
                        if (uv.Count != mesh.vertexCount || uv.Any(v => !float.IsFinite(v.sqrMagnitude)))
                            throw new InvalidOperationException(label + ": invalid UV" + i);
                    }
                    var materials = skin.sharedMaterials;
                    foreach (var m in materials)
                        if (!m || (m.name != Lining && !Texture(m.name)))
                            throw new InvalidOperationException(label + ": missing original JPG for " + (m ? m.name : "(null)"));
                    int caps = materials.Count(m => m.name == Lining);
                    if ((key.StartsWith("Upper") || key.StartsWith("Lower") || key=="Torso") && caps != 0 ||
                        (key.StartsWith("Loose") || key.StartsWith("Tip")) && (caps != 1 || materials.Length < 2) ||
                        (key.StartsWith("End") || key.StartsWith("MidEnd")) && (caps != 1 || materials.Length != 1))
                        throw new InvalidOperationException(label + ": invalid CutLining assignment");
                }
                rows.Add($"{name}: {skins.Count} skins, {animator.avatar.name}");
            }
            string report = string.Join("\n",rows);
            Debug.Log(report);
            return report;
        }

        static Dictionary<string,SkinnedMeshRenderer> Skins(GameObject root) =>
            root.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r => r.name);
        static Texture2D Texture(string stem)
        {
            const string textures = FixedPerformerImport.Game + "Textures/";
            var faceted = AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "Faceted/" + stem + ".png");
            return faceted ? faceted : AssetDatabase.LoadAssetAtPath<Texture2D>(textures + stem + ".jpg");
        }

        [MenuItem(Menu + "2. Build candidates and review gallery")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Build in Edit Mode");
            foreach (string name in FixedPerformerImport.Names)
                AssetDatabase.ImportAsset(ModelPath(name),ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            Inspect();
            var names = FixedPerformerImport.Names;
            var sources = names.Select(n => AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(n))).ToArray();
            var exemplar = AssetDatabase.LoadAssetAtPath<GameObject>(PerformerPrefabBuilder.Prefabs+"Starling.prefab").GetComponent<HumanoidModel>();
            var controller = exemplar.Animator.runtimeAnimatorController;
            if (!controller) throw new InvalidOperationException("Missing performer controller");
            controller = FixedPerformerMotions.Build(controller);
            if (!controller) throw new InvalidOperationException("Missing fixed performer motion override");
            const string folder = Candidates;
            var materialNames = sources.SelectMany(s => Skins(s).Values).SelectMany(r => r.sharedMaterials)
                .Select(m => m.name).Distinct().ToArray();
            var outputs = materialNames.Select(n => folder+"/"+n+".mat")
                .Concat(names.Select(n => Prefab(folder,n)))
                .Concat(names.Select(n => folder+"/"+n+" Meshes.asset"))
                .Append(folder+"/Fixed Performer Gallery.unity").ToArray();
            bool existing = AssetDatabase.IsValidFolder(folder);
            string backup = Directory.CreateDirectory("Library/FixedPerformerBuild-"+Guid.NewGuid().ToString("N")).FullName;
            foreach (string file in outputs.Where(File.Exists))
                File.Copy(file,Path.Combine(backup,Path.GetFileName(file)));
            if (!existing) AssetDatabase.CreateFolder(Output,"Candidates");
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var shader = Shader.Find("CurtainCall/Characters/Modular cloth");
                if (!shader) throw new InvalidOperationException("Missing Modular cloth shader");
                var materials = new Dictionary<string,Material>();
                foreach (var key in materialNames)
                {
                    string path = folder+"/"+key+".mat";
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (!mat) { mat = new Material(shader) { name = key }; AssetDatabase.CreateAsset(mat,path); }
                    mat.shader = shader;
                    mat.SetFloat("_FixedToon",1f);
                    mat.SetFloat("_SectionLayers",key == Lining ? 1f : 0f);
                    if (key == Lining) mat.SetColor("_ClothColor",new Color(.38f,.28f,.23f));
                    else mat.SetTexture("_BaseMap",Texture(key));
                    EditorUtility.SetDirty(mat);
                    AssetDatabase.SaveAssetIfDirty(mat);
                    materials.Add(key,mat);
                }
                var donors = sources.Select(Skins).ToArray();
                for (int id = 0; id < names.Length; id++)
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(sources[id],scene);
                    PrefabUtility.UnpackPrefabInstance(go,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                    go.name = names[id];
                    try { BuildBody(go,id,donors,materials,controller,folder); }
                    finally { Object.DestroyImmediate(go); }
                }
                Debug.Log(FixedPerformerReview.Verify(folder));
                FixedPerformerReview.CreateGallery(folder);
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab(folder,names[0]));
                Debug.Log("Fixed performer candidates: " + folder);
            }
            catch
            {
                foreach (string file in outputs)
                {
                    string saved = Path.Combine(backup,Path.GetFileName(file));
                    if (File.Exists(saved))
                    {
                        File.Copy(saved,file,true);
                        AssetDatabase.ImportAsset(file,ImportAssetOptions.ForceUpdate);
                    }
                    else if (File.Exists(file)) AssetDatabase.DeleteAsset(file);
                }
                if (!existing && !Directory.EnumerateFileSystemEntries(folder).Any()) AssetDatabase.DeleteAsset(folder);
                throw;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); Directory.Delete(backup,true); }
        }

        static void BuildBody(GameObject go, int id, Dictionary<string,SkinnedMeshRenderer>[] donors,
            Dictionary<string,Material> materials, RuntimeAnimatorController controller, string folder)
        {
            var all = Skins(go);
            var animator = go.GetComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            var model = go.AddComponent<HumanoidModel>();
            var w = go.AddComponent<PerformerWardrobe>();
            model.Animator = animator;
            model.PlayerTintMaterialSlots = new[]{-1};
            model.CrawlHeightOffset = -.05f;
            w.body = (PerformerBody)id;
            w.fixedCostume = true;
            w.model = model;
            w.mask = PerformerMask.Bare;
            // Wear() may toggle this hidden renderer. The modeled mask is part of Torso.
            w.humanHead = all["Tip0"];
            w.humanHead.forceRenderingOff = true;
            w.masks = w.tails = Array.Empty<Renderer>();
            w.torso = all["Torso"];
            var root = animator.GetBoneTransform(HumanBodyBones.Hips);
            var allBones = all.Values.SelectMany(r => r.bones).Distinct().ToArray();
            while (root && allBones.Any(t => !t.IsChildOf(root))) root = root.parent;
            if (!root) throw new InvalidOperationException(go.name+": no common skeleton root");
            w.skeleton = root.GetComponentsInChildren<Transform>(true).Where(t => !t.GetComponent<Renderer>()).ToArray();
            foreach (var skin in all.Values)
            {
                skin.gameObject.SetActive(true);
                skin.rootBone = root;
                skin.sharedMaterials = skin.sharedMaterials.Select(m => materials[m.name]).ToArray();
                skin.enabled = skin == w.torso;
            }
            w.humanHead.gameObject.SetActive(false);
            SkinnedMeshRenderer[] Parts(string prefix) => Enumerable.Range(0,4).Select(i => all[prefix+i]).ToArray();
            model.Original = all["Stage0"];
            model.Bodies = Enumerable.Range(1,4).Select(i => all["Stage"+i]).ToArray();
            model.Limbs = Parts("Loose");
            w.sleeves = Parts("Upper");
            w.segments = Parts("Lower");
            w.ends = Parts("End");
            w.midEnds = Parts("MidEnd");
            w.grafts = new PerformerWardrobe.Skin[32];
            w.loose = new PerformerWardrobe.Skin[32];
            foreach (var stage in model.Bodies.Append(model.Original)) stage.forceRenderingOff = true;
            // HumanoidModel uses Stage0's submesh count to iterate every skin's tint slots.
            // One hidden physics submesh also works for performers whose limbs have fewer materials.
            var proxy = Object.Instantiate(model.Original.sharedMesh);
            var tris = proxy.triangles;
            proxy.subMeshCount = 1;
            proxy.SetTriangles(tris,0);
            proxy.name = "Stage0 physics";
            string meshes = folder+"/"+go.name+" Meshes.asset";
            var existingMeshes = File.Exists(meshes) ? AssetDatabase.LoadAllAssetsAtPath(meshes).OfType<Mesh>().ToDictionary(m => m.name) :
                new Dictionary<string,Mesh>();
            var previousProxy = AssetDatabase.LoadAssetAtPath<Mesh>(meshes);
            if (previousProxy) proxy.name = previousProxy.name;
            var liveSkins = Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>()
                .Where(r => r.gameObject.scene.IsValid() && !EditorUtility.IsPersistent(r) && r.sharedMesh)
                .ToLookup(r => r.sharedMesh);
            Mesh UpdateMesh(Mesh fresh)
            {
                if (!existingMeshes.TryGetValue(fresh.name,out var previous)) return fresh;
                try { ReplaceLoadedMesh(previous, fresh, liveSkins[previous]); }
                finally { Object.DestroyImmediate(fresh); }
                EditorUtility.SetDirty(previous);
                return previous;
            }
            proxy = UpdateMesh(proxy);
            if (!EditorUtility.IsPersistent(proxy)) AssetDatabase.CreateAsset(proxy,meshes);
            model.Original.sharedMesh = proxy;
            model.Original.sharedMaterials = new[]{model.Original.sharedMaterial};
            model.Original.enabled = false;
            var palette = Enumerable.Range(0,w.skeleton.Length).ToArray();
            PerformerWardrobe.Skin Data(Mesh mesh, Material[] slots)
            {
                mesh = UpdateMesh(mesh);
                if (!EditorUtility.IsPersistent(mesh)) AssetDatabase.AddObjectToAsset(mesh,proxy);
                return new PerformerWardrobe.Skin { mesh=mesh, materials=slots, bones=palette };
            }
            for (int limb = 0; limb < 4; limb++)
            {
                var target = w.segments[limb];
                var dropped = model.Limbs[limb];
                // Skin.Bind swaps data only. Both renderers need the same local space for every donor.
                dropped.transform.SetParent(target.transform.parent,false);
                dropped.transform.SetLocalPositionAndRotation(target.transform.localPosition,target.transform.localRotation);
                dropped.transform.localScale = target.transform.localScale;
                for (int depth = 0; depth < 2; depth++)
                    for (int donor = 0; donor < 4; donor++)
                    {
                        var source = donors[donor][(depth == 0 ? "Loose" : "Tip")+limb];
                        var slots = source.sharedMaterials;
                        int cap = Array.FindIndex(slots,m => m.name == Lining);
                        var surface = slots.Where((_,i) => i != cap).Select(m => materials[m.name]).ToArray();
                        var capped = surface.Append(materials[Lining]).ToArray();
                        string label = $"{go.name}-{FixedPerformerImport.Names[donor]}-{limb}-{depth}";
                        var pair = FixedPerformerGraft.Build(label,source,depth==0 ? w.ends[limb] : w.midEnds[limb],
                            target.transform,w.skeleton,donor==id,cap);
                        int index = (limb*2+depth)*4+donor;
                        w.grafts[index] = Data(pair.attached,donor==id ? surface : capped);
                        w.loose[index] = Data(pair.loose,capped);
                    }
                int own = limb*8+id;
                w.grafts[own].Bind(target,w.skeleton);
                w.loose[own].Bind(dropped,w.skeleton);
                target.enabled = true;
            }
            w.InitialiseDonors();
            ConfigureFingers(go,animator,model.Original);
            go.AddComponent<FixedPerformerOutline>();
            var bounds = new Bounds();
            bool first = true;
            foreach (var vertex in proxy.vertices)
            {
                var p = model.Original.transform.TransformPoint(vertex);
                if (first) { bounds = new Bounds(p,Vector3.zero); first = false; } else bounds.Encapsulate(p);
            }
            // Each renderer now uses a common rootBone, including disable/rebind transitions.
            var local = new Bounds(root.InverseTransformPoint(bounds.center),Vector3.zero);
            foreach (int x in new[]{-1,1}) foreach (int y in new[]{-1,1}) foreach (int z in new[]{-1,1})
                local.Encapsulate(root.InverseTransformPoint(bounds.center+Vector3.Scale(bounds.extents,new Vector3(x,y,z))));
            local.Expand(local.size.magnitude * .35f);
            foreach (var skin in all.Values) skin.localBounds = local;
            go.AddComponent<BoxCollider>().enabled = false;
            float scale = GameSettings.Base.Character.ModelHeight / bounds.size.y;
            go.transform.localScale *= scale;
            go.transform.position -= new Vector3(bounds.center.x,bounds.min.y,bounds.center.z)*scale;
            NormalizeBakeRenderers(model);
            EditorUtility.SetDirty(proxy);
            AssetDatabase.SaveAssetIfDirty(proxy);
            if (!PrefabUtility.SaveAsPrefabAsset(go,Prefab(folder,go.name)))
                throw new InvalidOperationException("Could not save " + go.name);
        }

        // A gallery or preview may still have skinning buffers for the previous topology.
        // Release the renderer binding while the same persistent Mesh is rebuilt.
        internal static void ReplaceLoadedMesh(Mesh target, Mesh source, IEnumerable<SkinnedMeshRenderer> users)
        {
            var live = users.Where(r => r && r.sharedMesh == target)
                .Select(r => (skin: r, enabled: r.enabled, bounds: r.localBounds)).ToArray();
            try
            {
                foreach (var user in live)
                {
                    user.skin.enabled = false;
                    user.skin.sharedMesh = null;
                }
                ReplaceMeshData(target, source);
                target.MarkModified();
            }
            finally
            {
                foreach (var user in live)
                {
                    if (!user.skin) continue;
                    user.skin.sharedMesh = target;
                    user.skin.localBounds = user.bounds;
                    user.skin.enabled = user.enabled;
                }
            }
        }

        // Keep the subasset fileID and rebuild native geometry through Mesh APIs.
        static void ReplaceMeshData(Mesh target, Mesh source)
        {
            using var read = Mesh.AcquireReadOnlyMeshData(source);
            var data = read[0];
            target.ClearBlendShapes();
            target.Clear(false);
            target.SetVertexBufferParams(data.vertexCount, source.GetVertexAttributes());
            for (int stream = 0; stream < data.vertexBufferCount; stream++)
            {
                var bytes = data.GetVertexData<byte>(stream);
                target.SetVertexBufferData(bytes, 0, 0, bytes.Length, stream);
            }
            if (source.indexFormat == IndexFormat.UInt16)
            {
                var indices = data.GetIndexData<ushort>();
                target.SetIndexBufferParams(indices.Length, source.indexFormat);
                target.SetIndexBufferData(indices, 0, 0, indices.Length);
            }
            else
            {
                var indices = data.GetIndexData<uint>();
                target.SetIndexBufferParams(indices.Length, source.indexFormat);
                target.SetIndexBufferData(indices, 0, 0, indices.Length);
            }
            target.subMeshCount = data.subMeshCount;
            for (int i = 0; i < data.subMeshCount; i++)
                target.SetSubMesh(i, data.GetSubMesh(i), MeshUpdateFlags.DontRecalculateBounds);
            target.bindposes = source.bindposes;
            target.SetBoneWeights(source.GetBonesPerVertex(), source.GetAllBoneWeights());
            for (int shape = 0; shape < source.blendShapeCount; shape++)
            {
                var positions = new Vector3[data.vertexCount];
                var normals = new Vector3[data.vertexCount];
                var tangents = new Vector3[data.vertexCount];
                for (int frame = 0; frame < source.GetBlendShapeFrameCount(shape); frame++)
                {
                    source.GetBlendShapeFrameVertices(shape, frame, positions, normals, tangents);
                    target.AddBlendShapeFrame(source.GetBlendShapeName(shape), source.GetBlendShapeFrameWeight(shape, frame),
                        positions, normals, tangents);
                }
            }
            target.bounds = source.bounds;
        }

        static void ConfigureFingers(GameObject go, Animator animator, SkinnedMeshRenderer source)
        {
            var bones=source.bones;
            var bind=source.sharedMesh.bindposes;
            var world=new Dictionary<Transform,Matrix4x4>();
            for(int i=0;i<bones.Length;i++)world[bones[i]]=source.localToWorldMatrix*bind[i].inverse;
            Vector3 Position(Transform t) => world[t].GetColumn(3);
            Vector3 Human(HumanBodyBones id) => Position(animator.GetBoneTransform(id));
            var up=(Human(HumanBodyBones.Head)-Human(HumanBodyBones.Hips)).normalized;
            var left=(Human(HumanBodyBones.LeftUpperArm)-Human(HumanBodyBones.RightUpperArm)).normalized;
            var forward=Vector3.Cross(up,left).normalized;
            if(Vector3.Dot(forward,Human(HumanBodyBones.LeftToes)-Human(HumanBodyBones.LeftFoot))<0)forward=-forward;
            var result=new List<PerformerFingerRig.Joint>(30);
            foreach(string side in new[]{"Left","Right"})
                foreach(string digit in new[]{"Thumb","Index","Middle","Ring","Little"})
                {
                    var chain=new[]{"Proximal","Intermediate","Distal"}
                        .Select(level=>animator.GetBoneTransform((HumanBodyBones)Enum.Parse(typeof(HumanBodyBones),side+digit+level))).ToArray();
                    var toward=digit=="Thumb" ? forward*.72f + up*.15f + left*(side=="Left" ? -.75f : .75f) : forward;
                    for(int i=0;i<chain.Length;i++)
                    {
                        var bone=chain[i];
                        var direction=i==2 ? Position(bone)-Position(chain[i-1]) : Position(chain[i+1])-Position(bone);
                        var desired=Quaternion.Inverse(world[bone].rotation)*Vector3.Cross(direction,toward).normalized;
                        // Blender aligned bone roll with the palmar flexion target.
                        // FBX axis conversion permutes the local basis axes.
                        var axis=new[]{Vector3.right,Vector3.up,Vector3.forward}
                            .OrderByDescending(a=>Mathf.Abs(Vector3.Dot(a,desired))).First();
                        var localBind=world[bone.parent].inverse*world[bone];
                        result.Add(new PerformerFingerRig.Joint {bone=bone,open=localBind.rotation,
                            bindPosition=localBind.GetColumn(3),
                            axis=axis*Mathf.Sign(Vector3.Dot(axis,desired)),
                            limit=(i==0 ? 75f : i==1 ? 90f : 55f)*(digit=="Thumb" ? .8f : 1f)});
                    }
                }
            var handRig=go.AddComponent<PerformerFingerRig>();
            handRig.joints=result.ToArray();
            handRig.animator=animator;
        }

        // BakeMesh(false) returns posed metres in the renderer's rotation frame. BakePiece
        // and the ragdoll bounds transform those points with lossyScale; give them unit
        // renderers at the authored game height. Skinning still uses the same bind poses.
        public static void NormalizeBakeRenderers(HumanoidModel model)
        {
            foreach (var skin in model.Bodies.Concat(model.Limbs).Append(model.Original))
            {
                var t = skin.transform;
                var s = t.lossyScale;
                t.localScale = Vector3.Scale(t.localScale,new Vector3(1/s.x,1/s.y,1/s.z));
            }
        }

        [MenuItem(Menu + "3. Register reviewed candidates in lobby catalog")]
        public static void RegisterSelected()
        {
            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(Selection.activeObject))?.Replace('\\','/');
            Register(folder);
        }

        [MenuItem(Menu + "4. Use reviewed performers as player defaults")]
        public static void ActivateReviewedDefaults()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Apply defaults in Edit Mode");
            var catalog = AssetDatabase.LoadAssetAtPath<PlayerAppearanceCatalog>(CatalogPath);
            var defaults = (PlayerAppearanceCatalog.SlotDefault[])catalog.defaults.Clone();
            if (defaults.Length != FixedPerformerImport.Names.Length) throw new InvalidOperationException("Expected four player slots");
            for (int slot = 0; slot < defaults.Length; slot++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab(Candidates, FixedPerformerImport.Names[slot]));
                int index = Array.FindIndex(catalog.models, entry => entry.prefab == prefab);
                if (!prefab || !catalog.HasFixedCostume(index)) throw new InvalidOperationException("Register reviewed candidates first");
                defaults[slot].model = index;
            }
            const string playerPath = "Assets/Resources/Prefabs/Characters/Players/Player.prefab";
            using (var scope = new PrefabUtility.EditPrefabContentsScope(playerPath))
            {
                var playerSlot = new SerializedObject(scope.prefabContentsRoot.GetComponent<PlayerModelSlot>());
                playerSlot.FindProperty("modelPrefab").objectReferenceValue = catalog.models[defaults[0].model].prefab;
                playerSlot.ApplyModifiedPropertiesWithoutUndo();
            }
            catalog.defaults = defaults;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }

        internal static void Register(string folder)
        {
            if (folder != Candidates)
                throw new InvalidOperationException("Select a generated candidate prefab");
            Debug.Log(FixedPerformerReview.Verify(folder));
            var catalog = AssetDatabase.LoadAssetAtPath<PlayerAppearanceCatalog>(CatalogPath);
            var options = catalog.models.ToList();
            for (int i = 0; i < Labels.Length; i++)
            {
                var name = FixedPerformerImport.Names[i];
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab(folder,name));
                if (!prefab || !prefab.TryGetComponent<PerformerWardrobe>(out var w) ||
                    w.grafts.Length != 32 || w.loose.Any(s => !s.mesh)) throw new InvalidOperationException("Incomplete candidate "+name);
                int index = options.FindIndex(o => o.prefab && o.prefab.name==name &&
                    AssetDatabase.GetAssetPath(o.prefab).StartsWith(Output+"/Candidates",StringComparison.Ordinal));
                var option = new PlayerAppearanceCatalog.ModelOption {name=Labels[i],prefab=prefab,outfitPrefabs=Array.Empty<GameObject>()};
                if (index < 0) options.Add(option); else options[index]=option;
            }
            catalog.models = options.ToArray();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
        }
    }
}
