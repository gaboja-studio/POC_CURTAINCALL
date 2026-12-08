using System;
using UnityEngine;

namespace CurtainCall.CharacterArt
{
    public sealed partial class PerformerAnimationStudio
    {
        static readonly string[] Cast={"노랑","초록","파랑","분홍"};
        static readonly string[] Masks={"맨얼굴","토끼","곰","원숭이","강아지"};
        static readonly string[] Palettes={"분홍","파랑","노랑","초록"};
        static readonly string[] Limbs={"왼팔","오른팔","왼다리","오른다리"};
        int tab,limb,donor,mode;
        Vector2 scroll,resultsScroll;
        string filter="";
        Font uiFont;
        GUIStyle title,subhead,small,button,selected,caption,field;
        Texture2D panel,active,inactive;
        readonly Color ink=new Color(.94f,.94f,.91f);
        Texture2D Pixel(Color c)
        {
            var tex=new Texture2D(1,1);
            tex.SetPixel(0,0,c);tex.Apply();return tex;
        }
        void InitSkin()
        {
            if(title!=null)return;
            uiFont=Font.CreateDynamicFontFromOSFont(new[]{"Malgun Gothic","Apple SD Gothic Neo","Noto Sans CJK KR","Arial"},15);
            panel=Pixel(new Color(.104f,.118f,.125f));
            active=Pixel(new Color(.30f,.39f,.37f));
            inactive=Pixel(new Color(.17f,.19f,.20f));
            GUIStyle Text(int size,Color color,FontStyle weight=FontStyle.Normal)
            {
                var style=new GUIStyle(GUI.skin.label){font=uiFont,fontSize=size,fontStyle=weight,wordWrap=false};
                style.normal.textColor=color;return style;
            }
            title=Text(23,ink,FontStyle.Bold);subhead=Text(15,new Color(.85f,.78f,.64f),FontStyle.Bold);
            small=Text(13,ink);caption=Text(12,new Color(.7f,.76f,.75f));
            field=new GUIStyle(GUI.skin.textField){font=uiFont,fontSize=14};
            button=new GUIStyle(GUI.skin.button){font=uiFont,fontSize=13,alignment=TextAnchor.MiddleCenter,
                margin=new RectOffset(1,1,2,2),padding=new RectOffset(3,3,3,3),fixedHeight=26};
            button.normal.background=inactive;button.normal.textColor=ink;
            button.hover.background=active;button.hover.textColor=Color.white;
            selected=new GUIStyle(button);selected.normal.background=active;selected.normal.textColor=Color.white;
        }
        void OnDestroy()
        {
            if(badge)badge.enabled=restoreBadge;
            if(voiceOverlay)voiceOverlay.PresentationSuppressed=restoreVoice;
            foreach(var texture in new[]{panel,active,inactive})if(texture)Destroy(texture);
            if(uiFont)Destroy(uiFont);
        }
        bool Btn(string text,bool on=false)=>GUILayout.Button(text,on?selected:button);
        void Label(string text)=>GUILayout.Label(text,small);
        void Row(string[] labels,int chosen,Action<int> change)
        {
            GUILayout.BeginHorizontal();
            for(int i=0;i<labels.Length;i++)if(Btn(labels[i],i==chosen))change(i);
            GUILayout.EndHorizontal();
        }
        void OnGUI()
        {
            if(tracks[0]==null)return;
            InitSkin();
            var old=GUI.matrix;float scale=UiScale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            float width=PanelWidth/scale,height=Screen.height/scale;
            GUI.DrawTexture(new Rect(0,0,width,height),panel);
            GUILayout.BeginArea(new Rect(9,6,width-18,height-12));
            GUILayout.Label("단원 검수실",title);
            Row(new[]{"전체","노랑","초록","파랑","분홍"},target+1,i=>SelectActor(i-1));
            GUILayout.BeginHorizontal();
            if(Btn("탈 · 포인트색 무작위"))ShuffleAppearance();
            if(Btn("팔다리 무작위 이식"))ShuffleLimbs();
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
            Row(new[]{"전신","왼쪽 어깨","얼굴","게임 시점"},framing,i=>SetView(i,yaw));
            GUILayout.Label("무대에서 우클릭 드래그로 회전 · 휠로 확대",caption);
            Row(new[]{"애니메이션","착용 · 절단"},tab,i=>{tab=i;scroll=Vector2.zero;});
            scroll=GUILayout.BeginScrollView(scroll,false,false);
            if(tab==0) PlaybackControls();else WardrobeControls();
            GUILayout.Space(6);
            GUILayout.Label("시점 각도",subhead);
            Row(new[]{"정면","옆면","뒷면"},Mathf.Abs(yaw)<1?0:Mathf.Abs(yaw-90)<1?1:Mathf.Abs(Mathf.Abs(yaw)-180)<1?2:-1,
                i=>SetView(framing,i*90));
            float angle=GUILayout.HorizontalSlider(yaw,-180,180);
            if(Mathf.Abs(angle-yaw)>.01f){yaw=angle;UpdateCamera();}
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            if(target<0)
            {
                for(int i=0;i<actors.Length;i++)
                {
                    Vector3 foot=studioCamera.WorldToScreenPoint(actors[i].transform.position);
                    var box=new Rect(foot.x/scale-32,(Screen.height-foot.y)/scale+4,64,25);
                    if(foot.z<=0 || box.center.x<width+32 || box.center.x>Screen.width/scale-32)continue;
                    if(GUI.Button(box,Cast[i],button))SelectActor(i);
                }
            }
            GUI.matrix=old;
        }

