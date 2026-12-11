using CurtainCall.HumanCannon;
using CurtainCall.ItemArt;
using CurtainCall.WaitingRoom;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Settings;
using UnityEngine;

namespace CurtainCall.Player
{
    // Values 0..4 are the existing generic item gestures. New gestures share
    // the manipulation policy and only transmit motion, never typed content.
    internal enum StationGesture { None = 0, Keyboard = 5, Keypad, InsertCell, RemoveCell, Tap, Release }

    public sealed partial class HumanoidPlayerPresentation
    {
        /// <summary>상호작용 동작 레이어(몸통·머리·양팔). 이동 중에도 상체 전체로 손을 뻗는다.</summary>
        public const string ItemUpperBodyLayer = "ItemRightHand";
        /// <summary>계속 든 자세(들기·조준·꺼내기·넣기) 레이어(오른팔만). 몸통·왼팔은 이동 동작을 따른다.</summary>
        public const string ItemRightArmLayer = "ItemRightArm";
        string itemAction, itemLayerState, shownItem, visualItem, gestureItem;
        StationGesture station;
        bool typing, tapLeft;
        float lastTap, keyWeight;
        bool AtKeys => station is StationGesture.Keyboard or StationGesture.Keypad;
        bool AtSocket => station is StationGesture.InsertCell or StationGesture.RemoveCell;
        Coroutine toolUse;
        int itemActionRevision;
        float itemActionUntil, itemActionSince;
        Vector3 reachPoint;
        bool pickingUp, pickupFromEmpty, supportedItemCrawl;
        float movingReach;
        int droppingUid;
        Renderer[] hiddenDrop;
        bool Reaching => (pickingUp || droppingUid != 0) && Time.time < itemActionUntil;
        bool FixedItemPose => model && model.HasPlatformArms && model.Animator.isHuman;
        float interactionMoveLockUntil;
        float interactionActionUntil;
        int activeInteractionKind = -1;
        bool activeInteractionAllowsMovement;
        public bool InteractionActionLocked => isActiveAndEnabled && Time.time < interactionActionUntil && activeInteractionKind >= 0
            && !GameSettings.Base.Presentation.InteractionPolicy(activeInteractionKind).AllowInterrupt && CanUseItemHands;
        public bool InteractionMovementLocked => isActiveAndEnabled && Time.time < interactionMoveLockUntil && CanUseItemHands;
        bool CanUseItemHands => (balance == null || !balance.HasFallen)
            && (network == null || !network.IsSpawned || network.State == PlayerState.Normal && !HumanCannonCarry.HasOccupiedHands(network));
        static float InteractionDuration(int kind) => kind == 0 ? 1.2f : kind == 2 ? 1.6f : 1.4f;
        GameObject heldItemVisual;
        public GameObject HeldItemVisual => heldItemVisual;
        public string ItemMotion => itemAction;
        /// <summary>벽 부수기 연타 간격(초). 누를 때마다 내려치기 동작을 처음부터 다시 재생하고 바로 한 번 친다(2026-11-02 사용자).</summary>
        const float WallMashGap = .18f, WallMashImpact = .12f;
        float lastWallMash = -1f;
        public void UseToolAtContact(IShopTarget target, IShopPresentation presentation, IExplorationTarget tool)
        {
            if (ExplorationTargets.ToolsBlocked) return;
            if (model == null || condition.AllLimbsLost || !CanUseItemHands) return;
            if (target is BreakableWall)
            {
                // 연타: 앞 동작이 끝나기를 기다리지 않고 동작을 초기화해 다시 내려친다. 앞 타격 판정은 그대로 살린다.
                if (Time.time - lastWallMash < WallMashGap) return;
                lastWallMash = Time.time;
                interactionActionUntil = 0f;
                RequestItemMotion(0, presentation.PresentationPoint);
                StartCoroutine(CompleteToolUse(target, presentation, tool, WallMashImpact, tracked: false));
                return;
            }
            if (InteractionActionLocked) return;
            if (toolUse != null) { StopCoroutine(toolUse); toolUse = null; }
            int kind = tool.ToolId == ItemUses.StakePuller ? 0 : 1;
            RequestItemMotion(kind, presentation.PresentationPoint);
            toolUse = StartCoroutine(CompleteToolUse(target, presentation, tool, kind == 0 ? .66f : .7f, tracked: true));
        }
        System.Collections.IEnumerator CompleteToolUse(IShopTarget target, IShopPresentation presentation, IExplorationTarget tool, float seconds, bool tracked)
        {
            int revision = itemActionRevision;
            yield return new WaitForSeconds(seconds);
            bool exists = target is not Object obj || obj != null;
            if (revision == itemActionRevision && CanUseItemHands && exists && presentation.IsAvailable
                && !condition.AllLimbsLost && target.Reach(transform.position, this) >= 0
                && (ExplorationTargets.LocalHolds(tool.ToolId) || ExplorationTargets.AllowsBareHands(tool)))
            {
                target.Interact();
                Sound.SoundManager.Play(Sound.SoundSituations.InteractionAccepted);
            }
            if (!tracked) yield break;
            yield return new WaitForSeconds(.5f);
            if (revision == itemActionRevision) toolUse = null;
        }
        float slowStrikeUntil, slowStrikeProgress;
        /// <summary>
        /// 맨몸 부수기(2026-11-13 사용자): F를 누르고 있는 동안 타격 동작을 진행(0~1)에 맞춰 느리게 보여 준다. 매 프레임 부르고, 부르지 않으면 곧 끝난다.
        /// 지금 손을 쓸 수 없으면 false. 다른 화면에는 한 번 휘두를 때마다 타격 동작을 한 번 알린다.
        /// </summary>
        public bool HoldSlowStrike(int kind, Vector3 point, float progress)
        {
            if (kind < 0 || kind > 2 || model == null || condition.AllLimbsLost || !CanUseItemHands) return false;
            progress = Mathf.Clamp(progress, 0f, .98f);
            bool begin = Time.time >= slowStrikeUntil || progress < slowStrikeProgress;
            slowStrikeProgress = progress;
            slowStrikeUntil = Time.time + .15f;
            if (begin)
            {
                if (toolUse != null) { StopCoroutine(toolUse); toolUse = null; }
                bool allowMovement = GameSettings.Base.Presentation.InteractionPolicy(kind).AllowMovement;
                ReceiveItemMotion(kind, point, allowMovement);
                if (network != null && network.IsSpawned) network.SendItemGesture(kind, point, allowMovement);
            }
            itemActionUntil = slowStrikeUntil;
            if (!activeInteractionAllowsMovement) interactionMoveLockUntil = slowStrikeUntil;
            return true;
        }
        public void RequestItemMotion(int kind, Vector3 point) => RequestItemMotion(kind, point, kind);
        /// <summary>kind는 재생할 동작, policyKind는 이동·스킵 허용을 읽을 설정 항목(예: 열쇠 줍기 = 줍기 동작 + 열쇠 설정).</summary>
        public void RequestItemMotion(int kind, Vector3 point, int policyKind)
        {
            if (!ExplorationKeys.Enabled && (kind == 3 || policyKind == 3)) return;
            if (kind < 0 || kind > (int)StationGesture.RemoveCell || policyKind < 0 || policyKind > 4 || model == null || condition.AllLimbsLost
                || !CanUseItemHands || InteractionActionLocked) return;
            if (toolUse != null) { StopCoroutine(toolUse); toolUse = null; }
            activeInteractionAllowsMovement = GameSettings.Base.Presentation.InteractionPolicy(policyKind).AllowMovement;
            interactionMoveLockUntil = activeInteractionAllowsMovement ? 0f : Time.time + InteractionDuration(kind);
            interactionActionUntil = itemActionUntil = Time.time + InteractionDuration(kind);
            ReceiveItemMotion(kind, point, activeInteractionAllowsMovement);
            activeInteractionKind = policyKind;
            if (network != null && network.IsSpawned) network.SendItemGesture(kind, point, activeInteractionAllowsMovement);
        }
        public void ReceiveItemMotion(int kind, Vector3 point, bool allowMovement)
        {
            if (!ExplorationKeys.Enabled && kind == 3) return;
            if (kind < 0 || kind > (int)StationGesture.Release || model == null || condition.AllLimbsLost || !CanUseItemHands) return;
            if (kind == (int)StationGesture.Release)
            {
                if (AtKeys) typing = false;
                return;
            }
            if (kind == (int)StationGesture.Tap)
            {
                if (typing) { tapLeft = !tapLeft; lastTap = Time.time; }
                return;
            }
            EndReach();
            station = kind >= (int)StationGesture.Keyboard ? (StationGesture)kind : StationGesture.None;
            typing = AtKeys;
            lastTap = float.NegativeInfinity;
            keyWeight = 0f;
            // Distant or invalid targets retain the general interaction clip.
            pickingUp = kind == 4 && FixedItemPose && string.IsNullOrEmpty(FloorPropsView.CurrentSpace)
                && (point - transform.position).sqrMagnitude <= 6.25f;
            pickupFromEmpty = pickingUp && shownItem == null;
            reachPoint = point;
            activeInteractionKind = station == StationGesture.None ? kind : 1;
            activeInteractionAllowsMovement = allowMovement;
            gestureItem = AtSocket ? ItemUses.PowerBattery : kind == 3 ? "route-key" : null;
            itemAction = ItemVisualAssets.Motions[kind>=3?1:kind];
            itemActionSince = Time.time; itemActionUntil = Time.time + InteractionDuration(kind);
            itemLayerState = null;
            // Locomotion stays on the base layer; PresentItemMotion starts the action layer.
        }
        internal void KeyboardInput(bool release)
        {
            if (!typing || (!release && Time.time - lastTap < .065f)) return;
            int kind = (int)(release ? StationGesture.Release : StationGesture.Tap);
            ReceiveItemMotion(kind, reachPoint, false);
            // Release is independent of the original panel's reach after a teleport.
            if (network != null && network.IsSpawned)
                network.SendItemGesture(kind, release ? transform.position : reachPoint, false);
        }

