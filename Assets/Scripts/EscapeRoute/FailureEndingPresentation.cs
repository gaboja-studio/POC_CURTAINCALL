using System.Collections;
using CurtainCall.Campaign;
using CurtainCall.Player;
using CurtainCall.Settings;
using CurtainCall.SpaceLink;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace CurtainCall.EscapeRoute
{
    /// <summary>Shared failure result, held until the host starts the next run's first morning.</summary>
    [DefaultExecutionOrder(950)]
    public sealed class FailureEndingPresentation : MonoBehaviour
    {
        public static FailureEndingPresentation Current { get; private set; }
        [SerializeField] CanvasGroup fade;
        [SerializeField] FailureEndingStage stage;
        [SerializeField, Min(.1f)] float fadeOutSeconds = .8f, fadeInSeconds = 1.25f;
        [SerializeField, Min(0)] float blackHoldSeconds = .25f, sceneHoldSeconds = 1.5f;
        EscapeEndingResults results;
        CampaignRun run;
        int generation = -1;
        int restartNoticeGeneration;
        RunEndReason failureReason;
        bool started, returning, release, finished;
        Coroutine sequence;
        Scene disposalScene;
        public bool IsPresenting => started && !finished;
        public bool Ready => IsPresenting && results != null && results.View != null && results.View.Visible && !returning;
        public float FadeAlpha => fade != null ? fade.alpha : 0;

        public static bool IsFailureEnding(CampaignSnapshot state) => state.Phase == CampaignPhase.Ending
            && CampaignSnapshot.IsFailureEnd(state.LastEnd);

        public static FailureEndingPresentation EnsureExists()
        {
            if (Current != null) return Current;
            var prefab = Resources.Load<GameObject>("Prefabs/Endings/FailureEndingA");
            if (prefab == null) { Debug.LogError("FailureEndingA prefab is missing."); return null; }
            var instance = Instantiate(prefab);
            DontDestroyOnLoad(instance);
            return instance.GetComponent<FailureEndingPresentation>();
        }

        void Awake()
        {
            Current = this;
            results = GetComponent<EscapeEndingResults>();
            fade.alpha = 0; fade.blocksRaycasts = fade.interactable = false;
            SceneManager.sceneLoaded += Loaded;
        }

        void LateUpdate()
        {
            run = CampaignRun.Instance;
            TryShowRestartNotice();
            if (run == null || !IsFailureEnding(run.State))
            {
                if (IsPresenting && run != null && run.State.Generation > generation)
                {
                    restartNoticeGeneration = run.State.Generation;
                    // Keep the failure frame covered until the destination has activated.
                    var director = SpaceLinkDirector.Instance;
                    if (director != null && director.Current == SpaceId.WaitingRoom && !director.IsTransitioning) Finish();
                    return;
                }
                if (started) ResetPresentation();
                return;
            }
            if (generation != run.State.Generation) ResetPresentation();
            if (!started) Begin();
            if (!IsPresenting) return;
            CurtainCall.UI.SceneIntegration.CommonPerformanceUI.Current?.HideHints();
            if (Ready) results.Show(run.HasAuthority);
        }

        void TryShowRestartNotice()
        {
            if (restartNoticeGeneration <= 0 || run == null || IsPresenting) return;
            var state = run.State;
            if (state.Generation != restartNoticeGeneration) { restartNoticeGeneration = 0; return; }
            var director = SpaceLinkDirector.Instance;
            if (director == null || director.Current != SpaceId.WaitingRoom || director.IsTransitioning
                || CurtainCall.UI.SceneIntegration.SceneCurtainTransition.IsActive) return;
            bool missedQuota = failureReason == RunEndReason.PerformanceQuotaMissed;
            var card = CurtainCall.UI.SceneIntegration.HudUIManager.Current.ShowSystemEvent(
                (missedQuota ? "생존 포인트 목표를 채우지 못했습니다." : "탈출하지 못했습니다.")
                    + "\n새로운 런 · 1일차 아침이 시작됩니다", transform, missedQuota ? "생존 목표 미달" : "탈출 실패",
                kind: CurtainCall.UI.SceneIntegration.HudEventKind.Warning);
            if (card != null) restartNoticeGeneration = 0;
        }

        void Begin()
        {
            if (started || run == null) return;
            started = true; finished = returning = release = false;
            generation = run.State.Generation;
            failureReason = run.State.LastEnd;
            results.Freeze();
            InputGate.SetBlocking(this, true);
            sequence = StartCoroutine(Present());
        }

        IEnumerator Present()
        {
            yield return FadeTo(1, fadeOutSeconds);
            while (IsPresenting && !results.HasSnapshot) { results.Freeze(); yield return null; }
            if (!IsPresenting) yield break;
            string scenePath = failureReason == RunEndReason.PerformanceQuotaMissed
                ? GameSettings.Base.SpaceTransition.PerformanceQuotaDisposalScene : null;
            if (!string.IsNullOrWhiteSpace(scenePath)) yield return PlayDisposalScene(scenePath);
            if (!IsPresenting) yield break;
            stage.Begin(results.People);
            yield return new WaitForSecondsRealtime(blackHoldSeconds);
            yield return FadeTo(0, fadeInSeconds);
            yield return new WaitForSecondsRealtime(sceneHoldSeconds);
            if (IsPresenting) results.Show(run != null && run.HasAuthority);
            sequence = null;
        }

        IEnumerator PlayDisposalScene(string path)
        {
            int sceneIndex = SceneUtility.GetBuildIndexByScenePath(path);
            if (sceneIndex < 0 || SceneManager.GetSceneByPath(path).isLoaded)
            {
                Debug.LogWarning($"[실패 엔딩] 폐기 컷씬 씬을 추가로 열 수 없습니다: {path}", this);
                yield break;
            }
            int cutsceneGeneration = generation;
            var load = SceneManager.LoadSceneAsync(sceneIndex, LoadSceneMode.Additive);
            if (load == null) yield break;
            load.completed += _ =>
            {
                var scene = SceneManager.GetSceneByPath(path);
                if (!scene.isLoaded) return;
                if (this == null || !IsPresenting || generation != cutsceneGeneration
                    || run == null || run.State.Generation != cutsceneGeneration || !IsFailureEnding(run.State))
                    SceneManager.UnloadSceneAsync(scene);
                else disposalScene = scene;
            };
            yield return load;
            if (!disposalScene.isLoaded) yield break;
            PlayableDirector director = null;
            foreach (var root in disposalScene.GetRootGameObjects())
            {
                director = root.GetComponentInChildren<PlayableDirector>();
                if (director != null) break;
            }
            if (director != null && director.playableAsset != null && double.IsFinite(director.duration) && director.duration > 0)
            {
                director.timeUpdateMode = DirectorUpdateMode.UnscaledGameTime;
                director.extrapolationMode = DirectorWrapMode.None;
                director.time = 0;
                director.Play();
                yield return FadeTo(0, Mathf.Min(fadeInSeconds, (float)director.duration / 3));
                while (director != null && director.state == PlayState.Playing && IsPresenting) yield return null;
                if (IsPresenting) yield return FadeTo(1, fadeOutSeconds);
            }
            else Debug.LogWarning($"[실패 엔딩] 폐기 컷씬 씬에 재생할 Playable Director가 없습니다: {path}", this);
            var unload = UnloadDisposalScene();
            if (unload != null) yield return unload;
        }

        AsyncOperation UnloadDisposalScene()
        {
            var scene = disposalScene;
            disposalScene = default;
            return scene.isLoaded ? SceneManager.UnloadSceneAsync(scene) : null;
        }

        IEnumerator FadeTo(float alpha, float seconds)
        {
            float before = fade.alpha;
            fade.blocksRaycasts = true;
            for (float elapsed = 0; elapsed < seconds; elapsed += Time.unscaledDeltaTime)
            { fade.alpha = Mathf.Lerp(before, alpha, Mathf.SmoothStep(0, 1, elapsed / seconds)); yield return null; }
            fade.alpha = alpha;
            fade.blocksRaycasts = alpha > 0;
        }

        public bool StartNextRun()
        {
            if (!Ready || run == null || !run.HasAuthority) return false;
            returning = true;
            sequence = StartCoroutine(Return());
            return true;
        }
        IEnumerator Return()
        {
            yield return FadeTo(1, fadeOutSeconds);
            release = true;
            if (run == null || !run.RestartAfterFailure())
            {
                release = returning = false;
                yield return FadeTo(0, fadeInSeconds);
                results.View?.SetReturnAllowed(run != null && run.HasAuthority);
            }
            sequence = null;
        }
        public IEnumerator HoldBeforeTransition()
        {
            run = CampaignRun.Instance;
            Begin();
            while (isActiveAndEnabled && !release && run != null && IsFailureEnding(run.State)) yield return null;
        }
        void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (IsPresenting && run != null && run.State.Generation > generation
                && scene.name == CurtainCall.Settings.GameSettings.Base.SpaceTransition.WaitingRoomScene)
            { restartNoticeGeneration = run.State.Generation; Finish(); }
        }
        void Finish()
        {
            finished = true;
            if (sequence != null) StopCoroutine(sequence);
            sequence = null;
            UnloadDisposalScene();
            stage.Stop();
            if (results.View != null) results.View.SetVisible(false);
            fade.alpha = 0; fade.blocksRaycasts = false;
            InputGate.SetBlocking(this, false);
        }
        void ResetPresentation()
        {
            Finish();
            results.Reset();
            started = returning = release = finished = false;
            generation = -1;
        }
        void OnDestroy()
        {
            SceneManager.sceneLoaded -= Loaded;
            UnloadDisposalScene();
            if (stage != null) stage.Stop();
            InputGate.SetBlocking(this, false);
            if (Current == this) Current = null;
        }
    }
}
