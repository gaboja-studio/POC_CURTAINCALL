using Unity.Netcode;

namespace CurtainCall.Campaign
{
    /// <summary>
    /// 런의 현재 시간대. 방 상태(<c>GameSessionState</c>: 로비 / 런 진행 / 런 종료)와 별개다.
    /// 숫자로 전송하므로 값은 끝에만 추가한다.
    /// </summary>
    public enum CampaignPhase : byte
    {
        /// <summary>런이 시작되지 않았다(로비).</summary>
        None,
        /// <summary>도입 컷씬(세대 2부터는 세대 교체 연출).</summary>
        Intro,
        /// <summary>공연 중.</summary>
        Performance,
        /// <summary>쉬는 시간(아침·가이드·공연 사이).</summary>
        RestTime,
        /// <summary>밤 정비. 기본 무제한이며, 전원 준비 완료 또는 설정한 제한시간 만료로 끝난다.</summary>
        Night,
        /// <summary>탈출로. 쉬는 시간 타이머는 멈춘다.</summary>
        Escape,
        /// <summary>성공 또는 실패 엔딩. 날짜·런 기록을 유지하고 로비 확인을 기다린다.</summary>
        Ending,
        /// <summary>0.1.0 한정: 4일차 아침 데모 종료 연출. 탐색 타이머 없음.</summary>
        DemoEnding,
        /// <summary>밤 준비 완료 후 화면을 가리는 중. 전원 페이드아웃 완료 후 다음 날 아침.</summary>
        Dawn,
        /// <summary>1일차 서명 뒤 대기실 연습실에서 하는 최초 리허설(Task-097). 타이머 없음. 전원이 무대 입구 통로에 모이면 첫 공연.</summary>
        Rehearsal,
    }

    /// <summary>쉬는 시간 종류.</summary>
    public enum RestKind : byte
    {
        None,
        /// <summary>2일차부터 첫 공연 전. 마지막 날 다음 날 아침이면 끝날 때 런 실패.</summary>
        Morning,
        /// <summary>1일차 첫 공연 뒤(첫 대기실 진입). 길이는 공통 세팅의 가이드 쉬는 시간.</summary>
        Guide,
        /// <summary>2일차부터 공연 사이.</summary>
        Between,
    }

    /// <summary>쉬는 시간 타이머 상태.</summary>
    public enum RestTimerState : byte
    {
        /// <summary>쉬는 시간이 아니다.</summary>
        None,
        /// <summary>
        /// 아직 흐르지 않는다. 옛 B안(대기실에서 나와야 시작) 값이었고, Task-097부터는 가이드 쉬는 시간이 전원 대기실 tutorial 완료를 기다리는 상태로 쓴다.
        /// <see cref="RunState.Tick"/>·구역 규칙은 이 값을 건드리지 않는다.
        /// </summary>
        WaitingForExit,
        /// <summary>흐르는 중.</summary>
        Running,
        /// <summary>탈출 개시로 멈췄다.</summary>
        Stopped,
        /// <summary>제한시간 없음. 남은 시간은 유한한 0으로 전송하고 소집 경보를 울리지 않는다.</summary>
        Unlimited = 4,
        /// <summary>시간 만료 후 추격 중.</summary>
        Pursuit = 5,
    }

    /// <summary>런이 끝난 이유. 숫자로 전송하므로 값은 끝에만 추가한다.</summary>
    public enum RunEndReason : byte
    {
        None,
        /// <summary>마지막 날 다음 날 아침 쉬는 시간이 끝남(기한 초과) → 런 실패.</summary>
        Deadline,
        /// <summary>탈출로에서 전원 리타이어 → 런 실패.</summary>
        EscapeAllRetired,
        /// <summary>한 명 이상 탈출로 목적지 도착 → 엔딩.</summary>
        EscapeSucceeded,
        /// <summary>호스트가 대기실에서 현재 런을 포기함 → 런 실패(실패 엔딩 연출 뒤 다음 세대 1일차 아침, 기한 초과와 같은 경로).</summary>
        Abandoned,
        PerformanceQuotaMissed,
    }