        void PlaybackControls()
        {
            var track=tracks[Lead];var motion=motions[track.index];
            GUILayout.Label(motion.name,subhead);
            GUILayout.Label($"{motion.layerName}   ·   {track.index+1}/{motions.Length}",caption);
            GUILayout.BeginHorizontal();
            if(Btn(track.paused?"재생":"일시정지"))ConfigurePlayback(track.sequence,!track.paused,track.speed);
            if(Btn("탭 순차 재생",track.sequence && track.sequenceGroup==browserGroup))StartBrowserSequence();
            if(Btn("한 동작 반복",!track.sequence))ConfigurePlayback(false,false,track.speed);
            GUILayout.EndHorizontal();
            Row(GroupLabels,(int)browserGroup,i=>
            {
                browserGroup=(MotionGroup)i;resultsScroll=Vector2.zero;filter="";
            });
            GUILayout.BeginHorizontal();
            GUILayout.Label("검색",caption,GUILayout.Width(34));
            string query=GUILayout.TextField(filter,field);
            if(query!=filter){filter=query;resultsScroll=Vector2.zero;}
            GUILayout.EndHorizontal();
            resultsScroll=GUILayout.BeginScrollView(resultsScroll,GUILayout.Height(130));
            int matches=0;
            for(int i=0;i<motions.Length;i++)
            {
                var m=motions[i];
                if(!InGroup(i,browserGroup) || (labels[i].IndexOf(filter,StringComparison.OrdinalIgnoreCase)<0 &&
                   m.name.IndexOf(filter,StringComparison.OrdinalIgnoreCase)<0 &&
                   m.clip.IndexOf(filter,StringComparison.OrdinalIgnoreCase)<0))continue;
                matches++;
                if(Btn(labels[i],i==track.index))
                {
                    ChooseMotion(i);
                    ConfigurePlayback(false,false,track.speed);
                }
            }
            if(matches==0)GUILayout.Label("일치하는 동작이 없습니다.",caption);
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if(Btn("이전"))ChooseMotion(AdjacentMotion(track.index,-1,browserGroup));
            if(Btn("다음"))ChooseMotion(AdjacentMotion(track.index,1,browserGroup));
            GUILayout.EndHorizontal();
            if(Btn("매달리기 · 팔 최대 높이"))
            {
                ChooseMotion(Array.FindIndex(motions,m=>m.layer==0&&m.name=="Hanging"));
                Seek(17f/61);
            }
            GUILayout.Label($"위상   {track.time:P0}",caption);
            float time=GUILayout.HorizontalSlider(track.time,0,.99999f);
            if(Mathf.Abs(time-track.time)>.0001f)Seek(time);
            GUILayout.Label("속도",caption);
            Row(new[]{"¼×","½×","1×","2×"},Array.IndexOf(Speeds,track.speed),i=>ConfigurePlayback(track.sequence,track.paused,Speeds[i]));
        }
        static readonly float[] Speeds={.25f,.5f,1,2};

        void WardrobeControls()
        {
            var t=tracks[Lead];
            bool sameMask=target>=0 || Array.TrueForAll(actors,w=>w.mask==actors[Lead].mask);
            bool sameOutfit=target>=0 || Array.TrueForAll(tracks,x=>x.outfit==t.outfit);
            GUILayout.Label("탈",subhead);
            GUILayout.BeginHorizontal();
            if(Btn("탈 벗기"))SetMasksWorn(false);
            if(Btn("다시 쓰기"))SetMasksWorn(true);
            GUILayout.EndHorizontal();
            Row(Masks,sameMask?(int)actors[Lead].mask:-1,i=>Wear((PerformerMask)i));
            GUILayout.Label("의상 포인트색",subhead);
            if(Btn("원본색",sameOutfit && t.outfit<0))Surface(-1,t.stains);
            Row(Palettes,sameOutfit?t.outfit:-1,i=>Surface(i,t.stains));
            if(Btn(t.stains?"혈흔 표시 중":"혈흔 숨김",t.stains))
            {
                bool show=!t.stains;
                for(int i=0;i<actors.Length;i++)if(Applies(i))
                {tracks[i].stains=show;actors[i].SetSurface(tracks[i].outfit,show);}
            }
            GUILayout.Label("사지 연결",subhead);
            if(target>=0)
                GUILayout.Label($"왼팔 {Cast[t.donors[0]]} · 오른팔 {Cast[t.donors[1]]}\n왼다리 {Cast[t.donors[2]]} · 오른다리 {Cast[t.donors[3]]}",caption);
            Row(Limbs,limb,i=>{limb=i;donor=t.donors[i];mode=t.modes[i];});
            GUILayout.Label("이식할 단원",caption);
            Row(Cast,donor,i=>donor=i);
            bool arm=limb<2;
            Row(new[]{arm?"어깨 이식":"골반 이식",arm?"팔꿈치 이식":"무릎 이식"},mode,i=>mode=i);
            Row(new[]{arm?"어깨 분리":"골반 분리",arm?"팔꿈치 분리":"무릎 분리"},mode-2,i=>mode=i+2);
            if(Btn("연결 상태 적용"))FitLimb(limb,donor,mode);
            if(Btn("동작에 맞춰 절단 단계 표시",t.followCuts))FollowMotionCuts(!t.followCuts);
        }
    }
}
