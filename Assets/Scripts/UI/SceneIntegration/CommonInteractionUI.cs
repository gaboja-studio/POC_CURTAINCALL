using System.Collections.Generic;
using CurtainCall.HumanCannon;
using CurtainCall.Network.PlayerSync;
using CurtainCall.Network.Session;
using CurtainCall.Player;
using CurtainCall.StartLobby;
using CurtainCall.Settings;
using CurtainCall.Tightrope;
using CurtainCall.UI.InteractionV1;
using CurtainCall.WaitingRoom;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace CurtainCall.UI.SceneIntegration
{
    [DefaultExecutionOrder(500)]
    public sealed class CommonInteractionUI : MonoBehaviour
    {
        public const string ScenePath = "Assets/Scenes/InGame/UI/CommonInteractionUI.unity";
        [SerializeField] InteractionPromptView prompt;
        [SerializeField] RectTransform promptAnchor;
        [Tooltip("안내 후보를 모으는 시야 거리(m). 외곽선은 플레이어 상호작용 거리와 화면 기준점 범위 안의 대상에만 그린다.")]
        [SerializeField, Min(.1f)] float highlightDistance = 4f;
        // 2026-11-16 상호작용 고도화: 외곽선 두께·색·기준점 범위는 Resources/Settings/Interaction/InteractionFocusSettings에서 조정한다.
        readonly List<Candidate> candidates = new();
        readonly List<Candidate> selected = new();
        readonly List<InteractionOutline> outlines = new();
        readonly RaycastHit[] hits = new RaycastHit[64];
        LobbyInteractable[] lobby = System.Array.Empty<LobbyInteractable>();
        LobbyRoom lobbyRoom;
        PlayerInputReader offlineReader;
        Material inRangeMaterial, selectedMaterial;
        InteractionCrosshair crosshair;
        readonly List<RectTransform> rescueRings = new();
        Sprite rescueTrack;
        string warmedDeviceText;
        (InteractionPromptView view, PlayerInputReader reader, string key, string action, string helper,
            InteractionAvailability availability, bool hold) shownDevice;
        public int HighlightCount => outlines.Count;
        public IReadOnlyList<Transform> Highlighted => outlines.ConvertAll(o => o.Target);
        public InteractionPromptView Prompt => prompt;

        sealed class Candidate
        {
            public Transform Root; public Vector3 Point; public string Action; public bool Available, Focused, WaitingRoom, Lobby, Pole;
            public float Distance; public float? Progress;
            public string Helper, Key = "F";
            public bool Hold, ScreenGuide, NoOutline, Device;
            /// <summary>설명만 보여 주는 대상: 키 버튼을 그리지 않는다(2026-11-17 사용자).</summary>
            public bool NoKey;
            /// <summary>플레이어 상호작용 거리 안(InFocus는 이번 프레임 외곽선 대상 여부).</summary>
            public bool Reachable = true, InFocus;
            /// <summary>외줄 전용 장치(그네·릴레이·공중그네)처럼 자기 시스템이 대상을 정하는 후보. LowGuide는 목마 해제 같은 후순위 화면 안내.</summary>
            public bool Legacy, LowGuide;
        }
        public void Configure(InteractionPromptView view, RectTransform anchor) { prompt = view; promptAnchor = anchor; }
        // 2026-11-26 그네 탑승 프레임 드랍: 첫 장치 안내(봉 잡기·도약)를 띄우는 프레임에 배치 부품을 만들던 비용(TMP 배열·글리프 준비)을 씬 시작으로 옮긴다.
        NotificationTextLayout EnsurePromptLayout()
        {
            if (prompt == null) return null;
            var layout = prompt.GetComponent<NotificationTextLayout>();
            return layout != null ? layout : prompt.gameObject.AddComponent<NotificationTextLayout>();
        }
        void Awake()
        {
            var shader = Resources.Load<Shader>("TightropeOutline");
            if (shader != null)
            {
                selectedMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, name = "Interaction highlight selected (runtime)" };
                // 기존 검정 외곽선 다음에 그려 상호작용 강조가 덮이지 않게 한다.
                selectedMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry + 2;
                inRangeMaterial = new Material(selectedMaterial) { hideFlags = HideFlags.HideAndDontSave, name = "Interaction highlight in range (runtime)" };
                SyncOutlineMaterials();
            }
        }
        /// <summary>설정 에셋의 외곽선 두께·색을 재질에 옮긴다(플레이 중 수정 즉시 반영).</summary>
        void SyncOutlineMaterials()
        {
            var look = InteractionFocusSettings.Current.Outline;
            if (selectedMaterial != null) { selectedMaterial.SetColor("_OutlineColor", look.selectedColor); selectedMaterial.SetFloat("_OutlinePixels", look.selectedPixels); }
            if (inRangeMaterial != null) { inRangeMaterial.SetColor("_OutlineColor", look.inRangeColor); inRangeMaterial.SetFloat("_OutlinePixels", look.inRangePixels); }
        }
        void OnEnable()
        {
            CurtainCall.Localization.GameLanguage.Changed += RefreshPromptLanguage;
            SceneManager.sceneLoaded += SceneLoaded;
            InputSystem.onActionChange += BindingChanged;
            InputSystem.onDeviceChange += DeviceChanged;
            Refresh();
            if (Application.isPlaying) EnsurePromptLayout();
        }
        void BindingChanged(object _, InputActionChange change)
        {
            if (change == InputActionChange.BoundControlsChanged) shownDevice = default;
        }
        void RefreshPromptLanguage() => shownDevice = default;
        void DeviceChanged(InputDevice _, InputDeviceChange change)
        {
            if (change == InputDeviceChange.ConfigurationChanged) shownDevice = default;
        }
        void SceneLoaded(Scene _, LoadSceneMode mode) => Refresh();
        void Refresh()
        {
            if (lobbyRoom != null) lobbyRoom.ExternalInteractionPresentation = false;
            lobby = FindObjectsByType<LobbyInteractable>(FindObjectsSortMode.None);
            lobbyRoom = FindFirstObjectByType<LobbyRoom>();
            if (lobbyRoom != null) lobbyRoom.ExternalInteractionPresentation = prompt != null;
        }
        PlayerInputReader Reader()
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                var local = NetworkPlayer.Local;
                return local != null && local.State == PlayerState.Normal ? local.GetComponent<PlayerInputReader>() : null;
            }
            if (offlineReader == null) offlineReader = CurtainCall.Player.OfflineLocalPlayer.Reader;
            return offlineReader;
        }
        void LateUpdate()
        {
            ShopReach.HasExternalPresentation = prompt != null;
            var reader = Reader(); var camera = Camera.main;
            if (reader == null || !reader.isActiveAndEnabled || camera == null || InputGate.IsBlocked || SceneCurtainTransition.IsActive) { Hide(); return; }
            UpdateRescueRings(camera);
            candidates.Clear(); selected.Clear();
            Vector3 feet = reader.transform.position;
            foreach (var target in ShopReach.Targets)
            {
                if (target is not IShopPresentation p || p.VisualRoot == null || !p.VisualRoot.gameObject.activeInHierarchy) continue;
                // 최적화(2026-10-31): 외곽선 거리보다 한참 먼 대상은 안내 문구·위치 계산 전에 건너뛴다(대기실 대상 수백 개).
                if ((p.VisualRoot.position - feet).sqrMagnitude > FarSkip * FarSkip && !ReferenceEquals(target, ShopReach.Focused)) continue;
                string action = target is ExpertRoomView && !p.IsAvailable
                    ? WaitingRoomText.Get("prompt.expert-room-not-bought", "서비스를 구매한 고객만 이용 가능합니다") : p.ActionLabel;
                Add(p.VisualRoot, p.PresentationPoint, action, p.IsAvailable, ReferenceEquals(target, ShopReach.Focused), feet);
                candidates[candidates.Count - 1].WaitingRoom = true;
                candidates[candidates.Count - 1].Helper = (target as IShopPresentationDetails)?.HelperLabel;
                candidates[candidates.Count - 1].NoOutline = target is IShopOutlineOptional { HideOutline: true };
                candidates[candidates.Count - 1].NoKey = target is IShopHintOnly;
                candidates[candidates.Count - 1].Reachable = PlayerInteraction.RestrictReach(target.Reach(feet, reader), reader) >= 0f;
            }
            foreach (var item in lobby)
            {
                if (item == null || !item.isActiveAndEnabled) continue;
                string action = item.PromptWithoutKey(out bool usable);
                Add(item.transform, Center(item.transform), action, usable, lobbyRoom != null && lobbyRoom.FocusedInteraction == item, feet);
                candidates[candidates.Count - 1].Lobby = true;
                candidates[candidates.Count - 1].Reachable = PlayerInteraction.InRange(reader, item.transform.position, GameSettings.Base.Interaction.Distance, item.transform);
            }
            int legacyFrom = candidates.Count;
            AddTightropeDevices(feet);
            for (int i = legacyFrom; i < candidates.Count; i++) candidates[i].Legacy = true;
            AddEscapeCooperativeButton(feet);
            AddCannon(feet);
            AddPiggybackOnlyPoleHint(feet);
            AddPiggyback(feet);
            // 2026-11-16 상호작용 고도화: 플레이어 상호작용 거리 안 대상은 얇게, F 대상(공통 선택)은 강조한다. 기준점은 선택 순서만 정한다.
            SyncOutlineMaterials();
            var selectedRoot = CommonInteractionSelection.SelectedRoot(reader);
            Candidate chosen = null;
            foreach (var candidate in candidates)
            {
                if (candidate.ScreenGuide) continue;
                candidate.InFocus = candidate.Legacy || candidate.Reachable;
                if (chosen == null && selectedRoot != null && candidate.Root == selectedRoot) chosen = candidate;
            }
            // 안내 순서: 사용 중 장치 안내 → 공통 선택 대상 → 외줄 전용 장치 → 거리 안의 쓸 수 없는 대상 → 목마 해제 안내.
            Candidate focused = null;
            foreach (var candidate in candidates) if (candidate.ScreenGuide && candidate.Focused && !candidate.LowGuide) { focused = candidate; break; }
            if (focused == null && chosen != null) { focused = chosen; focused.Focused = true; }
            if (focused == null)
                foreach (var candidate in candidates)
                    if (candidate.Legacy && !candidate.ScreenGuide && candidate.Focused && IsVisible(candidate, camera, reader.transform)) { focused = candidate; break; }
            if (focused == null)
                foreach (var candidate in candidates)
                    if (!candidate.ScreenGuide && !candidate.Available && candidate.InFocus && IsVisible(candidate, camera, reader.transform))
                    { focused = candidate; focused.Focused = true; break; }
            if (focused == null)
                foreach (var candidate in candidates) if (candidate.ScreenGuide && candidate.LowGuide) { focused = candidate; break; }
            var outlineLook = InteractionFocusSettings.Current.Outline;
            bool thin = outlineLook.showInRange && outlineLook.inRangePixels > 0f && outlineLook.inRangeColor.a > 0f;
            foreach (var candidate in candidates)
            {
                if (candidate.ScreenGuide || candidate.NoOutline || !candidate.InFocus) continue;
                bool isFocused = candidate == focused;
                if (!isFocused && (!thin || !candidate.Available)) continue;
                if (!IsVisible(candidate, camera, reader.transform)) continue;
                if (isFocused) selected.Insert(0, candidate); else selected.Add(candidate);
            }
            for (int i = outlines.Count - 1; i >= 0; i--)
            {
                bool keep = false;
                foreach (var candidate in selected) if (candidate.Root == outlines[i].Target) keep = true;
                if (!keep) { outlines[i].Dispose(); outlines.RemoveAt(i); }
            }
            if (selectedMaterial != null)
                foreach (var candidate in selected)
                {
                    // 같은 루트가 여러 후보에 있으면 선택 대상의 강조를 유지한다.
                    bool isSelected = focused != null && candidate.Root == focused.Root;
                    var style = isSelected ? selectedMaterial : inRangeMaterial;
                    var source = isSelected ? focused : candidate;
                    var cue = InteractionOutline.ObjectCue.Original;
                    if (!source.NoKey && source.Root && !source.Root.GetComponentInParent<NetworkPlayer>())
                        cue = !source.Available || !source.Reachable ? InteractionOutline.ObjectCue.Unavailable
                            : isSelected ? InteractionOutline.ObjectCue.Selected : InteractionOutline.ObjectCue.Nearby;
                    InteractionOutline existing = null;
                    foreach (var outline in outlines) if (outline.Target == candidate.Root) { existing = outline; break; }
                    if (existing == null)
                    {
                        existing = new InteractionOutline(candidate.Root, style);
                        outlines.Add(existing);
                    }
                    existing.Present(style, cue);
                }
            UpdateCrosshair(focused != null && !focused.ScreenGuide && focused.Available);
            if (focused == null || prompt == null) { if (prompt != null) prompt.HideImmediate(); return; }
            // Selection, line of sight, and input still use the original gameplay target.
            Vector3 displayPoint=focused.Point;
            RoomPromptAppearance display=null;
            if(focused.WaitingRoom && focused.Root)
            {
                if(focused.Root.TryGetComponent<WaitingRoomPromptDisplay>(out var custom) && custom.isActiveAndEnabled)display=custom.hud;
                else if(focused.Root.TryGetComponent<ShopPhone>(out var phone))display=phone.hud;
            }
            if(display!=null)
            {
                displayPoint=display.At(focused.Root,displayPoint);
                if(focused.Available && focused.Focused && !string.IsNullOrWhiteSpace(display.availableAction))
                    focused.Action=display.availableAction;
            }
            ShowPrompt(reader, focused);
            if (focused.ScreenGuide && promptAnchor != null && promptAnchor.parent is RectTransform parent)
                promptAnchor.anchoredPosition = new Vector2(parent.rect.xMin + promptAnchor.rect.width * .5f + 24,
                    parent.rect.yMin + promptAnchor.rect.height + 144);
            else PositionPrompt(displayPoint, camera);
        }
        void ShowPrompt(PlayerInputReader reader, Candidate focused)
        {
            bool cannonOrPole = focused.Device || focused.Root != null && (focused.Root.GetComponent<HumanCannonStation>() != null
                || focused.Root.GetComponent<HumanCannonPole>() != null);
            string helper = focused.Focused ? focused.Helper ?? "" : WaitingRoomText.Get("prompt.come-closer", "가까이 다가가세요");
            var availability = focused.Available && focused.Focused ? InteractionAvailability.Available : InteractionAvailability.Unavailable;
            float progress = focused.Hold && focused.Available ? focused.Progress ?? reader.Current.InteractHoldProgress : 0;
            var state = (prompt, reader, focused.Key, focused.Action, helper, availability, focused.Hold);
            // Show resets the action text rectangle. Keep the fitted device layout while only hold progress changes.
            if (cannonOrPole && shownDevice == state && prompt.HasRuntimePresentation
                && (warmedDeviceText != null || !TryGetComponent<UiRuntimeFontFallback>(out _)))
            {
                if (focused.Hold) prompt.SetProgress01(progress);
                return;
            }
            string interactKey = reader.BindingLabel("Interact", "F"), jumpKey = reader.BindingLabel("Action", "Space");
            string key = FormatControlLabels(focused.Key, interactKey, jumpKey);
            helper = FormatControlLabels(helper, interactKey, jumpKey,
                reader.BindingPartLabel("Move", "positive", "W") + "/" + reader.BindingPartLabel("Move", "negative", "S"),
                reader.BindingPartLabel("Posture", "negative", "A") + "/" + reader.BindingPartLabel("Posture", "positive", "D"));
            var actionLabel = focused.Action;
            if (CommonUiSceneLoader.CurrentWaitingRoom)
            {
                actionLabel = PerformanceHudProfile.FormatKeys(actionLabel, reader);
                helper = PerformanceHudProfile.FormatKeys(helper, reader);
            }
            // The kit copies these strings to strip line breaks, which discards their formatting arguments.
            actionLabel = CurtainCall.Localization.GameLanguage.Display(actionLabel);
            key = CurtainCall.Localization.GameLanguage.Display(key);
            helper = CurtainCall.Localization.GameLanguage.Display(helper);
            bool presented = HudUIManager.ShowInteraction(actionLabel, prompt, key, availability, focused.Hold, progress, helper);
            SetKeyBadgeVisible(!focused.NoKey);
            var layout = EnsurePromptLayout();
            string deviceText = key + actionLabel + helper;
            if (cannonOrPole && deviceText != warmedDeviceText && TryGetComponent(out UiRuntimeFontFallback fonts))
            {
                fonts.WarmUpLocalText(prompt.transform, deviceText); warmedDeviceText = deviceText;
            }
            else if (!cannonOrPole) warmedDeviceText = null;
            layout.SetDeviceText(cannonOrPole);
            layout.RefreshLayout();
            shownDevice = cannonOrPole && presented ? state : default;
        }

        // 안내 판의 키 버튼(테두리·글자)은 공용 UI 묶음 안의 비공개 칸이라 한 번 찾아 두고 켜고 끈다.
        Behaviour[] keyBadge; InteractionPromptView keyBadgeOwner;
        void SetKeyBadgeVisible(bool visible)
        {
            if (prompt == null) return;
            if (keyBadge == null || keyBadgeOwner != prompt)
            {
                keyBadgeOwner = prompt; var found = new System.Collections.Generic.List<Behaviour>();
                foreach (string name in new[] { "keyFrame", "keyLabel" })
                    if (typeof(InteractionPromptView).GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(prompt) is Behaviour b) found.Add(b);
                keyBadge = found.ToArray();
            }
            foreach (var b in keyBadge) if (b != null && b.enabled != visible) b.enabled = visible;
        }

        float FarSkip => highlightDistance + 10f;
        public static string FormatControlLabels(string text, string interactKey, string jumpKey, string move = "W/S", string posture = "A/D") =>
            WaitingRoomText.Fill(text, new (string, object)[] { ("legacyInteract", interactKey), ("legacyJump", jumpKey),
                ("legacyMove", move), ("legacyPosture", posture) }, MarkLegacyKeys);

        static string MarkLegacyKeys(string text) =>
            System.Text.RegularExpressions.Regex.Replace(text, @"(?<![A-Za-z])(?:F|Space|SPACE|W/S|A/D)(?![A-Za-z])",
                m => m.Value switch { "F" => "{legacyInteract}", "W/S" => "{legacyMove}", "A/D" => "{legacyPosture}", _ => "{legacyJump}" });
        void Add(Transform root, Vector3 point, string action, bool available, bool focused, Vector3 feet)
        {
            candidates.Add(new Candidate { Root = root, Point = point, Action = action, Available = available, Focused = focused,
                Distance = Vector3.Distance(feet + Vector3.up * .75f, point) });
        }
        void AddTightropeDevices(Vector3 feet)
        {
            var player = NetworkPlayer.Local;
            var course = TightropeCourse.Current;
            if (player == null || player.State != PlayerState.Normal || course == null || !course.IsGameplayActive) return;
            if (AddHangGuide(player, feet)) return;
            var trapeze = TightropeTrapeze.Current;
            if (trapeze != null && trapeze.IsActive)
            {
                if (trapeze.IsHeld(player))
                {
                    bool lower = trapeze.IsLower(player);
                    bool canJump = lower || trapeze.PassengerAt(trapeze.HeldPole(player)) == ulong.MaxValue;
                    DeviceGuide(player, feet, "SPACE", lower ? "다음 봉으로 점프" : "봉에서 점프", canJump,
                        canJump ? "공중에서 F로 봉 또는 동료를 잡으세요" : "아래 단원이 먼저 점프해야 합니다");
                    return;
                }
                for (int i = 0; i < trapeze.PoleCount; i++)
                {
                    if (trapeze.CanGrabPole(i, player) && trapeze.PoleVisual(i) != null)
                    {
                        Add(trapeze.PoleVisual(i), Center(trapeze.PoleVisual(i)), "봉 잡기", true, true, feet);
                        candidates[candidates.Count - 1].Pole = true;
                        return;
                    }
                    if (trapeze.CanAttachToPole(i, player))
                    {
                        DeviceGuide(player, feet, "F", "매달린 동료 잡기", true, "");
                        AddHangingTeammate(trapeze.HolderAt(i), feet);
                        return;
                    }
                }
                if (trapeze.IsInFlight(player))
                { DeviceGuide(player, feet, "F", "봉 또는 동료 잡기", false, "봉이나 동료 가까이 이동하세요"); return; }
            }
            var relay = TightropeRelayGate.Current;
            if (relay != null && relay.IsActive)
            {
                int held = relay.HeldPole(player);
                if (held >= 0)
                {
                    DeviceGuide(player, feet, "F / F 홀드", "봉 놓기", true,
                        relay.IsUnlimitedHold(held) ? "SPACE로도 놓기" : $"SPACE로도 놓기 · 남은 {relay.HoldRemaining(held):0.0}초", true);
                    return;
                }
                for (int i = 0; i < relay.PoleCount; i++)
                    if (relay.CanUsePole(i, player) && relay.PoleVisual(i) != null)
                    {
                        Add(relay.PoleVisual(i), relay.PoleVisual(i).position, "매달려 길 만들기", true, true, feet);
                        candidates[candidates.Count - 1].Pole = true;
                        return;
                    }
            }
            var swing = TightropeSwingPole.Current?.ForPlayer(player);
            if (swing != null && swing.IsInFlight(player) && swing.ChainsToNext)
            {
                var nextPole = swing.AirCatchVisual;
                if (nextPole == null) { DeviceGuide(player, feet, "F", "봉 잡기", false, "다음 그네 가까이 이동하세요"); return; }
                Add(nextPole, nextPole.position, "봉 잡기", true, true, feet);
                candidates[candidates.Count - 1].Pole = true;
                return;
            }
            if (swing != null && swing.PoleVisual != null && swing.CanGrabPole(player))
            {
                Add(swing.PoleVisual, swing.PoleVisual.position, "봉 잡기", true, true, feet);
                candidates[candidates.Count - 1].Pole = true;
            }
        }
        /// <summary>M2 추락 매달림: 매달린 본인은 남은 시간, 끌어올리는 동료는 진행, 근처 동료에게는 F 안내.</summary>
        int lastHangSecond, lastHangFrame = -2;
        bool AddHangGuide(NetworkPlayer player, Vector3 feet)
        {
            var hangs = TightropeHangSystem.Current;
            if (hangs == null) return false;
            foreach (var hang in hangs.Hangs)
            {
                if (hang.Id == player.OwnerClientId)
                {
                    float remaining = hangs.RemainingSeconds(hang);
                    int second = Mathf.CeilToInt(remaining);
                    bool newlyShown = lastHangFrame < Time.frameCount - 1;
                    if (!hang.IsPulling && second > 0 && (newlyShown || second < lastHangSecond))
                        Sound.SoundManager.Play(Sound.SoundSituations.HangCountdown, new Sound.SoundPlayOptions { Loop = false });
                    if (!hang.IsPulling || newlyShown) lastHangSecond = second;
                    lastHangFrame = Time.frameCount;
                    DeviceGuide(player, feet, "-", hang.IsPulling ? "동료가 끌어올리는 중" : "줄에 매달려 버티는 중", false,
                        hang.IsPulling ? $"끌어올리기 {hangs.PullProgress(hang) * 100f:0}%"
                            : $"동료가 F로 끌어올려야 합니다 · 남은 {remaining:0.0}초");
                    return true;
                }
                if (hang.Rescuer == player.OwnerClientId)
                {
                    DeviceGuide(player, feet, "F 홀드", "끌어올리는 중", true, "손을 떼면 취소됩니다", true);
                    candidates[candidates.Count - 1].Progress = hangs.PullProgress(hang);
                    return true;
                }
            }
            if (hangs.IsHanging(player))
            { DeviceGuide(player, feet, "-", "줄을 잡는 중", false, ""); return true; }
            var target = hangs.NearestRescueTarget(player);
            if (target == null) return false;
            NetworkPlayer targetPlayer = null;
            foreach (var other in NetworkPlayer.All) if (other != null && other.OwnerClientId == target.Id) { targetPlayer = other; break; }
            string label = targetPlayer != null && targetPlayer.Slot >= 0 ? $"플레이어 {targetPlayer.Slot + 1} 올리기" : "동료 올리기";
            DeviceGuide(player, feet, "F", label, true, $"계속 누르기 · 남은 {hangs.RemainingSeconds(target):0.0}초", true);
            return true;
        }
        // 구조자의 머리 위에 진행 표시를 둔다.
        void UpdateRescueRings(Camera camera)
        {
            foreach (var ring in rescueRings) if (ring != null) ring.gameObject.SetActive(false);
            var hangs = TightropeHangSystem.Current;
            var canvas = prompt != null ? prompt.GetComponentInParent<Canvas>() : null;
            if (hangs == null || canvas == null) return;
            if (rescueTrack == null)
            {
                var prefab = Resources.Load<GameObject>("Prefabs/UIs/Roles/Retained/Interaction/InteractionPrompt");
                if (prefab == null) return;
                foreach (var image in prefab.GetComponentsInChildren<Image>(true))
                {
                    if (image.name == "50_HoldTrack") rescueTrack = image.sprite;
                }
                if (rescueTrack == null) return;
            }
            var parent = canvas.transform as RectTransform;
            if (parent == null) return;
            int index = 0;
            foreach (var hang in hangs.Hangs)
            {
                if (!hang.IsPulling) continue;
                foreach (var player in NetworkPlayer.All)
                {
                    if (player == null || !player.IsSpawned || player.OwnerClientId != hang.Rescuer) continue;
                    Vector3 screen = camera.WorldToScreenPoint(player.transform.position + Vector3.up * 2.15f);
                    if (screen.z <= 0f) continue;
                    Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, uiCamera, out var pos)) continue;
                    if (index == rescueRings.Count) rescueRings.Add(CreateRescueRing(parent));
                    var ring = rescueRings[index++];
                    ring.anchoredPosition = pos;
                    ring.GetComponentInChildren<RescueProgressRing>(true).Progress = hangs.PullProgress(hang);
                    ring.gameObject.SetActive(true);
                }
            }
        }

        RectTransform CreateRescueRing(RectTransform parent)
        {
            var template = Resources.Load<GameObject>("Prefabs/UIs/Roles/Retained/Interaction/RescueProgress");
            if (template != null)
            {
                var instance = Instantiate(template, parent, false);
                return (RectTransform)instance.transform;
            }
            // 프리팹을 아직 생성하지 않은 프로젝트에서도 구조 안내를 유지한다.
            var root = new GameObject("RescueProgress", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rect = (RectTransform)root.transform;
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(64f, 64f);
            var track = root.GetComponent<Image>(); track.sprite = rescueTrack; track.color = new Color(.25f, .08f, .08f, .9f); track.raycastTarget = false;
            var outline = root.AddComponent<Outline>(); outline.effectColor = Color.black; outline.effectDistance = new Vector2(2f, -2f);
            var child = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(RescueProgressRing));
            var fillRect = (RectTransform)child.transform; fillRect.SetParent(rect, false);
            fillRect.anchorMin = Vector2.zero; fillRect.anchorMax = Vector2.one; fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            var fill = child.GetComponent<RescueProgressRing>(); fill.Sprite = rescueTrack; fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Radial360; fill.fillOrigin = (int)Image.Origin360.Top; fill.fillClockwise = true; fill.color = new Color(1f, .12f, .12f, 1f); fill.raycastTarget = false;
            return rect;
        }
        /// <summary>그네에 매달린 팀원에게 매달릴 수 있으면 그 팀원 캐릭터에 상호작용 외곽선을 그린다(안내 문구는 바꾸지 않음).</summary>
        void AddHangingTeammate(ulong teammate, Vector3 feet)
        {
            if (teammate == CannonSeatState.Nobody) return;
            foreach (var other in NetworkPlayer.All)
            {
                if (other == null || !other.IsSpawned || other.OwnerClientId != teammate || other == NetworkPlayer.Local) continue;
                Add(other.transform, PlayerInteraction.Center(other), "매달린 동료 잡기", true, false, feet);
                candidates[candidates.Count - 1].Pole = true;
                candidates[candidates.Count - 1].Legacy = true;
                return;
            }
        }
        void DeviceGuide(NetworkPlayer player, Vector3 feet, string key, string action, bool available, string helper, bool hold = false)
        {
            candidates.Add(new Candidate { Root = player.transform, Point = feet, Key = key, Action = action,
                Available = available, Focused = true, ScreenGuide = true, Hold = hold, Helper = helper });
        }
        void AddPiggyback(Vector3 feet)
        {
            var player = NetworkPlayer.Local;
            var system = PiggybackSystem.Current;
            var course = TightropeCourse.Current;
            // 목마 던지기(Task-20261220-244)는 대기실·외줄·인간대포 어디서나 같은 F 안내를 쓴다.
            float charge = system != null ? system.LocalThrowCharge : -1f;
            if (player != null && system != null && system.isActiveAndEnabled && system.CanThrow(player)
                && (charge >= 0f || CommonInteractionSelection.Allows(player, PiggybackSystem.ThrowToken)))
            {
                bool rope = course != null && course.UsesRopeRules(player);
                // 차징 전에는 길게 누르기 링(차징 시작까지), 차징 중에는 힘(0~1)을 링으로 보여 준다. 궤적 화살표는 PiggybackSystem이 함께 그린다.
                candidates.Add(new Candidate { Root = player.transform, Point = feet, Key = "F",
                    Action = charge >= 0f ? $"던지기 힘 {Mathf.RoundToInt(charge * 100f)}%" : "친구 던지기",
                    Available = true, Focused = true, ScreenGuide = true, LowGuide = charge < 0f, Hold = true, Progress = charge >= 0f ? charge : null,
                    Helper = charge >= 0f
                        ? rope ? "떼면 던짐 · A/D를 누른 채 떼면 그쪽 줄로" : "떼면 화면 가운데로 던짐"
                        : "짧게: 앞에 내려놓기 · 길게: 힘 차징 후 떼서 던지기" });
                return;
            }
            if (player == null || player.State != PlayerState.Normal || system == null || !system.isActiveAndEnabled
                || UsingTightropeDevice(player)) return;
            // 목마는 외줄 코스가 없는 공연에서도 쓴다. 탑승 중 안내는 현재 목마 연결로 판단한다.
            if (system.GetSupportingPlayer(player) != null)
            {
                bool canRelease = system.GetAbove(player) == null;
                bool preparingThrow = system.IsCarriedByChargingPlayer(player);
                candidates.Add(new Candidate { Root = player.transform, Point = feet,
                    Action = preparingThrow ? "친구가 던지기 준비 중" : "목마 해제",
                    Available = canRelease, Focused = true, ScreenGuide = true, Hold = true, LowGuide = !preparingThrow,
                    Helper = canRelease ? (preparingThrow ? "F 길게: 준비 취소 후 하차" : "F를 길게 누르세요")
                        : "위 단원이 내려온 뒤 해제할 수 있습니다" });
                return;
            }
            bool waitingRoom = CurtainCall.Settings.WaitingRoomScenes.IsWaitingRoom(SceneManager.GetActiveScene());
            if (!waitingRoom && (course == null || !course.IsGameplayActive)) return;
            if (player.IsAirborne || system.IsInStack(player)) return;
            var catcher = TightropeCatchSystem.Current;
            if (catcher != null && catcher.IsReady(player)) return;
            // 2026-11-16: 다른 대상과 겹치면 공통 선택(우선순위·기준점)이 고른 쪽만 안내한다.
            var target = system.FindMountTarget(player);
            if (target != null)
            {
                Add(target.transform, PlayerInteraction.Center(target), "목마 타기", true, false, feet);
                candidates[candidates.Count - 1].Pole = true;
                // Keep the interaction prompt without tracing the moving teammate a second time.
                candidates[candidates.Count - 1].NoOutline = true;
            }
        }
        /// <summary>
        /// 2026-11-26 사용자: 높은 그네(목마 전용)의 조작법을 모른다. 가까이 있지만 아직 잡을 수 없으면
        /// 혼자/목마 위/목마 아래 상태에 맞는 순서를 화면 아래 안내로 보여 준다. 다른 안내·선택 대상보다 뒤(LowGuide)다.
        /// 문구는 GameSettings › 봉 설정(PoleSettings)에서 고친다.
        /// </summary>
        void AddPiggybackOnlyPoleHint(Vector3 feet)
        {
            var player = NetworkPlayer.Local;
            var poles = HumanCannonPoleSystem.Current;
            if (player == null || poles == null || player.State != PlayerState.Normal || poles.FindPiggybackOnlyHint(player) < 0) return;
            var stack = PiggybackSystem.Current;
            bool carrier = stack != null && stack.GetAbove(player) != null;
            bool top = !carrier && stack != null && stack.GetBelow(player) != null;
            var rules = GameSettings.Poles;
            candidates.Add(new Candidate { Root = player.transform, Point = feet, Key = "F",
                Action = carrier ? rules.CarrierHintTitle : top ? rules.TopHintTitle : rules.SoloHintTitle,
                Helper = carrier ? rules.CarrierHintBody : top ? rules.TopHintBody : rules.SoloHintBody,
                Available = false, Focused = true, ScreenGuide = true, LowGuide = true });
        }

        static bool UsingTightropeDevice(NetworkPlayer player) =>
            TightropeSwingPole.Current != null && TightropeSwingPole.Current.IsCrossing(player)
            || TightropeRelayGate.Current != null && TightropeRelayGate.Current.IsHeld(player)
            || TightropeTrapeze.Current != null && TightropeTrapeze.Current.IsCrossing(player);

        void AddCannon(Vector3 feet)
        {
            var player = NetworkPlayer.Local; var system = HumanCannonSystem.Current;
            if (player == null || system == null || player.State != PlayerState.Normal) return;
            var heldPoles = HumanCannonPoleSystem.Current;
            int heldPole = heldPoles != null ? heldPoles.HeldBy(player.OwnerClientId) : -1;
            var seated = system.SeatedStation(player.OwnerClientId);
            if (seated != null || heldPole >= 0)
            {
                var root = seated != null ? seated.transform : heldPoles.Pole(heldPole).transform;
                bool holdingInput = player.TryGetComponent(out PlayerInputReader reader) && reader.Current.InteractHoldProgress > 0;
                bool ready = seated == null || seated.ReadyToUse;
                candidates.Insert(0, new Candidate { Root = root, Point = feet, Available = ready || holdingInput, Focused = true,
                    ScreenGuide = true, NoOutline = true, Key = seated != null ? "F" : "Space",
                    Action = seated != null ? holdingInput ? "대포에서 내리기" : ready ? "대포 발사" : "대포 가동 대기" : "그네에서 도약",
                    Hold = seated != null && holdingInput,
                    Helper = seated != null ? ready ? "Space 또는 F로 발사 · F를 길게 눌러 내리기" : "전원·포신 가동을 기다리세요 · F를 길게 눌러 내리기"
                        : "W/S로 반동 · Space로 도약 · F를 길게 눌러 아래로 내려오기" });
                return;
            }
            if (player.TryGetComponent(out PlayerController controller) && controller.Scheme is TightropeControlScheme)
            {
                // Every map uses the same reachable pole candidate as the shared rope input.
                var course = TightropeCourse.Current;
                var exitPoles = HumanCannonPoleSystem.Current;
                int exitPole = exitPoles != null && exitPoles.IndependentInteraction ? exitPoles.FindGrabbable(player)
                    : course != null && course.TryGetComponent(out CourseControlSwitcher switcher) ? switcher.FindCannonPoleExit(player) : -1;
                if (exitPole >= 0 && exitPoles != null && exitPoles.Pole(exitPole) is { } pole)
                {
                    Add(pole.CommonVisual != null ? pole.CommonVisual : pole.transform,
                        exitPoles.InteractionPoint(exitPole, player), "봉 잡기", true, true, feet);
                    candidates[candidates.Count - 1].Pole = true;
                    candidates[candidates.Count - 1].Device = true;
                    candidates[candidates.Count - 1].Legacy = true; // 외줄에서 봉으로 넘어가기는 외줄 입력이 대상을 정한다.
                    var locks = CurtainCall.EscapeRoute.EscapeCooperativeLocks.Current;
                    if (locks != null && locks.IsHelperPole(pole))
                        candidates[candidates.Count - 1].Helper = locks.HelperInstruction(pole);
                    AddHangingTeammate(exitPoles.GrabTeammate(exitPole, player), feet);
                }
                return;
            }
            var carried = HumanCannonCarry.Held(player.OwnerClientId);
            if (carried != null)
            {
                Add(carried.CarryRoot, carried.Handle.position, WaitingRoomText.Fill("{tool} 내려놓기", new (string, object)[] { ("tool", carried.CarryName) }), true, true, feet);
                var carryHint = candidates[candidates.Count - 1];
                carryHint.Pole = true; carryHint.Hold = true; carryHint.ScreenGuide = true;
                carryHint.Helper = carried is CurtainCall.EscapeRoute.EscapeExitSaw saw ? saw.Guidance : "F를 길게 눌러 장치를 내려놓습니다";
                return;
            }
            if (system.IsSeated(player.OwnerClientId)) return;
            var carryTarget = HumanCannonCarry.SelectedGrabbable(player) ?? HumanCannonCarry.FindGrabbable(player);
            bool canCarry = carryTarget != null;
            var poles = HumanCannonPoleSystem.Current;
            int focused = poles != null ? poles.FindGrabbable(player) : -1;
            // 2026-11-16: 봉·운반물·대포가 함께 닿으면 공통 선택(우선순위·기준점)이 고른 쪽만 안내한다. 후보는 모두 올린다.
            int boardable = system.FindBoardableStation(player);
            if (boardable >= 0)
            {
                var station = system.Station(boardable);
                Add(station.transform, station.Seat.position, "대포 타기", true, false, feet);
                candidates[candidates.Count - 1].Pole = true;
                var locks = CurtainCall.EscapeRoute.EscapeCooperativeLocks.Current;
                if (locks != null) candidates[candidates.Count - 1].Helper = locks.StationInstruction(station);
            }
            if (canCarry)
            {
                Add(carryTarget.CarryRoot, carryTarget.Handle.position, WaitingRoomText.Fill("{tool} 잡기", new (string, object)[] { ("tool", carryTarget.CarryName) }), true, false, feet);
                candidates[candidates.Count - 1].Pole = true;
                if (carryTarget is CurtainCall.EscapeRoute.EscapeExitSaw saw) candidates[candidates.Count - 1].Helper = saw.Guidance;
            }
            var exitSaw = CurtainCall.EscapeRoute.EscapeExitSaw.Current;
            if (!canCarry && focused < 0 && exitSaw != null && exitSaw.CableSocket != null
                && Vector3.Distance(player.transform.position, exitSaw.CableSocket.position) < 4)
            {
                Add(exitSaw.CableSocket, exitSaw.CableSocket.position, exitSaw.DoorOpen ? "출구 잠금 해제" : "출구 잠금 배선", false, true, feet);
                candidates[candidates.Count - 1].Pole = true;
                candidates[candidates.Count - 1].Reachable = InCommonReach(exitSaw.CableSocket.position, exitSaw.CableSocket);
                candidates[candidates.Count - 1].Helper = exitSaw.DoorOpen || exitSaw.ProjectileMode ? exitSaw.Guidance : "휴대 절단기를 가져와 회전 날로 배선을 자르세요";
            }
            if (boardable < 0 && focused < 0 && !canCarry)
                for (int i = 0; i < system.StationCount; i++)
                {
                    var station = system.Station(i);
                    if (station == null || !station.isActiveAndEnabled || station.ReadyToUse
                        || !PlayerInteraction.InRange(player, station.BoardingPoint.position, station.BoardingDistance, station.transform)) continue;
                    bool recovering = station.InteractionAvailable;
                    Add(station.transform, station.Seat.position, "대포가 활성화 되지 않았습니다", false, true, feet);
                    var locks = CurtainCall.EscapeRoute.EscapeCooperativeLocks.Current;
                    candidates[candidates.Count - 1].Helper = recovering ? "포신이 완전히 올라오면 탑승할 수 있습니다"
                        : locks != null ? locks.StationInstruction(station) : "동료 장치 해제를 기다립니다";
                    candidates[candidates.Count - 1].Pole = true;
                }
            // FindGrabbable은 대포 비행뿐 아니라 허용된 지상/일반 점프/낙하 진입도 판정한다.
            // 표시만 IsFlying으로 제한하면 F로 잡을 수 있는 봉의 안내/강조가 사라진다.
            if (poles != null && focused >= 0)
            {
                for (int i = 0; i < poles.PoleCount; i++)
                {
                    var pole = poles.Pole(i);
                    if (pole != null && pole.isActiveAndEnabled && poles.CanGrab(i, player))
                    {
                        bool relay = CurtainCall.EscapeRoute.EscapeCooperativeLocks.Current != null
                            && CurtainCall.EscapeRoute.EscapeCooperativeLocks.Current.IsHelperPole(pole);
                        int crewCapacity = Mathf.Min(pole != null ? pole.RiderCapacity : 1,
                            Mathf.Max(1, NetworkSessionManager.Instance?.PlayerCount ?? 1));
                        // 2026-11-26: 이미 매달린 동료 아래에 매달리는 경우를 봉 잡기와 구분해 알려 준다.
                        bool teammate = poles.GrabTeammate(i, player) != CannonSeatState.Nobody;
                        string label = relay ? "연결 장치 봉 잡기" : teammate
                            ? $"매달린 동료 잡기 ({poles.OccupantCount(i)}/{crewCapacity})" : pole.RiderCapacity > 1
                            ? $"함께 그네 잡기 ({poles.OccupantCount(i)}/{crewCapacity})" : "봉 잡기";
                        Add(pole.CommonVisual != null ? pole.CommonVisual : pole.transform,
                            poles.InteractionPoint(i, player), label, true, false, feet);
                        candidates[candidates.Count - 1].Pole = true;
                        candidates[candidates.Count - 1].Device = true;
                        if (relay) candidates[candidates.Count - 1].Helper = CurtainCall.EscapeRoute.EscapeCooperativeLocks.Current.HelperInstruction(pole);
                        else if (teammate) candidates[candidates.Count - 1].Helper = "F로 동료 몸을 잡아 아래에 매달립니다 · 위 사람이 W/S로 흔들고 Space로 각자 도약";
                        else if (pole.RiderCapacity > 1) candidates[candidates.Count - 1].Helper = "W/S 박자를 맞춰 흔들고 Space로 각자 도약합니다";
                        if (i == focused) AddHangingTeammate(poles.GrabTeammate(i, player), feet);
                    }
                }
            }
        }

        void AddEscapeCooperativeButton(Vector3 feet)
        {
            var locks = CurtainCall.EscapeRoute.EscapeCooperativeLocks.Current;
            if (locks != null) for (int i = 0; i < locks.Count; i++)
            {
                var usableControl = locks.UsableControl(NetworkPlayer.Local, i);
                var control = usableControl != null ? usableControl : locks.Control(i);
                Vector3 point = CurtainCall.EscapeRoute.EscapeSwitchInteraction.Center(control);
                if (control != null && control.gameObject.activeInHierarchy && Vector3.Distance(feet, point) < 7)
                {
                    bool usable = usableControl != null;
                    Add(control, point, locks.IsArmed(i) ? locks.Status(i) : locks.Prompt(i), usable, usable, feet);
                    candidates[candidates.Count - 1].Pole = true;
                    candidates[candidates.Count - 1].Reachable = usable || InCommonReach(point, control);
                    candidates[candidates.Count - 1].Helper = locks.IsArmed(i) ? locks.Status(i)
                        : usable ? locks.ControlInstruction(i, control) : "버튼 가까이에서 F를 누르세요";
                }
            }
            var course = CurtainCall.EscapeRoute.EscapeCooperativeRopes.Current;
            if (course == null || course.Button == null || !course.Button.gameObject.activeInHierarchy
                || Vector3.Distance(feet, course.ButtonPoint) >= 7) return;
            bool canUse = course.CanUseButton(NetworkPlayer.Local);
            Add(course.Button, course.ButtonPoint, course.ReturnOpen ? "복귀 계단 · 열림" : "복귀 계단 열기", canUse, canUse, feet);
            candidates[candidates.Count - 1].Pole = true;
            candidates[candidates.Count - 1].Reachable = canUse || InCommonReach(course.ButtonPoint, course.Button);
            candidates[candidates.Count - 1].Helper = course.ReturnOpen ? "아래 단원도 계단으로 합류할 수 있습니다"
                : "가까이에서 F → 복귀 계단 문 열림";
        }
        /// <summary>안내는 멀리서도 띄우던 대상의 외곽선은 공통 상호작용 거리 안에서만 그린다(2026-11-16).</summary>
        static bool InCommonReach(Vector3 point, Transform root) => NetworkPlayer.Local != null
            && PlayerInteraction.InRange(NetworkPlayer.Local, point, GameSettings.Base.Interaction.Distance, root);
        static Vector3 Center(Transform root)
        {
            foreach (var source in root.GetComponentsInChildren<Renderer>())
                if ((source is MeshRenderer || source is SkinnedMeshRenderer) && source.enabled && !source.name.StartsWith("__")) return source.bounds.center;
            Renderer renderer = root.GetComponentInChildren<MeshRenderer>();
            if (renderer == null) renderer = root.GetComponentInChildren<Renderer>();
            return renderer != null ? renderer.bounds.center : root.position;
        }
        public static bool InViewAndRange(Camera camera, Vector3 feet, Vector3 point, float maxDistance)
        {
            if (camera == null || (point - feet).sqrMagnitude > maxDistance * maxDistance) return false;
            Vector3 viewport = camera.WorldToViewportPoint(point);
            return viewport.z > camera.nearClipPlane && viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1;
        }
        bool IsVisible(Candidate target, Camera camera, Transform local)
        {
            if (target.ScreenGuide) return true;
            float range = target.Pole ? Mathf.Max(highlightDistance, target.Distance + .01f) : highlightDistance;
            if (!InViewAndRange(camera, local.position + Vector3.up * .75f, target.Point, range)) return false;
            Vector3 offset = target.Point - camera.transform.position;
            int count = Physics.RaycastNonAlloc(camera.transform.position, offset.normalized, hits, Mathf.Max(0, offset.magnitude - .08f), ~0, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i].transform;
                if (hit.IsChildOf(target.Root) || hit.IsChildOf(local)) continue;
                // 이동만 막는 보이지 않는 벽(로비 경계 등)은 안내·외곽선 시야를 가리지 않는다.
                if (hits[i].collider.TryGetComponent<InteractionPassThrough>(out _)) continue;
                return false;
            }
            return true;
        }
        void PositionPrompt(Vector3 point, Camera camera)
        {
            if (promptAnchor == null || promptAnchor.parent is not RectTransform parent) return;
            Vector3 screen = camera.WorldToScreenPoint(point);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, null, out var local)) return;
            // The outer view position is separate from the prefab Motion child's offsets.
            var size = promptAnchor.rect.size;
            float half = Mathf.Max(160, size.x * .5f);
            promptAnchor.anchoredPosition = new Vector2(Mathf.Clamp(local.x, parent.rect.xMin + half, parent.rect.xMax - half),
                Mathf.Clamp(local.y - 70, parent.rect.yMin + Mathf.Max(100, size.y + 16), parent.rect.yMax - 100));
        }
        /// <summary>화면 정중앙 기준점. 안내 문구와 같은 캔버스에 둔다.</summary>
        void UpdateCrosshair(bool targeted)
        {
            if (crosshair == null && prompt != null)
            {
                var canvas = prompt.GetComponentInParent<Canvas>();
                crosshair = InteractionCrosshair.Ensure(canvas != null ? canvas.rootCanvas : null);
            }
            if (crosshair == null) return;
            crosshair.SetVisible(true);
            crosshair.SetTargeted(targeted);
        }
        void Hide()
        {
            if (crosshair != null) crosshair.SetVisible(false);
            foreach (var ring in rescueRings) if (ring != null) ring.gameObject.SetActive(false);
            foreach (var outline in outlines) outline.Dispose(); outlines.Clear();
            if (prompt != null) prompt.HideImmediate();
        }
        void OnDisable()
        {
            CurtainCall.Localization.GameLanguage.Changed -= RefreshPromptLanguage;
            InputSystem.onActionChange -= BindingChanged;
            InputSystem.onDeviceChange -= DeviceChanged;
            shownDevice = default;
            SceneManager.sceneLoaded -= SceneLoaded; ShopReach.HasExternalPresentation = false;
            if (lobbyRoom != null) lobbyRoom.ExternalInteractionPresentation = false;
            Hide();
        }
        void OnDestroy() { foreach (var ring in rescueRings) if (ring != null) Destroy(ring.gameObject); if (selectedMaterial != null) Destroy(selectedMaterial); if (inRangeMaterial != null) Destroy(inRangeMaterial); }
    }
}
