using System;
using System.Collections.Generic;

namespace CurtainCall.Results
{
    public enum PerformanceFailure : byte { None, TrickFailed, InsufficientSurvivors }

    /// <summary>세션·세대·일차·순번이 공연의 동일성이다. 다시 시작해도 같은 지급 ID를 쓴다.</summary>
    public sealed class PerformanceIdentity
    {
        public string SessionId { get; }
        public int Generation { get; }
        public int Day { get; }
        public int Index { get; }
        public string TrickId { get; }
        public string Id => $"{SessionId}:{Generation}:{Day}:{Index}";

        public PerformanceIdentity(string sessionId, int generation, int day, int index, string trickId)
        {
            if (!Guid.TryParseExact(sessionId, "N", out _) || generation < 1 || day < 1 || index < 0
                || string.IsNullOrWhiteSpace(trickId) || trickId.Length > 100)
                throw new ArgumentException("공연 식별자가 올바르지 않습니다.");
            SessionId = sessionId;
            Generation = generation;
            Day = day;
            Index = index;
            TrickId = trickId;
        }
    }

    public sealed class PerformanceParticipantResult
    {
        public string ParticipantId { get; }
        public ulong ClientId { get; }
        public int Slot { get; }
        public int StartingLostCount { get; }
        public int EndingLostCount { get; }
        public bool Dead { get; }
        public bool Connected { get; }
        public bool Eligible => Connected && !Dead;
        public string Judgement { get; }
        /// <summary>확정 호응도(0~단계 상한). 사망자는 사망 전 값, 이탈자는 0.</summary>
        public long Segment { get; }
        /// <summary>이 단원에게 정산된 최종 지급량.</summary>
        public long Settlement { get; }
        public bool UsesPerformancePoints { get; }
        public long RestorationDeduction { get; }
        public long AllowanceTopUp { get; }
        public long EarnedScore => CheerPayout(Segment, Dead, Connected, UsesPerformancePoints);
        /// <summary>완주 인정자(실제 도착 또는 종료 시 진행률 기준 충족)의 보너스. <see cref="Settlement"/>에 포함되어 있다.</summary>
        public long CompletionBonus { get; }
        public bool Arrived => CompletionBonus > 0;
        public double? MaximumDistance { get; }
        /// <summary>정산 직전의 마지막 위치. 사망자는 사망 직전 마지막으로 관찰한 위치다.</summary>
        public double? FinalDistance { get; }

        /// <summary>호응 보상 지급액. 완주 보너스를 뺀 값이다.</summary>
        public static long CheerPayout(long segment, bool dead, bool connected, bool points = false)
        {
            if (!connected) return 0;
            if (points) return dead ? segment / 2 : segment;
            return dead ? segment : checked(segment * 2);
        }

        public PerformanceParticipantResult(string participantId, ulong clientId, int slot, int startingLostCount,
            int endingLostCount, bool dead, bool connected, string judgement, long segment, long settlement,
            double? maximumDistance = null, long completionBonus = 0, double? finalDistance = null,
            bool usesPerformancePoints = false, long restorationDeduction = 0, long allowanceTopUp = 0)
        {
            long gross = checked(CheerPayout(segment, dead, connected, usesPerformancePoints) + completionBonus);
            if (string.IsNullOrWhiteSpace(participantId) || participantId.Length > 100 || slot < -1 || slot > 63
                || startingLostCount < 0 || startingLostCount > 4 || endingLostCount < 0 || endingLostCount > 4
                || string.IsNullOrWhiteSpace(judgement) || judgement.Length > 100 || segment < 0 || settlement < 0 || completionBonus < 0
                || (!connected && segment != 0) || ((!connected || dead) && completionBonus != 0)
                || restorationDeduction < 0 || restorationDeduction > gross || allowanceTopUp < 0
                || ((!usesPerformancePoints || !connected) && (restorationDeduction != 0 || allowanceTopUp != 0))
                || settlement != checked(gross - restorationDeduction + allowanceTopUp))
                throw new ArgumentException("참가자 결과가 올바르지 않습니다.");
            if (maximumDistance.HasValue && (!double.IsFinite(maximumDistance.Value) || maximumDistance.Value < 0))
                throw new ArgumentException("Invalid maximum distance.");
            if (finalDistance.HasValue && (!double.IsFinite(finalDistance.Value) || finalDistance.Value < 0))
                throw new ArgumentException("Invalid final distance.");
            MaximumDistance = maximumDistance;
            FinalDistance = finalDistance;
            ParticipantId = participantId;
            ClientId = clientId;
            Slot = slot;
            StartingLostCount = startingLostCount;
            EndingLostCount = endingLostCount;
            Dead = dead;
            Connected = connected;
            Judgement = judgement;
            Segment = segment;
            Settlement = settlement;
            CompletionBonus = completionBonus;
            UsesPerformancePoints = usesPerformancePoints;
            RestorationDeduction = restorationDeduction;
            AllowanceTopUp = allowanceTopUp;
        }
    }

