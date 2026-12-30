using System;
using System.Collections.Generic;
using StrikeKings.Core;

namespace StrikeKings.Analytics
{
    // CS01-CS16. The recorder supplies a validated live prefix. Only numeric
    // counters and the identities of already-published cards are retained.
    internal sealed class AnalyticsCardAccumulator
    {
        private sealed class Counters
        {
            internal int Drawn, Played, Discarded, Resolved;
            internal int Landed, Missed, Damage, Energy;
        }

        private enum Outcome : byte { None, Landed, Missed, Canceled }

        private sealed class AttackEvidence
        {
            internal Counters Card;
            internal long InstanceId;
            internal Outcome Outcome;
            internal int Paid;
            internal bool DamageRecorded;
        }

        private sealed class NowOrNeverEvidence
        {
            internal Counters Card;
            internal long InstanceId;
            internal int Paid;
            internal bool Finalized;
        }

        private readonly Dictionary<(int seat, string card), Counters> records =
            new Dictionary<(int, string), Counters>();
        private readonly Dictionary<(int seat, long instance), string> identities =
            new Dictionary<(int, long), string>();
        private readonly Dictionary<(int turn, int round, int source, int target,
            long sequence, int index), AttackEvidence> attacks =
            new Dictionary<(int, int, int, int, long, int), AttackEvidence>();
        private readonly Dictionary<(int turn, int round, int seat, long attempt),
            NowOrNeverEvidence> nowOrNever =
            new Dictionary<(int, int, int, long), NowOrNeverEvidence>();

        // Only the immediately preceding published CardPlayed can bind a
        // NowOrNeverAttempted event. The 11.3.11 publisher commits that card
        // atomically and publishes Attempted directly afterwards.
        private long lastPlayedSequence;
        private int lastPlayedSeat, lastPlayedTurn, lastPlayedRound;
        private long lastPlayedInstance;
        private Counters lastPlayedCard;
        private long lastSequence;
        private bool sealedStatistics;

        internal AnalyticsCardStatisticsCollection CreateSnapshot()
        {
            var keys = new List<(int seat, string card)>(records.Keys);
            keys.Sort((a, b) =>
            {
                int seat = a.seat.CompareTo(b.seat);
                return seat != 0 ? seat : StringComparer.Ordinal.Compare(a.card, b.card);
            });
            var result = new List<AnalyticsCardStatistics>(keys.Count);
            foreach (var key in keys)
            {
                Counters c = records[key];
                result.Add(new AnalyticsCardStatistics(key.seat, key.card,
                    c.Drawn, c.Played, c.Discarded, c.Resolved,
                    c.Landed + c.Missed, c.Landed, c.Missed, c.Damage, c.Energy));
            }
            return new AnalyticsCardStatisticsCollection(result);
        }

