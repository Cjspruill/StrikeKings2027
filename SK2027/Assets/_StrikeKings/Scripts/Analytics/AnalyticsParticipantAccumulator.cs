using System;
using System.Collections.Generic;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // PS01-PS13. Only the recorder's validated, ordered live stream calls
    // Accumulate. No game state, card identities, RNG or raw events retained.
    internal sealed class AnalyticsParticipantAccumulator
    {
        private sealed class Participant
        {
            internal int Durability;
            internal int Energy;
            internal int Landed;
            internal int Missed;
            internal int DamageDealt;
            internal int DamageReceived;
            internal int EnergyGained;
            internal int EnergySpent;
            internal int CardsDrawn;
            internal int CardsDiscarded;
            internal int DeckRefreshes;
        }

        private enum Outcome : byte { None, Landed, Missed, Canceled }

        private sealed class AttackEvidence
        {
            internal Outcome Outcome;
            internal bool DamageRecorded;
            internal string CardId;
            internal long CardInstanceId;
        }

        private readonly Participant[] participants;
        // Sequence IDs may be local to a turn or player. Include the entire
        // attempt identity, not a card ID (cards can be reused after refresh).
        private readonly Dictionary<(int turn, int round, int source, int target,
            long sequence, int index), AttackEvidence> attacks =
            new Dictionary<(int, int, int, int, long, int), AttackEvidence>();

        private readonly Dictionary<(int seat, long instance), string> cardIdentities =
            new Dictionary<(int, long), string>();

        private bool sealedStatistics;
        private long lastSequence;

        internal AnalyticsParticipantAccumulator(int firstDurability, int firstEnergy,
            int secondDurability, int secondEnergy)
        {
            participants = new[]
            {
                new Participant { Durability = firstDurability, Energy = firstEnergy },
                new Participant { Durability = secondDurability, Energy = secondEnergy }
            };
        }

        internal AnalyticsParticipantStatistics CreateSnapshot(int index)
        {
            Participant p = participants[index];
            return new AnalyticsParticipantStatistics(index, p.Durability, p.Energy,
                p.Landed + p.Missed, p.Landed, p.Missed,
                p.DamageDealt, p.DamageReceived, p.EnergyGained, p.EnergySpent,
                p.CardsDrawn, p.CardsDiscarded, p.DeckRefreshes);
        }

        internal void Accumulate(GameplayEvent entry)
        {
            if (sealedStatistics || entry == null || entry.SequenceNumber <= lastSequence)
                return;
            lastSequence = entry.SequenceNumber;
            if (!entry.SourcePlayerIndex.HasValue ||
                entry.SourcePlayerIndex.Value < 0 || entry.SourcePlayerIndex.Value > 1)
                return;

            int source = entry.SourcePlayerIndex.Value;
            Participant p = participants[source];
            switch (entry.EventType)
            {
                case GameplayEventType.AttackAttempted:
                case GameplayEventType.AttackLanded:
                case GameplayEventType.AttackMissed:
                case GameplayEventType.AttackCanceled:
                    if (entry.TargetPlayerIndex == 1 - source &&
                        entry.Payload is AttackGameplayEventPayload outcome)
                        RecordOutcome(entry, p, source, outcome);
                    break;

                case GameplayEventType.DamageApplied:
                    if (entry.TargetPlayerIndex == 1 - source &&
                        entry.Payload is DamageGameplayEventPayload damage)
                        RecordDamage(entry, p, source, damage);
                    break;

                case GameplayEventType.EnergyGained:
                case GameplayEventType.EnergySpent:
                case GameplayEventType.DurabilityGained:
                case GameplayEventType.DurabilityLost:
                    if (!entry.TargetPlayerIndex.HasValue &&
                        entry.Payload is ResourceGameplayEventPayload resource)
                        ApplyResource(entry.EventType, p, resource);
                    break;

                case GameplayEventType.CardDrawn:
                    if (!entry.TargetPlayerIndex.HasValue && entry.Payload is CardGameplayEventPayload drawn &&
                        RegisterCardIdentity(source, drawn.CardId, drawn.CardInstanceId))
                        p.CardsDrawn = Add(p.CardsDrawn, 1);
                    break;

                case GameplayEventType.CardDiscarded:
                    if (!entry.TargetPlayerIndex.HasValue && entry.Payload is CardGameplayEventPayload discarded &&
                        RegisterCardIdentity(source, discarded.CardId, discarded.CardInstanceId))
                        p.CardsDiscarded = Add(p.CardsDiscarded, 1);
                    break;

                case GameplayEventType.CardPlayed:
                case GameplayEventType.CardResolved:
                    if (!entry.TargetPlayerIndex.HasValue && entry.Payload is CardGameplayEventPayload observedCard)
                        RegisterCardIdentity(source, observedCard.CardId, observedCard.CardInstanceId);
                    break;

                case GameplayEventType.DeckRefreshed:
                    if (!entry.TargetPlayerIndex.HasValue && entry.Payload is DeckRefreshGameplayEventPayload)
                        p.DeckRefreshes = Add(p.DeckRefreshes, 1);
                    break;

                // Declarations, card retrieval,
                // card play, effect and ability notifications, refresh costs
                // embedded in payloads, and terminal records are NOT counters.
            }
        }

        private bool RegisterCardIdentity(int seat, string cardId, long instance)
        {
            if (string.IsNullOrWhiteSpace(cardId) || instance <= 0)
                return false;
            var key = (seat, instance);
            if (cardIdentities.TryGetValue(key, out string known))
                return StringComparer.Ordinal.Equals(known, cardId);
            cardIdentities.Add(key, cardId);
            return true;
        }

        private AttackEvidence GetEvidence(GameplayEvent entry, int source,
            long sequence, int index, string cardId, long cardInstanceId)
        {
            if (string.IsNullOrWhiteSpace(cardId) || cardInstanceId <= 0)
                return null;
            var key = (entry.TurnNumber, entry.RoundNumber, source, 1 - source, sequence, index);
            if (!attacks.TryGetValue(key, out AttackEvidence evidence))
            {
                if (!RegisterCardIdentity(source, cardId, cardInstanceId))
                    return null;
                evidence = new AttackEvidence { CardId = cardId, CardInstanceId = cardInstanceId };
                attacks.Add(key, evidence);
            }

            return evidence.CardInstanceId == cardInstanceId &&
                StringComparer.Ordinal.Equals(evidence.CardId, cardId) ? evidence : null;
        }

        private void RecordOutcome(GameplayEvent entry, Participant p, int source,
            AttackGameplayEventPayload payload)
        {
            var evidence = GetEvidence(entry, source, payload.AttackSequenceId, payload.AttackIndex,
                payload.CardId, payload.CardInstanceId);
            if (evidence == null || entry.EventType == GameplayEventType.AttackAttempted)
                return;
            if (entry.EventType == GameplayEventType.AttackCanceled)
            {
                // A canceled identity never contributes to attempts or hit
                // rate, even if a contact had already been reported.
                if (evidence.Outcome == Outcome.Landed)
                    p.Landed--;
                else if (evidence.Outcome == Outcome.Missed)
                    p.Missed--;
                evidence.Outcome = Outcome.Canceled;
                return;
            }

            if (evidence.Outcome != Outcome.None || p.Landed + p.Missed == int.MaxValue)
                return;

            if (entry.EventType == GameplayEventType.AttackLanded)
            {
                // Includes blocked contact, independent of damage amount.
                p.Landed++;
                evidence.Outcome = Outcome.Landed;
            }
            else
            {
                p.Missed++;
                evidence.Outcome = Outcome.Missed;
            }
        }

        private void RecordDamage(GameplayEvent entry, Participant p, int source,
            DamageGameplayEventPayload payload)
        {
            var evidence = GetEvidence(entry, source, payload.AttackSequenceId, payload.AttackIndex,
                payload.CardId, payload.CardInstanceId);
            if (evidence == null || evidence.DamageRecorded)
                return;

            evidence.DamageRecorded = true;
            // Overkill and defeat prevention may reduce submitted damage.
            // Preserve actual committed loss even if resolution later aborts.
            int actual = payload.ActualDurabilityLost;
            p.DamageDealt = Add(p.DamageDealt, actual);
            Participant target = participants[1 - source];
            target.DamageReceived = Add(target.DamageReceived, actual);
        }

        private static void ApplyResource(GameplayEventType type, Participant p,
            ResourceGameplayEventPayload payload)
        {
            int before = payload.PreviousValue;
            int after = payload.CurrentValue;
            if (before < 0 || after < 0)
                return;

            switch (type)
            {
                case GameplayEventType.EnergyGained when after >= before:
                    p.Energy = after;
                    p.EnergyGained = Add(p.EnergyGained, after - before);
                    break;
                case GameplayEventType.EnergySpent when before >= after:
                    p.Energy = after;
                    p.EnergySpent = Add(p.EnergySpent, before - after);
                    break;
                case GameplayEventType.DurabilityGained when after >= before:
                case GameplayEventType.DurabilityLost when before >= after:
                    // Resource loss has no attacker attribution. DamageApplied
                    // is the sole authority for dealt/received attack damage.
                    p.Durability = after;
                    break;
            }
        }

        // Analytics must not cause gameplay errors on arbitrarily long matches.
        // Saturate independent nonnegative counters; paired attack totals are
        // capped together in RecordOutcome to preserve the schema invariant.
        private static int Add(int current, int increment) =>
            increment <= 0 ? current : (int)Math.Min(int.MaxValue, (long)current + increment);

        internal void Seal(int firstDurability, int firstEnergy,
            int secondDurability, int secondEnergy)
        {
            if (sealedStatistics)
                return;
            participants[0].Durability = firstDurability;
            participants[0].Energy = firstEnergy;
            participants[1].Durability = secondDurability;
            participants[1].Energy = secondEnergy;
            sealedStatistics = true;
            attacks.Clear();
            cardIdentities.Clear();
        }
    }
}
