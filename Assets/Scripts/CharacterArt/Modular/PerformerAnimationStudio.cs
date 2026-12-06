using System;
using CurtainCall.Cameras;
using CurtainCall.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CurtainCall.CharacterArt
{
    // Scene-only playback of the same humanoid models, wardrobe and controller states used by Player.
    public sealed partial class PerformerAnimationStudio : MonoBehaviour
    {
        [Serializable]
        public struct Motion
        {
            public string name, path, layerName, clip;
            public int layer, lostParts;
            public float seconds;
        }

        [SerializeField] public PerformerWardrobe[] actors;
        [SerializeField] public Motion[] motions;
        [SerializeField] public Camera studioCamera;

        sealed class Track
        {
            public int index, outfit;
            public PerformerMask lastMask;
            public float time;
            public bool sequence = true, paused, stains = true;
            public MotionGroup sequenceGroup;
            public float speed = 1;
            public BodyPart manualLoss;
            public bool followCuts = true;
            public readonly int[] donors = new int[4], modes = new int[4];
        }

        readonly Track[] tracks = new Track[4];
        int target = -1, framing;
        float yaw, pitch, zoom = 1;
        bool orbitDrag;
        CameraViewPreset gameplayView;
        Renderer[][] visibleRenderers;
        public int Target => target;
        public int CurrentMotion(int actor) => tracks[actor].index;
        public float Phase(int actor) => tracks[actor].time;
        public bool Sequencing(int actor) => tracks[actor].sequence;
        int Lead => target < 0 ? 0 : target;
        static readonly BodyPart[] Parts = {BodyPart.LeftArm, BodyPart.RightArm, BodyPart.LeftLeg, BodyPart.RightLeg};
        bool Applies(int actor) => target < 0 || target == actor;

        void Start()
        {
            HideStudioOverlays();
            gameplayView = Resources.Load<CameraViewSettings>("Settings/Camera/CameraViewSettings").DefaultThirdPerson;
            IndexMotions();
            visibleRenderers = new Renderer[actors.Length][];
            int start = Array.FindIndex(motions, m => m.name == "Idle" && m.layer == 0);
            for (int i = 0; i < actors.Length; i++)
            {
                var a = actors[i].model.Animator;
                a.applyRootMotion = false;
                a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                a.speed = 0;
                a.SetFloat(HumanoidModel.LocomotionRateParameter, 1);
                tracks[i] = new Track {outfit = PlayerAppearanceCatalog.Current.DefaultFor(i).outfit,
                    lastMask = actors[i].mask == PerformerMask.Bare ? (PerformerMask)((int)actors[i].body+1) : actors[i].mask};
                Array.Fill(tracks[i].donors, i);
                // Keep permanently hidden proxy meshes hidden when leaving solo view.
                visibleRenderers[i] = Array.FindAll(actors[i].GetComponentsInChildren<Renderer>(true), r => !r.forceRenderingOff);
                actors[i].SetSurface(tracks[i].outfit, true);
                Begin(i, Mathf.Max(0,start));
            }
            UpdateCamera();
        }

        CurtainCall.Dev.DevModeBadge badge;
        CurtainCall.Voice.VoiceChatDevOverlay voiceOverlay;
        bool restoreBadge,restoreVoice;
        void HideStudioOverlays()
        {
            badge=FindFirstObjectByType<CurtainCall.Dev.DevModeBadge>();
            if(badge){restoreBadge=badge.enabled;badge.enabled=false;}
            voiceOverlay=FindFirstObjectByType<CurtainCall.Voice.VoiceChatDevOverlay>();
            if(voiceOverlay){restoreVoice=voiceOverlay.PresentationSuppressed;voiceOverlay.PresentationSuppressed=true;}
        }

        void Begin(int i, int motion)
        {
            var track = tracks[i];
            track.index = motion;
            track.time = 0;
            var a = actors[i].model.Animator;
            for (int k=1; k<a.layerCount; k++) a.SetLayerWeight(k, motions[motion].layer == k ? 1 : 0);
            RefreshLoss(i);
            Sample(i);
        }

        void RefreshLoss(int i)
        {
            var t = tracks[i];
            actors[i].ApplyLoss(t.followCuts ? PlayerCondition.PartsForLostCount(motions[t.index].lostParts) : t.manualLoss);
        }

        void Sample(int i)
        {
            var a = actors[i].model.Animator;
            var t = tracks[i];
            var m = motions[t.index];
            if (m.layer > 0)
            {
                var baseState = m.name.Contains("Crawl") ? "Crawl" : m.name.Contains("Crouch") ? "CrouchWalk" : "Walk";
                a.Play(baseState, 0, t.time);
            }
            a.Play(Animator.StringToHash(m.path), m.layer, t.time);
            a.Update(0);
        }

        void LateUpdate()
        {
            for (int i=0; i<actors.Length; i++)
            {
                var t = tracks[i];
                if (t.paused) continue;
                float elapsed = t.time * motions[t.index].seconds + Time.unscaledDeltaTime * t.speed;
                while (elapsed >= motions[t.index].seconds)
                {
                    elapsed -= motions[t.index].seconds;
                    if (t.sequence) Begin(i, AdjacentMotion(t.index, 1, t.sequenceGroup));
                }
                t.time = elapsed / motions[t.index].seconds;
                Sample(i);
            }
            UpdateCamera();
        }

        public void SelectActor(int index)
        {
            target = Mathf.Clamp(index,-1,actors.Length-1);
            donor=tracks[Lead].donors[limb];mode=tracks[Lead].modes[limb];
            if (target < 0 && (framing==1 || framing==2)) framing = 0;
            for(int i=0; i<actors.Length; i++)
                foreach(var r in visibleRenderers[i]) r.forceRenderingOff = !Applies(i);
            UpdateCamera();
        }
        public void ChooseMotion(int index)
        {
            if ((uint)index >= motions.Length) throw new ArgumentOutOfRangeException(nameof(index));
            for (int i=0; i<actors.Length; i++) if (Applies(i))
            {
                tracks[i].sequence = false;
                Begin(i,index);
            }
        }
        public void ConfigurePlayback(bool sequence, bool paused, float speed)
        {
            for (int i=0; i<actors.Length; i++) if (Applies(i))
            {
                tracks[i].paused=paused;
                tracks[i].sequence=sequence;
                tracks[i].speed=Mathf.Clamp(speed,.1f,3);
            }
        }

        public void ShuffleAppearance()
        {
            if(target>=0)
            {
                int mask=(int)actors[target].mask-1;
                var track=tracks[target];
                SetMask(target,(PerformerMask)(1+DifferentOption(mask, Masks.Length-1)));
                track.outfit=DifferentOption(track.outfit,Palettes.Length);
                actors[target].SetSurface(track.outfit,track.stains);
                return;
            }
            // Independent decks give all four masks and colours a place in each group preview.
            int[] masks=ShuffleDeck(), outfits=ShuffleDeck();
            bool same=true;
            for(int i=0;i<actors.Length;i++)
                same &= (int)actors[i].mask==masks[i]+1 && tracks[i].outfit==outfits[i];
            if(same) (masks[0],masks[1])=(masks[1],masks[0]);
            for(int i=0;i<actors.Length;i++)
            {
                SetMask(i,(PerformerMask)(masks[i]+1));
                tracks[i].outfit=outfits[i];
                actors[i].SetSurface(outfits[i],tracks[i].stains);
            }
        }
        static int DifferentOption(int old,int count) => old<0 ? UnityEngine.Random.Range(0,count) :
            (old+UnityEngine.Random.Range(1,count))%count;
        static int[] ShuffleDeck()
        {
            int[] deck={0,1,2,3};
            for(int i=deck.Length-1;i>0;i--)
            {
                int j=UnityEngine.Random.Range(0,i+1);
                (deck[i],deck[j])=(deck[j],deck[i]);
            }
            return deck;
        }
        public void Seek(float phase)
        {
            for (int i=0; i<actors.Length; i++) if (Applies(i))
            {
                tracks[i].paused = true;
                tracks[i].time = Mathf.Clamp(phase,0,.99999f);
                Sample(i);
            }
            UpdateCamera();
        }
        public void Wear(PerformerMask mask)
        {
            for (int i=0; i<actors.Length; i++) if (Applies(i)) SetMask(i,mask);
        }
        void SetMask(int actor,PerformerMask mask)
        {
            if(mask!=PerformerMask.Bare) tracks[actor].lastMask=mask;
            actors[actor].Wear(mask);
        }

        public void SetMasksWorn(bool worn)
        {
            for(int i=0;i<actors.Length;i++) if(Applies(i))
                SetMask(i,worn ? tracks[i].lastMask : PerformerMask.Bare);
        }

        public void ShuffleLimbs()
        {
            Span<int> candidates=stackalloc int[3];
            for(int i=0;i<actors.Length;i++) if(Applies(i))
            {
                var track=tracks[i];
                int host=(int)actors[i].body;
                track.manualLoss=BodyPart.None;
                for(int part=0;part<Parts.Length;part++)
                {
                    int count=0;
                    for(int other=0;other<actors.Length;other++)
                        if(other!=host && other!=track.donors[part]) candidates[count++]=other;
                    int next=candidates[UnityEngine.Random.Range(0,count)];
                    track.donors[part]=next;
                    track.modes[part]=UnityEngine.Random.Range(0,2);
                    actors[i].Attach(Parts[part],(PerformerBody)next,track.modes[part]==1);
                }
                RefreshLoss(i);
            }
            donor=tracks[Lead].donors[limb];
            mode=tracks[Lead].modes[limb];
        }
        public void Surface(int outfit,bool showStains)
        {
            for (int i=0; i<actors.Length; i++) if (Applies(i))
            {
                tracks[i].outfit=outfit;
                tracks[i].stains=showStains;
                actors[i].SetSurface(outfit,showStains);
            }
        }
        public void FollowMotionCuts(bool follow)
        {
            for (int i=0; i<actors.Length; i++) if (Applies(i))
            {
                var track=tracks[i];
                track.followCuts=follow;
                for(int p=0;p<Parts.Length;p++)
                {
                    actors[i].Attach(Parts[p],(PerformerBody)track.donors[p],track.modes[p]==1);
                    if(!follow && track.modes[p]==3)actors[i].DetachDistal(Parts[p]);
                }
                RefreshLoss(i);
            }
        }

        // mode: complete, distal graft, proximal loss, distal loss.
        public void FitLimb(int part,int donor,int mode)
        {
            for (int i=0; i<actors.Length; i++) if (Applies(i))
            {
                var w=actors[i];var t=tracks[i];
                if(t.followCuts)t.manualLoss=PlayerCondition.PartsForLostCount(motions[t.index].lostParts);
                t.followCuts=false;t.donors[part]=donor;t.modes[part]=mode;
                w.Attach(Parts[part],(PerformerBody)donor,mode==1);
                if(mode==3)w.DetachDistal(Parts[part]);
                if(mode==2)t.manualLoss |= Parts[part]; else t.manualLoss &= ~Parts[part];
                RefreshLoss(i);
            }
        }

        public void SetView(int view, float rotation)
        {
            framing = Mathf.Clamp(view,0,3);
            if ((framing==1 || framing==2) && target<0) SelectActor(0);
            yaw = rotation; pitch=0; zoom=1;
            UpdateCamera();
        }

        float UiScale => Mathf.Clamp(Mathf.Min(Screen.height/650f,Screen.width/940f),.64f,1.55f);
        float PanelWidth => Mathf.Min(282*UiScale,Screen.width*.42f);
        void Update()
        {
            var mouse = Mouse.current;
            if (mouse==null || !Application.isFocused) { orbitDrag=false; return; }
            Vector2 pointer=mouse.position.ReadValue();
            bool onStage=studioCamera.pixelRect.Contains(pointer);
            if(mouse.rightButton.wasPressedThisFrame) orbitDrag=onStage;
            if(!mouse.rightButton.isPressed) orbitDrag=false;
            if(orbitDrag)
            {
                Vector2 delta=mouse.delta.ReadValue()*gameplayView.MouseSensitivity;
                yaw=Mathf.DeltaAngle(0,yaw+delta.x);
                pitch=Mathf.Clamp(pitch-delta.y,-gameplayView.PitchLimit,gameplayView.PitchLimit);
            }
            float wheel=mouse.scroll.ReadValue().y;
            if(onStage && wheel!=0)
                zoom=Mathf.Clamp(zoom*Mathf.Pow(.86f,Mathf.Sign(wheel)),.38f,2.8f);
        }
        void OnApplicationFocus(bool focus) { if(!focus) orbitDrag=false; }

        void UpdateCamera()
        {
            float left = PanelWidth / Mathf.Max(1,Screen.width);
            studioCamera.rect = new Rect(left,0,1-left,1);
            Vector3 center = target < 0 ? transform.position : actors[target].transform.position;
            float aspect=(Screen.width-PanelWidth)/Mathf.Max(1,Screen.height);
            studioCamera.orthographic=framing!=3;
            if(framing==3)
            {
                studioCamera.fieldOfView=gameplayView.FieldOfView;
                Vector3 feet=center;
                Vector3 position=CameraViewDirector.FreeThirdPersonPose(gameplayView,feet,180+yaw,pitch,out var rotation);
                Vector3 pivot=feet+Vector3.up*gameplayView.LookHeight;
                float fit=target<0 ? Mathf.Max(1,2.85f/(Mathf.Max(.1f,aspect)*Mathf.Tan(.5f*Mathf.Deg2Rad*gameplayView.FieldOfView)*Mathf.Max(.1f,gameplayView.Distance))) : 1;
                // At inspection distances keep the actor centered as the gameplay look-ahead recedes.
                Vector3 look=pivot+Quaternion.Euler(0,180+yaw,0)*Vector3.forward*gameplayView.LookAhead;
                if(!Mathf.Approximately(fit*zoom,1) || position.y<feet.y+.08f)
                {
                    position=pivot+(position-pivot)*fit*zoom;
                    position.y=Mathf.Max(position.y,feet.y+.08f);
                    look=Vector3.Lerp(look,pivot,Mathf.InverseLerp(1,.55f,zoom));
                    rotation=Quaternion.LookRotation(look-position);
                }
                studioCamera.transform.SetPositionAndRotation(position,rotation);
                return;
            }
            center.y += 1.12f;
            float vertical=1.28f;
            if (framing!=0 && target>=0)
            {
                var animator=actors[target].model.Animator;
                center = framing==1 ? animator.GetBoneTransform(HumanBodyBones.LeftUpperArm).position :
                                       animator.GetBoneTransform(HumanBodyBones.Head).position+Vector3.up*.13f;
                vertical=framing==1 ? .235f : .45f;
            }
            studioCamera.orthographicSize = zoom*(target<0 ? Mathf.Max(vertical,2.75f/Mathf.Max(.15f,aspect)) : vertical);
            Vector3 eye=center+Quaternion.Euler(pitch,180+yaw,0)*Vector3.back*(framing==0?5f:1.5f);
            eye.y=Mathf.Max(eye.y,transform.position.y+.06f);
            studioCamera.transform.position=eye;
            studioCamera.transform.LookAt(center,Vector3.up);
        }
    }
}