        public void ReceiveDropMotion(Vector3 point, int uid)
        {
            if (!isActiveAndEnabled || !FixedItemPose || !CanUseItemHands || condition.AllLimbsLost) return;
            EndReach();
            station = StationGesture.None;
            gestureItem = null;
            typing = false;
            droppingUid = uid;
            reachPoint = point + Vector3.up * .12f;
            itemAction = "ItemStow";
            itemActionSince = Time.time;
            itemActionUntil = itemActionSince + .88f;
            itemLayerState = null;
        }

        void RevealDrop()
        {
            if (hiddenDrop == null) return;
            foreach (var renderer in hiddenDrop)
                if (renderer) renderer.forceRenderingOff = false;
            hiddenDrop = null;
        }

        void EndReach()
        {
            RevealDrop();
            pickingUp = false;
            droppingUid = 0;
        }

        string SelectedHandItem()
        {
            if (gestureItem != null && Time.time < itemActionUntil) return gestureItem;
            var carry = PropCarry.Instance;
            if (carry == null) return null;
            ulong id = network != null && network.IsSpawned ? network.OwnerClientId : carry.LocalClientId;
            bool uv = network != null && network.IsSpawned ? network.UvOn : false;
            if (network == null || !network.IsSpawned || network.IsOwner)
            {
                var reader = GetComponent<PlayerInputReader>();
                if (reader != null && reader.Current.UvLightHeld && !InputGate.IsBlocked)
                    foreach (var item in carry.Held(id)) if (item.ItemId == ItemUses.UvLamp) uv = true;
            }
            if (uv) return ItemUses.UvLamp;
            var selected = carry.Selected(id);
            return selected.Uid != 0 && ItemVisualAssets.IsTool(selected.ItemId) ? selected.ItemId : null;
        }
        bool PresentItemMotion(bool moving, bool inAir)
        {
            var a = model.Animator;
            if (!a.isActiveAndEnabled) { itemLayerState = null; return false; }
            int upper = a.GetLayerIndex(ItemUpperBodyLayer);
            if (upper < 0) return false;
            int arm = a.GetLayerIndex(ItemRightArmLayer);
            if ((pickingUp || droppingUid != 0) && (!Reaching || !FixedItemPose)) EndReach();
            movingReach = Mathf.MoveTowards(movingReach, moving || inAir ? 1f : 0f, Time.deltaTime * 6f);
            if (AtKeys)
            {
                keyWeight = Mathf.MoveTowards(keyWeight, typing ? 1f : 0f, Time.deltaTime * 5f);
                if (!typing && keyWeight == 0f)
                {
                    station = StationGesture.None;
                    itemActionUntil = Time.time;
                }
            }
            // A temporary key or cell must not restart when the next equip/stow
            // action reuses the action timer.
            if (Time.time >= itemActionUntil)
            {
                gestureItem = null;
                if (station == StationGesture.InsertCell) shownItem = null;
                if (AtSocket) station = StationGesture.None;
            }
            string item = SelectedHandItem();
            if (item != shownItem)
            {
                string previous = shownItem; shownItem = item;
                if (Time.time >= itemActionUntil && (item != null || previous != null))
                {
                    itemAction = item != null ? "ItemEquip" : "ItemStow";
                    itemActionSince = Time.time; itemActionUntil = Time.time + .6f; itemLayerState = null;
                }
            }
            if (item != null && (heldItemVisual == null || visualItem != item))
            {
                if (heldItemVisual != null) Destroy(heldItemVisual);
                // The player survives scene travel. Its hand visual must share that lifetime,
                // rather than being destroyed with the scene that was active when it was created.
                heldItemVisual = ItemVisualAssets.Create(item, transform); visualItem = item;
                if (heldItemVisual != null) heldItemVisual.name = "RightHand_" + item;
            }
            bool action = Time.time < itemActionUntil;
            if (!action && shownItem == null && heldItemVisual != null) { Destroy(heldItemVisual); heldItemVisual = null; visualItem = null; }
            string motion = action ? itemAction : item == ItemUses.UvLamp ? "ItemAim" : item != null ? "ItemHold" : null;
            ClearItemLayers(a);
            // Keep the same prone base pose at rest, while carrying, and through
            // interactions. The working arm is solved after the support contacts.
            if (FixedItemPose && condition.LostLegCount == 2 && !inAir &&
                (balance == null || !balance.IsActive) && (motion != null || Reaching || AtKeys))
            {
                supportedItemCrawl = true;
                itemLayerState = null;
                return false;
            }
            if (FixedItemPose && (AtKeys || AtSocket))
            {
                itemLayerState = null;
                return false;
            }
            if (Reaching)
            {
                // Keep the locomotion pose under the reach. During a walk
                // shorten the reach instead of twisting back toward a passed item.
                itemLayerState = null;
                if (pickingUp && activeInteractionAllowsMovement && !heldItemVisual && condition.LostLegCount < 2)
                {
                    // A slot-only pickup still plays the sender's upper-body layer.
                    string pickup = ItemVisualAssets.State(itemAction, model.MotionStage);
                    a.SetLayerWeight(upper, 1f);
                    if (!a.GetCurrentAnimatorStateInfo(upper).IsName(pickup)) a.Play(pickup, upper, ReachPhase);
                }
                else if (arm >= 0 && condition.LostLegCount < 2 && heldItemVisual)
                {
                    float phase = ReachPhase;
                    float hold = pickingUp ? (pickupFromEmpty ? Mathf.InverseLerp(.43f, .94f, phase) : 1f)
                        : 1f - Mathf.InverseLerp(.1f, .62f, phase);
                    a.SetLayerWeight(arm, Mathf.SmoothStep(0f, 1f, hold));
                    string holdState = ItemVisualAssets.State("ItemHold", model.MotionStage);
                    if (!a.GetCurrentAnimatorStateInfo(arm).IsName(holdState)) a.Play(holdState, arm, 0f);
                }
                return false;
            }
            if(item != null && condition.LostLegCount == 2 && moving && !inAir && !action)
            {
                itemLayerState=null;
                PlayGroundCrawl(ItemVisualAssets.State("ItemCrawl",model.MotionStage), true);
                return true;
            }
            if (motion == null) { itemLayerState = null; itemAction = null; return false; }
            string state = ItemVisualAssets.State(motion, model.MotionStage);
            bool fullBody = !inAir && !moving && ((action && !activeInteractionAllowsMovement) || (!action && condition.LostLegCount == 2));
            // Only interactions reach with the torso. Holding keeps the locomotion torso and left arm.
            bool interaction = action && itemAction != "ItemEquip" && itemAction != "ItemStow";
            int layer = interaction || arm < 0 ? upper : arm;
            if (!fullBody) a.SetLayerWeight(layer, 1);
            string layerState=state+"/"+(fullBody?0:layer);
            int targetLayer = fullBody ? 0 : layer;
            bool playing = a.GetCurrentAnimatorStateInfo(targetLayer).IsName(state)
                || (a.IsInTransition(targetLayer) && a.GetNextAnimatorStateInfo(targetLayer).IsName(state));
            // 느린 타격(맨몸 부수기)은 누른 진행에 맞춰 매 프레임 동작 위치를 정한다.
            bool slow = interaction && Time.time < slowStrikeUntil;
            bool restoreState = itemLayerState != layerState || !playing || slow;
            float at = slow ? slowStrikeProgress : action ? Mathf.Clamp01((Time.time-itemActionSince)/(itemActionUntil-itemActionSince)) : 0f;
            if (fullBody)
            {
                model.Play(state);
                if (restoreState) a.Play(state, 0, at);
            }
            else if (restoreState) a.Play(state, layer, at);
            itemLayerState = layerState;
            return fullBody;
        }
        static void ClearItemLayers(Animator a)
        {
            int upper = a.GetLayerIndex(ItemUpperBodyLayer), arm = a.GetLayerIndex(ItemRightArmLayer);
            if (upper >= 0) a.SetLayerWeight(upper, 0);
            if (arm >= 0) a.SetLayerWeight(arm, 0);
        }
        void ApplyItemAlignment()
        {
            if (model == null || !model.Animator.isActiveAndEnabled || condition.AllLimbsLost || IsHanging || !CanUseItemHands)
            {
                RevealDrop();
                if (heldItemVisual != null) heldItemVisual.SetActive(false);
                return;
            }
            bool groundedCarry = supportedItemCrawl && model.UsesPlatformArms && model.Motion != null &&
                model.Motion.StartsWith("ItemCrawl", System.StringComparison.Ordinal);
            bool acting = FixedItemPose && !Reaching && Time.time < itemActionUntil &&
                (itemAction == "ItemStrike" || itemAction == "ItemPull" || itemAction == "ItemManipulate");
            float phase = Time.time < slowStrikeUntil ? slowStrikeProgress : ReachPhase;
            if (groundedCarry) model.ItemArms.CarryAtSide();
            if (FixedItemPose && AtKeys)
            {
                if (heldItemVisual) heldItemVisual.SetActive(false);
                float stroke = Mathf.Clamp01((Time.time - lastTap) / .19f);
                model.ItemArms.TypeAt(condition.LostParts, reachPoint, station == StationGesture.Keyboard,
                    groundedCarry, Mathf.SmoothStep(0f, 1f, keyWeight), tapLeft, Mathf.Sin(stroke * Mathf.PI));
                return;
            }
            if (FixedItemPose && AtSocket)
                model.ItemArms.Socket(condition.LostParts, reachPoint, groundedCarry, phase, station == StationGesture.RemoveCell);
            else if (acting)
                model.ItemArms.Interact(condition.LostParts, itemAction, phase, groundedCarry, reachPoint);
            if (!Reaching) RevealDrop();
            else ApplyItemReach();
            if (!FixedItemPose && shownItem == ItemUses.UvLamp && Time.time >= itemActionUntil)
            {
                var lamp = FindFirstObjectByType<UvFlashlight>();
                var forward = network != null && network.IsSpawned && !network.IsOwner ? network.UvForward : lamp != null ? lamp.LastForward : transform.forward;
                if (condition.LostLegCount < 2 && forward.sqrMagnitude > .01f)
                    AimUpperBody(model.Animator, transform.forward, forward);
            }
            if (heldItemVisual != null)
            {
                bool visible = seatedStation == null && rescueHang == null && (droppingUid == 0 || ReachPhase < .55f);
                if (AtSocket) visible &= station == StationGesture.InsertCell ? phase < .58f : phase >= .42f;
                heldItemVisual.SetActive(visible);
                if (visible)
                {
                    bool useLeft = (condition.LostParts & BodyPart.RightArm) != 0;
                    if (groundedCarry && condition.ArmCount == 1)
                        CarryBesideHip(useLeft, acting, phase);
                    else ItemVisualAssets.Attach(heldItemVisual, model.Animator, visualItem, useLeft);
                    if (Reaching) TransferItemVisual();
                }
                else RevealDrop();
            }
        }
        // UvFlashlight runs after the player pose and supplies this frame's
        // clamped direction before it publishes the light origin.
        internal bool AlignUvLamp(Vector3 forward, out Vector3 origin)
        {
            origin = default;
            if (visualItem != ItemUses.UvLamp || !heldItemVisual || !heldItemVisual.activeInHierarchy ||
                !CanUseItemHands || IsHanging || forward.sqrMagnitude < .001f) return false;
            var prop = heldItemVisual.transform;
            var emitter = new Vector3(0f, .14f, 0f);
            if (FixedItemPose && condition.ArmCount > 0 && !Reaching && !AtKeys && !AtSocket)
            {
                bool left = (condition.LostParts & BodyPart.RightArm) != 0;
                bool low = condition.LostLegCount == 2 && !airborne;
                // The native lantern emits along local +X, including vertical aim.
                var rotation = Quaternion.LookRotation(forward, transform.up) * Quaternion.Euler(0f, -90f, 0f);
                if (low && condition.ArmCount == 1)
                {
                    // The only hand is load bearing. Clip the housing to the
                    // outer shoulder, above the palm's path through each stroke.
                    var shoulder = model.Animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                    var mount = shoulder.position + transform.right * (left ? -.15f : .15f)
                        + transform.up * .09f + transform.forward * .10f;
                    prop.SetPositionAndRotation(mount - rotation * emitter, rotation);
                }
                else
                {
                    model.ItemArms.RaiseLamp(left, low, forward.normalized);
                    ItemVisualAssets.Attach(heldItemVisual, model.Animator, visualItem, left);
                    var grip = ItemVisualAssets.Grip(visualItem);
                    var handle = prop.position + prop.rotation * grip;
                    prop.SetPositionAndRotation(handle - rotation * grip, rotation);
                }
            }
            origin = prop.TransformPoint(emitter);
            return true;
        }

