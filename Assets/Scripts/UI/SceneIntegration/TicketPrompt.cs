using CurtainCall.WaitingRoom;
using UnityEngine;
using static CurtainCall.UI.SceneIntegration.TicketUI;

namespace CurtainCall.UI.SceneIntegration
{
    // Keep target selection and progress on the common interaction presenter.
    internal sealed class TicketPrompt
    {
        RectTransform root, card, meter;
        string last;
        public void Hide(){if(root)root.gameObject.SetActive(false);}
        public void Dispose()=>DestroyRoot(root);
        public void Show(Transform owner,string key,string action,string help,bool enabled,bool hold,float progress,bool noKey,Transform target)
        {
            if(!root)root=CanvasRoot(owner,"InteractionTicket",190);
            root.gameObject.SetActive(true);
            string item=ShopDeliverySlot.FocusedItem(target);
            if(item!=null && WaitingRoomShop.Instance)
                help+=$"    대기 {WaitingRoomShop.Instance.Waiting.Count}개";
            string state=$"{key}|{action}|{help}|{enabled}|{hold}|{noKey}|{item}";
            if(last!=state || !card)
            {
                last=state;DestroyRoot(card);
                float width=item!=null?490:Mathf.Clamp(131+Mathf.Max(action.Length*21,help.Length*14),302,600);
                float h=string.IsNullOrWhiteSpace(help)?63:83;
                card=Plate(root,"Action",0,34,width,h,Ink);
                card.anchorMin=card.anchorMax=card.pivot=new Vector2(.5f,0);
                card.anchoredPosition=new Vector2(0,30);
                float x=18;
                if(!noKey)
                {
                    Plate(card,"KeyStub",2,2,68,h-4,Wine,false);
                    var cap=Plate(card,"Key",15,(h-41)/2,42,41,enabled?Gold:Muted,false);
                    Label(cap,key,1,0,40,41,23,Ink);
                    x=88;
                }
                if(item!=null)
                {
                    Art(card,CurtainCall.ItemArt.ItemVisualAssets.Icon(item),x-7,5,70,70);
                    x+=71;
                }
                Label(card,action,x,h==63?6:4,width-x-15,h==63?49:41,21,enabled?Cream:Muted,true);
                if(h>63)Label(card,help,x,41,width-x-12,31,16,Gold,true);
                meter=hold?Plate(card,"HoldProgress",9,h-7,0,5,Gold,false):null;
                Warm(card);
            }
            if(meter)meter.sizeDelta=new Vector2((card.rect.width-18)*Mathf.Clamp01(progress),5);
        }
    }
}
