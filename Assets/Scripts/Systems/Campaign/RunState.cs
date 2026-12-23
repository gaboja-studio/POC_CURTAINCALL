using System.Collections.Generic;
using CurtainCall.Settings;

namespace CurtainCall.Campaign
{
    /// <summary>
    /// 런 진행 판정(호스트 또는 오프라인에서만 돌린다). 네트워크·Unity 오브젝트와 분리한 순수 로직.
    /// 흐름(기획 게임 흐름 2-2, 9-1):
    ///   1일차: 도입 → 최초 리허설 → 공연 → 가이드 쉬는 시간 → 공연 → 밤 정비
    ///   2일차~: 아침 쉬는 시간 → 공연 → 쉬는 시간 → 공연 → 밤 정비
    ///   공연하는 날 수 다음 날: 아침 쉬는 시간만. 끝나면 런 실패 → 세대 교체 → 1일차 첫 공연.
    ///   0.1.0: 4일차 아침은 탐색 없이 데모 종료 연출로 전환한다.
    ///   쉬는 시간 중 탈출 개시 → 탈출로 → 성공이면 엔딩, 전원 리타이어면 런 실패.
    /// 유한 제한시간은 단계 진입부터 흐른다(M2). 제한시간은 진입할 때, 나머지 수치는 필요할 때 공통 세팅에서 읽는다.
    /// 각 메서드는 지금 시간대에 맞지 않는 신호면 아무것도 하지 않고 false를 돌려준다.
    /// </summary>
    public sealed class RunState
    {
        public const int MaxDifficulty = 3;

        readonly HashSet<ulong> ready = new();
        // 가이드 쉬는 시간: 대기실 tutorial을 마친 플레이어(Task-097). 전원이 마치면 타이머가 흐른다.
        readonly HashSet<ulong> tutorialDone = new();
        bool rehearsalPending;
        bool guideRestUnlimited;
        // 쉬는 시간 타이머 멈춤 사유: 탐색 구역 규칙과 대기실 리허설. 하나라도 있으면 멈춘다.
        bool zonePaused, rehearsalHold;
        readonly Dictionary<int, string[]> setlists = new();
        readonly Dictionary<int, int[]> levels = new();
        // 묘기별로 이번 런에서 성공한 가장 높은 단계(M2 난이도 선택). 런 범위라 세대 교체 때 지운다.
        readonly Dictionary<string, int> cleared = new();
        readonly bool demoVersion;
        readonly bool dayPresentation;
        readonly bool pursuitEnabled;
        readonly bool waitForGuides;
        CampaignSnapshot s;

        public RunState() : this(false) { }
        public RunState(bool demoVersion) : this(demoVersion, false) { }
        public RunState(bool demoVersion, bool dayPresentation, bool pursuitEnabled = false) : this(demoVersion, dayPresentation, pursuitEnabled, false) { }
        public RunState(bool demoVersion, bool dayPresentation, bool pursuitEnabled, bool waitForGuides)
        {
            this.demoVersion = demoVersion;
            this.dayPresentation = dayPresentation;
            this.pursuitEnabled = pursuitEnabled;
            this.waitForGuides = waitForGuides;
        }

        static BaseGameSettings.RunSettings Rules => GameSettings.Base.Run;

        public CampaignSnapshot Snapshot => s;

        /// <summary>세대 1부터 새로 시작한다(게임 시작). <paramref name="withRehearsal"/>이면 도입 뒤 연습실 최초 리허설을 거친다(Task-097, 실제 게임 흐름).</summary>
        public void StartSession(bool withRehearsal = false)
        {
            StartRun(1, RunEndReason.None);
            rehearsalPending = withRehearsal;
        }

        /// <summary>도입 컷씬(세대 교체 연출)이 끝났다 → 최초 리허설(세대 1·요청 시) 또는 1일차 첫 공연.</summary>
        public bool EndIntro()
        {
            if (s.Phase != CampaignPhase.Intro) return false;
            if (rehearsalPending) EnterRehearsal();
            else EnterPerformance(0);
            return true;
        }

        /// <summary>최초 리허설이 끝나고 전원이 무대 입구 통로에 모였다 → 1일차 첫 공연.</summary>
        public bool EndRehearsal()
        {
            if (s.Phase != CampaignPhase.Rehearsal) return false;
            EnterPerformance(0);
            return true;
        }

        /// <summary>실패 결과 확인 후 새 세대의 1일차 아침. 공연 해금/클리어는 새 런에서 다시 얻는다.</summary>
        public bool RestartAfterFailure()
            => CampaignSnapshot.IsFailureEnd(s.LastEnd) && RestartAfterEnding();