        internal void Accumulate(GameplayEvent entry, long? executingNowOrNeverCard = null)
        {
            if (sealedStatistics || entry == null || entry.SequenceNumber <= lastSequence)
                return;
            lastSequence = entry.SequenceNumber;

            if (entry.EventType == GameplayEventType.MatchCompleted ||
                entry.EventType == GameplayEventType.MatchAborted)
            {
                sealedStatistics = true;
                attacks.Clear();
                identities.Clear();
                nowOrNever.Clear();
                lastPlayedCard = null;
                return;
            }

            if (!entry.SourcePlayerIndex.HasValue || entry.SourcePlayerIndex.Value < 0 ||
                entry.SourcePlayerIndex.Value > 1)
                return;
            int seat = entry.SourcePlayerIndex.Value;

            switch (entry.EventType)
            {
                case GameplayEventType.CardDrawn:
                case GameplayEventType.CardPlayed:
                case GameplayEventType.CardDiscarded:
                case GameplayEventType.CardResolved:
                    if (!entry.TargetPlayerIndex.HasValue &&
                        entry.Payload is CardGameplayEventPayload lifecycle)
                        RecordLifecycle(entry, seat, lifecycle);
                    break;

                case GameplayEventType.AttackAttempted:
                case GameplayEventType.AttackLanded:
                case GameplayEventType.AttackMissed:
                case GameplayEventType.AttackCanceled:
                    if (entry.TargetPlayerIndex == 1 - seat &&
                        entry.Payload is AttackGameplayEventPayload outcome)
                        RecordAttack(entry, seat, outcome);
                    break;

                case GameplayEventType.DamageApplied:
                    if (entry.TargetPlayerIndex == 1 - seat &&
                        entry.Payload is DamageGameplayEventPayload damage)
                        RecordDamage(entry, seat, damage);
                    break;

                case GameplayEventType.NowOrNeverAttempted:
                case GameplayEventType.NowOrNeverSucceeded:
                case GameplayEventType.NowOrNeverFailed:
                    if (entry.TargetPlayerIndex == 1 - seat &&
                        entry.Payload is NowOrNeverGameplayEventPayload special)
                        RecordNowOrNever(entry, seat, special);
                    break;

                case GameplayEventType.EnergySpent:
                    if (executingNowOrNeverCard.HasValue &&
                        !entry.TargetPlayerIndex.HasValue &&
                        entry.Payload is ResourceGameplayEventPayload resource)
                        RecordNowOrNeverResource(entry, seat, executingNowOrNeverCard.Value, resource);
                    break;

                // Retrieval is not drawing; effects/reactions are not extra
                // card resolutions; deck refresh and unrelated resource costs
                // are not attack/card expenditure.
            }
        }

        private Counters GetCard(int seat, string id, long instance)
        {
            if (string.IsNullOrWhiteSpace(id) || instance <= 0)
                return null;
            var identity = (seat, instance);
            if (identities.TryGetValue(identity, out string known))
            {
                if (!StringComparer.Ordinal.Equals(known, id))
                    return null;
            }
            else
                identities.Add(identity, id);

            var key = (seat, id);
            if (!records.TryGetValue(key, out Counters card))
            {
                card = new Counters();
                records.Add(key, card);
            }
            return card;
        }

        private void RecordLifecycle(GameplayEvent entry, int seat, CardGameplayEventPayload payload)
        {
            Counters c = GetCard(seat, payload.CardId, payload.CardInstanceId);
            if (c == null)
                return;
            // The accepted event sequence identifies each discrete zone
            // operation. Never deduplicate by instance alone: the same card
            // may be drawn, played or discarded again after recycling.
            switch (entry.EventType)
            {
                case GameplayEventType.CardDrawn: c.Drawn = Add(c.Drawn, 1); break;
                case GameplayEventType.CardDiscarded: c.Discarded = Add(c.Discarded, 1); break;
                case GameplayEventType.CardResolved: c.Resolved = Add(c.Resolved, 1); break;
                case GameplayEventType.CardPlayed:
                    c.Played = Add(c.Played, 1);
                    lastPlayedSequence = entry.SequenceNumber;
                    lastPlayedSeat = seat;
                    lastPlayedTurn = entry.TurnNumber;
                    lastPlayedRound = entry.RoundNumber;
                    lastPlayedInstance = payload.CardInstanceId;
                    lastPlayedCard = c;
                    break;
            }
        }

        private AttackEvidence GetAttack(GameplayEvent entry, int seat, long sequence,
            int index, string id, long instance)
        {
            var key = (entry.TurnNumber, entry.RoundNumber, seat, 1 - seat, sequence, index);
            if (attacks.TryGetValue(key, out AttackEvidence evidence))
            {
                // Do not let contradictory evidence redirect an attempt to
                // another card record or introduce a new empty record.
                if (evidence.InstanceId != instance ||
                    !identities.TryGetValue((seat, instance), out string known) ||
                    !StringComparer.Ordinal.Equals(known, id))
                    return null;
                return evidence;
            }

            Counters card = GetCard(seat, id, instance);
            if (card == null)
                return null;
            evidence = new AttackEvidence { Card = card, InstanceId = instance };
            attacks.Add(key, evidence);
            return evidence;
        }