        float ReachPhase => Mathf.InverseLerp(itemActionSince, itemActionUntil, Time.time);

        float CrawlCarryWeight()
        {
            if (!Reaching || pickingUp && !pickupFromEmpty) return 1f;
            float grip = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.38f, .54f, ReachPhase));
            return pickingUp ? grip : 1f - grip;
        }

        void CarryBesideHip(bool left, bool acting, float phase)
        {
            // A sole remaining hand must open to bear weight. Carry the selected
            // prop against the near hip between uses, without changing inventory.
            var a = model.Animator;
            var hip = a.GetBoneTransform(HumanBodyBones.Hips);
            var chest = a.GetBoneTransform(HumanBodyBones.Chest) ?? a.GetBoneTransform(HumanBodyBones.Spine);
            Vector3 side = transform.right * (left ? -1f : 1f);
            var center = Vector3.Lerp(hip.position, chest.position, .78f) + side * .19f + transform.up * .04f;
            // TransferItemVisual keeps the prop on the ground until contact.
            // Leave the supporting fingers open while the palm lifts off.
            if (pickingUp && pickupFromEmpty && phase <= .36f) return;

            // Travel from the ground to the hip, then from the hip to the active grip.
            // Reverse the same path when putting the prop away.
            float transfer = 0f;
            if (Reaching) transfer = pickingUp ? (1f - phase) / .50f : phase / .56f;
            else if (acting) transfer = Mathf.Min(phase, 1f - phase) / .37f;
            float reachHip = Mathf.SmoothStep(0f, 1f, 1f - Mathf.Abs(2f * transfer - 1f));
            model.ItemArms.ReachHip(left, center, reachHip);

            float weight = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.39f, .61f, transfer));
            if (weight < 1f) ItemVisualAssets.Attach(heldItemVisual, a, visualItem, left);
            if (weight <= 0f) return;

            // Pivot around the handle, including props whose origin is off the grip.
            var prop = heldItemVisual.transform;
            var grip = ItemVisualAssets.Grip(visualItem);
            var hipRotation = Quaternion.LookRotation(side, (transform.up + transform.forward * .6f).normalized);
            var rotation = Quaternion.Slerp(prop.rotation, hipRotation, weight);
            var handle = Vector3.Lerp(prop.position + prop.rotation * grip, center, weight);
            prop.SetPositionAndRotation(handle - rotation * grip, rotation);
            prop.localScale = Vector3.one;
        }

        void TransferItemVisual()
        {
            if (pickingUp && !pickupFromEmpty) return;
            float phase = ReachPhase;
            var visual = heldItemVisual.transform;
            var point = reachPoint;
            if (droppingUid != 0)
            {
                // Leave the floor target selectable. Only suppress its duplicate
                // meshes while the hand still shows the same item.
                var floor = FloorPropsView.VisualForDrop(droppingUid);
                if (floor)
                {
                    point = floor.position;
                    if (hiddenDrop == null)
                    {
                        hiddenDrop = floor.GetComponentsInChildren<Renderer>();
                        for (int i = 0; i < hiddenDrop.Length; i++)
                        {
                            if (hiddenDrop[i].forceRenderingOff) hiddenDrop[i] = null;
                            else hiddenDrop[i].forceRenderingOff = true;
                        }
                    }
                }
            }
            float grip = pickingUp ? Mathf.InverseLerp(.36f, .53f, phase)
                : 1f - Mathf.InverseLerp(.38f, .55f, phase);
            grip = Mathf.SmoothStep(0f, 1f, grip);
            visual.position = Vector3.Lerp(point, visual.position, grip);
            visual.rotation = Quaternion.Slerp(Quaternion.identity, visual.rotation, grip);
            visual.localScale = Vector3.one * Mathf.Lerp(ItemVisualAssets.WorldDisplayScale, 1f, grip);
        }

        void ApplyItemReach()
        {
            var lost = condition.LostParts;
            if ((lost & PlayerCondition.Arms) == PlayerCondition.Arms) return;
            bool left = (lost & BodyPart.RightArm) != 0;
            bool seated = condition.LostLegCount == 2;
            float phase = ReachPhase;
            float body = Mathf.SmoothStep(0f, 1f, phase / .38f) * Mathf.SmoothStep(0f, 1f, (1f - phase) / .49f);
            float reach = Mathf.SmoothStep(0f, 1f, phase / .44f) * Mathf.SmoothStep(0f, 1f, (1f - phase) / .45f);
            var a = model.Animator;
            var spine = a.GetBoneTransform(HumanBodyBones.Spine);
            var head = a.GetBoneTransform(HumanBodyBones.Head);
            var target = transform.InverseTransformPoint(reachPoint);
            float side = left ? -1f : 1f;
            target = Vector3.Lerp(target, new Vector3(.18f * side, seated ? .26f : .79f, .47f), movingReach);
            target.x = Mathf.Clamp(target.x + side * .05f, -.42f, .42f);
            target.z = Mathf.Clamp(target.z, .32f, .72f);
            target.y = Mathf.Clamp(target.y, .10f, seated ? .74f : 1.45f);
            if (supportedItemCrawl && model.UsesPlatformArms)
            {
                model.ItemArms.CrawlReach(left, transform.TransformPoint(target), reach);
                return;
            }
            float low = Mathf.InverseLerp(.96f, .12f, target.y);
            if (!seated && !mover.IsCrouched)
                model.BendKnees(.43f * low * body * (1f - movingReach));
            // Incline from the waist and keep the head looking towards the item.
            float lean = seated ? Mathf.Lerp(8f, 53f, low) : Mathf.Lerp(5f, 72f, low);
            float pitch = Vector3.SignedAngle(transform.up, Vector3.ProjectOnPlane(head.position - spine.position, transform.right), transform.right);
            float bend = (lean - pitch) * body;
            spine.rotation = Quaternion.AngleAxis(bend, transform.right) * spine.rotation;
            head.rotation = Quaternion.AngleAxis(-bend * .45f, transform.right) * head.rotation;

            var hand = a.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            var finger = a.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            var index = a.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            var little = a.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            var upper = a.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            var elbow = a.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            var shoulderPose = upper.rotation;
            var elbowPose = elbow.rotation;
            var handPose = hand.rotation;
            Vector3 palm = Palm(a, left);
            var normal = Vector3.Cross(index.position - little.position, finger.position - hand.position) * side;
            var frame = Quaternion.LookRotation(finger.position - hand.position, normal);
            var direction = transform.forward - transform.up * (.36f + low * .9f) - transform.right * (side * .14f);
            var desired = Quaternion.LookRotation(direction, transform.up);
            hand.rotation = Quaternion.Slerp(hand.rotation, desired * Quaternion.Inverse(frame) * hand.rotation, reach);
            var pole = -transform.forward + transform.right * (side * .42f) - transform.up * .55f;
            AlignArmToContact(a, left, Vector3.Lerp(palm, transform.TransformPoint(target), reach), pole);
            // Fade the elbow pole too, so a bent arm does not snap to its IK plane.
            float blend = Mathf.SmoothStep(0f, 1f, reach * 1.7f);
            upper.rotation = Quaternion.Slerp(shoulderPose, upper.rotation, blend);
            elbow.rotation = Quaternion.Slerp(elbowPose, elbow.rotation, blend);
            hand.rotation = Quaternion.Slerp(handPose, hand.rotation, blend);
        }
        static void AimUpperBody(Animator animator, Vector3 facing, Vector3 direction)
        {
            var spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            if (spine != null && facing.sqrMagnitude > .01f && direction.sqrMagnitude > .01f)
                spine.rotation = Quaternion.FromToRotation(facing.normalized, direction.normalized) * spine.rotation;
        }
        internal void CancelItemAction()
        {
            EndReach();
            station = StationGesture.None;
            typing = false;
            keyWeight = 0f;
            if (toolUse != null) StopCoroutine(toolUse); toolUse = null;
            itemActionRevision++;
            if (gestureItem != null) shownItem = null;
            itemAction = itemLayerState = gestureItem = null;
            itemActionUntil = interactionActionUntil = interactionMoveLockUntil = slowStrikeUntil = 0f;
            activeInteractionKind = -1;
            activeInteractionAllowsMovement = false;
        }

        void ClearItemVisual()
        {
            if (heldItemVisual != null) Destroy(heldItemVisual);
            heldItemVisual = null;
            shownItem = visualItem = null;
        }
    }
}