        public bool RestartAfterSuccess()
            => s.LastEnd == RunEndReason.EscapeSucceeded && RestartAfterEnding();

        bool RestartAfterEnding()
        {
            if (s.Phase != CampaignPhase.Ending || s.Generation == int.MaxValue) return false;
            StartRun(s.Generation + 1, s.LastEnd);
            EnterRest(RestKind.Morning, 0);
            return true;
        }

        /// <summary>
        /// 가이드 쉬는 시간: 이 플레이어가 대기실 tutorial(연계 안내)을 마쳤다. 전원이 마치면 <see cref="RefreshGuideRest"/>가 타이머를 흘린다.
        /// 다른 시간대·이미 흐르는 중이면 false.
        /// </summary>
        public bool SetTutorialDone(ulong clientId)
        {
            if (!IsGuideRestWaiting) return false;
            return tutorialDone.Add(clientId);
        }

        /// <summary>가이드 쉬는 시간이 전원 tutorial 완료를 기다리는 중인지.</summary>
        public bool IsGuideRestWaiting => (s.Phase == CampaignPhase.RestTime || s.Phase == CampaignPhase.Night) && s.Timer == RestTimerState.WaitingForExit;

        /// <summary>가이드 쉬는 시간 인원을 다시 센다. 나간 사람을 빼고 남은 전원이 tutorial을 마쳤으면 타이머를 시작한다. 바뀌었으면 true.</summary>
        public bool RefreshGuideRest(IReadOnlyCollection<ulong> players)
        {
            if (!IsGuideRestWaiting) return false;
            tutorialDone.RemoveWhere(id => !Contains(players, id));
            int before = s.ReadyCount, beforeRequired = s.RequiredCount;
            s.ReadyCount = tutorialDone.Count;
            s.RequiredCount = players.Count;
            if (s.RequiredCount > 0 && s.ReadyCount >= s.RequiredCount)
            {
                s.Timer = guideRestUnlimited ? RestTimerState.Unlimited : RestTimerState.Running;
                CheckAlarm();
                return true;
            }
            return before != s.ReadyCount || beforeRequired != s.RequiredCount;
        }

        /// <summary>공연이 끝났다 → 다음 쉬는 시간, 또는 그날 마지막 공연이면 밤 정비.</summary>
        public bool EndPerformance()
        {
            if (s.Phase != CampaignPhase.Performance) return false;
            s.CompletedScheduleSlots |= CampaignSnapshot.ScheduleSlotBit(s.Day, s.PerformanceIndex);
            int next = s.PerformanceIndex + 1;
            if (next >= Rules.PerformancesPerDay)
                EnterNight();
            else
                EnterRest(s.Day == 1 && next == 1 ? RestKind.Guide : RestKind.Between, next);
            return true;
        }

        /// <summary>전원이 무대 입구 통로에 들어갔다 → 쉬는 시간 조기 종료. 마지막 아침에는 공연이 없으므로 무시한다.</summary>
        public bool NotifyAllAtStageEntrance()
        {
            if (s.Phase == CampaignPhase.Rehearsal) return EndRehearsal();
            if ((s.Phase != CampaignPhase.RestTime && s.Phase != CampaignPhase.Night) || s.IsFinalMorning) return false;
            // 첫 공연 뒤에는 전원이 튜토리얼을 마치기 전까지 집결해도 다음 공연으로 넘어가지 않는다.
            if (IsGuideRestWaiting) return false;
            if (s.Phase == CampaignPhase.Night)
            {
                if (s.Day >= Rules.DayCount) return false;
                s.Day++;
                EnterPerformance(0);
                return true;
            }
            EndRest();
            return true;
        }

        /// <summary>이전 도구 호환성. 일정 확정은 더 이상 집결을 막지 않는다.</summary>
        public static System.Func<bool> SecondPerformanceGate { get; set; }
        public bool IsSecondPerformanceSelectionPending => false;

        /// <summary>
        /// 첫날 둘째 공연을 호스트가 고른 묘기로 바꾼다(첫 공연 뒤 가이드 쉬는 시간, 안내 완료 후). 첫 공연 칸은 고정이다.
        /// 발견하지 않은 공연은 받지 않는다.
        /// </summary>
        public bool SetFirstDaySecondTrick(string trickId)
        {
            if (!s.IsRunning || s.Day != 1 || s.Phase != CampaignPhase.RestTime || s.Rest != RestKind.Guide
                || string.IsNullOrEmpty(trickId) || !s.IsTrickUnlocked(trickId) || Rules.PerformancesPerDay < 2) return false;
            var list = new string[Rules.PerformancesPerDay];
            setlists.TryGetValue(1, out var old);
            for (int i = 0; i < list.Length; i++)
                list[i] = old != null && i < old.Length && !string.IsNullOrEmpty(old[i]) ? old[i] : Rules.FirstDayTrick(i);
            list[0] = Rules.FirstDayTrick(0);
            list[1] = trickId;
            setlists[1] = list;
            RefreshCurrent();
            return true;
        }

