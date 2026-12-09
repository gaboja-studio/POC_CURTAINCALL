using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CurtainCall.Cameras;
using CurtainCall.CharacterArt;
using CurtainCall.Dev;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using CurtainCall.StartLobby;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Pipeline run_script entry points. Only the existing UI and Input System drive the game.
public static class StartGameplay
{
    const string StartPath = "Assets/Scenes/InGame/Start.unity";
    const string Root = "Library/StartGameplay/";
    const string Session = Root + "restore.txt";
    const string Candidate = "Assets/_ThirdParty/CharacterArt/FixedPerformers/Candidates/";
    static NetworkPlayer Player => NetworkPlayer.Local;
    static string folder, actor, section, keys;
    static Keyboard keyboard;
    static int frames;
    static bool recording;
    static readonly WaitForEndOfFrame EndFrame = new WaitForEndOfFrame();

    public static string Begin()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || File.Exists(Session))
            throw new InvalidOperationException("Stop and restore the previous capture first");
        var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(StartPath);
        if (!scene) throw new IOException(StartPath);
        Directory.CreateDirectory(Root);
        File.WriteAllLines(Session, new[] { AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene),
            DevMode.Enabled.ToString(), EditorPrefs.HasKey(DevMode.EditorPrefsKey).ToString() });
        EditorSceneManager.playModeStartScene = scene;
        DevMode.SetEditorEnabled(true);
        EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor")).Focus();
        EditorApplication.EnterPlaymode();
        return StartPath;
    }

    public static string Restore()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Still playing");
        var lines = File.ReadAllLines(Session);
        EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(lines[0]) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(lines[0]);
        DevMode.SetEditorEnabled(bool.Parse(lines[1]));
        if (!bool.Parse(lines[2])) EditorPrefs.DeleteKey(DevMode.EditorPrefsKey);
        File.Delete(Session);
        return SceneManager.GetActiveScene().path;
    }

    public static string Run(string subject, string output)
    {
        if (!Application.isPlaying || SceneManager.GetActiveScene().path != StartPath)
            throw new Exception("Expected live Start scene");
        if (!new[] {"Penguin","Seal","Cat","Monkey","Lobby"}.Contains(subject) || !output.StartsWith(Root)
            || output.Contains("..") || Directory.Exists(output)) throw new ArgumentException("Fresh capture folder required");
        folder = output;
        Directory.CreateDirectory(folder);
        actor = subject;
        frames = 0;
        section = "title";
        keys = "";
        keyboard = InputSystem.AddDevice<Keyboard>();
        var host = new GameObject("Start gameplay evidence");
        Object.DontDestroyOnLoad(host);
        var runner = host.AddComponent<StartGameplayRunner>();
        EditorApplication.LockReloadAssemblies();
        EditorApplication.playModeStateChanged += UnlockOnExit;
        recording = true;
        runner.StartCoroutine(Guard(Record()));
        runner.StartCoroutine(Guard(Play()));
        return folder;
    }

    static void UnlockOnExit(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.ExitingPlayMode) return;
        EditorApplication.playModeStateChanged -= UnlockOnExit;
        EditorApplication.UnlockReloadAssemblies();
    }

    static IEnumerator Guard(IEnumerator work)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(work);
        while (stack.Count > 0 && recording)
        {
            object next;
            try
            {
                var top = stack.Peek();
                if (!top.MoveNext()) { stack.Pop(); continue; }
                next = top.Current;
                if (next is IEnumerator nested) { stack.Push(nested); continue; }
            }
            catch (Exception ex)
            {
                recording = false;
                Press();
                File.WriteAllText(folder + "/error.txt", section + "\n" + ex);
                yield break;
            }
            yield return next;
        }
    }

    [Serializable] class Frame
    {
        public int index, unityFrame, slot, selection, peers;
        public float gameTime;
        public double clock;
        public string section, scene, camera, sceneOfCamera, cameraPaths, loadedScenes, keys, prefab, instance, avatar, player, mode, focus;
        public Vector3 position;
        public bool matched, crouched, sprint, jump, blocked;
        public float move, side;
    }

    static IEnumerator Record()
    {
        const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var gameView = EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"));
        var target = Type.GetType("UnityEditor.PlayModeView,UnityEditor").GetField("m_TargetTexture",fields);
        double next = 0;
        while (recording)
        {
            yield return EndFrame;
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < next || !recording) continue;
            next = now + 1.0 / 18.0;
            var camera = Camera.main;
            var scene = SceneManager.GetActiveScene();
            var f = new Frame {index=frames, unityFrame=Time.frameCount, clock=now, gameTime=Time.time, section=section,
                scene=scene.path, camera=camera ? camera.name : "", sceneOfCamera=camera ? camera.gameObject.scene.path : "",
                loadedScenes=string.Join("|",Enumerable.Range(0,SceneManager.sceneCount).Select(i=>SceneManager.GetSceneAt(i).path)),
                cameraPaths=string.Join("|",Camera.allCameras.Where(c=>c.enabled && !c.targetTexture).Select(c=>c.gameObject.scene.path+"#"+c.name)),
                keys=keys, slot=-1, selection=-1, blocked=InputGate.IsBlocked };
            var p=Player;
            if (p)
            {
                var slot=p.GetComponent<PlayerModelSlot>();
                var model=slot.CurrentModel;
                var presented=p.GetComponent<HumanoidPlayerPresentation>().Model;
                var anim=model ? model.GetComponentInChildren<Animator>() : null;
                var cat=PlayerAppearanceCatalog.Current;
                f.player=p.name; f.position=p.transform.position; f.slot=p.Slot; f.selection=p.AppearanceModel;
                f.peers=NetworkSessionManager.Instance.PlayerCount; f.mode=NetworkSessionManager.Instance.ConnectionState.ToString();
                f.prefab=AssetDatabase.GetAssetPath(slot.CurrentPrefab); f.instance=model ? model.name : "";
                f.avatar=anim && anim.avatar ? AssetDatabase.GetAssetPath(anim.avatar) : "";
                f.matched=model && presented && presented.gameObject==model && model.transform.IsChildOf(p.transform)
                    && cat.PrefabFor(p.AppearanceModel,p.AppearanceOutfit)==slot.CurrentPrefab && p.IsOwner && p.IsSpawned;
                var input=p.GetComponent<PlayerInputReader>().Current;
                f.move=input.Move; f.side=input.Posture; f.crouched=p.GetComponent<PlayerMover>().IsCrouched;
                f.sprint=input.SprintHeld; f.jump=input.ActionPressed;
                var room=Object.FindFirstObjectByType<LobbyRoom>();
                f.focus=room && room.FocusedInteraction ? room.FocusedInteraction.name : "";
            }
            // Read the fully composited Game view target using the installed Pipeline capture convention.
            var source=target.GetValue(gameView) as RenderTexture;
            if (!source) throw new InvalidOperationException("Missing Game view render target");
            var copy=RenderTexture.GetTemporary(source.width,source.height,0,RenderTextureFormat.ARGB32);
            var previous=RenderTexture.active;
            var tex=new Texture2D(source.width,source.height,TextureFormat.RGB24,false);
            try
            {
                if (SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(source,copy,new Vector2(1,-1),new Vector2(0,1));
                else Graphics.Blit(source,copy);
                RenderTexture.active=copy;
                tex.ReadPixels(new Rect(0,0,source.width,source.height),0,0);
                tex.Apply();
                File.WriteAllBytes(folder+"/"+frames.ToString("D5")+".jpg",tex.EncodeToJPG(91));
            }
            finally { RenderTexture.active=previous; RenderTexture.ReleaseTemporary(copy); Object.Destroy(tex); }
            File.AppendAllText(folder+"/frames.jsonl",JsonUtility.ToJson(f)+"\n");
            frames++;
        }
    }

    static void Press(params Key[] pressed)
    {
        keys=string.Join("+",pressed);
        InputSystem.QueueStateEvent(keyboard,new KeyboardState(pressed));
    }
    static IEnumerator Until(Func<bool> condition, string name, float timeout=45)
    {
        float until=Time.realtimeSinceStartup+timeout;
        while (!condition())
        {
            if (Time.realtimeSinceStartup>until) throw new TimeoutException(name);
            yield return null;
        }
    }
    static void Click(Button button)
    {
        if (!button || !button.isActiveAndEnabled || !button.IsInteractable()) throw new Exception("Unavailable button "+button);
        ExecuteEvents.Execute(button.gameObject,new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left},
            ExecuteEvents.pointerClickHandler);
    }
    static IEnumerator Approach(LobbyRoom room, LobbyInteractable item)
    {
        var mover=Player.GetComponent<PlayerMover>();
        float until=Time.realtimeSinceStartup+15;
        while (room.FocusedInteraction!=item || !item.PromptAvailable())
        {
            var diff=item.transform.position-Player.transform.position;
            var view=CameraViewDirector.Current;
            var forward=view && view.UsesMouseLook ? view.ViewForward : mover.CourseForward;
            forward=Vector3.ProjectOnPlane(forward,Vector3.up).normalized;
            float x=Vector3.Dot(diff,Vector3.Cross(Vector3.up,forward)), z=Vector3.Dot(diff,forward);
            var held=new List<Key>();
            if (Mathf.Abs(x)>.18f) held.Add(x>0 ? Key.D : Key.A);
            if (Mathf.Abs(z)>.18f) held.Add(z>0 ? Key.W : Key.S);
            Press(held.ToArray());
            if (Time.realtimeSinceStartup>until) throw new Exception("Cannot reach "+item.name+" delta="+diff+" focus="+room.FocusedInteraction+" "+item.Prompt(out _));
            yield return null;
        }
        Press();
        yield return null;
        Press(Key.F);
        yield return new WaitForSecondsRealtime(.10f);
        Press();
    }
    static bool PromptAvailable(this LobbyInteractable item) { item.Prompt(out bool usable); return usable; }

    static IEnumerator Play()
    {
        var menu=Object.FindFirstObjectByType<StartMenu>();
        yield return new WaitForSecondsRealtime(1.5f);
        Click(menu.lan);
        section="lan";
        yield return new WaitForSecondsRealtime(1f);
        Click(menu.lanHost);
        section="connecting";
        yield return Until(()=>Player && GameObject.Find("Appearance Panel/Model") && !InputGate.IsBlocked,"LAN host lobby");
        section="selection";
        if (actor=="Lobby")
        {
            Press(Key.S);
            yield return new WaitForSecondsRealtime(.65f);
            Press();
            foreach (var name in new[] {"Penguin","Seal","Cat","Monkey"})
            {
                section="selection";
                yield return SelectModel(name);
                yield return new WaitForSecondsRealtime(.2f);
                section="portrait-"+name;
                yield return new WaitForSecondsRealtime(1.65f);
            }
            Finish();
            yield break;
        }
        yield return SelectModel(actor);
        section="equipped";
        yield return new WaitForSecondsRealtime(1f);
        var room=Object.FindFirstObjectByType<LobbyRoom>();
        var board=Object.FindFirstObjectByType<LobbyReadyBoard>();
        section="sign";
        yield return Approach(room,board);
        yield return Until(()=>board.LocalReady,"signature",5);
        section="lever";
        yield return Approach(room,Object.FindFirstObjectByType<LobbyCurtainLever>());
        yield return Until(()=>NetworkSessionManager.Instance.GameState==GameSessionState.Playing,"curtain lever",5);
        section="curtain";
        yield return Until(()=>Enumerable.Range(0,SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
            .Any(s=>s.isLoaded && (s.name=="WaitingRoom" || s.name=="Tightrope" || s.name=="HumanCannon")) && !InputGate.IsBlocked,"first gameplay space",90);
        yield return new WaitForSecondsRealtime(1.5f);
        yield return Until(()=>!InputGate.IsBlocked,"input released");
        section="play";
        if (actor=="Monkey")
        {
            var balance=Player.GetComponent<PlayerBalance>();
            float end=Time.realtimeSinceStartup+3.5f;
            while (Time.realtimeSinceStartup<end)
            {
                if (balance.IsActive && Mathf.Abs(balance.Value)>.12f)
                    Press(Key.W,balance.Value>0 ? Key.A : Key.D);
                else Press(Key.W);
                yield return null;
            }
        }
        Press(Key.W); yield return new WaitForSecondsRealtime(.55f);
        Press(Key.D,Key.LeftShift); yield return new WaitForSecondsRealtime(.55f);
        Press(Key.Space); yield return new WaitForSecondsRealtime(.10f);
        Press(); yield return new WaitForSecondsRealtime(.7f);
        Press(Key.LeftCtrl); yield return new WaitForSecondsRealtime(.65f);
        Press(); yield return new WaitForSecondsRealtime(.55f);
        Finish();
    }

    static IEnumerator SelectModel(string name)
    {
        var button=GameObject.Find("Appearance Panel/Model").GetComponent<Button>();
        var slot=Player.GetComponent<PlayerModelSlot>();
        for(int i=0; AssetDatabase.GetAssetPath(slot.CurrentPrefab)!=Candidate+name+".prefab"; i++)
        {
            if(i>=PlayerAppearanceCatalog.Current.models.Length) throw new Exception("Model unavailable: "+name);
            int prior=Player.AppearanceModel;
            Click(button);
            yield return Until(()=>Player.AppearanceModel!=prior && slot.CurrentPrefab==PlayerAppearanceCatalog.Current.PrefabFor(Player.AppearanceModel,Player.AppearanceOutfit),"lobby model selection",6);
        }
    }

    static void Finish()
    {
        recording=false;
        InputSystem.RemoveDevice(keyboard);
        File.WriteAllText(folder+"/done.txt",frames.ToString());
    }
}
public sealed class StartGameplayRunner : MonoBehaviour { }
