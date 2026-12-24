using System;
using CurtainCall.Player;
using CurtainCall.Sound;
using CurtainCall.StartLobby;
using CurtainCall.SpaceLink;
using CurtainCall.UI.PanelsV1;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace CurtainCall.UI.SceneIntegration
{
    // ESC must see the pre-close state of Shop/Schedule before their Update and the camera.
    [DefaultExecutionOrder(-1000)]
    public sealed class CommonMenuUI : MonoBehaviour
    {
        public const string ScenePath = "Assets/Scenes/InGame/UI/CommonMenuUI.unity";
        static readonly string[] SpacePaths = {
            "Assets/Scenes/InGame/MainStage/Tightrope.unity",
            "Assets/Scenes/InGame/MainStage/HumanCannon.unity",
            "Assets/Scenes/InGame/WaitingRoom/WaitingRoom.unity",
            "Assets/Scenes/InGame/Escape/escape_route.unity",
            "Assets/Scenes/InGame/Lobby.unity", "Assets/Scenes/InGame/Start.unity" };
        public static CommonMenuUI Current { get; private set; }
        public static Scene CurrentScene
        {
            get
            {
                var active = SceneManager.GetActiveScene();
                var waiting = CommonUiSceneLoader.CurrentWaitingRoom;
                var waitingScene = waiting != null ? waiting.gameObject.scene : default;
                if (CurtainCall.Settings.WaitingRoomScenes.IsWaitingRoom(active) && active.isLoaded) return active;
                if (waitingScene.isLoaded && waitingScene == active) return waitingScene;
                foreach (var path in SpacePaths) if (active.path == path && active.isLoaded) return active;
                if (waitingScene.isLoaded) return waitingScene;
                foreach (var path in SpacePaths) { var scene = SceneManager.GetSceneByPath(path); if (scene.isLoaded) return scene; }
                return default;
            }
        }
        public static bool HasSupportedSpace => CurrentScene.IsValid();
        public static bool IsStart => CurrentScene.name == "Start";
        [SerializeField] CurtainCallMenuPanels menu;
        [SerializeField] CommonSettingsUI settings;
        [SerializeField] GameObject backdrop;
        [SerializeField] TMP_Text leaveMessage;
        [SerializeField] TMP_Text footer;
        CurtainCallPanelView[] panels;
        enum MenuWindow { None, Menu, LeaveConfirmation, Settings, SettingsConfirmation }
        MenuWindow shownWindow;
        int contextHandle;
        bool leaving;
        EventSystem ownedEvents;
        public CurtainCallMenuPanels Menu => menu;
        public CommonSettingsUI Settings => settings;
        public bool IsOpen => menu.IsMenuOpen || menu.IsConfirmationOpen || settings.IsOpen;
        bool Transitioning => SceneCurtainTransition.IsActive
            || (SpaceLinkDirector.Instance != null && SpaceLinkDirector.Instance.IsTransitioning)
            || (PerformanceEndingPresentation.Current != null && PerformanceEndingPresentation.Current.ResultVisible);
        public void Configure(CurtainCallMenuPanels view, CommonSettingsUI options, GameObject block, TMP_Text message, TMP_Text hint)
        { menu = view; settings = options; backdrop = block; leaveMessage = message; footer = hint; }
        void Awake()
        {
            Current = this; contextHandle = CurrentScene.handle;
            panels = menu.GetComponentsInChildren<CurtainCallPanelView>(true);
            TicketWindows.Menu(menu.transform);
            UiButtonSound.Bind(menu.transform);
            InputGate.AddReleaseKeys(Key.Escape);
            menu.OnSettingsRequested.AddListener(OpenMenuSettings);
            menu.OnLeaveConfirmed.AddListener(Leave);
            backdrop.SetActive(false);
        }
        void Update()
        {
            EnsureEvents();
            if (CurrentScene.handle != contextHandle || Transitioning || !HasSupportedSpace)
            {
                if (IsOpen) CloseAll();
                contextHandle = CurrentScene.handle;
            }
            bool cancel = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            cancel |= Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame;
            if (cancel && !Transitioning && !leaving)
            {
                if (settings.IsOpen) settings.CancelTop();
                else if (menu.IsMenuOpen || menu.IsConfirmationOpen) menu.Cancel();
                // 대기실 슬롯 설명이 켜져 있으면 ESC는 설명만 끈다(2026-11-18 사용자).
                else if (CommonInventoryUI.Current != null && CommonInventoryUI.Current.CloseSlotTooltip()) { }
                else if (!IsStart && HasSupportedSpace && !InputGate.IsBlocked) OpenMenu();
            }
            SyncInput();
        }
        void EnsureEvents()
        {
            if (!HasSupportedSpace) return;
            // 씬 전체 검색이라 매 프레임 하지 않는다(2026-11-14 최적화). 다른 EventSystem이 생겨도 0.5초 안에 넘겨준다.
            if (Time.unscaledTime < nextEventsCheck) return;
            nextEventsCheck = Time.unscaledTime + .5f;
            EventSystem external = null;
            foreach (var events in FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
                if (events != ownedEvents && events.isActiveAndEnabled) { external = events; break; }
            if (external != null)
            {
                if (ownedEvents != null)
                {
                    ownedEvents.gameObject.SetActive(false);
                    Destroy(ownedEvents.gameObject); ownedEvents = null;
                    EventSystem.current = external;
                }
                return;
            }
            if (ownedEvents != null) return;
            var root = new GameObject("CommonUiEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            root.transform.SetParent(transform, false);
            ownedEvents = root.GetComponent<EventSystem>();
        }
        float nextEventsCheck;
        void LateUpdate()
        {
            SyncInput();
            var window = settings.IsExtensionOpen ? MenuWindow.SettingsConfirmation
                : settings.IsOpen ? MenuWindow.Settings
                : menu.IsConfirmationOpen ? MenuWindow.LeaveConfirmation
                : menu.IsMenuOpen ? MenuWindow.Menu : MenuWindow.None;
            if (window == shownWindow) return;
            bool closing = window == MenuWindow.None
                || (shownWindow == MenuWindow.LeaveConfirmation && window == MenuWindow.Menu)
                || (shownWindow == MenuWindow.SettingsConfirmation && window == MenuWindow.Settings)
                || (shownWindow == MenuWindow.Settings && window == MenuWindow.Menu);
            shownWindow = window;
            SoundManager.Play(closing ? SoundSituations.WindowClosed : SoundSituations.WindowOpened);
        }
        void SyncInput()
        {
            bool owns = IsOpen || leaving;
            if (!owns) foreach (var panel in panels) owns |= panel.IsAnimating;
            InputGate.SetBlocking(this, owns);
            CurtainCall.Voice.VoiceChat.SetMuteKeyBlocked(this, owns);
            backdrop.SetActive(owns);
            if (owns) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }
        public void OpenMenu()
        {
            if (IsStart || !HasSupportedSpace || Transitioning || leaving || InputGate.IsBlocked) return;
            var network = NetworkManager.Singleton;
            bool host = network != null && network.IsServer;
            leaveMessage.text = host ? "방장이 나가면 방이 종료되고\n모든 단원이 시작 화면으로 돌아갑니다." :
                CommonUiSceneLoader.HasPerformanceSpace ? "진행 중인 공연에서 이탈하고\n시작 화면으로 돌아갑니다." : "방에서 나가고\n시작 화면으로 돌아갑니다.";
            footer.text = CommonUiSceneLoader.HasPerformanceSpace ? "공연은 계속 진행 중입니다" : "게임은 계속 진행 중입니다";
            menu.Show(); SyncInput();
        }
        public void OpenStartSettings(Action closed)
        {
            if (!IsStart || Transitioning) { closed?.Invoke(); return; }
            settings.Open(false, () => { closed?.Invoke(); SyncInput(); }); SyncInput();
        }
        void OpenMenuSettings()
        {
            menu.Hide();
            settings.Open(true, () => { if (!Transitioning && !leaving) menu.Show(); SyncInput(); });
            SyncInput();
        }
        public bool TryOpenDevGraphics()
        {
            if (!Dev.DevMode.Enabled || IsStart || !HasSupportedSpace || IsOpen || Transitioning || leaving || InputGate.IsRequested)
                return false;
            settings.Open(true, SyncInput);
            settings.OpenGraphics();
            SyncInput();
            return settings.IsOpen;
        }
        void Leave()
        {
            if (leaving) return;
            leaving = true; settings.Close(); SyncInput();
            StartLobbyFlow.EnsureExists().LeaveToStart();
        }
        public void CloseAll()
        { settings.Close(); menu.Hide(); SyncInput(); }
        void OnDisable()
        {
            shownWindow = MenuWindow.None;
            if (settings != null) settings.Close();
            InputGate.SetBlocking(this, false);
            CurtainCall.Voice.VoiceChat.SetMuteKeyBlocked(this, false);
            if (Current == this) Current = null;
        }
    }
}