        /// <summary>시간을 흘린다. 쉬는 시간 타이머가 흐르는 중이 아니면 false.</summary>
        public bool Tick(float deltaTime, System.Action<CampaignSnapshot> onExpired = null)
        {
            if ((s.Phase != CampaignPhase.RestTime && s.Phase != CampaignPhase.Night)
                || s.Timer != RestTimerState.Running || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) || deltaTime < 0f) return false;
            s.TimeRemaining -= deltaTime;
            if (s.TimeRemaining <= 0f)
            {
                s.TimeRemaining = 0f;
                s.RestExpiryCount++;
                if (s.IsFinalMorning && !pursuitEnabled) { FailRun(RunEndReason.Deadline); return true; }
                // 쉬는 시간 상태가 지워지기 전에 실제 만료를 알린다.
                if (pursuitEnabled) s.Timer = RestTimerState.Pursuit;
                if (onExpired != null)
                    foreach (System.Action<CampaignSnapshot> observer in onExpired.GetInvocationList())
                        try { observer(s); } catch { /* Observers cannot change progression. */ }
                if (!pursuitEnabled)
                {
                    if (s.Phase == CampaignPhase.Night) CompleteNight();
                    else EndRest();
                }
                return true;
            }
            CheckAlarm();
            return true;
        }

        /// <summary>밤 준비 / 아침 전환 가림 완료 / 데모 종료 확인. 그 외 시간대면 무시한다.</summary>
        public bool SetReady(ulong clientId, bool value)
        {
            if (IsGuideRestWaiting) return false;
            if (s.Phase != CampaignPhase.Night && s.Phase != CampaignPhase.Dawn && s.Phase != CampaignPhase.DemoEnding) return false;
            if (s.Phase != CampaignPhase.Night && !value) return false;
            bool changed = value ? ready.Add(clientId) : ready.Remove(clientId);
            return changed;
        }

        public bool IsReady(ulong clientId) => s.Phase == CampaignPhase.Night && ready.Contains(clientId);

        /// <summary>
        /// 호스트: 리허설이 진행 중이면 수면 전환을 기다린다. 일정 작성·확정은 종료 조건이 아니다.
        /// </summary>
        public static System.Func<bool> NightEndGate { get; set; }

        /// <summary>
        /// 밤 정비 인원을 다시 센다. 나간 사람은 준비 목록에서 빼고, 남은 전원이 준비됐으면 다음 날 아침 쉬는 시간으로 넘어간다.
        /// </summary>
        public bool RefreshNight(IReadOnlyCollection<ulong> players) => RefreshNight(players, null);

        public bool RefreshNight(IReadOnlyCollection<ulong> players, IReadOnlyCollection<ulong> normalPlayers)
        {
            if (IsGuideRestWaiting) return false;
            if (s.Phase != CampaignPhase.Night && s.Phase != CampaignPhase.Dawn && s.Phase != CampaignPhase.DemoEnding) return false;
            // Only living participants prepare for sleep; Dawn still waits for every connected screen.
            var required = s.Phase == CampaignPhase.Night && normalPlayers != null ? normalPlayers : players;
            ready.RemoveWhere(id => !Contains(required, id));
            int before = s.ReadyCount, beforeRequired = s.RequiredCount;
            s.ReadyCount = ready.Count;
            s.RequiredCount = required.Count;

            bool nobodyCanPrepare = s.Phase == CampaignPhase.Night && normalPlayers != null && required.Count == 0;
            // An all-dead party completes the night; living players wait for rehearsal to end.
            bool gateOpen = nobodyCanPrepare || s.Phase != CampaignPhase.Night || NightEndGate == null || NightEndGate();
            if (players.Count > 0 && s.ReadyCount >= s.RequiredCount && gateOpen)
            {
                if (s.Phase == CampaignPhase.DemoEnding)
                {
                    // Legacy demo acknowledgement is separate from the playable final morning.
                    StartRun(s.Generation + 1, RunEndReason.Deadline);
                    EnterPerformance(0);
                }
                else if (s.Phase == CampaignPhase.Night)
                    CompleteNight();
                else
                {
                    s.Day++;
                    EnterRest(RestKind.Morning, 0);
                }
                return true;
            }
            return before != s.ReadyCount || beforeRequired != s.RequiredCount;
        }