        private void RecordAttack(GameplayEvent entry, int seat, AttackGameplayEventPayload payload)
        {
            AttackEvidence e = GetAttack(entry, seat, payload.AttackSequenceId,
                payload.AttackIndex, payload.CardId, payload.CardInstanceId);
            if (e == null)
                return;

            // Early paid cost and deferred outcome cost describe one actual
            // transaction. A canceled identity retains already-paid energy.
            RecordPaid(e.Card, ref e.Paid, payload.EnergySpent);
            Counters c = e.Card;
            if (entry.EventType == GameplayEventType.AttackCanceled)
            {
                if (e.Outcome == Outcome.Landed) c.Landed--;
                else if (e.Outcome == Outcome.Missed) c.Missed--;
                e.Outcome = Outcome.Canceled;
            }
            else if (e.Outcome == Outcome.None && c.Landed + c.Missed < int.MaxValue)
            {
                if (entry.EventType == GameplayEventType.AttackLanded)
                {
                    c.Landed++;
                    e.Outcome = Outcome.Landed;
                }
                else if (entry.EventType == GameplayEventType.AttackMissed)
                {
                    c.Missed++;
                    e.Outcome = Outcome.Missed;
                }
            }
            // AttackAttempted does not count until an actual outcome exists.
        }

        private void RecordDamage(GameplayEvent entry, int seat, DamageGameplayEventPayload payload)
        {
            AttackEvidence e = GetAttack(entry, seat, payload.AttackSequenceId,
                payload.AttackIndex, payload.CardId, payload.CardInstanceId);
            if (e == null || e.DamageRecorded)
                return;
            e.DamageRecorded = true;
            e.Card.Damage = Add(e.Card.Damage, payload.ActualDurabilityLost);
        }

        private void RecordNowOrNever(GameplayEvent entry, int seat, NowOrNeverGameplayEventPayload payload)
        {
            var key = (entry.TurnNumber, entry.RoundNumber, seat, payload.AttemptId);
            if (entry.EventType == GameplayEventType.NowOrNeverAttempted)
            {
                if (nowOrNever.ContainsKey(key) || lastPlayedCard == null ||
                    lastPlayedSequence != entry.SequenceNumber - 1 ||
                    lastPlayedSeat != seat || lastPlayedTurn != entry.TurnNumber ||
                    lastPlayedRound != entry.RoundNumber)
                    return;
                nowOrNever.Add(key, new NowOrNeverEvidence
                    { Card = lastPlayedCard, InstanceId = lastPlayedInstance });
            }
            else if (nowOrNever.TryGetValue(key, out NowOrNeverEvidence e) && !e.Finalized)
            {
                RecordPaid(e.Card, ref e.Paid, payload.EnergySpent);
                e.Finalized = true;
            }
            // Now or Never is not an ordinary accuracy roll. It contributes
            // lifecycle and paid energy, never ordinary hit rate or damage.
        }

        private void RecordNowOrNeverResource(GameplayEvent entry, int seat, long instance,
            ResourceGameplayEventPayload payload)
        {
            // The publisher uses the commitment turn as AttemptId.
            var key = (entry.TurnNumber, entry.RoundNumber, seat, (long)entry.TurnNumber);
            if (nowOrNever.TryGetValue(key, out NowOrNeverEvidence e) &&
                !e.Finalized && e.InstanceId == instance &&
                payload.PreviousValue >= payload.CurrentValue && payload.CurrentValue >= 0)
                RecordPaid(e.Card, ref e.Paid, payload.PreviousValue - payload.CurrentValue);
        }

        private static void RecordPaid(Counters c, ref int paid, int actual)
        {
            if (actual <= paid)
                return;
            c.Energy = Add(c.Energy, actual - paid);
            paid = actual;
        }

        private static int Add(int current, int amount) =>
            amount <= 0 ? current : (int)Math.Min(int.MaxValue, (long)current + amount);
    }
}
