using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // A bounded, post-match diagnostic prefix. These are copied scalar
    // observations, not commands to replay or references to gameplay objects.
    [DataContract]
    public sealed class AnalyticsObservedEvent
    {
        [DataMember(IsRequired = true)] public long SequenceNumber { get; private set; }
        [DataMember(IsRequired = true)] public string EventType { get; private set; }
        [DataMember(IsRequired = true)] public int TurnNumber { get; private set; }
        [DataMember(IsRequired = true)] public int RoundNumber { get; private set; }
        [DataMember(IsRequired = true)] public int? SourcePlayerIndex { get; private set; }
        [DataMember(IsRequired = true)] public int? TargetPlayerIndex { get; private set; }
        [DataMember(EmitDefaultValue = false)] public string PlayedCardId { get; private set; }
        [DataMember(EmitDefaultValue = false)] public long? PlayedCardInstance { get; private set; }
        [DataMember(EmitDefaultValue = false)] public long? AttackSequenceId { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? AttackIndex { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? EffectiveAccuracy { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? DiceRoll { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? EnergySpent { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? ResolvedDamage { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? ActualDurabilityLost { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? PreviousValue { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? CurrentValue { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? CommittedAttackCount { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? ResolvedAttackCount { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? CanceledAttackCount { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? CardsRecycled { get; private set; }
        [DataMember(EmitDefaultValue = false)] public long? ReactionWindowId { get; private set; }
        [DataMember(EmitDefaultValue = false)] public long? ReactionId { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double? ClaimElapsedSeconds { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double? SelectionElapsedSeconds { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double? PreClaimDeclineElapsedSeconds { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double? PostClaimDeclineElapsedSeconds { get; private set; }
        [DataMember(EmitDefaultValue = false)] public double? TimeoutElapsedSeconds { get; private set; }
        [DataMember(EmitDefaultValue = false)] public string WindowType { get; private set; }
        [DataMember(EmitDefaultValue = false)] public string ReactionType { get; private set; }
        [DataMember(EmitDefaultValue = false)] public string EffectId { get; private set; }
        [DataMember(EmitDefaultValue = false)] public long? EffectInstanceId { get; private set; }
        [DataMember(EmitDefaultValue = false)] public string AbilityId { get; private set; }
        [DataMember(EmitDefaultValue = false)] public long? AttemptId { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? FirstDiceRoll { get; private set; }
        [DataMember(EmitDefaultValue = false)] public int? SecondDiceRoll { get; private set; }
        [DataMember(EmitDefaultValue = false)] public bool? DiceMatch { get; private set; }
        [DataMember(EmitDefaultValue = false)] public string PreviousPhase { get; private set; }
        [DataMember(EmitDefaultValue = false)] public string CurrentPhase { get; private set; }

        internal static AnalyticsObservedEvent From(GameplayEvent entry)
        {
            var row = new AnalyticsObservedEvent
            {
                SequenceNumber = entry.SequenceNumber, EventType = entry.EventType.ToString(),
                TurnNumber = entry.TurnNumber, RoundNumber = entry.RoundNumber,
                SourcePlayerIndex = entry.SourcePlayerIndex, TargetPlayerIndex = entry.TargetPlayerIndex
            };
            switch (entry.Payload)
            {
                case CardGameplayEventPayload card:
                    // No concealed draw, retrieval or discard identity is copied.
                    if (entry.EventType == GameplayEventType.CardPlayed || entry.EventType == GameplayEventType.CardResolved)
                    { row.PlayedCardId = card.CardId; row.PlayedCardInstance = card.CardInstanceId; }
                    break;
                case AttackGameplayEventPayload attack:
                    row.AttackSequenceId = attack.AttackSequenceId; row.AttackIndex = attack.AttackIndex;
                    row.EffectiveAccuracy = attack.EffectiveAccuracy; row.DiceRoll = attack.DiceRoll;
                    row.EnergySpent = attack.EnergySpent;
                    if (entry.EventType != GameplayEventType.AttackCanceled)
                    { row.PlayedCardId = attack.CardId; row.PlayedCardInstance = attack.CardInstanceId; }
                    break;
                case AttackSequenceGameplayEventPayload chain:
                    row.AttackSequenceId = chain.AttackSequenceId;
                    row.CommittedAttackCount = chain.CommittedAttackCount;
                    row.ResolvedAttackCount = chain.ResolvedAttackCount;
                    row.CanceledAttackCount = chain.CanceledAttackCount;
                    break;
                case DamageGameplayEventPayload damage:
                    row.AttackSequenceId = damage.AttackSequenceId; row.AttackIndex = damage.AttackIndex;
                    row.ResolvedDamage = damage.ResolvedDamage; row.ActualDurabilityLost = damage.ActualDurabilityLost;
                    row.PlayedCardId = damage.CardId; row.PlayedCardInstance = damage.CardInstanceId;
                    break;
                case ResourceGameplayEventPayload resource:
                    row.PreviousValue = resource.PreviousValue; row.CurrentValue = resource.CurrentValue;
                    break;
                case DeckRefreshGameplayEventPayload refresh:
                    row.CardsRecycled = refresh.CardsRecycled; row.EnergySpent = refresh.EnergySpent;
                    row.ActualDurabilityLost = refresh.DurabilityLost;
                    break;
                case EffectGameplayEventPayload effect:
                    row.EffectId = effect.EffectId; row.EffectInstanceId = effect.EffectInstanceId;
                    break;
                case ReactionWindowGameplayEventPayload window:
                    row.ReactionWindowId = window.ReactionWindowId; row.WindowType = window.WindowType;
                    row.AttackSequenceId = window.AttackSequenceId; row.AttackIndex = window.AttackIndex;
                    break;
                case ReactionGameplayEventPayload reaction:
                    row.ReactionWindowId = reaction.ReactionWindowId; row.ReactionId = reaction.ReactionId;
                    row.ReactionType = reaction.ReactionType;
                    break;
                case FighterAbilityGameplayEventPayload ability:
                    // Fighter source-card identity may refer to a concealed retrieval.
                    row.AbilityId = ability.AbilityId;
                    break;
                case NowOrNeverGameplayEventPayload attempt:
                    row.AttemptId = attempt.AttemptId; row.EnergySpent = attempt.EnergySpent;
                    row.FirstDiceRoll = attempt.FirstDiceRoll; row.SecondDiceRoll = attempt.SecondDiceRoll;
                    row.DiceMatch = attempt.DiceMatch;
                    break;
                case PhaseChangedGameplayEventPayload phase:
                    row.PreviousPhase = phase.PreviousPhase; row.CurrentPhase = phase.CurrentPhase;
                    break;
            }
            return row;
        }

        private bool sealedRow;
        internal void Seal() => sealedRow = true;

        internal void ObserveClaimElapsed(double? elapsed)
        {
            // Only the recorder calls this before publishing the sealed timeline.
            if (!sealedRow) ClaimElapsedSeconds = elapsed;
        }

        internal void ObserveReactionTiming(AnalyticsReactionTimingEvidence timing)
        {
            if (sealedRow) return;
            SelectionElapsedSeconds = timing.SelectionElapsedSeconds;
            PreClaimDeclineElapsedSeconds = timing.PreClaimDeclineElapsedSeconds;
            PostClaimDeclineElapsedSeconds = timing.PostClaimDeclineElapsedSeconds;
            TimeoutElapsedSeconds = timing.TimeoutElapsedSeconds;
        }

        private static bool ValidDuration(double? seconds, bool expected) =>
            !seconds.HasValue || (expected && seconds.Value >= 0 && !double.IsNaN(seconds.Value) &&
                !double.IsInfinity(seconds.Value));

        internal GameplayEventType Validate(long expectedSequence)
        {
            var type = AnalyticsStorageWire.ReadEnum<GameplayEventType>(EventType);
            AnalyticsStorageWire.Require(SequenceNumber == expectedSequence && TurnNumber >= 0 && RoundNumber >= 0 &&
                ValidSeat(SourcePlayerIndex) && ValidSeat(TargetPlayerIndex), "Invalid timeline row.");
            bool played = type == GameplayEventType.CardPlayed || type == GameplayEventType.CardResolved ||
                type == GameplayEventType.AttackAttempted || type == GameplayEventType.AttackLanded ||
                type == GameplayEventType.AttackMissed || type == GameplayEventType.DamageApplied;
            AnalyticsStorageWire.Require(played ? !string.IsNullOrWhiteSpace(PlayedCardId) && PlayedCardInstance > 0 :
                PlayedCardId == null && !PlayedCardInstance.HasValue, "Invalid or concealed timeline card identity.");
            AnalyticsStorageWire.Require(!ClaimElapsedSeconds.HasValue || (type == GameplayEventType.ReactionWindowClaimed &&
                ClaimElapsedSeconds.Value >= 0d && !double.IsInfinity(ClaimElapsedSeconds.Value) && !double.IsNaN(ClaimElapsedSeconds.Value)),
                "Invalid timeline claim timing.");
            AnalyticsStorageWire.Require(
                ValidDuration(SelectionElapsedSeconds, type == GameplayEventType.ReactionSubmitted) &&
                ValidDuration(PreClaimDeclineElapsedSeconds, type == GameplayEventType.ReactionWindowDeclined) &&
                ValidDuration(PostClaimDeclineElapsedSeconds, type == GameplayEventType.ReactionWindowDeclined) &&
                !(PreClaimDeclineElapsedSeconds.HasValue && PostClaimDeclineElapsedSeconds.HasValue) &&
                ValidDuration(TimeoutElapsedSeconds, type == GameplayEventType.ReactionWindowTimedOut),
                "Invalid timeline supplemental reaction timing.");
            return type;
        }

        private static bool ValidSeat(int? seat) => !seat.HasValue || seat.Value == 0 || seat.Value == 1;
    }

    public sealed class AnalyticsEventTimeline
    {
        public const int CurrentTimelineVersion = 1;
        public const int MaximumRows = 4096;
        public long AcceptedEventCount { get; }
        public bool IsTruncated => Events.Count != AcceptedEventCount;
        public IReadOnlyList<AnalyticsObservedEvent> Events { get; }

        internal AnalyticsEventTimeline(long count, IEnumerable<AnalyticsObservedEvent> events)
        {
            AcceptedEventCount = count;
            var rows = events.ToArray();
            foreach (var row in rows) row.Seal();
            Events = Array.AsReadOnly(rows);
        }

        [DataContract]
        internal sealed class Wire
        {
            [DataMember(IsRequired = true)] public int TimelineVersion;
            [DataMember(IsRequired = true)] public long AcceptedEventCount;
            [DataMember(IsRequired = true)] public bool IsTruncated;
            [DataMember(IsRequired = true)] public AnalyticsObservedEvent[] Events;

            internal AnalyticsEventTimeline ToContract(long expectedCount, bool started, bool terminal, AnalyticsEventTally tally)
            {
                AnalyticsStorageWire.Require(TimelineVersion == CurrentTimelineVersion &&
                    AcceptedEventCount == expectedCount && Events != null && Events.Length <= MaximumRows &&
                    Events.LongLength <= expectedCount && IsTruncated == (Events.LongLength != expectedCount),
                    "Invalid timeline extent.");
                var counts = new Dictionary<(GameplayEventType, int?), long>();
                for (int i = 0; i < Events.Length; i++)
                {
                    var row = Events[i];
                    AnalyticsStorageWire.Require(row != null, "Null timeline row.");
                    var type = row.Validate(i + 1L);
                    bool isTerminal = type == GameplayEventType.MatchCompleted || type == GameplayEventType.MatchAborted;
                    AnalyticsStorageWire.Require((type == GameplayEventType.MatchStarted) == (i == 0 && started) &&
                        (!isTerminal || (terminal && i + 1L == expectedCount)), "Inconsistent timeline lifecycle.");
                    var key = (type, row.SourcePlayerIndex);
                    counts.TryGetValue(key, out long previous);
                    counts[key] = previous + 1;
                }
                if (!IsTruncated && terminal)
                    AnalyticsStorageWire.Require(Events.Length > 0 &&
                        (Events[Events.Length - 1].EventType == GameplayEventType.MatchCompleted.ToString() ||
                         Events[Events.Length - 1].EventType == GameplayEventType.MatchAborted.ToString()), "Timeline lacks terminal event.");
                if (tally != null)
                {
                    foreach (var pair in counts)
                        AnalyticsStorageWire.Require(pair.Value <= tally.GetSourceCount(pair.Key.Item1, pair.Key.Item2),
                            "Timeline exceeds event tally.");
                    if (!IsTruncated && tally.TotalEvents == expectedCount)
                        AnalyticsStorageWire.Require(counts.Values.Sum() == tally.TotalEvents, "Timeline/tally mismatch.");
                }
                return new AnalyticsEventTimeline(AcceptedEventCount, Events);
            }
        }

        internal Wire ToWire() => new Wire { TimelineVersion = CurrentTimelineVersion,
            AcceptedEventCount = AcceptedEventCount, IsTruncated = IsTruncated, Events = Events.ToArray() };
    }
}