    /// <summary>
    /// 모두가 같게 보는 런 상태 한 장. 호스트가 만들어 모두에게 보낸다(<see cref="CampaignRun"/>).
    /// 세션 범위(세대가 바뀌어도 유지)는 <see cref="Generation"/>, 나머지는 런 범위(세대 교체 때 초기화).
    /// </summary>
    public struct CampaignSnapshot
    {
        /// <summary>세대 번호(1부터). 런 실패마다 1 오른다.</summary>
        public int Generation;
        /// <summary>일차(1부터). 공연하는 날 수 다음 날은 아침 쉬는 시간만 있다.</summary>
        public int Day;
        public CampaignPhase Phase;
        public RestKind Rest;
        /// <summary>그날 지금(공연 중) 또는 다음(쉬는 시간) 공연 순번(0부터).</summary>
        public int PerformanceIndex;
        /// <summary>지금 또는 다음 공연 묘기 이름. 정해지지 않았으면 빈 문자열.</summary>
        public string TrickId;
        public RestTimerState Timer;
        /// <summary>쉬는 시간 남은 시간(초).</summary>
        public float TimeRemaining;
        /// <summary>이번 세대에서 제한 시간이 실제로 만료된 횟수.</summary>
        public int RestExpiryCount;
        /// <summary>이번 쉬는 시간에 소집 경보가 울렸는지.</summary>
        public bool AlarmRaised;
        /// <summary>마지막 탈출 기회(공연하는 날 수 다음 날 아침 쉬는 시간)인지.</summary>
        public bool IsFinalMorning;
        /// <summary>밤 정비 준비 완료 인원 / 필요 인원(접속 중 전원).</summary>
        public int ReadyCount;
        public int RequiredCount;
        /// <summary>직전 런이 끝난 이유. 세대 1 첫 런은 <see cref="RunEndReason.None"/>.</summary>
        public RunEndReason LastEnd;
        /// <summary>지금 또는 다음 공연의 난이도 단계(1~3). 공연이 정해지지 않았으면 0. 1일차는 1단계 고정(M2).</summary>
        public int Difficulty;
        /// <summary>
        /// 이번 런에서 인간 대포·트램펄린 배치 기물을 발견해 '인간 대포' 공연이 열렸는지(기물 기획: 시야에 들어오면 즉시 해금, 런 초기화 시 다시 필요).
        /// </summary>
        public bool CannonUnlocked;
        public int CompletedScheduleSlots;
        public int SurvivalDeadlineDay;
        public int SurvivalTeamSize;
        public long SurvivalGoal;
        public long SurvivalPointsAtStart;
        public long SurvivalCredit;

        public long SurvivalEarned(long teamTotal) => System.Math.Max(0, teamTotal - SurvivalPointsAtStart);
        // The paper schedule shows three days at a time; older slots keep their serialized bits.
        internal static int ScheduleSlotBit(int day, int slot) =>
            day >= 1 && day <= 3 && slot >= 0 && slot < 2 ? 1 << ((day - 1) * 2 + slot) : 0;
        public bool CompletedSlot(int day, int slot) => day >= 1 && slot is >= 0 and < 2
            && (day < Day || day == Day && (Phase == CampaignPhase.Night || Phase == CampaignPhase.Dawn
                || PerformanceIndex > slot && (Phase is CampaignPhase.Performance or CampaignPhase.RestTime)
                || (CompletedScheduleSlots & ScheduleSlotBit(day, slot)) != 0));

        public const string TightropeId = "Tightrope", HumanCannonId = "HumanCannon";

        /// <summary>그 공연을 지금 고를 수 있는지. 인간 대포만 발견이 필요하다.</summary>
        public bool IsTrickUnlocked(string trickId) => trickId != HumanCannonId || CannonUnlocked;

        /// <summary>실패 엔딩 연출을 거쳐 새 런을 시작하는 런 실패 이유(기한 초과·탈출로 전원 리타이어·런 포기).</summary>
        public static bool IsFailureEnd(RunEndReason reason)
            => reason is RunEndReason.Deadline or RunEndReason.EscapeAllRetired or RunEndReason.Abandoned or RunEndReason.PerformanceQuotaMissed;

        public bool IsFirstMorningAfterEnding => Generation > 1 && Day == 1 && Phase == CampaignPhase.RestTime
            && Rest == RestKind.Morning && (IsFailureEnd(LastEnd) || LastEnd == RunEndReason.EscapeSucceeded);

        public bool IsRunning => Phase != CampaignPhase.None;

        /// <summary>세대 교체 연출(세대 2부터의 도입) 중인지.</summary>
        public bool IsGenerationChangeIntro => Phase == CampaignPhase.Intro && Generation > 1;