        /// <summary>쉬는 시간 중 탈출 개시(전원 입구 집결) → 탈출로. 쉬는 시간 타이머는 멈춘다.</summary>
        internal static bool CanStartEscape(in CampaignSnapshot state) =>
            (state.Phase == CampaignPhase.RestTime || state.Phase == CampaignPhase.Night)
            && state.Timer != RestTimerState.WaitingForExit;

        public bool StartEscape()
        {
            if (!CanStartEscape(s)) return false;
            EnterEscape();
            return true;
        }

        void EnterEscape()
        {
            s.Phase = CampaignPhase.Escape;
            s.Timer = RestTimerState.Stopped;
        }

        /// <summary>
        /// 탐색 구역 규칙(2026-10-30): 재생 구역에 아무도 없으면 쉬는 시간 타이머를 멈추고, 들어오면 남은 시간부터 다시 흐른다.
        /// 유한 쉬는 시간·밤 정비에 적용하며 바뀐 때만 true. 마지막 아침도 편집한 안전지대를 따른다.
        /// </summary>
        public bool SetRestTimerPaused(bool paused)
        {
            zonePaused = paused;
            return ApplyRestTimerPause();
        }

        /// <summary>
        /// 대기실 리허설(인간대포·외줄 재연습) 동안 구역 규칙과 상관없이 쉬는 시간 타이머를 멈춘다(2026-11-13 사용자).
        /// 풀 때 남은 시간이 <paramref name="minimumOnRelease"/>초 미만이면 <paramref name="bonusOnRelease"/>초를 더해 공연 편성 시간을 보장한다.
        /// 바뀐 때만 true.
        /// </summary>
        public bool HoldRestTimerForRehearsal(bool held, float minimumOnRelease, float bonusOnRelease)
        {
            if (rehearsalHold == held) return false;
            rehearsalHold = held;
            bool changed = false;
            if (!held && IsFiniteRestTimer && s.TimeRemaining < minimumOnRelease && bonusOnRelease > 0f)
            {
                s.TimeRemaining += bonusOnRelease;
                // 늘어난 시간이 소집 경보 시점보다 길면 경보를 다시 울릴 수 있게 한다.
                if (s.TimeRemaining > Rules.RecallAlarmLeadTime) s.AlarmRaised = false;
                CheckAlarm();
                changed = true;
            }
            return ApplyRestTimerPause() | changed;
        }

        bool IsFiniteRestTimer => (s.Phase == CampaignPhase.RestTime || s.Phase == CampaignPhase.Night)
            && (s.Timer == RestTimerState.Running || s.Timer == RestTimerState.Stopped);

        bool ApplyRestTimerPause()
        {
            if (!IsFiniteRestTimer) return false;
            var wanted = zonePaused || rehearsalHold ? RestTimerState.Stopped : RestTimerState.Running;
            if (s.Timer == wanted) return false;
            s.Timer = wanted;
            return true;
        }

        /// <summary>탈출로가 끝났다. 성공·실패 모두 날짜와 세대를 유지한 엔딩으로 간다.</summary>
        public bool EndEscape(bool anyoneArrived)
        {
            if (s.Phase != CampaignPhase.Escape) return false;
            if (anyoneArrived)
            {
                s.Phase = CampaignPhase.Ending;
                s.Timer = RestTimerState.None;
                s.LastEnd = RunEndReason.EscapeSucceeded;
            }
            else
            {
                FailRun(RunEndReason.EscapeAllRetired);
            }
            return true;
        }

        /// <summary>
        /// <paramref name="day"/>일차 공연 순서(세트리스트)를 정한다. 1일차는 공통 세팅의 고정 순서를 쓰므로 무시한다.
        /// 런 범위라 세대 교체 때 지워진다.
        /// </summary>
        public bool SetSetlist(int day, string[] tricks) => SetSetlist(day, tricks, null);

        /// <summary>
        /// 공연 순서와 묘기별 난이도 단계(밤 정비에서 고름)를 함께 정한다. 단계가 없거나 0이면 1단계.
        /// 실제 공연 단계는 시작할 때 다시 "깬 단계의 다음 단계"까지로 줄인다(<see cref="MaxSelectableTier"/>).
        /// </summary>
        public bool SetSetlist(int day, string[] tricks, int[] tiers)
        {
            if (!s.IsRunning || day <= 1) return false;
            setlists[day] = tricks != null ? (string[])tricks.Clone() : null;
            levels[day] = tiers != null ? (int[])tiers.Clone() : null;
            RefreshCurrent();
            return true;
        }

