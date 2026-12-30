using System;
using System.Collections.Generic;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // Only the validated live stream calls this accumulator. Window IDs and
    // reaction selection IDs are independent, match-local identities.
    internal sealed class AnalyticsReactionAccumulator
    {
        private enum Disposition : byte { Pending, Claimed, Declined, TimedOut, Canceled }

        private sealed class Participant
        {
            internal int Observed, Classified, Claimed, Declined, TimedOut, Canceled;
            internal int Submitted, Resolved, LateDeclined, LateCanceled;
            internal int MultipleWindows, ExtraSubmitted, ExtraResolved, ClaimSamples;
            internal double ClaimMean;
            internal int SelectionSamples;
            internal double SelectionMean;
            internal int PreClaimDeclineSamples;
            internal double PreClaimDeclineMean;
            internal int PostClaimDeclineSamples;
            internal double PostClaimDeclineMean;
            internal int TimeoutSamples;
            internal double TimeoutMean;

            internal AnalyticsReactionStatistics Snapshot(int index) =>
                new AnalyticsReactionStatistics(index, Classified, Claimed, Declined,
                    TimedOut, Canceled, Submitted, Resolved);

            internal AnalyticsReactionObservationStatistics Observation(int index) =>
                new AnalyticsReactionObservationStatistics(Snapshot(index), Observed,
                    LateDeclined, LateCanceled, MultipleWindows, ExtraSubmitted,
                    ExtraResolved, ClaimSamples, ClaimSamples == 0 ? (double?)null : ClaimMean,
                    SelectionSamples, SelectionSamples == 0 ? (double?)null : SelectionMean,
                    PreClaimDeclineSamples, PreClaimDeclineSamples == 0 ? (double?)null : PreClaimDeclineMean,
                    PostClaimDeclineSamples, PostClaimDeclineSamples == 0 ? (double?)null : PostClaimDeclineMean,
                    TimeoutSamples, TimeoutSamples == 0 ? (double?)null : TimeoutMean);

            internal static void ObserveDuration(double? duration, ref int count, ref double mean)
            {
                if (!duration.HasValue || duration.Value < 0d || double.IsNaN(duration.Value) ||
                    double.IsInfinity(duration.Value) || count == int.MaxValue) return;
                count++;
                mean += (duration.Value - mean) / count;
            }

            internal void ObserveClaim(double? duration)
            {
                if (!duration.HasValue || duration.Value < 0d ||
                    double.IsNaN(duration.Value) || double.IsInfinity(duration.Value) ||
                    ClaimSamples == int.MaxValue)
                    return;
                ClaimSamples++;
                ClaimMean += (duration.Value - ClaimMean) / ClaimSamples;
            }
        }

        private sealed class WindowEvidence
        {
            internal int Source, Turn, Round;
            internal int? Target;
            internal string Type;
            internal long? AttackSequence, AttackIndex;
            internal Disposition Disposition;
            internal bool Closed;
            internal int Submitted, Resolved;
        }

        private sealed class SelectionEvidence
        {
            internal long WindowId;
            internal string Type, CardId;
            internal long? CardInstanceId;
            internal bool Resolved, Additional;
        }

        private readonly Participant[] participants = { new Participant(), new Participant() };
        private readonly Dictionary<long, WindowEvidence> windows =
            new Dictionary<long, WindowEvidence>();
        private readonly Dictionary<long, SelectionEvidence> selections =
            new Dictionary<long, SelectionEvidence>();
        private long lastSequence;
        private bool sealedStatistics;

        internal AnalyticsReactionStatisticsCollection CreateSnapshot() =>
            new AnalyticsReactionStatisticsCollection(new[]
            {
                participants[0].Snapshot(0), participants[1].Snapshot(1)
            });

        internal IReadOnlyList<AnalyticsReactionObservationStatistics> CreateObservationSnapshot() =>
            Array.AsReadOnly(new[]
            {
                participants[0].Observation(0), participants[1].Observation(1)
            });

        internal void Accumulate(GameplayEvent entry, double? claimSeconds = null, AnalyticsReactionTimingEvidence timing = default)
        {
            if (sealedStatistics || entry == null || entry.SequenceNumber <= lastSequence)
                return;
            lastSequence = entry.SequenceNumber;
            if (entry.EventType == GameplayEventType.MatchCompleted ||
                entry.EventType == GameplayEventType.MatchAborted)
            {
                // Terminal cleanup publishes real cancellations/resolutions
                // before sealing. Never invent a disposition for missing evidence.
                sealedStatistics = true;
                windows.Clear();
                selections.Clear();
                return;
            }

            if (!entry.SourcePlayerIndex.HasValue || entry.SourcePlayerIndex.Value < 0 ||
                entry.SourcePlayerIndex.Value > 1 ||
                (entry.TargetPlayerIndex.HasValue &&
                 (entry.TargetPlayerIndex.Value < 0 || entry.TargetPlayerIndex.Value > 1)))
                return;
            int seat = entry.SourcePlayerIndex.Value;
            Participant p = participants[seat];

            switch (entry.EventType)
            {
                case GameplayEventType.ReactionWindowOffered:
                case GameplayEventType.ReactionWindowClaimed:
                case GameplayEventType.ReactionWindowDeclined:
                case GameplayEventType.ReactionWindowTimedOut:
                case GameplayEventType.ReactionWindowCanceled:
                    if (entry.Payload is ReactionWindowGameplayEventPayload window)
                        RecordWindow(entry, p, seat, window, claimSeconds, timing);
                    break;
                case GameplayEventType.ReactionSubmitted:
                case GameplayEventType.ReactionResolved:
                    if (entry.Payload is ReactionGameplayEventPayload selection)
                        RecordSelection(entry, p, seat, selection, timing);
                    break;
            }
        }

        private static bool Matches(GameplayEvent entry, int seat, WindowEvidence w) =>
            w.Source == seat && w.Target == entry.TargetPlayerIndex &&
            w.Turn == entry.TurnNumber && w.Round == entry.RoundNumber;

        private void RecordWindow(GameplayEvent entry, Participant p, int seat,
            ReactionWindowGameplayEventPayload payload, double? claimSeconds, AnalyticsReactionTimingEvidence timing)
        {
            long id = payload.ReactionWindowId;
            if (id <= 0 || string.IsNullOrWhiteSpace(payload.WindowType))
                return;

            if (entry.EventType == GameplayEventType.ReactionWindowOffered)
            {
                if (windows.ContainsKey(id) || p.Observed == int.MaxValue)
                    return;
                windows.Add(id, new WindowEvidence
                {
                    Source = seat, Target = entry.TargetPlayerIndex,
                    Turn = entry.TurnNumber, Round = entry.RoundNumber,
                    Type = payload.WindowType, AttackSequence = payload.AttackSequenceId,
                    AttackIndex = payload.AttackIndex
                });
                p.Observed++;
                return;
            }

            if (!windows.TryGetValue(id, out WindowEvidence w) || w.Closed ||
                !Matches(entry, seat, w) ||
                !StringComparer.Ordinal.Equals(w.Type, payload.WindowType) ||
                w.AttackSequence != payload.AttackSequenceId || w.AttackIndex != payload.AttackIndex)
                return;

            if (w.Disposition == Disposition.Pending)
            {
                // Exactly one first disposition per offered window (schema
                // denominator excludes unresolved offers until classified).
                switch (entry.EventType)
                {
                    case GameplayEventType.ReactionWindowClaimed:
                        w.Disposition = Disposition.Claimed;
                        p.Claimed++;
                        p.ObserveClaim(claimSeconds);
                        break;
                    case GameplayEventType.ReactionWindowDeclined:
                        w.Disposition = Disposition.Declined;
                        p.Declined++;
                        Participant.ObserveDuration(timing.PreClaimDeclineElapsedSeconds, ref p.PreClaimDeclineSamples, ref p.PreClaimDeclineMean);
                        w.Closed = true;
                        break;
                    case GameplayEventType.ReactionWindowTimedOut:
                        w.Disposition = Disposition.TimedOut;
                        p.TimedOut++;
                        Participant.ObserveDuration(timing.TimeoutElapsedSeconds, ref p.TimeoutSamples, ref p.TimeoutMean);
                        w.Closed = true;
                        break;
                    case GameplayEventType.ReactionWindowCanceled:
                        w.Disposition = Disposition.Canceled;
                        p.Canceled++;
                        w.Closed = true;
                        break;
                    default: return;
                }
                p.Classified++;
            }
            else if (w.Disposition == Disposition.Claimed)
            {
                // A claimed window can later be declined/canceled, including
                // after Greg's first selection. Keep the first disposition
                // (claim rate) and record the later closure separately.
                if (entry.EventType == GameplayEventType.ReactionWindowDeclined)
                {
                    p.LateDeclined++;
                    Participant.ObserveDuration(timing.PostClaimDeclineElapsedSeconds, ref p.PostClaimDeclineSamples, ref p.PostClaimDeclineMean);
                    w.Closed = true;
                }
                else if (entry.EventType == GameplayEventType.ReactionWindowCanceled)
                {
                    p.LateCanceled++;
                    w.Closed = true;
                }
            }
        }

        private void RecordSelection(GameplayEvent entry, Participant p, int seat,
            ReactionGameplayEventPayload payload, AnalyticsReactionTimingEvidence timing)
        {
            long windowId = payload.ReactionWindowId;
            long selectionId = payload.ReactionId;
            if (selectionId <= 0 || !windows.TryGetValue(windowId, out WindowEvidence w) ||
                w.Disposition != Disposition.Claimed || !Matches(entry, seat, w) ||
                string.IsNullOrWhiteSpace(payload.ReactionType))
                return;

            string card = payload.HasCard ? payload.CardId : null;
            long? instance = payload.HasCard ? (long?)payload.CardInstanceId : null;
            if (payload.HasCard &&
                (string.IsNullOrWhiteSpace(card) || !instance.HasValue || instance.Value <= 0))
                return;

            if (entry.EventType == GameplayEventType.ReactionSubmitted)
            {
                if (w.Closed || selections.ContainsKey(selectionId) || w.Submitted != w.Resolved)
                    return;
                bool additional = w.Submitted > 0;
                selections.Add(selectionId, new SelectionEvidence
                {
                    WindowId = windowId, Type = payload.ReactionType, CardId = card,
                    CardInstanceId = instance, Additional = additional
                });
                p.Submitted = Increment(p.Submitted);
                Participant.ObserveDuration(timing.SelectionElapsedSeconds, ref p.SelectionSamples, ref p.SelectionMean);
                if (additional)
                {
                    if (w.Submitted == 1) p.MultipleWindows = Increment(p.MultipleWindows);
                    p.ExtraSubmitted = Increment(p.ExtraSubmitted);
                }
                w.Submitted = Increment(w.Submitted);
            }
            else if (selections.TryGetValue(selectionId, out SelectionEvidence s) &&
                !s.Resolved && s.WindowId == windowId &&
                StringComparer.Ordinal.Equals(s.Type, payload.ReactionType) &&
                StringComparer.Ordinal.Equals(s.CardId, card) && s.CardInstanceId == instance)
            {
                // Finalization evidence may be delivered as part of terminal
                // cleanup. It is not proof that the selected effect succeeded.
                s.Resolved = true;
                w.Resolved = Increment(w.Resolved);
                p.Resolved = Increment(p.Resolved);
                if (s.Additional) p.ExtraResolved = Increment(p.ExtraResolved);
            }
        }

        private static int Increment(int value) => value == int.MaxValue ? value : value + 1;
    }
}
