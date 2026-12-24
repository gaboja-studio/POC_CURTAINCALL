using System.Collections.Generic;
using CurtainCall.UI.BackstageHudV1;
using CurtainCall.WaitingRoom;
using UnityEngine;
using UnityEngine.InputSystem;
using static CurtainCall.UI.SceneIntegration.TicketUI;

namespace CurtainCall.UI.SceneIntegration
{
    // Compare UIDs across both slots. Reordering or using a tool is not a pickup.
    sealed class InventorySlotTooltip
    {
        RectTransform root,card;
        int uid,first,second;
        bool synced;
        float expiry;
        Vector3? origin;
        public int Slot { get; private set; }=-1;
        public bool IsOpen=>Slot>=0;
        public void Reset(){synced=false;Hide();}

        public void Observe(IReadOnlyList<PropItem> held, bool allowed, Transform owner, Vector3? feet)
        {
            int a=held!=null && held.Count>0?held[0].Uid:0;
            int b=held!=null && held.Count>1?held[1].Uid:0;
            bool Added(int id)=>id!=0 && id!=first && id!=second;
            int index=Added(a)?0:Added(b)?1:-1;
            if(synced && allowed && index>=0)Show(index,held[index],owner,feet,true);
            first=a;second=b;synced=true;
        }
        public void Show(int index,PropItem item,Transform owner,Vector3? feet,bool pickup)
        {
            Hide();
            if(!root)root=CanvasRoot(owner,"InventorySlotTooltip",196);
            string body=ItemCatalog.Tooltip(item.ItemId);
            if(string.IsNullOrWhiteSpace(body))body=ItemCatalog.Description(item.ItemId);
            float height=Mathf.Clamp(142+(body?.Length??0)*.65f,164,298);
            card=Plate(root,"ItemTicket",0,0,367,height,Ink);
            Plate(card,"Title",2,2,363,53,Wine,false);
            Label(card,ItemCatalog.DisplayName(item),16,5,248,44,21,Cream,true);
            if(item.Uses!=ItemUses.Unlimited)
                Label(card,$"{item.Uses} / {ItemCatalog.NewUses(item.ItemId)}",265,5,90,44,18,Gold);
            Label(card,body,16,61,335,height-72,18,Cream,true,true);
            Warm(card);
            Slot=index;uid=item.Uid;origin=feet;expiry=pickup?Time.unscaledTime+3f:float.PositiveInfinity;
        }
        public void Tick(InventorySlotsView slots, Canvas slotCanvas, PropItem current, Vector3? feet, bool allowed)
        {
            if(!IsOpen)return;
            bool moved=origin.HasValue && feet.HasValue && Vector3.ProjectOnPlane(feet.Value-origin.Value,Vector3.up).sqrMagnitude>.0225f;
            var slot=slots && Slot<slots.SlotCount?slots.GetSlot(Slot):null;
            if(!allowed || !card || current.Uid!=uid || !slot || !slot.isActiveAndEnabled ||
                Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame ||
                Time.unscaledTime>=expiry || (float.IsPositiveInfinity(expiry)&&moved)){Hide();return;}
            var r=(RectTransform)slot.transform;
            var camera=slotCanvas && slotCanvas.renderMode!=RenderMode.ScreenSpaceOverlay?slotCanvas.worldCamera:null;
            var screen=RectTransformUtility.WorldToScreenPoint(camera,r.TransformPoint(r.rect.max));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root,screen,null,out var p);
            card.anchoredPosition=new Vector2(Mathf.Clamp(p.x-root.rect.xMin-card.rect.width,12,root.rect.width-card.rect.width-14),
                // Leave room for the selected item name that sits between the slots and the card.
                Mathf.Min(-10,p.y-root.rect.yMax+card.rect.height+46));
        }
        public void Hide(bool immediate=false){DestroyRoot(card);card=null;Slot=-1;uid=0;}
        public void Dispose(){Hide();DestroyRoot(root);}
    }
}