        /// <summary>
        /// 배치 기물을 발견해 공연을 연다(런 동안 유지, 런 초기화 때 닫힘). 이미 열렸거나 런 밖이면 false.
        /// 열리면 편성에서 기본 묘기로 대신했던 공연이 원래 고른 묘기로 돌아올 수 있게 현재 공연을 다시 계산한다.
        /// </summary>
        public bool UnlockTrick(string trickId)
        {
            if (!s.IsRunning || trickId != CampaignSnapshot.HumanCannonId || s.CannonUnlocked) return false;
            s.CannonUnlocked = true;
            if (s.Phase != CampaignPhase.Performance) RefreshCurrent();
            return true;
        }

        /// <summary>이번 런에서 그 묘기를 성공한 가장 높은 단계(없으면 0).</summary>
        public int ClearedTier(string trickId) => !string.IsNullOrEmpty(trickId) && cleared.TryGetValue(trickId, out int tier) ? tier : 0;

        /// <summary>그 묘기에 고를 수 있는 가장 높은 단계 = 깬 단계의 다음 단계(최대 3). 못 깨면 1단계만.</summary>
        public int MaxSelectableTier(string trickId) => System.Math.Min(MaxDifficulty, ClearedTier(trickId) + 1);

        /// <summary>
        /// 쉬는 시간에 바로 다음 공연의 단계만 다시 고른다(묘기는 그대로). 같은 날 앞 공연에서 연 단계를 바로 쓰기 위함.
        /// 1일차·마지막 아침·허용 범위 밖이면 무시한다.
        /// </summary>
        public bool AdjustNextTier(int tier)
        {
            if (s.Phase != CampaignPhase.RestTime || s.IsFinalMorning || s.Day <= 1 || string.IsNullOrEmpty(s.TrickId)
                || tier < 1 || tier > MaxSelectableTier(s.TrickId)) return false;
            if (!levels.TryGetValue(s.Day, out var list) || list == null || list.Length != Rules.PerformancesPerDay)
            {
                var old = list;
                list = new int[Rules.PerformancesPerDay];
                for (int i = 0; i < list.Length; i++) list[i] = old != null && i < old.Length ? old[i] : 1;
                levels[s.Day] = list;
            }
            if (s.PerformanceIndex < 0 || s.PerformanceIndex >= list.Length) return false;
            list[s.PerformanceIndex] = tier;
            RefreshCurrent();
            return true;
        }

        /// <summary>공연 성공을 기록한다. 그 단계가 지금까지보다 높으면 다음 단계가 열린다.</summary>
        public bool RecordClear(string trickId, int tier)
        {
            if (!s.IsRunning || string.IsNullOrEmpty(trickId) || tier < 1 || tier > MaxDifficulty) return false;
            if (ClearedTier(trickId) >= tier) return false;
            cleared[trickId] = tier;
            return true;
        }

        /// <summary>디버그: 쉬는 시간·밤 정비를 명시한 유한 제한시간으로 바꾼다.</summary>
        public bool DebugSetRemaining(float seconds)
        {
            if ((s.Phase != CampaignPhase.RestTime && s.Phase != CampaignPhase.Night)
                || float.IsNaN(seconds) || float.IsInfinity(seconds)) return false;
            s.TimeRemaining = seconds < 0f ? 0f : seconds;
            s.Timer = RestTimerState.Running;
            s.AlarmRaised = false;
            CheckAlarm();
            return true;
        }

        public bool DebugResetRestTimer()
        {
            if (s.Phase != CampaignPhase.RestTime && s.Phase != CampaignPhase.Night) return false;
            StartTimer(s.Phase == CampaignPhase.Night ? Rules.NightMaintenance : Rules.TimeLimit(s.Rest));
            return true;
        }

        public bool DebugBeginPursuit()
        {
            if ((s.Phase != CampaignPhase.RestTime && s.Phase != CampaignPhase.Night) || !pursuitEnabled) return false;
            s.TimeRemaining = 0;
            s.Timer = RestTimerState.Pursuit;
            return true;
        }

