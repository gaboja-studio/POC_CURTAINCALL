using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using static CurtainCall.UI.SceneIntegration.TicketUI;

namespace CurtainCall.UI.SceneIntegration
{
    // Owns the ticket colors of one control. Runs after the original visual, which repaints its label on state changes.
    [DefaultExecutionOrder(1000)]
    sealed class TicketControl : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        Selectable control;
        Toggle tab;
        TicketPlate skin;
        TMP_Text[] labels;
        Image[] icons;
        bool primary,warning,hovered;
        public void Bind(TicketPlate plate,bool isPrimary,bool isWarning)
        {
            skin=plate;primary=isPrimary;warning=isWarning;
            control=GetComponent<Selectable>();tab=control as Toggle;
            labels=GetComponentsInChildren<TMP_Text>(true);
            icons=System.Array.FindAll(GetComponentsInChildren<Image>(true),x=>x.enabled && x.name!="30_Focus" && x.transform!=transform);
            LateUpdate();
        }
        public void OnPointerEnter(PointerEventData e)=>hovered=true;
        public void OnPointerExit(PointerEventData e)=>hovered=false;
        void OnDisable()=>hovered=false;
        void LateUpdate()
        {
            if(!skin)return;
            bool usable=!control || control.IsInteractable();
            bool filled=tab?tab.isOn:primary && usable;
            Color back=filled?Gold:tab?(hovered?Row:Color.clear):warning && usable?Wine:Row;
            if(hovered && usable && !tab)back=Color.Lerp(back,Color.white,.16f);
            Color text=filled?Ink:usable?Cream:Muted;
            skin.color=back;
            Color edge=tab && !filled?Color.clear:usable?Gold:Line;
            if(skin.edge!=edge){skin.edge=edge;skin.SetVerticesDirty();}
            foreach(var label in labels)if(label){label.color=text;label.fontStyle=filled?FontStyles.Bold:FontStyles.Normal;}
            foreach(var icon in icons)if(icon)icon.color=text;
        }
    }

    // The confirmation is wider but shorter than the menu. Hide the menu ticket behind it until it has closed.
    sealed class TicketMenuCover : MonoBehaviour
    {
        CanvasGroup[] menu;
        CurtainCall.UI.PanelsV1.CurtainCallPanelView confirm;
        public void Bind(Transform panel,CurtainCall.UI.PanelsV1.CurtainCallPanelView dialog)
        {
            confirm=dialog;
            var parts=new System.Collections.Generic.List<CanvasGroup>();
            foreach(string path in new[]{"Ticket","50_Content/Header","50_Content/Tent","50_Content/TitleTMP","50_Content/Divider"})
                if(panel.Find(path) is Transform part)
                    parts.Add(part.TryGetComponent<CanvasGroup>(out var g)?g:part.gameObject.AddComponent<CanvasGroup>());
            menu=parts.ToArray();
        }
        void LateUpdate()
        {
            float alpha=confirm.IsShown || confirm.Group.alpha>0?0:1;
            foreach(var part in menu)if(part && part.alpha!=alpha)part.alpha=alpha;
        }
    }

    // Retain the original controls, events, focus, settings drafts and rebinding behavior.
    static class TicketWindows
    {
        static void Move(Transform parent,string path,float x,float y,float w,float h)
        {
            if(parent.Find(path) is RectTransform r)Place(r,x,y,w,h);
        }
        static void Face(RectTransform root,float w,float h)
        {
            foreach(string name in new[]{"00_Shadow","10_Body","20_Frame","30_Corners","40_WarningAccent"})
                if(root.Find(name) is Transform layer)layer.gameObject.SetActive(false);
            var bg=Plate(root,"Ticket",0,0,w,h,Ink);
            bg.SetAsFirstSibling();bg.GetComponent<TicketPlate>().raycastTarget=true;
        }
        static void Line(Transform p,Vector2 a,Vector2 b,float thickness=2)
        {
            var diff=b-a;
            var r=Plate(p,"Thread",a.x,a.y,diff.magnitude,thickness,Gold,false);
            r.localRotation=Quaternion.Euler(0,0,-Mathf.Atan2(diff.y,diff.x)*Mathf.Rad2Deg);
        }
        static void Brand(Transform p,float x,float y)
        {
            var m=Rect(p,"Tent",x-60,y,120,78);
            Line(m,new(60,1),new(60,13));Line(m,new(60,1),new(73,5));Line(m,new(73,5),new(60,9));
            for(int i=-2;i<=2;i++)
            {
                Line(m,new(60,13),new(60+i*22,33));
                Line(m,new(60+i*19,33),new(60+i*19,54));
            }
            Line(m,new(15,33),new(105,33));Line(m,new(14,54),new(106,54));
            Label(m,"C U R T A I N   C A L L",-40,57,200,20,14,Gold);
        }
        static void Accent(Transform root,string path,bool primary=false,bool warning=false)
        {
            var control=root.Find(path);
            if(!control)return;
            // The original visuals repaint these layers on every state change, so turn them off instead of tinting them.
            foreach(var img in control.GetComponentsInChildren<Image>(true))
                if(img.name is "00_Shadow" or "00_Body" or "10_Body" or "20_Frame" or "20_Selected")img.enabled=false;
            var r=(RectTransform)control;
            var skin=Plate(r,"TicketButton",0,0,0,0,primary?Gold:warning?Wine:Row);
            skin.anchorMin=Vector2.zero;skin.anchorMax=Vector2.one;skin.offsetMin=skin.offsetMax=Vector2.zero;
            // The disabled body used to receive the pointer, so the new plate takes over the hit area.
            skin.GetComponent<TicketPlate>().raycastTarget=true;
            skin.SetSiblingIndex(Mathf.Min(2,r.childCount-1));
            foreach(var t in control.GetComponentsInChildren<TMP_Text>(true))
                if(t.transform!=control){var top=t.transform;while(top.parent!=control)top=top.parent;top.SetAsLastSibling();}
            control.gameObject.AddComponent<TicketControl>().Bind(skin.GetComponent<TicketPlate>(),primary,warning);
        }

        public static void Menu(Transform root)
        {
            foreach(var panel in root.GetComponentsInChildren<RectTransform>(true))
            {
                bool main=panel.name=="Menu_C13";
                if(!main && panel.name!="LeaveConfirmation")continue;
                var c=panel.Find("50_Content");
                if(!c)continue;
                if(main)
                {
                    panel.sizeDelta=new(384,493);
                    Face(panel,384,493);
                    Plate(c,"Header",2,2,380,154,Wine,false).SetAsFirstSibling();
                    Brand(c,192,13);
                    Move(c,"TitleTMP",20,96,344,48);
                    if(c.Find("TitleTMP")?.GetComponent<TMP_Text>() is TMP_Text title)title.alignment=TextAlignmentOptions.Midline;
                    Move(c,"Divider",32,149,320,14);
                    var actions=c.Find("ActionsAndFooter");
                    if(actions)
                    {
                        Move(actions,"Button_Resume",32,179,320,56);
                        Move(actions,"Button_Settings",32,250,320,56);
                        Move(actions,"Button_RequestLeave",32,321,320,56);
                        Move(actions,"FooterTMP",20,405,344,60);
                        Move(actions,"Divider",32,387,320,12);
                        if(actions.Find("FooterTMP")?.GetComponent<TMP_Text>() is TMP_Text footer)footer.alignment=TextAlignmentOptions.Midline;
                        Accent(actions,"Button_Resume",true);
                        Accent(actions,"Button_Settings");
                        Accent(actions,"Button_RequestLeave",false,true);
                    }
                }
                else
                {
                    panel.anchoredPosition=Vector2.zero;
                    Face(panel,512,304);
                    Plate(c,"Header",2,2,508,80,Wine,false).SetAsFirstSibling();
                    Accent(c,"Button_ReturnToMenu",true);
                    Accent(c,"Button_ConfirmLeave",false,true);
                }
            }
            var panels=root.GetComponentsInChildren<CurtainCall.UI.PanelsV1.CurtainCallPanelView>(true);
            var menu=System.Array.Find(panels,x=>x.name=="Menu_C13");
            var confirm=System.Array.Find(panels,x=>x.name=="LeaveConfirmation");
            if(menu && confirm)root.gameObject.AddComponent<TicketMenuCover>().Bind(menu.transform,confirm);
        }
        public static void Settings(RectTransform root)
        {
            var vis=root.Find("00_Visuals") as RectTransform;
            var c=vis?vis.Find("40_Content"):null;
            if(!c || !c.Find("10_Tabs/00_Tab"))return;
            root.anchorMin=root.anchorMax=root.pivot=new Vector2(.5f,.5f);
            root.anchoredPosition=Vector2.zero;
            root.sizeDelta=new Vector2(1180,724);
            Face(vis,1180,724);
            var stub=Plate(c,"Admission",2,2,226,720,Wine,false);
            stub.SetAsFirstSibling();Brand(stub,113,34);
            Label(stub,"A D M I T   O N E",14,643,198,42,17,Gold);
            Move(c,"00_SettingsIcon",257,34,32,32);
            Move(c,"01_TitleTMP",309,23,304,52);
            Move(c,"02_GameplayHintTMP",711,30,408,38);
            for(int i=0;i<5;i++)
            {
                string tab="10_Tabs/"+i.ToString("00")+"_Tab";
                Move(c,tab,24,170+i*68,182,56);
                Accent(c,tab);
            }
            Move(c,"20_TopDivider",258,86,884,16);
            Move(c,"30_Scroll",266,115,868,482);
            Move(c,"30_Scroll/00_Viewport",0,0,840,482);
            Move(c,"30_Scroll/10_Scrollbar",844,0,24,482);
            Move(c,"40_FooterDivider",258,602,884,16);
            Move(c,"50_Cancel",266,638,216,56);
            Move(c,"60_FooterMessageTMP",490,638,406,56);
            Move(c,"70_Apply",916,638,216,56);
            Move(vis,"90_ActionConfirmation/00_Dialog",318,226,544,272);
            if(vis.Find("90_ActionConfirmation/00_Dialog") is RectTransform dialog)
            {
                Face(dialog,544,272);
                Plate(dialog,"Header",2,2,540,66,Wine,false).SetSiblingIndex(1);
            }
            Accent(c,"50_Cancel");Accent(c,"70_Apply",true);
            Warm(root);
        }
    }
}