    /// <summary>
    /// 부활·시간대 전환 전에 확정한다. NetworkPlayer나 가변 명부를 노출하지 않는다.
    /// 실패(전원 사망)도 사망 전 호응 보상을 지급한다. 기본 자금·전원 생존 보너스는 2026-10-28 결정으로 없앴다.
    /// </summary>
    public sealed class PerformanceResult
    {
        public PerformanceIdentity Performance { get; }
        public bool Succeeded => Failure == PerformanceFailure.None;
        public PerformanceFailure Failure { get; }
        public string EndReason { get; }
        public long Income { get; }
        /// <summary>호응 보상 합계(생존 호응×2 + 사망 호응).</summary>
        public long CheerReward { get; }
        /// <summary>완주 인정자 보너스 합계.</summary>
        public long CompletionReward { get; }
        public bool UsesPerformancePoints { get; }
        public long RestorationDeduction { get; }
        public long AllowanceTopUp { get; }
        public double? ElapsedSeconds { get; }
        public double? CourseLength { get; }
        public IReadOnlyList<PerformanceParticipantResult> Participants { get; }
        public IReadOnlyList<PerformanceParticipantResult> Deaths { get; }

        public PerformanceResult(PerformanceIdentity performance, PerformanceFailure failure, string endReason,
            IReadOnlyList<PerformanceParticipantResult> participants, double? elapsedSeconds = null, double? courseLength = null)
        {
            if (performance == null || failure > PerformanceFailure.InsufficientSurvivors
                || string.IsNullOrWhiteSpace(endReason) || endReason.Length > 100
                || participants == null || participants.Count > 64)
                throw new ArgumentException("공연 결과가 올바르지 않습니다.");
            if ((elapsedSeconds.HasValue && (!double.IsFinite(elapsedSeconds.Value) || elapsedSeconds.Value < 0))
                || (courseLength.HasValue && (!double.IsFinite(courseLength.Value) || courseLength.Value <= 0)))
                throw new ArgumentException("Invalid performance record.");
            ElapsedSeconds = elapsedSeconds;
            CourseLength = courseLength;
            var copy = new PerformanceParticipantResult[participants.Count];
            var deaths = new List<PerformanceParticipantResult>();
            var keys = new HashSet<string>();
            long cheer = 0, completion = 0, restoration = 0, allowance = 0, income = 0;
            UsesPerformancePoints = participants.Count > 0 && participants[0]?.UsesPerformancePoints == true;
            for (int i = 0; i < copy.Length; i++)
            {
                var person = participants[i];
                if (person == null || person.UsesPerformancePoints != UsesPerformancePoints || !keys.Add(person.ParticipantId))
                    throw new ArgumentException("공연 정산이 올바르지 않습니다.");
                copy[i] = person;
                completion = checked(completion + person.CompletionBonus);
                cheer = checked(cheer + person.EarnedScore);
                restoration = checked(restoration + person.RestorationDeduction);
                allowance = checked(allowance + person.AllowanceTopUp);
                income = checked(income + person.Settlement);
                if (person.Dead) deaths.Add(person);
            }
            Performance = performance;
            Failure = failure;
            EndReason = endReason;
            CheerReward = cheer;
            CompletionReward = completion;
            RestorationDeduction = restoration;
            AllowanceTopUp = allowance;
            Income = income;
            Participants = Array.AsReadOnly(copy);
            Deaths = deaths.AsReadOnly();
        }
    }
}