        /// <summary>
        /// 확인창을 연 시간대가 그대로일 때만 현재 런을 실패 처리한다. 기한 초과와 같은 실패 엔딩으로 들어가
        /// 실패 연출·결과 확인(<see cref="RestartAfterFailure"/>) 뒤 새 세대 1일차 아침이 된다.
        /// </summary>
        public bool AbandonRun(CampaignSnapshot expected)
        {
            if ((s.Phase != CampaignPhase.RestTime && s.Phase != CampaignPhase.Night)
                || s.Generation == int.MaxValue || s.Generation != expected.Generation
                || s.Day != expected.Day || s.Phase != expected.Phase || s.Rest != expected.Rest
                || s.PerformanceIndex != expected.PerformanceIndex) return false;
            FailRun(RunEndReason.Abandoned);
            return true;
        }

        /// <summary>개발용 전체 리셋. 새 세대 식별자로 명부·자금·부상 초기화를 알리되 실패로 기록하지 않는다.</summary>
        public bool DebugRestartRun()
        {
            if (!s.IsRunning || s.Generation == int.MaxValue) return false;
            StartRun(s.Generation + 1, RunEndReason.None);
            return true;
        }

        /// <summary>유효한 개발 시작 지점으로 새 세대를 만든다. 건너뛴 공연의 종료/보상 이벤트는 만들지 않는다.</summary>
        public bool DebugStartAt(RunStartPoint point, bool preserveUnlock = false,
            (int Tightrope, int HumanCannon) clearHistory = default)
        {
            if (!point.IsValid(out _) || s.Generation == int.MaxValue) return false;
            bool cannonUnlocked = preserveUnlock;
            StartRun(s.Generation > 0 ? s.Generation + 1 : 1, RunEndReason.None);
            RecordClear(CampaignSnapshot.TightropeId, clearHistory.Tightrope);
            RecordClear(CampaignSnapshot.HumanCannonId, clearHistory.HumanCannon);
            s.CannonUnlocked = cannonUnlocked;
            s.Day = point.Day;
            // 후속 공연도 미정으로 떨어지지 않도록 테스트 런에만 기본 편성을 둔다.
            for (int day = 1; day <= Rules.DayCount; day++)
            {
                var list = new string[Rules.PerformancesPerDay];
                for (int index = 0; index < list.Length; index++) list[index] = Rules.FirstDayTrick(index);
                setlists[day] = list;
            }
            // 개발 시작 지점이 고른 공연은 발견 없이 바로 할 수 있게 연다(다른 팀 공연 테스트용).
            if (point.TrickId == CampaignSnapshot.HumanCannonId) s.CannonUnlocked = true;
            int next = point.Phase == RunStartPhase.Morning || point.Phase == RunStartPhase.Escape ? 0 : point.PerformanceIndex;
            if (point.Day <= Rules.DayCount && point.Phase != RunStartPhase.Night && point.Phase != RunStartPhase.Escape)
                setlists[point.Day][next] = point.TrickId;
            switch (point.Phase)
            {
                // A development launch selects this performance only, without fabricating clears/unlocks or changing settings.
                case RunStartPhase.Performance: EnterPerformance(next); s.Difficulty = point.Difficulty; break;
                case RunStartPhase.Rehearsal: EnterRehearsal(); break;
                case RunStartPhase.Morning: EnterRest(RestKind.Morning, 0); break;
                case RunStartPhase.Between: EnterRest(point.Day == 1 && next == 1 ? RestKind.Guide : RestKind.Between, next); break;
                case RunStartPhase.Night: s.PerformanceIndex = Rules.PerformancesPerDay - 1; EnterNight(); break;
                case RunStartPhase.Escape:
                    // 정상 흐름과 같이 쉬는 시간에서 탈출을 개시한다(타이머 정지). 대기실 합류·로딩 이동은 건너뛴다.
                    // 데모 4일차 아침은 데모 종료로 바뀌므로 공연 사이 쉬는 시간을 거친다.
                    var rest = point.Day == 1 ? RestKind.Guide : demoVersion && point.Day == 4 ? RestKind.Between : RestKind.Morning;
                    EnterRest(rest, rest == RestKind.Morning ? 0 : 1);
                    // A direct development start has no waiting-room guide to complete.
                    EnterEscape();
                    break;
            }
            return true;
        }

        void StartRun(int generation, RunEndReason previousEnd)
        {
            ready.Clear();
            tutorialDone.Clear();
            rehearsalPending = false;
            setlists.Clear();
            levels.Clear();
            cleared.Clear();
            s = new CampaignSnapshot
            {
                Generation = generation,
                Day = 1,
                Phase = CampaignPhase.Intro,
                LastEnd = previousEnd,
            };
            RefreshCurrent(1, 0);
        }

