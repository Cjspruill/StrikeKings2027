using System;
using System.Diagnostics;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    public sealed partial class AnalyticsRecorder
    {
        private long? elapsedOrigin;
        private long? elapsedTerminalTimestamp;

        // A stable reference for the remainder of the recorder's lifetime,
        // including after detachment or either object's disposal.
        public AnalyticsFinalizedMatch FinalizedMatch { get; private set; }
        public bool HasFinalizedMatch => FinalizedMatch != null;
        public AnalyticsMatchRecord CompletedRecord => FinalizedMatch?.CompletedRecord;

        private void CaptureElapsedTimeOrigin()
        {
            if (StartInfo != null && !elapsedOrigin.HasValue)
            {
                elapsedOrigin = Stopwatch.GetTimestamp();
                activeTime?.Start(elapsedOrigin.Value);
            }
        }

        private void FinalizeCommittedMatch(MatchController controller, GameplayEvent entry)
        {
            if (FinalizedMatch != null || !HasTerminalEvent ||
                (entry.EventType != GameplayEventType.MatchCompleted &&
                 entry.EventType != GameplayEventType.MatchAborted) ||
                entry.MatchId != controller.MatchId ||
                entry.TurnNumber != controller.TurnNumber || entry.RoundNumber != controller.RoundNumber)
                return;

            bool completed = entry.EventType == GameplayEventType.MatchCompleted;
            string abortReason = null;
            string victoryReason = null;
            int? winnerIndex = null;
            if (completed)
            {
                if (entry.Payload is not MatchCompletedGameplayEventPayload payload ||
                    controller.Status != MatchStatus.Completed || StartInfo == null ||
                    payload.WinnerPlayerIndex < 0 || payload.WinnerPlayerIndex > 1 ||
                    payload.LoserPlayerIndex != 1 - payload.WinnerPlayerIndex ||
                    entry.SourcePlayerIndex != payload.WinnerPlayerIndex ||
                    entry.TargetPlayerIndex != payload.LoserPlayerIndex ||
                    payload.TotalTurns != entry.TurnNumber || payload.TotalRounds != entry.RoundNumber ||
                    controller.VictoryReason == VictoryReason.None ||
                    payload.VictoryReason != controller.VictoryReason.ToString() ||
                    !ReferenceEquals(controller.Winner, payload.WinnerPlayerIndex == 0
                        ? controller.PlayerOne : controller.PlayerTwo))
                    return;
                winnerIndex = payload.WinnerPlayerIndex;
                victoryReason = payload.VictoryReason;
            }
            else
            {
                if (entry.Payload is not MatchAbortedGameplayEventPayload payload ||
                    controller.Status != MatchStatus.Aborted || controller.Winner != null ||
                    controller.VictoryReason != VictoryReason.None ||
                    entry.SourcePlayerIndex.HasValue || entry.TargetPlayerIndex.HasValue ||
                    string.IsNullOrWhiteSpace(payload.AbortReason))
                    return;
                abortReason = payload.AbortReason;
            }

            // Observation only; no timers or RNG in the gameplay engine are touched.
            // Keep both time readings if the system clock moved backwards.
            DateTimeOffset observedEnd = DateTimeOffset.UtcNow;
            DateTimeOffset end = StartInfo != null && observedEnd < StartInfo.StartedAtUtc
                ? StartInfo.StartedAtUtc : observedEnd;
            TimeSpan? elapsed = null;
            if (elapsedOrigin.HasValue)
            {
                elapsedTerminalTimestamp = Stopwatch.GetTimestamp();
                double seconds = Math.Max(0d, ((double)elapsedTerminalTimestamp.Value -
                    elapsedOrigin.Value) / Stopwatch.Frequency);
                elapsed = TimeSpan.FromSeconds(seconds);
            }

            // Called AFTER all accumulators process the terminal event and
            // final resource reconciliation. Capture each collection once.
            var first = PlayerOneStatistics;
            var second = PlayerTwoStatistics;
            var cards = CardStatistics;
            var effects = EffectStatistics;
            var attributions = EffectAttributions;
            var reactions = ReactionStatistics;
            var observations = ReactionObservations;
            AnalyticsMatchOutcome outcome = null;
            AnalyticsMatchRecord record = null;
            var availability = AnalyticsCompletedRecordAvailability.Aborted;
            if (completed)
            {
                // The legacy contract is victory-only. If it rejects data,
                // preserve terminal evidence but never publish an invalid record.
                try
                {
                    outcome = new AnalyticsMatchOutcome(winnerIndex.Value, victoryReason,
                        entry.TurnNumber, entry.RoundNumber, end);
                    if (Metadata == null)
                        availability = AnalyticsCompletedRecordAvailability.MissingParticipantMetadata;
                    else if (first == null || second == null || cards == null || effects == null || reactions == null)
                        availability = AnalyticsCompletedRecordAvailability.MissingStatistics;
                    else
                    {
                        record = new AnalyticsMatchRecord(entry.MatchId, StartInfo.Seed,
                            Metadata, outcome, first, second, cards, effects, reactions);
                        availability = AnalyticsCompletedRecordAvailability.Available;
                    }
                }
                catch (ArgumentException)
                {
                    availability = AnalyticsCompletedRecordAvailability.ContractRejected;
                }
                catch (InvalidOperationException)
                {
                    availability = AnalyticsCompletedRecordAvailability.ContractRejected;
                }
            }

            // Atomic publication after construction; the validated event cursor
            // makes retry/duplicate terminal notifications non-authoritative.
            FinalizedMatch = new AnalyticsFinalizedMatch(entry.MatchId,
                StartInfo != null ? StartInfo.Seed : controller.Settings.Seed,
                entry.SequenceNumber, controller.Status, entry.TurnNumber, entry.RoundNumber,
                abortReason, winnerIndex, victoryReason, end, observedEnd, elapsed,
                StartInfo, Metadata, outcome, first, second, cards, effects, attributions,
                reactions, observations, record, availability, EventTally);
        }
    }
}
