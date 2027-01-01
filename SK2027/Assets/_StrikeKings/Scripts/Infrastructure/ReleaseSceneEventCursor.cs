using System;
using System.Collections.Generic;
using StrikeKings.Core;

namespace StrikeKings.Infrastructure
{
    public enum ReleaseSceneEventKind
    {
        MatchLifecycle, TurnLifecycle, CardLifecycle, Resource, Attack,
        EffectRefresh, ReactionRefresh, FighterAbilityRefresh, NowOrNever
    }

    // Detached visual notification. No raw payload, card ID, instance ID,
    // legal actions, runtime objects, hidden selections or random seed.
    public sealed class ReleaseSceneEventSignal
    {
        public Guid MatchId { get; }
        public long SequenceNumber { get; }
        public ReleaseSceneEventKind Kind { get; }
        public GameplayEventType? PublicEventType { get; }
        public int TurnNumber { get; }
        public int RoundNumber { get; }
        // Seat indices, not runtime PlayerId values.
        public int? SourceSeatIndex { get; }
        public int? TargetSeatIndex { get; }
        public int? PreviousValue { get; }
        public int? CurrentValue { get; }
        public int? FirstDie { get; }
        public int? SecondDie { get; }
        public int? ActualDurabilityLost { get; }

        private ReleaseSceneEventSignal(GameplayEvent entry, ReleaseSceneEventKind kind,
            bool hideDetails = false, int? previous = null, int? current = null,
            int? firstDie = null, int? secondDie = null, int? actualLost = null)
        {
            MatchId = entry.MatchId;
            SequenceNumber = entry.SequenceNumber;
            Kind = kind;
            TurnNumber = entry.TurnNumber;
            RoundNumber = entry.RoundNumber;
            PublicEventType = hideDetails ? (GameplayEventType?)null : entry.EventType;
            SourceSeatIndex = hideDetails ? null : entry.SourcePlayerIndex;
            TargetSeatIndex = hideDetails ? null : entry.TargetPlayerIndex;
            PreviousValue = previous;
            CurrentValue = current;
            FirstDie = firstDie;
            SecondDie = secondDie;
            ActualDurabilityLost = actualLost;
        }

