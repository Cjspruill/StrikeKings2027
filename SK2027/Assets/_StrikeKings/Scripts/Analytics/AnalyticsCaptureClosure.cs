using System;
using System.Collections.Generic;

namespace StrikeKings.Analytics
{
    // These are capture lifecycle classifications, not gameplay outcomes.
    public enum AnalyticsCaptureCloseReason
    {
        Completed,
        Aborted,
        Detached,
        RecorderDisposed,
        ControllerUnavailable,
        InterruptedEventStream,
        TerminalFinalizationUnavailable,
        ProcessingFault
    }

    // Immutable prefix or terminal observation. No match/controller references,
    // no invented participant balances, terminal events, defeat, or outcomes.
    public sealed class AnalyticsCaptureClosure
    {
        public AnalyticsEventTally EventTally { get; }
        public AnalyticsEventTimeline EventTimeline { get; }
        public Guid MatchId { get; }
        public int Seed { get; }
        public AnalyticsCaptureCloseReason Reason { get; }
        public long LastSequenceNumber { get; }
        public long AcceptedEventCount => LastSequenceNumber;
        public long LastFullyProcessedSequence { get; }
        public bool HasProcessingFault { get; }
        public int LastObservedTurn { get; }
        public int LastObservedRound { get; }
        public bool HasStarted { get; }
        public bool HasTerminalEvent { get; }
        public bool IsPartial => FinalizedMatch == null;
        public DateTimeOffset CaptureClosedAtUtc { get; }
        // Duration of observed session, not gameplay-only duration or a match
        // end time for interrupted prefixes. Null if no startup was observed.
        public TimeSpan? CapturedElapsedDuration { get; }
        // Only an opted-in, continuously observed terminal session supplies this.
        public TimeSpan? ActiveGameplayDuration { get; }
        public AnalyticsMatchStartInfo StartInfo { get; }
        public AnalyticsMatchMetadata Metadata { get; }
        public AnalyticsFinalizedMatch FinalizedMatch { get; }
        public AnalyticsParticipantStatistics PlayerOneStatistics { get; }
        public AnalyticsParticipantStatistics PlayerTwoStatistics { get; }
        public AnalyticsCardStatisticsCollection CardStatistics { get; }
        public AnalyticsEffectStatisticsCollection EffectStatistics { get; }
        public IReadOnlyList<AnalyticsEffectAttributionStatistics> EffectAttributions { get; }
        public AnalyticsReactionStatisticsCollection ReactionStatistics { get; }
        public IReadOnlyList<AnalyticsReactionObservationStatistics> ReactionObservations { get; }

        internal AnalyticsCaptureClosure(Guid matchId, int seed, AnalyticsCaptureCloseReason reason,
            long lastSequenceNumber, long lastFullyProcessedSequence, bool hasProcessingFault,
            int turn, int round, bool hasStarted, bool hasTerminalEvent,
            DateTimeOffset closedAtUtc, TimeSpan? elapsed, AnalyticsMatchStartInfo startInfo,
            AnalyticsMatchMetadata metadata, AnalyticsFinalizedMatch finalizedMatch,
            AnalyticsParticipantStatistics first, AnalyticsParticipantStatistics second,
            AnalyticsCardStatisticsCollection cards, AnalyticsEffectStatisticsCollection effects,
            IReadOnlyList<AnalyticsEffectAttributionStatistics> attributions,
            AnalyticsReactionStatisticsCollection reactions,
            IReadOnlyList<AnalyticsReactionObservationStatistics> observations, AnalyticsEventTally eventTally = null, AnalyticsEventTimeline timeline = null, TimeSpan? activeGameplayDuration = null)
        {
            EventTally = eventTally;
            EventTimeline = timeline;
            MatchId = matchId;
            Seed = seed;
            Reason = reason;
            LastSequenceNumber = lastSequenceNumber;
            LastFullyProcessedSequence = lastFullyProcessedSequence;
            HasProcessingFault = hasProcessingFault;
            LastObservedTurn = turn;
            LastObservedRound = round;
            HasStarted = hasStarted;
            HasTerminalEvent = hasTerminalEvent;
            CaptureClosedAtUtc = closedAtUtc;
            CapturedElapsedDuration = elapsed;
            if (activeGameplayDuration.HasValue && (finalizedMatch == null || !hasStarted ||
                !elapsed.HasValue || activeGameplayDuration.Value < TimeSpan.Zero ||
                activeGameplayDuration.Value > elapsed.Value))
                throw new ArgumentOutOfRangeException(nameof(activeGameplayDuration));
            ActiveGameplayDuration = activeGameplayDuration;
            StartInfo = startInfo;
            Metadata = metadata;
            FinalizedMatch = finalizedMatch;
            PlayerOneStatistics = first;
            PlayerTwoStatistics = second;
            CardStatistics = cards;
            EffectStatistics = effects;
            EffectAttributions = attributions;
            ReactionStatistics = reactions;
            ReactionObservations = observations;
        }
    }
}