        /// <summary>남은 시간만 다르면 같은 시간대로 본다.</summary>
        public bool SameStep(in CampaignSnapshot other) =>
            Generation == other.Generation && Day == other.Day && Phase == other.Phase && Rest == other.Rest
            && PerformanceIndex == other.PerformanceIndex && Timer == other.Timer && AlarmRaised == other.AlarmRaised
            && ReadyCount == other.ReadyCount && RequiredCount == other.RequiredCount && LastEnd == other.LastEnd
            && TrickId == other.TrickId && Difficulty == other.Difficulty && CannonUnlocked == other.CannonUnlocked
            && CompletedScheduleSlots == other.CompletedScheduleSlots && RestExpiryCount == other.RestExpiryCount
            && SurvivalDeadlineDay == other.SurvivalDeadlineDay && SurvivalTeamSize == other.SurvivalTeamSize
            && SurvivalGoal == other.SurvivalGoal && SurvivalPointsAtStart == other.SurvivalPointsAtStart
            && SurvivalCredit == other.SurvivalCredit;

        internal void Write(FastBufferWriter writer)
        {
            writer.WriteValueSafe(Generation);
            writer.WriteValueSafe(Day);
            writer.WriteValueSafe((byte)Phase);
            writer.WriteValueSafe((byte)Rest);
            writer.WriteValueSafe(PerformanceIndex);
            writer.WriteValueSafe(TrickId ?? "");
            writer.WriteValueSafe((byte)Timer);
            writer.WriteValueSafe(TimeRemaining);
            writer.WriteValueSafe(AlarmRaised);
            writer.WriteValueSafe(IsFinalMorning);
            writer.WriteValueSafe(ReadyCount);
            writer.WriteValueSafe(RequiredCount);
            writer.WriteValueSafe((byte)LastEnd);
            writer.WriteValueSafe((byte)Difficulty);
            writer.WriteValueSafe(CannonUnlocked);
            writer.WriteValueSafe(CompletedScheduleSlots);
            writer.WriteValueSafe(RestExpiryCount);
            writer.WriteValueSafe(SurvivalDeadlineDay);
            writer.WriteValueSafe(SurvivalTeamSize);
            writer.WriteValueSafe(SurvivalGoal);
            writer.WriteValueSafe(SurvivalPointsAtStart);
            writer.WriteValueSafe(SurvivalCredit);
        }

        internal static CampaignSnapshot Read(FastBufferReader reader)
        {
            var s = new CampaignSnapshot();
            reader.ReadValueSafe(out s.Generation);
            reader.ReadValueSafe(out s.Day);
            reader.ReadValueSafe(out byte phase);
            reader.ReadValueSafe(out byte rest);
            reader.ReadValueSafe(out s.PerformanceIndex);
            reader.ReadValueSafe(out s.TrickId);
            reader.ReadValueSafe(out byte timer);
            reader.ReadValueSafe(out s.TimeRemaining);
            reader.ReadValueSafe(out s.AlarmRaised);
            reader.ReadValueSafe(out s.IsFinalMorning);
            reader.ReadValueSafe(out s.ReadyCount);
            reader.ReadValueSafe(out s.RequiredCount);
            reader.ReadValueSafe(out byte lastEnd);
            reader.ReadValueSafe(out byte difficulty);
            reader.ReadValueSafe(out s.CannonUnlocked);
            reader.ReadValueSafe(out s.CompletedScheduleSlots);
            if (reader.TryBeginRead(sizeof(int))) reader.ReadValueSafe(out s.RestExpiryCount);
            if (reader.TryBeginRead(2 * sizeof(int) + 3 * sizeof(long)))
            {
                reader.ReadValueSafe(out s.SurvivalDeadlineDay);
                reader.ReadValueSafe(out s.SurvivalTeamSize);
                reader.ReadValueSafe(out s.SurvivalGoal);
                reader.ReadValueSafe(out s.SurvivalPointsAtStart);
                reader.ReadValueSafe(out s.SurvivalCredit);
            }
            s.Phase = (CampaignPhase)phase;
            s.Rest = (RestKind)rest;
            s.Timer = (RestTimerState)timer;
            s.LastEnd = (RunEndReason)lastEnd;
            s.Difficulty = difficulty;
            return s;
        }
    }
}