        internal static ReleaseSceneEventSignal Map(GameplayEvent entry)
        {
            switch (entry.EventType)
            {
                case GameplayEventType.MatchStarted:
                case GameplayEventType.MatchCompleted:
                case GameplayEventType.MatchAborted:
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.MatchLifecycle);
                case GameplayEventType.TurnStarted:
                case GameplayEventType.TurnCompleted:
                case GameplayEventType.RoundStarted:
                case GameplayEventType.RoundCompleted:
                case GameplayEventType.PhaseChanged:
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.TurnLifecycle);
                case GameplayEventType.CardDrawn:
                case GameplayEventType.CardPlayed:
                case GameplayEventType.CardDiscarded:
                case GameplayEventType.CardRetrieved:
                case GameplayEventType.CardResolved:
                case GameplayEventType.DeckRefreshed:
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.CardLifecycle);
                case GameplayEventType.EnergyGained:
                case GameplayEventType.EnergySpent:
                case GameplayEventType.DurabilityGained:
                case GameplayEventType.DurabilityLost:
                    var resource = entry.GetPayload<ResourceGameplayEventPayload>();
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.Resource,
                        previous: resource.PreviousValue, current: resource.CurrentValue);
                case GameplayEventType.AttackSequenceDeclared:
                case GameplayEventType.AttackSequenceCompleted:
                case GameplayEventType.AttackSequenceInterrupted:
                case GameplayEventType.AttackAttempted:
                case GameplayEventType.AttackCanceled:
                    // Attempted records can contain an already rolled die;
                    // defer its presentation to the committed contact outcome.
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.Attack);
                case GameplayEventType.AttackLanded:
                case GameplayEventType.AttackMissed:
                    var attack = entry.GetPayload<AttackGameplayEventPayload>();
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.Attack,
                        firstDie: attack.DiceRoll);
                case GameplayEventType.DamageApplied:
                    var damage = entry.GetPayload<DamageGameplayEventPayload>();
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.Attack,
                        actualLost: damage.ActualDurabilityLost);
                case GameplayEventType.EffectApplied:
                case GameplayEventType.EffectRefreshed:
                case GameplayEventType.EffectTriggered:
                case GameplayEventType.EffectConsumed:
                case GameplayEventType.EffectExpired:
                case GameplayEventType.EffectRemoved:
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.EffectRefresh, true);
                case GameplayEventType.ReactionWindowOffered:
                case GameplayEventType.ReactionWindowClaimed:
                case GameplayEventType.ReactionWindowDeclined:
                case GameplayEventType.ReactionWindowTimedOut:
                case GameplayEventType.ReactionWindowCanceled:
                case GameplayEventType.ReactionSubmitted:
                case GameplayEventType.ReactionResolved:
                    // Read current authorized decision, never reconstruct a prompt from history.
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.ReactionRefresh, true);
                case GameplayEventType.FighterAbilityTriggered:
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.FighterAbilityRefresh, true);
                case GameplayEventType.NowOrNeverAttempted:
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.NowOrNever);
                case GameplayEventType.NowOrNeverSucceeded:
                case GameplayEventType.NowOrNeverFailed:
                    var attempt = entry.GetPayload<NowOrNeverGameplayEventPayload>();
                    return new ReleaseSceneEventSignal(entry, ReleaseSceneEventKind.NowOrNever,
                        firstDie: attempt.FirstDiceRoll, secondDie: attempt.SecondDiceRoll);
                default:
                    // Unreviewed future event types must not cross the visibility boundary.
                    return null;
            }
        }
    }

    public sealed class ReleaseSceneEventBatch
    {
        public Guid MatchId { get; }
        public bool RequiresBoardResync { get; }
        public long LastSequenceNumber { get; }
        public IReadOnlyList<ReleaseSceneEventSignal> Signals { get; }

        internal ReleaseSceneEventBatch(Guid matchId, bool requiresBoardResync,
            List<ReleaseSceneEventSignal> signals = null, long lastSequenceNumber = 0)
        {
            MatchId = matchId;
            RequiresBoardResync = requiresBoardResync;
            LastSequenceNumber = lastSequenceNumber;
            Signals = Array.AsReadOnly(signals == null
                ? Array.Empty<ReleaseSceneEventSignal>() : signals.ToArray());
        }
    }

    // One consumer, main-thread use after host tick. Cursor carries no controller
    // reference and does not subscribe to or mutate the gameplay pipeline.
    public sealed class ReleaseSceneEventCursor
    {
        private readonly int maxBatchSize;
        private Guid? matchId;
        private long lastSequence;

        public ReleaseSceneEventCursor(int maxBatchSize = 256)
        {
            if (maxBatchSize <= 0) throw new ArgumentOutOfRangeException(nameof(maxBatchSize));
            this.maxBatchSize = maxBatchSize;
        }

        public void Reset()
        {
            matchId = null;
            lastSequence = 0;
        }

        // Null means no live session; consumer must clear old visual state.
        public ReleaseSceneEventBatch Poll(ReleaseMatchSceneHost host)
        {
            if (host == null || host.StopPending || host.OwnedSession == null ||
                host.OwnedSession.Session.IsDisposed)
            {
                Reset();
                return null;
            }

            var controller = host.OwnedSession.Session.Controller;
            if (matchId == controller.MatchId && lastSequence == controller.GameplayEventCount)
                return new ReleaseSceneEventBatch(controller.MatchId, false, lastSequenceNumber: lastSequence);

            return Read(controller.CreateGameplayHistorySnapshot());
        }

        internal ReleaseSceneEventBatch Read(MatchHistorySnapshot history)
        {
            if (history == null) throw new ArgumentNullException(nameof(history));
            long end = history.LastSequenceNumber;
            // Initial binding/rematch/overflow: reconcile current state, do not
            // replay stale history or deliver a partial, misleading batch.
            if (matchId != history.MatchId || end < lastSequence || end - lastSequence > maxBatchSize)
            {
                matchId = history.MatchId;
                lastSequence = end;
                return new ReleaseSceneEventBatch(history.MatchId, true, lastSequenceNumber: end);
            }

            var signals = new List<ReleaseSceneEventSignal>();
            // MatchHistorySnapshot validates consecutive sequences starting at 1.
            for (int index = (int)lastSequence; index < history.Count; index++)
            {
                var signal = ReleaseSceneEventSignal.Map(history.Events[index]);
                if (signal == null)
                {
                    lastSequence = end;
                    return new ReleaseSceneEventBatch(history.MatchId, true, lastSequenceNumber: end);
                }
                signals.Add(signal);
            }

            lastSequence = end;
            return new ReleaseSceneEventBatch(history.MatchId, false, signals, end);
        }
    }
}
