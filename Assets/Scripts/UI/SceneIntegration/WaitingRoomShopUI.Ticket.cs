using System;
using System.Linq;
using CurtainCall.Sound;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Player;
using CurtainCall.UI.ShopV1;
using CurtainCall.WaitingRoom;
using UnityEngine;
using UnityEngine.UI;
using static CurtainCall.UI.SceneIntegration.TicketUI;

namespace CurtainCall.UI.SceneIntegration
{
    public sealed partial class WaitingRoomShopUI
    {
        RectTransform ticketCanvas, ticketPanel;
        ShopPresentation ticketModel;
        string confirmation, ticketMessage, ticketKey;
        float messageUntil;
        Sprite handset;
        CanvasGroup standard;
        static readonly string[] Limbs={"왼팔","오른팔","왼다리","오른다리"};
        static readonly string[] Layers={"arm-left","arm-right","leg-left","leg-right","torso","head"};

        void CloseTicket()
        {
            if (phone && phone.CancelDialog == CancelDialog) phone.CancelDialog=null;
            if(ticketCanvas)ticketCanvas.gameObject.SetActive(false);
            confirmation=ticketKey=ticketMessage=null;
            WaitingRoomTicket.ShopOpen=false;
            ticketModel=null;
        }
        bool CancelDialog()
        {
            if(confirmation==null)return false;
            confirmation=null;ticketKey=null;
            return true;
        }
        void OnDestroy(){WaitingRoomTicket.ShopOpen=false;DestroyRoot(ticketCanvas);}
        void ChangeCount(int delta)
        {
            if(view.IsBusy || !service)return;
            medicalParts=Mathf.Clamp(medicalParts+delta,1,MedicalMax);
            fingerprint=null;nextRefresh=0; ticketKey=null;
        }
        BodyPart Lost => NetworkPlayer.Local ? NetworkPlayer.Local.LostParts : BodyPart.None;
        string Quote(ShopEntryPresentation e) => e==null?null:$"{e.Id}|{e.PriceText}|{shop.Balance}|{(e.Id=="medical"?medicalParts:0)}|{Lost}|{service?.BookedLimbs}";
        static bool Allowed(ShopEntryPresentation e) => e!=null && e.Available && e.Actions.Count>0 && e.Actions[0].Interactable;
        void Checkout()
        {
            if(!phone || !phone.IsOpen || !shop || view.IsBusy || confirmation==null)return;
            var entry=Build().Entries.FirstOrDefault(x=>x.Id==view.SelectedEntryId);
            bool valid=Allowed(entry) && Quote(entry)==confirmation;
            confirmation=null;ticketKey=fingerprint=null;nextRefresh=0;
            if(valid)view.RequestAction(entry.Actions[0].Id);
            else NotifyTicket("주문 정보가 바뀌었습니다. 다시 확인하세요.");
        }
        void NotifyTicket(string text)
        {
            ticketMessage=text;messageUntil=Time.unscaledTime+3f;ticketKey=null;
        }
        void LateUpdate()
        {
            if(!view || !view.IsVisible || !phone || !phone.IsOpen || !shop || ticketModel==null)
            {
                if(ticketCanvas && ticketCanvas.gameObject.activeSelf)CloseTicket();
                return;
            }
            if(!ticketCanvas)
            {
                var stage=view.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r=>r.name=="10_LayoutStage");
                if(!stage)return;
                standard=stage.gameObject.AddComponent<CanvasGroup>();
                standard.alpha=0;standard.blocksRaycasts=standard.interactable=false;
                handset=view.GetComponentsInChildren<Image>(true).FirstOrDefault(x=>x.name=="02_Handset")?.sprite;
                ticketCanvas=CanvasRoot(transform,"BackstageShop",345,true);
            }
            phone.CancelDialog=CancelDialog;
            ticketCanvas.gameObject.SetActive(true);
            WaitingRoomTicket.ShopOpen=true;
            if(Time.unscaledTime>=messageUntil)ticketMessage=null;
            var tab=view.CurrentTab;
            var entry=ticketModel.Entries.FirstOrDefault(x=>x.Id==view.SelectedEntryId && x.Tab==tab);
            if(confirmation!=null && (Quote(entry)!=confirmation || !Allowed(entry)))
            {
                confirmation=null; NotifyTicket("주문 정보가 바뀌었습니다. 다시 확인하세요.");
            }
            string key=$"{ticketModel.Revision}|{tab}|{entry?.Id}|{view.IsBusy}|{confirmation}|{ticketMessage}|{shop.Balance}|{shop.Waiting.Count}|{Lost}";
            if(ticketKey==key)return;
            ticketKey=key;
            DestroyRoot(ticketPanel);
            var r=ticketPanel=Plate(ticketCanvas,"ShopTicket",32,0,850,718,Ink);
            r.anchorMin=r.anchorMax=new Vector2(0,.5f); r.pivot=new Vector2(0,.5f);
            r.GetComponent<TicketPlate>().raycastTarget=true;
            Plate(r,"Header",2,2,846,85,Wine,false);
            Label(r,"상점",32,10,205,43,32,Cream,true);
            Label(r,"C U R T A I N   C A L L",33,51,250,26,15,Gold,true);
            Art(r,handset,303,7,208,73);
            Label(r,"공동 자금     "+shop.Balance+" 토큰",568,12,260,60,23,Gold);
            void Tab(ShopTab t,string name,int i)
            {
                var b=Button(r,name,24+141*i,104,129,49,()=>view.SelectTab(t),t==tab,!view.IsBusy);
                if(confirmation==null && t==tab)b.Select();
            }
            Tab(ExplorationTab,"탐색",0);Tab(PerformanceTab,"공연",1);Tab(ServiceTab,"서비스",2);
            Label(r,"배송구 대기   "+shop.Waiting.Count+"개",572,102,254,52,20,Gold);
            if(tab==ServiceTab && entry!=null) Medical(r,entry);
            else Products(r,entry);
            Plate(r,"Divider",24,638,802,2,Line,false);
            Button(r,"닫기   Esc",25,654,151,46,view.Close);
            Label(r,view.IsBusy?"요청 처리 중…":ticketMessage??"플레이는 계속됩니다",193,650,624,52,18,Muted);
            if(confirmation!=null && entry!=null) ConfirmTicket(r,entry);
            Warm(r);UiButtonSound.Bind(r);
        }
        void Products(RectTransform r,ShopEntryPresentation current)
        {
            int row=0;
            foreach(var item in ticketModel.Entries.Where(x=>x.Tab==view.CurrentTab))
            {
                var b=Button(r,"",24,178+row++*111,362,99,()=>view.SelectEntry(item.Id),false,!view.IsBusy);
                var bg=(TicketPlate)b.targetGraphic;
                if(item==current)bg.color=Wine;
                else bg.edge=Line;
                var t=b.transform;
                Art(t,view.ResolveIcon(item.IconKey),5,6,81,87);
                Label(t,item.Title,90,14,192,39,21,Cream,true);
                Label(t,item.Subtitle,90,53,228,28,16,Muted,true);
                Label(t,item.PriceText,285,14,69,39,22,Gold);
            }
            if(current==null)return;
            var d=Plate(r,"Details",405,178,421,438,Row,false);
            Art(d,view.ResolveIcon(current.IconKey),128,4,165,140);
            Label(d,current.Title,14,142,393,38,26,Cream);
            Label(d,current.Description,22,181,377,160,19,Cream,true,true);
            Label(d,current.UnavailableReason,14,339,393,31,17,Negative);
            Label(d,current.PriceDetail,12,371,158,49,18,Gold);
            if(current.Actions.Count>0)OrderButton(d,current,179,370,223);
        }
        void OrderButton(RectTransform r,ShopEntryPresentation e,int x,int y,int width)
        {
            Button(r,e.Actions[0].Label,x,y,width,52,()=>{confirmation=Quote(e);ticketKey=null;},true,Allowed(e)&&!view.IsBusy);
        }
        void Medical(RectTransform r,ShopEntryPresentation entry)
        {
            var lost=Lost;
            int already=service && service.LocalIsAdding?service.BookedLimbs:0;
            var restore=LimbBookingFigure.RestoreSet(lost,already+medicalParts);
            var figure=Plate(r,"Body",25,176,294,346,Row,false);
            for(int i=0;i<Layers.Length;i++)
            {
                var layer=Art(figure,Resources.Load<Sprite>("Prefabs/UIs/Roles/Retained/ShopUi/LimbFigure/limb-"+Layers[i]),49,14,196,275);
                if(!layer)continue;
                var part=i<4?(BodyPart)(1<<i):BodyPart.None;
                layer.color=(restore&part)!=0?Positive:(lost&part)!=0?Negative:Cream;
            }
            Label(figure,"정상",9,294,86,37,17,Cream);
            Label(figure,"이번 복구",95,294,104,37,17,Positive);
            Label(figure,"미복구",199,294,86,37,17,Negative);
            Label(r,"신체 복구 예약",346,173,451,49,30,Cream,true);
            Label(r,entry.PriceDetail,346,224,464,34,20,Gold,true);
            Label(r,"최근에 잃은 부위부터 복구합니다.",346,263,460,33,19,Muted,true);
            int line=0;
            for(var remaining=lost;remaining!=BodyPart.None && line<4;)
            {
                var part=PlayerCondition.NextRestore(remaining);
                if(part==BodyPart.None)break;
                remaining &= ~part;
                int i=Array.IndexOf(new[]{BodyPart.LeftArm,BodyPart.RightArm,BodyPart.LeftLeg,BodyPart.RightLeg},part);
                int y=304+line*42;
                Label(r,$"{line+1:00}     {Limbs[i]}",346,y,210,39,21,Cream,true);
                Label(r,line<already?"기존 예약":(restore&part)!=0?"복구 예정":"미복구",635,y,175,39,19,(restore&part)!=0?Positive:Negative);
                line++;
            }
            Label(r,string.IsNullOrEmpty(entry.UnavailableReason)?entry.StatusText:entry.UnavailableReason,337,480,480,46,18,Negative,false,true);
            bool change=!view.IsBusy && service && MedicalMax>1;
            Button(r,"−",28,554,56,52,()=>ChangeCount(-1),false,change && medicalParts>1);
            Label(r,lost==BodyPart.None?"0 / 0":medicalParts+" / "+MedicalMax,87,554,134,52,23,Cream);
            Button(r,"+",224,554,56,52,()=>ChangeCount(1),false,change && medicalParts<MedicalMax);
            Label(r,"합계   "+(lost==BodyPart.None?"0":entry.PriceText)+" 토큰",306,554,246,52,22,Gold);
            OrderButton(r,entry,575,554,240);
            Label(r,"예약 후 로비 ⑧ 신체 복구 승강기에서 이용하세요.",330,606,490,25,16,Muted);
        }
        void ConfirmTicket(RectTransform r,ShopEntryPresentation e)
        {
            var shade=Plate(r,"Block",0,0,850,718,new Color(0,0,0,.72f),false);
            shade.GetComponent<TicketPlate>().raycastTarget=true;
            var box=Plate(shade,"Confirm",144,160,562,395,Ink);
            bool med=e.Id=="medical";
            Plate(box,"Header",2,2,558,65,Wine,false);
            Label(box,med?"예약 확인":"구매 확인",22,5,518,59,23,Cream,true);
            Label(box,med?"신체 복구를 예약할까요?":"공동 자금으로 구매할까요?",20,83,522,45,27,Cream);
            Label(box,e.Title+"     "+e.PriceText+" 토큰",18,135,526,45,23,Gold);
            Label(box,med?"로비 ⑧ 신체 복구 승강기에서 이용하세요.":"구매한 기물은 배송구에서 받으세요.",14,186,534,40,19,Muted);
            if(long.TryParse(e.PriceText,out long cost))
                Label(box,$"공동 자금   {shop.Balance}      →      잔액   {shop.Balance-cost}",18,234,526,52,23,Gold);
            var cancel=Button(box,"취소",26,311,246,55,()=>CancelDialog());
            var submit=Button(box,med?"예약 확정":"구매 확정",289,311,246,55,Checkout,true);
            var nav=new Navigation{mode=Navigation.Mode.Explicit,selectOnRight=submit};cancel.navigation=nav;
            nav.selectOnRight=null;nav.selectOnLeft=cancel;submit.navigation=nav;cancel.Select();
        }
    }
}
