using System;
using System.Collections.Generic;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public enum AnalyticsCompletedRecordAvailability
    {
        Available,
        Aborted,
        MissingParticipantMetadata,
        MissingStatistics,
        ContractRejected
    }

    // A sealed observation of one authoritative terminal event. Separate from
    // the victory-only Phase 11.1 record: an abort never invents an outcome.
    // Retains only immutable analytics contracts and scalar evidence.
    public sealed class AnalyticsFinalizedMatch
    {
        public AnalyticsEventTally EventTally { get; }
        public Guid MatchId { get; }
        public int Seed { get; }
        public long TerminalSequenceNumber { get; }
        public MatchStatus Status { get; }
        public bool IsCompleted => Status == MatchStatus.Completed;
        public bool IsAborted => Status == MatchStatus.Aborted;
        public int TotalTurns { get; }
        public int TotalRounds { get; }
        public string AbortReason { get; }
        public int? WinnerPlayerIndex { get; }
        public string VictoryReason { get; }
        public DateTimeOffset EndedAtUtc { get; }
        public DateTimeOffset ObservedEndedAtUtc { get; }
        public bool WasWallClockAdjusted => EndedAtUtc != ObservedEndedAtUtc;
        public TimeSpan? WallClockDuration => StartInfo == null
            ? (TimeSpan?)null : EndedAtUtc - StartInfo.StartedAtUtc;
        // Includes waiting/selection; NOT active gameplay time.
        public TimeSpan? ElapsedDuration { get; }
        public AnalyticsMatchStartInfo StartInfo { get; }
        public AnalyticsMatchMetadata Metadata { get; }
        public AnalyticsMatchOutcome Outcome { get; }
        public AnalyticsParticipantStatistics PlayerOneStatistics { get; }
        public AnalyticsParticipantStatistics PlayerTwoStatistics { get; }
        public AnalyticsCardStatisticsCollection CardStatistics { get; }
        public AnalyticsEffectStatisticsCollection EffectStatistics { get; }
        public IReadOnlyList<AnalyticsEffectAttributionStatistics> EffectAttributions { get; }
        public AnalyticsReactionStatisticsCollection ReactionStatistics { get; }
        public IReadOnlyList<AnalyticsReactionObservationStatistics> ReactionObservations { get; }
        public AnalyticsMatchRecord CompletedRecord { get; }
        public AnalyticsCompletedRecordAvailability RecordAvailability { get; }

        internal AnalyticsFinalizedMatch(Guid matchId, int seed, long terminalSequenceNumber,
            MatchStatus status, int turns, int rounds, string abortReason, int? winner,
            string victoryReason, DateTimeOffset endedAt, DateTimeOffset observedEndedAt,
            TimeSpan? elapsedDuration, AnalyticsMatchStartInfo startInfo,
            AnalyticsMatchMetadata metadata, AnalyticsMatchOutcome outcome,
            AnalyticsParticipantStatistics first, AnalyticsParticipantStatistics second,
            AnalyticsCardStatisticsCollection cards, AnalyticsEffectStatisticsCollection effects,
            IReadOnlyList<AnalyticsEffectAttributionStatistics> effectAttributions,
            AnalyticsReactionStatisticsCollection reactions,
            IReadOnlyList<AnalyticsReactionObservationStatistics> reactionObservations,
            AnalyticsMatchRecord completedRecord, AnalyticsCompletedRecordAvailability availability,
            AnalyticsEventTally eventTally = null)
        {
            EventTally = eventTally;
            MatchId = matchId;
            Seed = seed;
            TerminalSequenceNumber = terminalSequenceNumber;
            Status = status;
            TotalTurns = turns;
            TotalRounds = rounds;
            AbortReason = abortReason;
            WinnerPlayerIndex = winner;
            VictoryReason = victoryReason;
            EndedAtUtc = endedAt;
            ObservedEndedAtUtc = observedEndedAt;
            ElapsedDuration = elapsedDuration;
            StartInfo = startInfo;
            Metadata = metadata;
            Outcome = outcome;
            PlayerOneStatistics = first;
            PlayerTwoStatistics = second;
            CardStatistics = cards;
            EffectStatistics = effects;
            EffectAttributions = effectAttributions;
            ReactionStatistics = reactions;
            ReactionObservations = reactionObservations;
            CompletedRecord = completedRecord;
            RecordAvailability = availability;
        }
    }
}
