using System;
using System.Collections.Generic;
using System.Linq;
using CurtainCall.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace CurtainCall.CharacterArt.Editor
{
    public sealed class FixedPerformerReview : EditorWindow
    {
        internal static void CreateGallery(string folder)
        {
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var names = FixedPerformerImport.Names;
                for (int i = 0; i < names.Length; i++)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FixedPerformerBuilder.Prefab(folder,names[i]));
                    var actor = (GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
                    actor.transform.position += new Vector3((i-1.5f)*1.35f,0,0);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(actor.transform);
                }
                var camera = new GameObject("Review Camera").AddComponent<Camera>();
                camera.transform.position = new Vector3(0,.88f,5);
                camera.transform.rotation = Quaternion.Euler(0,180,0);
                camera.orthographic = true;
                camera.orthographicSize = 1.65f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.18f,.2f,.22f);
                var light = new GameObject("Review Light").AddComponent<Light>();
                light.type = LightType.Directional;
                light.transform.rotation = Quaternion.Euler(35,155,0);
                if (!EditorSceneManager.SaveScene(scene,folder+"/Fixed Performer Gallery.unity"))
                    throw new InvalidOperationException("Could not save gallery");
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene,true);
            }
        }

        [MenuItem(FixedPerformerBuilder.Menu+"Review gallery controls")]
        static void ShowWindow() => GetWindow<FixedPerformerReview>("Fixed performers");
        int actor, donor, limb, stage;
        bool distal, blood = true;
        void OnGUI()
        {
            EditorGUILayout.HelpBox("Open Fixed Performer Gallery and enter Play Mode to inspect poses, cuts and transplants.",MessageType.Info);
            var names = FixedPerformerImport.Names;
            actor = EditorGUILayout.Popup("Receiver",actor,FixedPerformerBuilder.Labels);
            var w = Object.FindObjectsByType<PerformerWardrobe>(FindObjectsSortMode.None)
                .FirstOrDefault(x => x.gameObject.name == names[actor]);
            using (new EditorGUI.DisabledScope(!Application.isPlaying || !w))
            {
                donor = EditorGUILayout.Popup("Donor",donor,FixedPerformerBuilder.Labels);
                limb = EditorGUILayout.Popup("Limb",limb,new[]{"Left leg","Right leg","Left arm","Right arm"});
                distal = EditorGUILayout.Toggle("Knee / elbow",distal);
                if (GUILayout.Button("Attach donor")) w.Attach(PlayerCondition.CutOrder[limb],(PerformerBody)donor,distal);
                if (GUILayout.Button("Open distal cut")) w.DetachDistal(PlayerCondition.CutOrder[limb]);
                stage = EditorGUILayout.IntSlider("Loss stage",stage,0,4);
                blood = EditorGUILayout.Toggle("Show blood",blood);
                if (GUILayout.Button("Apply loss and blood"))
                {
                    w.SetSurface(actor,blood);
                    w.model.Apply(PlayerCondition.PartsForLostCount(w.model.Stage),PlayerCondition.PartsForLostCount(stage),true,null);
                }
                foreach (string motion in new[]{"Idle","Walk","Run","Hanging"})
                    if (GUILayout.Button(motion)) w.model.Play(motion);
            }
        }

        // Bake both edges after rotating the actual receiver joints. The strip's host edge
        // must coincide with its cap throughout the pose, independently of donor topology.
        public static string Verify(string folder)
        {
            int bindings = 0, poses = 0;
            float worst = 0;
            var scene = EditorSceneManager.NewPreviewScene();
            var bakedCap = new Mesh();
            var bakedGraft = new Mesh();
            try
            {
                foreach (var name in FixedPerformerImport.Names)
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FixedPerformerBuilder.Prefab(folder,name));
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
                    var w = go.GetComponent<PerformerWardrobe>();
                    w.SendMessage("Awake");
                    var model = w.model;
                    for (int i = 0; i < 4; i++)
                        for (int depth = 0; depth < 2; depth++)
                            for (int donor = 0; donor < 4; donor++)
                            {
                                w.Attach(PlayerCondition.CutOrder[i],(PerformerBody)donor,depth==1);
                                var segment = w.segments[i];
                                var loose = model.Limbs[i];
                                if (loose.sharedMaterials.Last().name != "CutLining" ||
                                    !segment.enabled || w.sleeves[i].enabled != (depth==1))
                                    throw new InvalidOperationException("Incorrect graft state on " + name);
                                bindings++;
                                var retained = depth==0 ? (SkinnedMeshRenderer)w.torso : w.sleeves[i];
                                var boneTypes = depth==0 ? new[]{HumanBodyBones.LeftUpperLeg,HumanBodyBones.RightUpperLeg,HumanBodyBones.LeftUpperArm,HumanBodyBones.RightUpperArm} :
                                    new[]{HumanBodyBones.LeftLowerLeg,HumanBodyBones.RightLowerLeg,HumanBodyBones.LeftLowerArm,HumanBodyBones.RightLowerArm};
                                var joint = model.Animator.GetBoneTransform(boneTypes[i]);
                                var rest = joint.localRotation;
                                var mesh = segment.sharedMesh;
                                bool foreign = donor != (int)w.body;
                                // The source vertices precede all appended host-ring vertices.
                                int firstHostVertex = loose.sharedMesh.vertexCount;
                                var edge = foreign ? mesh.GetTriangles(mesh.subMeshCount-1).Distinct().Where(v => v>=firstHostVertex).ToArray() : Array.Empty<int>();
                                if (foreign && edge.Length < 3) throw new InvalidOperationException("Missing receiving ring");
                                foreach (int angle in new[]{0,45})
                                {
                                    joint.localRotation = rest * Quaternion.AngleAxis(angle,Vector3.right);
                                    segment.BakeMesh(bakedGraft,true);
                                    retained.BakeMesh(bakedCap,true);
                                    var receiver = bakedCap.vertices.Select(retained.transform.TransformPoint);
                                    const float tolerance = .0005f;
                                    Vector3Int Cell(Vector3 p) => Vector3Int.FloorToInt(p/tolerance);
                                    var grid = receiver.ToLookup(Cell);
                                    var verts = bakedGraft.vertices;
                                    foreach (int v in edge)
                                    {
                                        var p = segment.transform.TransformPoint(verts[v]);
                                        var cell = Cell(p);
                                        float distanceSquared = float.PositiveInfinity;
                                        for (int x=-1;x<=1;x++) for (int y=-1;y<=1;y++) for (int z=-1;z<=1;z++)
                                            foreach (var q in grid[cell+new Vector3Int(x,y,z)])
                                                distanceSquared = Mathf.Min(distanceSquared,(q-p).sqrMagnitude);
                                        float gap = Mathf.Sqrt(distanceSquared);
                                        worst = Mathf.Max(worst,gap);
                                        if (gap > tolerance) throw new InvalidOperationException($"{name} {i}/{depth}/{donor} posed seam beyond 0.5 mm at {p}");
                                    }
                                    poses++;
                                }
                                joint.localRotation = rest;
                            }
                    for (int stage=0;stage<=4;stage++)
                    {
                        var loss = PlayerCondition.PartsForLostCount(stage);
                        model.Apply(loss,loss,false,null);
                        foreach (bool show in new[]{true,false})
                        {
                            w.SetSurface(2,show);
                            var block = new MaterialPropertyBlock();
                            w.ends[0].GetPropertyBlock(block);
                            if (w.ends[0].enabled != (stage>0) || (block.GetFloat("_CutFace")>.5f) != (show && stage>0))
                                throw new InvalidOperationException(name+": blood or cut visibility");
                        }
                    }
                    Object.DestroyImmediate(go);
                }
                return $"{bindings} graft bindings, {poses} sampled poses, max host edge error {worst*1000:F4} mm";
            }
            finally
            {
                Object.DestroyImmediate(bakedCap);
                Object.DestroyImmediate(bakedGraft);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
