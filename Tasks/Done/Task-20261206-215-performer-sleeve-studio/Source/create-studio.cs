using System;
using System.Collections.Generic;
using System.Linq;
using CurtainCall.CharacterArt;
using CurtainCall.CharacterArt.Editor;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class CreateStudio
{
    public const string Location="Assets/Scenes/Tests/CharacterArt/PerformerAnimationStudio.unity";
    public static object Build()
    {
        if(Application.isPlaying)throw new InvalidOperationException("Exit Play Mode first");
        if(AssetDatabase.LoadAssetAtPath<SceneAsset>(Location))throw new InvalidOperationException("Scene already exists");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        var owner=new GameObject("Performer animation studio").AddComponent<PerformerAnimationStudio>();
        var catalog=PlayerAppearanceCatalog.Current;
        owner.actors=new PerformerWardrobe[4];
        for(int i=0;i<4;i++)
        {
            var d=catalog.DefaultFor(i);
            var obj=(GameObject)PrefabUtility.InstantiatePrefab(catalog.PrefabFor(d.model,d.outfit),scene);
            obj.transform.position=Vector3.right*((1.5f-i)*1.34f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(obj.transform);
            owner.actors[i]=obj.GetComponent<PerformerWardrobe>();
        }
        var runtime=owner.actors[0].model.Animator.runtimeAnimatorController;
        var overrides=runtime as AnimatorOverrideController;
        var controller=(AnimatorController)(overrides?overrides.runtimeAnimatorController:runtime);
        var motions=new List<PerformerAnimationStudio.Motion>();
        void Visit(AnimatorStateMachine machine,int layer,string path)
        {
            foreach(var entry in machine.states)
            {
                var s=entry.state;var clip=s.motion as AnimationClip;
                if(!clip)throw new Exception("Missing clip for "+s.name);
                if(overrides)clip=overrides[clip]??clip;
                int cut=s.name.LastIndexOf("_Cut",StringComparison.Ordinal);
                int stage=cut>=0&&int.TryParse(s.name.Substring(cut+4),out int value)?value:0;
                motions.Add(new PerformerAnimationStudio.Motion{name=s.name,path=path+"."+s.name,layerName=controller.layers[layer].name,
                    clip=clip.name,layer=layer,lostParts=stage,seconds=Mathf.Max(.05f,clip.length/Mathf.Max(.01f,Mathf.Abs(s.speed)))});
            }
            foreach(var child in machine.stateMachines)Visit(child.stateMachine,layer,path+"."+child.stateMachine.name);
        }
        for(int i=0;i<controller.layers.Length;i++)Visit(controller.layers[i].stateMachine,i,controller.layers[i].name);
        owner.motions=motions.ToArray();
        var cam=new GameObject("Studio camera").AddComponent<Camera>();cam.tag="MainCamera";cam.orthographic=true;cam.orthographicSize=1.7f;
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.175f,.197f,.201f);
        cam.transform.position=new Vector3(0,1.12f,6);cam.transform.LookAt(new Vector3(0,1.12f,0));owner.studioCamera=cam;
        var lamp=new GameObject("Softbox").AddComponent<Light>();lamp.type=LightType.Directional;lamp.intensity=1.28f;
        lamp.transform.rotation=Quaternion.LookRotation(new Vector3(.40f,-.65f,-1));lamp.shadows=LightShadows.Soft;
        RenderSettings.sun=lamp;RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.61f,.60f,.57f);
        RenderSettings.fog=false;RenderSettings.skybox=null;
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Studio floor";floor.transform.localScale=new Vector3(18,.05f,10);
        floor.transform.position=new Vector3(0,-.03f,-1);floor.GetComponent<Renderer>().sharedMaterial=
            AssetDatabase.LoadAssetAtPath<Material>("Assets/Scenes/Tests/CharacterArt/PracticeFloor.mat");
        UnityEngine.Object.DestroyImmediate(floor.GetComponent<Collider>());
        if(!EditorSceneManager.SaveScene(scene,Location))throw new Exception("Could not write studio");
        EditorSceneManager.CloseScene(scene,true);
        if(Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty))return "Saved; another open scene has edits";
        EditorSceneManager.OpenScene(Location,OpenSceneMode.Single);
        return motions.Count+" motion states, four linked prefab instances";
    }
}