        void RefreshCurrent()
        {
            if (s.Phase == CampaignPhase.Night || s.Phase == CampaignPhase.Dawn || s.Phase == CampaignPhase.DemoEnding || s.IsFinalMorning) return;
            RefreshCurrent(s.Day, s.PerformanceIndex);
        }

        // 지금(또는 다음) 공연 묘기와 단계를 함께 맞춘다.
        void RefreshCurrent(int day, int index)
        {
            s.TrickId = TrickFor(day, index);
            s.Difficulty = string.IsNullOrEmpty(s.TrickId) ? 0 : TierFor(day, index, s.TrickId);
        }

        // 1일차는 1단계 고정. 그 뒤는 고른 단계를 깬 단계의 다음 단계까지로 줄인다.
        int TierFor(int day, int index, string trickId)
        {
            if (day <= 1) return 1;
            int chosen = levels.TryGetValue(day, out var list) && list != null && index >= 0 && index < list.Length ? list[index] : 1;
            return System.Math.Clamp(chosen, 1, MaxSelectableTier(trickId));
        }

        void FailRun(RunEndReason reason)
        {
            // 런 포기도 기한 초과·탈출 실패와 같은 실패 엔딩을 거친다(2026-11-20 사용자: 바로 1일차 공연으로 건너뛰지 않는다).
            if (CampaignSnapshot.IsFailureEnd(reason))
            {
                ClearTimer();
                s.Phase = CampaignPhase.Ending;
                s.LastEnd = reason;
                return;
            }
            StartRun(s.Generation + 1, reason);
            EnterPerformance(0);
        }

        public void UpdatePerformanceSurvival(long teamPoints, int connectedPlayers)
        {
            if (!s.IsRunning || s.Phase == CampaignPhase.Ending) return;
            if (s.SurvivalTeamSize == 0 && connectedPlayers < 2) return;
            if (s.SurvivalDeadlineDay > 0 && s.Day <= s.SurvivalDeadlineDay) return;

            long surplus = 0;
            if (s.SurvivalDeadlineDay > 0)
            {
                long earned = s.SurvivalEarned(teamPoints);
                if (earned < s.SurvivalGoal - s.SurvivalCredit)
                {
                    FailRun(RunEndReason.PerformanceQuotaMissed);
                    return;
                }
                // An allowance from an earlier period cannot create a new surplus.
                surplus = System.Math.Max(0, earned - s.SurvivalGoal);
            }

            int completedDays = s.Day - 1;
            int interval = Rules.PerformanceSurvivalIntervalDays;
            int checkpoint = completedDays / interval + 1;
            long deadline = (long)checkpoint * interval;
            int teamSize = System.Math.Clamp(connectedPlayers, 2, 4);
            bool hasFullWindow = deadline <= Rules.DayCount;
            s.SurvivalDeadlineDay = hasFullWindow ? (int)deadline : 0;
            s.SurvivalTeamSize = teamSize;
            s.SurvivalGoal = hasFullWindow ? Rules.PerformanceSurvivalGoal(checkpoint, teamSize) : 0;
            s.SurvivalPointsAtStart = teamPoints;
            s.SurvivalCredit = Rules.PerformanceSurvivalCredit(surplus, s.SurvivalGoal);
        }

        public bool DebugFailureEnding(RunEndReason reason)
        {
            if (!CurtainCall.Dev.DevMode.Enabled || !s.IsRunning || s.Phase == CampaignPhase.Ending
                || (reason != RunEndReason.Deadline && reason != RunEndReason.EscapeAllRetired)) return false;
            FailRun(reason);
            return true;
        }

        // 연습실 최초 리허설. 첫 공연(1일차 0번)을 다음 공연으로 보여 주고 타이머는 없다.
        void EnterRehearsal()
        {
            rehearsalPending = false;
            s.Phase = CampaignPhase.Rehearsal;
            s.Rest = RestKind.None;
            s.PerformanceIndex = 0;
            RefreshCurrent(s.Day, 0);
            ClearTimer();
        }

        void EnterPerformance(int index)
        {
            s.Phase = CampaignPhase.Performance;
            s.Rest = RestKind.None;
            s.PerformanceIndex = index;
            RefreshCurrent(s.Day, index);
            ClearTimer();
        }

