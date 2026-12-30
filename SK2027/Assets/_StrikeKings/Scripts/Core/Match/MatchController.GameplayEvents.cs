using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        // One controller owns one match identity and one private event
        // pipeline, regardless of when the participant processor is created.
        // Identity generation never consumes the seeded gameplay RNG.
        private readonly GameEventDispatcher gameplayEvents =
            new GameEventDispatcher(Guid.NewGuid());

        internal Guid MatchId => gameplayEvents.MatchId;

        // Trusted diagnostics only. Do not expose raw history to participant
        // decision snapshots or return the mutable dispatcher to consumers.
        internal int GameplayEventCount => gameplayEvents.HistoryCount;

        internal MatchHistorySnapshot CreateGameplayHistorySnapshot() =>
            gameplayEvents.CreateHistorySnapshot();

        // A MatchStarted record is a lifecycle marker at 0/0, not a turn
        // event. The activation commit hook publishes it before the
        // initial round, turn, and phase records.
        private void PublishMatchStarted()
        {
            int openingPlayerIndex = ReferenceEquals(OpeningPlayer, PlayerOne)
                ? 0
                : 1;

            var payload = new MatchStartedGameplayEventPayload(
                Settings.Seed,
                Settings.Mode.ToString(),
                openingPlayerIndex,
                GetGameplayEventFighterId(PlayerOne),
                GetGameplayEventFighterId(PlayerTwo));

            PublishGameplayRecord(
                GameplayEventType.MatchStarted,
                turnNumber: 0,
                roundNumber: 0,
                payload: payload);
        }

        // MatchState invokes this private observer only after committing a
        // transition. The previous coordinates preserve departing ownership;
        // the live state supplies the newly committed coordinates.
        private void PublishCommittedGameplayTransition(
            MatchPhase previousPhase,
            int previousTurn,
            int previousRound,
            PlayerState previousPlayer)
        {
            if (!Match.IsTerminal && previousTurn == 0)
            {
                PublishMatchStarted();
                PublishRoundBoundary(GameplayEventType.RoundStarted,
                    TurnNumber, RoundNumber);
                PublishTurnBoundary(GameplayEventType.TurnStarted,
                    TurnNumber, RoundNumber, ActivePlayer);
            }
            else if (!Match.IsTerminal && TurnNumber != previousTurn)
            {
                PublishTurnBoundary(GameplayEventType.TurnCompleted,
                    previousTurn, previousRound, previousPlayer);

                if (RoundNumber != previousRound)
                {
                    PublishRoundBoundary(GameplayEventType.RoundCompleted,
                        previousTurn, previousRound);
                    PublishRoundBoundary(GameplayEventType.RoundStarted,
                        TurnNumber, RoundNumber);
                }

                PublishTurnBoundary(GameplayEventType.TurnStarted,
                    TurnNumber, RoundNumber, ActivePlayer);
            }

            // At a terminal transition the previous owner is still the
            // relevant participant. Do not synthesize turn/round completion.
            if (previousPhase != CurrentPhase)
            {
                PublishGameplayRecord(
                    GameplayEventType.PhaseChanged,
                    turnNumber: TurnNumber,
                    roundNumber: RoundNumber,
                    sourcePlayerIndex: GetGameplayEventPlayerIndex(
                        ActivePlayer ?? previousPlayer),
                    payload: new PhaseChangedGameplayEventPayload(
                        previousPhase.ToString(), CurrentPhase.ToString()));
            }

            if (Match.IsTerminal)
            {
                committedTerminalTransition = true;
                TryPublishCommittedTerminalGameplayEvent();
            }
        }

        private void PublishTurnBoundary(
            GameplayEventType eventType,
            int turnNumber,
            int roundNumber,
            PlayerState player)
        {
            PublishGameplayRecord(eventType,
                turnNumber: turnNumber,
                roundNumber: roundNumber,
                sourcePlayerIndex: GetGameplayEventPlayerIndex(player));
        }

        private void PublishRoundBoundary(
            GameplayEventType eventType,
            int turnNumber,
            int roundNumber)
        {
            PublishGameplayRecord(eventType,
                turnNumber: turnNumber,
                roundNumber: roundNumber);
        }

        private int GetGameplayEventPlayerIndex(PlayerState player)
        {
            if (ReferenceEquals(player, PlayerOne))
                return 0;

            if (ReferenceEquals(player, PlayerTwo))
                return 1;

            throw new InvalidOperationException(
                "Gameplay event owner is not a match participant.");
        }

        // Startup draws and standalone fixture operations are not match
        // gameplay. The source is the card owner, not necessarily the
        // current active participant (e.g. opponent reactions).
        private void PublishCommittedCardEvent(
            GameplayEventType eventType, CardInstance card)
        {
            if (IsDisposed || !Match.IsActive || card == null ||
                !Match.TryGetPlayer(card.OwnerId, out PlayerState owner))
            {
                return;
            }

            string cardId = string.IsNullOrWhiteSpace(card.CardId)
                ? "__missing_card_id__"
                : card.CardId;

            PublishGameplayRecord(eventType,
                turnNumber: TurnNumber,
                roundNumber: RoundNumber,
                sourcePlayerIndex: GetGameplayEventPlayerIndex(owner),
                payload: new CardGameplayEventPayload(cardId, card.InstanceId));
        }

        private void PublishCommittedDeckRefresh(int ownerId, DeckRefreshResult result)
        {
            if (IsDisposed || !Match.IsActive || result == null ||
                !result.WasRefreshed || result.RecycledCardCount <= 0 ||
                !Match.TryGetPlayer(ownerId, out PlayerState owner))
            {
                return;
            }

            PublishGameplayRecord(GameplayEventType.DeckRefreshed,
                turnNumber: TurnNumber,
                roundNumber: RoundNumber,
                sourcePlayerIndex: GetGameplayEventPlayerIndex(owner),
                payload: new DeckRefreshGameplayEventPayload(
                    result.RecycledCardCount, result.EnergySpent, result.DurabilityLost));
        }

        // Observe the authoritative transaction after all costs, caps and
        // defeat prevention have been applied. A committed no-op is not a
        // resource change. Resource history records net values, not attempted
        // damage or transient values within the same transaction.
        private void PublishCommittedResourceTransaction(ResourceTransactionResult result)
        {
            if (IsDisposed || !Match.IsActive || !result.Success ||
                !Match.TryGetPlayer(result.OwnerId, out PlayerState owner))
            {
                return;
            }

            int participantIndex = GetGameplayEventPlayerIndex(owner);

            PublishResourceDelta(
                GameplayEventType.EnergyGained, GameplayEventType.EnergySpent,
                result.EnergyBefore, result.EnergyAfter, participantIndex);

            PublishResourceDelta(
                GameplayEventType.DurabilityGained, GameplayEventType.DurabilityLost,
                result.DurabilityBefore, result.DurabilityAfter, participantIndex);

            // Deep Breath triggers only when a committed placement uses
            // the extra allowance, not on UI/AI eligibility queries.
            if (result.Type == ResourceTransactionType.EnergyPlacement &&
                ActivePlayer == owner && CurrentPhase == MatchPhase.EnergyPlacement)
            {
                var effect = owner.Effects.ActiveSpecial;
                if (effect != null && effect.Special == SpecialType.DeepBreath)
                {
                    var modifiers = ModifierResolver.EvaluateTurnModifiers(owner.Effects,
                        owner.PlayerId, TurnNumber, RoundNumber);
                    if (modifiers.EnergyPlacementBonus > 0 &&
                        owner.Energy.EnergyPlacedThisTurn > modifiers.BaseEnergyPlacementAllowance)
                        owner.Effects.RecordGameplayEffectTrigger(effect);
                }
            }
        }

        private void PublishResourceDelta(
            GameplayEventType increase, GameplayEventType decrease,
            int previousValue, int currentValue, int participantIndex)
        {
            if (previousValue == currentValue)
                return;

            PublishGameplayRecord(
                currentValue > previousValue ? increase : decrease,
                turnNumber: TurnNumber,
                roundNumber: RoundNumber,
                sourcePlayerIndex: participantIndex,
                payload: new ResourceGameplayEventPayload(previousValue, currentValue));
        }

        private static string GetGameplayEventFighterId(PlayerState player)
        {
            // Legacy/synthetic fighter definitions can lack serialized IDs.
            // Keep existing initialization behavior and mark missing metadata
            // explicitly instead of inventing a catalog identity.
            string fighterId = player.Fighter.FighterId;
            return string.IsNullOrWhiteSpace(fighterId)
                ? "__missing_fighter_id__"
                : fighterId;
        }
    }
}
