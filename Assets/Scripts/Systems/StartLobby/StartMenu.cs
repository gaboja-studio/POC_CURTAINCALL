using System.Collections.Generic;
using System.Threading.Tasks;
using CurtainCall.Network.Session;
using CurtainCall.Sound;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CurtainCall.StartLobby
{
    /// <summary>시작 씬의 방 생성·참가와 페이지 표시를 담당한다.</summary>
    public sealed class StartMenu : MonoBehaviour
    {
        public enum Page { Main, Join, Lan, Settings, Credits }

        [Header("페이지")]
        public GameObject mainPage;
        public GameObject joinPage;
        public GameObject lanPage;
        public SettingsPanel settingsPage;
        public bool useCommonSettings;
        [Header("시작 화면 연출")]
        [SerializeField] StartMenuHangingTitle hangingTitle;
        [SerializeField] StartMenuBackdrop backdrop;
        [Header("개발 및 라이선스")]
        public StartMenuCreditsSettings creditsSettings;
        StartMenuCreditsPanel creditsPanel;

        [Header("메인")]
        public Button host;
        public Button join;
        public Button lan;
        public Button settings;
        public Button credits;
        public Button quit;

        [Header("방 코드 참가")]
        public TMP_InputField code;
        public Button joinConfirm;
        public Button joinBack;

        [Header("LAN")]
        public TMP_InputField address;
        public Button lanHost;
        public Button lanJoin;
        public Button lanBack;

        [Header("상태")]
        public TMP_Text status;

        NetworkSessionManager session;
        StartLobbyFlow flow;
        bool busy, waitingForTransition, controlsLocked;
        readonly Dictionary<Selectable, bool> controlStates = new();
        public bool IsBusy => busy;
        bool CanUseMenu => !busy && session != null && session.ConnectionState == SessionConnectionState.Offline
            && !session.NetworkManager.ShutdownInProgress;
        public Page Current { get; private set; }

        void Start()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            flow = StartLobbyFlow.EnsureExists();
            session = NetworkSessionManager.EnsureExists();
            host.onClick.AddListener(() => Run(HostSession));
            join.onClick.AddListener(() => Show(Page.Join));
            lan.onClick.AddListener(() => Show(Page.Lan));
            settings.onClick.AddListener(() => Show(Page.Settings));
            credits.onClick.AddListener(() => Show(Page.Credits));
            quit.onClick.AddListener(Quit);
            joinConfirm.onClick.AddListener(() => Run(JoinSession, true, true));
            joinBack.onClick.AddListener(() => Show(Page.Main));
            lanHost.onClick.AddListener(() => Run(HostLan));
            lanJoin.onClick.AddListener(() => Run(JoinLan, true));
            lanBack.onClick.AddListener(() => Show(Page.Main));
            if (settingsPage != null) settingsPage.Closed += () => Show(Page.Main);
            creditsPanel = StartMenuCreditsPanel.Create(this, creditsSettings != null ? creditsSettings :
                Resources.Load<StartMenuCreditsSettings>(StartMenuCreditsSettings.ResourcePath));
            UiButtonSound.Bind(transform);
            if (hangingTitle) hangingTitle.Initialize(this);
            Show(Page.Main);
            SetStatus(flow.TakeMessage());
            if (backdrop) backdrop.Initialize(this);
        }

        public void Show(Page page)
        {
            if (!CanUseMenu) return;
            Current = page;
            mainPage.SetActive(page == Page.Main);
            joinPage.SetActive(page == Page.Join);
            lanPage.SetActive(page == Page.Lan);
            if (settingsPage != null) settingsPage.gameObject.SetActive(page == Page.Settings);
            if (creditsPanel != null) creditsPanel.SetVisible(page == Page.Credits);
            if (page == Page.Settings && useCommonSettings) StartCoroutine(OpenCommonSettings());
            if (page == Page.Join) code.Select();
        }

        System.Collections.IEnumerator OpenCommonSettings()
        {
            while (UI.SceneIntegration.CommonMenuUI.Current == null && Current == Page.Settings) yield return null;
            if (CanUseMenu && Current == Page.Settings)
                UI.SceneIntegration.CommonMenuUI.Current.OpenStartSettings(() => { if (this != null) Show(Page.Main); });
        }

        void Update()
        {
            if (waitingForTransition && session != null && session.ConnectionState == SessionConnectionState.Offline)
            {
                waitingForTransition = busy = false;
                SetStatus(Failure());
            }
            SetControlsLocked(!CanUseMenu);
        }

        void SetControlsLocked(bool locked)
        {
            if (controlsLocked == locked) return;
            controlsLocked = locked;
            if (locked)
            {
                controlStates.Clear();
                foreach (var control in GetComponentsInChildren<Selectable>(true)) Lock(control);
                foreach (var control in new Selectable[] { host, join, lan, settings, credits, quit, joinConfirm, joinBack,
                    lanHost, lanJoin, lanBack, code, address }) Lock(control);
                foreach (var page in new[] { mainPage, joinPage, lanPage, settingsPage != null ? settingsPage.gameObject : null })
                    if (page != null)
                        foreach (var control in page.GetComponentsInChildren<Selectable>(true)) Lock(control);
            }
            else
            {
                foreach (var pair in controlStates) if (pair.Key != null) pair.Key.interactable = pair.Value;
                controlStates.Clear();
            }
        }

        void Lock(Selectable control)
        {
            if (control == null || controlStates.ContainsKey(control)) return;
            controlStates.Add(control, control.interactable);
            control.interactable = false;
        }

        async void Run(System.Func<Task<bool>> action, bool joining = false, bool requireCode = false)
        {
            if (!CanUseMenu) return;
            if (requireCode && string.IsNullOrWhiteSpace(code.text))
            {
                SetStatus("방 코드를 입력하세요.");
                return;
            }
            busy = true;
            SetControlsLocked(true);
            SetStatus("연결하는 중...");
            bool ok = false;
            try { ok = await action(); }
            catch (System.Exception e) { Debug.LogException(e); }
            if (this == null) return;
            if (ok)
            {
                // 접속 성공과 씬 전환 사이에도 다른 버튼을 받지 않는다.
                waitingForTransition = true;
                return;
            }
            try
            {
                if (session != null && session.ConnectionState != SessionConnectionState.Offline)
                    await session.LeaveAsync();
            }
            catch (System.Exception e) { Debug.LogWarning($"[Start] 연결 정리 실패: {e.Message}"); }
            if (this == null) return;
            busy = false;
            string reason = Failure();
            SetStatus(joining ? NetworkSessionManager.JoinFailureMessage : reason);
            SetControlsLocked(!CanUseMenu);
        }

        async Task<bool> HostSession() => await session.HostSessionAsync() && flow.OpenLobbyAsHost();
        async Task<bool> HostLan() => await session.HostLanAsync() && flow.OpenLobbyAsHost();
        Task<bool> JoinSession() => session.JoinSessionAsync(code.text.Trim().ToUpperInvariant());
        Task<bool> JoinLan() => session.JoinLanAsync(address.text.Trim());

        string Failure()
        {
            string reason = flow.TakeMessage();
            if (string.IsNullOrEmpty(reason)) reason = session.LastDisconnectReason;
            return string.IsNullOrEmpty(reason) ? "연결하지 못했습니다." : reason;
        }

        void SetStatus(string text)
        {
            if (status != null) status.text = text ?? "";
        }

        void Quit()
        {
            if (!CanUseMenu) return;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