        void EnterRest(RestKind kind, int nextPerformance)
        {
            if (demoVersion && !pursuitEnabled && kind == RestKind.Morning && s.Day == 4)
            {
                ClearTimer();
                s.Phase = CampaignPhase.DemoEnding;
                s.Rest = RestKind.Morning;
                s.PerformanceIndex = 0;
                s.TrickId = ""; s.Difficulty = 0;
                ready.Clear();
                s.ReadyCount = 0;
                return;
            }
            var rules = Rules;
            s.Phase = CampaignPhase.RestTime;
            s.Rest = kind;
            s.PerformanceIndex = nextPerformance;
            s.IsFinalMorning = kind == RestKind.Morning && s.Day > rules.DayCount;
            if (s.IsFinalMorning) { s.TrickId = ""; s.Difficulty = 0; } else RefreshCurrent(s.Day, nextPerformance);
            // 제한시간은 진입할 때만 적용한다. 도중 설정 변경으로 남은 시간을 재시작하지 않는다.
            StartTimer(rules.TimeLimit(kind));
            // 가이드 쉬는 시간은 전원이 대기실 tutorial을 마친 뒤부터 흐른다(Task-097, 기획서 2장).
            if (kind == RestKind.Guide || waitForGuides)
            {
                guideRestUnlimited = s.Timer == RestTimerState.Unlimited;
                s.Timer = RestTimerState.WaitingForExit;
                s.AlarmRaised = false;
                tutorialDone.Clear();
                s.ReadyCount = 0;
                s.RequiredCount = 0;
            }
        }

        void EnterNight()
        {
            s.Phase = CampaignPhase.Night;
            s.Rest = RestKind.None;
            s.TrickId = ""; s.Difficulty = 0;
            ClearTimer();
            StartTimer(Rules.NightMaintenance);
            ready.Clear();
            s.ReadyCount = 0;
            if (waitForGuides)
            {
                guideRestUnlimited = s.Timer == RestTimerState.Unlimited;
                s.Timer = RestTimerState.WaitingForExit;
                s.AlarmRaised = false;
                tutorialDone.Clear();
                s.RequiredCount = 0;
            }
        }

        // 전원 준비와 제한시간 만료는 같은 밤 종료 경로를 쓴다.
        void CompleteNight()
        {
            ClearTimer();
            ready.Clear();
            s.ReadyCount = 0;
            if (dayPresentation)
                s.Phase = CampaignPhase.Dawn;
            else
            {
                s.Day++;
                EnterRest(RestKind.Morning, 0);
            }
        }

        void StartTimer(BaseGameSettings.RunSettings.RestTimeLimitSettings limit)
        {
            s.Timer = limit.Unlimited ? RestTimerState.Unlimited : RestTimerState.Running;
            s.TimeRemaining = limit.Unlimited ? 0f : limit.Seconds;
            s.AlarmRaised = false;
            CheckAlarm();
        }

        void EndRest()
        {
            if (s.IsFinalMorning)
                FailRun(RunEndReason.Deadline);
            else
                EnterPerformance(s.PerformanceIndex);
        }

        public bool NotifyAllPursuitCaught()
        {
            if ((s.Phase != CampaignPhase.RestTime && s.Phase != CampaignPhase.Night) || s.Timer != RestTimerState.Pursuit) return false;
            if (s.Phase == CampaignPhase.Night) CompleteNight();
            else EndRest();
            return true;
        }

        void ClearTimer()
        {
            s.Timer = RestTimerState.None;
            s.TimeRemaining = 0f;
            s.AlarmRaised = false;
            s.IsFinalMorning = false;
        }

        void CheckAlarm()
        {
            if ((s.Phase == CampaignPhase.RestTime || s.Phase == CampaignPhase.Night) && s.Timer == RestTimerState.Running
                && !s.AlarmRaised && s.TimeRemaining <= Rules.RecallAlarmLeadTime)
                s.AlarmRaised = true;
        }

        string TrickFor(int day, int index)
        {
            string trick = setlists.TryGetValue(day, out var list) && list != null && index >= 0 && index < list.Length && !string.IsNullOrEmpty(list[index])
                ? list[index]
                // 스케줄표로 편성하지 않은 공연은 기본 묘기(M2: 외줄타기)로 한다. 1일차는 공통 세팅의 고정 순서.
                : day == 1 ? Rules.FirstDayTrick(index) : Rules.DefaultTrick;
            // 아직 발견하지 않은 공연은 할 수 없다 → 외줄타기로 대신한다(2026-10-30 사용자: 1일차도 미발견이면 줄타기).
            if (!s.IsTrickUnlocked(trick)) trick = s.IsTrickUnlocked(Rules.DefaultTrick) ? Rules.DefaultTrick : CampaignSnapshot.TightropeId;
            return trick;
        }

        static bool Contains(IReadOnlyCollection<ulong> players, ulong id)
        {
            foreach (var p in players)
                if (p == id) return true;
            return false;
        }
    }
}
