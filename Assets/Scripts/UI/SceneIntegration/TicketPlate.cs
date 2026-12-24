using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace CurtainCall.UI.SceneIntegration
{
    // Shared ticket geometry. Coordinates are in canvas units measured from the top left.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TicketPlate : MaskableGraphic
    {
        public float cut = 8;
        public Color edge = TicketUI.Gold;
        public float border = 1.4f;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            if (r.width <= 0 || r.height <= 0) return;
            if (border > 0) Fill(vh, r, edge, cut);
            r.xMin += border; r.xMax -= border; r.yMin += border; r.yMax -= border;
            if (r.width > 0 && r.height > 0) Fill(vh, r, color, Mathf.Max(0,cut-border*.6f));
        }

        static void Fill(VertexHelper vh, Rect r, Color tint, float c)
        {
            c = Mathf.Min(c, Mathf.Min(r.width, r.height)*.5f);
            int s = vh.currentVertCount;
            void V(float x, float y) => vh.AddVert(new Vector3(x,y), tint, Vector2.zero);
            V(r.xMin+c,r.yMax); V(r.xMax-c,r.yMax); V(r.xMax,r.yMax-c); V(r.xMax,r.yMin+c);
            V(r.xMax-c,r.yMin); V(r.xMin+c,r.yMin); V(r.xMin,r.yMin+c); V(r.xMin,r.yMax-c);
            for (int i=1;i<7;i++) vh.AddTriangle(s,s+i,s+i+1);
        }
    }

    internal static class TicketUI
    {
        internal static readonly Color Gold = new Color32(255,208,131,255), Cream = new Color32(255,238,211,255),
            Wine = new Color32(124,29,49,255), Ink = new Color32(33,21,29,252), Row = new Color32(57,39,46,255),
            Muted = new Color32(214,182,153,255), Line = new Color32(169,122,77,255), Negative = new Color32(255,157,144,255),
            Positive = new Color32(126,229,173,255);
        static TMP_FontAsset font;
        public static RectTransform Rect(Transform p,string name,float x,float y,float w,float h)
        {
            var r = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(p,false); Place(r,x,y,w,h);
            return r;
        }
        public static void Place(RectTransform r,float x,float y,float w,float h)
        {
            r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
            r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(w,h);
        }
        public static RectTransform CanvasRoot(Transform owner,string name,int order,bool interactive=false)
        {
            var root=Rect(null,name,0,0,0,0);
            var scene=owner.gameObject.scene;
            if(scene.name=="DontDestroyOnLoad") Object.DontDestroyOnLoad(root.gameObject);
            else if(scene.IsValid() && scene.isLoaded) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root.gameObject,scene);
            var canvas=root.gameObject.AddComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=order;
            var scale=root.gameObject.AddComponent<CanvasScaler>();
            scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution=new Vector2(1600,900);scale.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            if(interactive) root.gameObject.AddComponent<GraphicRaycaster>();
            return root;
        }
        public static RectTransform Plate(Transform p,string name,float x,float y,float w,float h,Color c,bool frame=true)
        {
            var r=Rect(p,name,x,y,w,h);
            r.gameObject.AddComponent<CanvasRenderer>();
            var plate=r.gameObject.AddComponent<TicketPlate>();
            plate.color=c;plate.raycastTarget=false;
            if(!frame)plate.border=0;
            return r;
        }
        public static TMP_Text Label(Transform p,string s,float x,float y,float w,float h,float size,Color c,bool left=false,bool wrap=false)
        {
            var t=Rect(p,"TicketLabel",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            if(!font)font=Resources.Load<TMP_FontAsset>("Fonts/SettingsUi/Pretendard-SemiBold SDF");
            if(font)t.font=font;
            t.raycastTarget=false;t.richText=false;t.color=c;t.text=s??"";
            // Thin dark strokes wash out on gold in linear color space.
            if(c==Ink)t.fontStyle=FontStyles.Bold;
            t.textWrappingMode=wrap?TextWrappingModes.Normal:TextWrappingModes.NoWrap;
            t.alignment=left?TextAlignmentOptions.MidlineLeft:TextAlignmentOptions.Midline;
            t.enableAutoSizing=true;t.fontSizeMax=size;t.fontSizeMin=Mathf.Min(14,size);t.overflowMode=TextOverflowModes.Ellipsis;
            return t;
        }
        public static Image Art(Transform p,Sprite sprite,float x,float y,float w,float h)
        {
            if(!sprite)return null;
            var i=Rect(p,"Art",x,y,w,h).gameObject.AddComponent<Image>();
            i.sprite=sprite;i.preserveAspect=true;i.raycastTarget=false;return i;
        }
        public static Button Button(Transform p,string title,float x,float y,float w,float h,UnityAction action,bool primary=false,bool enabled=true)
        {
            var r=Plate(p,title,x,y,w,h,primary&&enabled?Gold:Row);
            var hit=r.GetComponent<TicketPlate>();hit.raycastTarget=true;
            var b=r.gameObject.AddComponent<Button>();b.targetGraphic=hit;b.interactable=enabled;
            var colors=b.colors;colors.highlightedColor=new Color(1.18f,1.18f,1.18f);colors.selectedColor=colors.highlightedColor;
            colors.pressedColor=new Color(.8f,.75f,.7f);colors.disabledColor=Color.white;b.colors=colors;
            if(!enabled)hit.edge=Line;
            if(title.Length>0)Label(r,title,6,0,w-12,h,21,enabled?(primary?Ink:Cream):Muted);
            b.onClick.AddListener(action);return b;
        }
        public static void Warm(Transform root)
        {
            if(!HudUIManager.Current || !HudUIManager.Current.TryGetComponent<UiRuntimeFontFallback>(out var f))return;
            var s=new System.Text.StringBuilder();
            foreach(var t in root.GetComponentsInChildren<TMP_Text>(true))s.Append(t.text);
            f.WarmUpLocalText(root,s.ToString());
        }
        public static void DestroyRoot(RectTransform root)
        {
            if(!root)return;
            root.gameObject.SetActive(false);Object.Destroy(root.gameObject);
        }
    }
}
