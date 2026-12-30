using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class PlayerCardOperationResolver
    {
        public const int NormalTurnDrawCount = 2;

        private readonly PlayerState player;

        // Only committed card operations notify the match-owned observer.
        internal event Action<PlayerCardOperationResolver, FighterAbilityType,
            CardInstance, int?> OnFighterAbilityCommitted;

        private bool isResolving;

        private int lastResolvedTurnNumber = -1;

        private int lastResolvedCleanupExchangeTurn = -1;

        private int lastResolvedMandatoryCleanupTurn = -1;

        public int OwnerId =>
            player.PlayerId;

        public int LastResolvedTurnNumber =>
            lastResolvedTurnNumber;

        public int LastResolvedCleanupExchangeTurn =>
    lastResolvedCleanupExchangeTurn;

        public int LastResolvedMandatoryCleanupTurn =>
    lastResolvedMandatoryCleanupTurn;

        public PlayerCardOperationResolver(
            PlayerState player)
        {
            this.player = player ??
                throw new ArgumentNullException(
                    nameof(player));
        }

        private PlayerCardOperationOutcome?
            GetOperationBlockReason()
        {
            if (GameplayObserverMutationGuard.IsActive || isResolving)
            {
                return PlayerCardOperationOutcome
                    .OperationInProgress;
            }

            if (player.IsDisposed ||
                player.Cards.IsDisposed ||
                player.Cards.Deck.IsDisposed)
            {
                return PlayerCardOperationOutcome
                    .PlayerDisposed;
            }

            if (!player.IsActive)
            {
                return PlayerCardOperationOutcome
                    .PlayerDefeated;
            }

            if (!player.Cards.IsStartingHandInitialized)
            {
                return PlayerCardOperationOutcome
                    .PlayerNotInitialized;
            }

            return null;
        }

        internal TurnDrawResult ResolveTurnDraw(
            int turnNumber)
        {
            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            TurnDrawResult Reject(
                PlayerCardOperationOutcome outcome)
            {
                return new TurnDrawResult(
                    OwnerId,
                    outcome,
                    0);
            }

            var blockReason =
                GetOperationBlockReason();

            if (blockReason.HasValue)
            {
                return Reject(blockReason.Value);
            }

            if (turnNumber <= lastResolvedTurnNumber)
            {
                return Reject(
                    PlayerCardOperationOutcome
                        .AlreadyResolved);
            }

            isResolving = true;

            try
            {
                bool additionalDrawRequested =
                    player.AbilityResolver
                        .CanResolveAdditionalTurnDraw();

                int requestedCount =
                    NormalTurnDrawCount +
                    (additionalDrawRequested ? 1 : 0);

                DrawSequenceResult drawResult = null;

                bool additionalDrawResolved = false;

                if (additionalDrawRequested)
                {
                    additionalDrawResolved =
                        player.AbilityResolver
                            .TryResolveAdditionalTurnDraw(
                                () =>
                                {
                                    drawResult =
                                        player.Cards
                                            .DrawSequence
                                            .DrawCards(
                                                requestedCount,
                                                DrawPolicy
                                                    .Unrestricted);

                                    return drawResult.DrawnCount >
                                        NormalTurnDrawCount;
                                });
                }

                if (drawResult == null)
                {
                    additionalDrawRequested = false;

                    drawResult =
                        player.Cards.DrawSequence.DrawCards(
                            NormalTurnDrawCount,
                            DrawPolicy.Unrestricted);
                }

                // Record the turn if the operation was
                // accepted or produced committed changes.
                if (!drawResult.TransactionRejected ||
                    drawResult.DrawnCount > 0 ||
                    drawResult.EnergySpent > 0 ||
                    drawResult.DurabilityLost > 0)
                {
                    lastResolvedTurnNumber = turnNumber;
                }

                if (additionalDrawResolved)
                    OnFighterAbilityCommitted?.Invoke(this,
                        FighterAbilityType.AdditionalTurnDraw,
                        drawResult.DrawnCards[NormalTurnDrawCount], turnNumber);

                PlayerCardOperationOutcome outcome =
                    ConvertDrawOutcome(drawResult);

                return new TurnDrawResult(
                    OwnerId,
                    outcome,
                    NormalTurnDrawCount,
                    additionalDrawRequested,
                    additionalDrawResolved,
                    drawResult);
            }
            finally
            {
                isResolving = false;
            }
        }

        private static PlayerCardOperationOutcome
            ConvertDrawOutcome(
                DrawSequenceResult result)
        {
            switch (result.Outcome)
            {
                case DrawSequenceOutcome.Completed:
                    return PlayerCardOperationOutcome
                        .Completed;

                case DrawSequenceOutcome.PlayerDefeated:
                    return PlayerCardOperationOutcome
                        .PlayerDefeated;

                case DrawSequenceOutcome.TransactionRejected:
                    return PlayerCardOperationOutcome
                        .TransactionRejected;

                case DrawSequenceOutcome.CardsUnavailable:
                case DrawSequenceOutcome.HandCapacityReached:
                    return PlayerCardOperationOutcome
                        .CardsUnavailable;

                default:
                    throw new InvalidOperationException(
                        "Unsupported draw sequence outcome.");
            }
        }

        internal IReadOnlyList<CardInstance>
    GetEligibleCyrusRetrievalCards()
        {
            var eligibleCards =
                new List<CardInstance>();

            if (GetOperationBlockReason().HasValue)
                return eligibleCards.AsReadOnly();

            if (!player.AbilityResolver
                .CanResolveDiscardedEnergyRetrieval())
            {
                return eligibleCards.AsReadOnly();
            }

            var discardedCards =
                player.GetCardsInZone(
                    CardZone.DiscardPile);

            foreach (CardInstance card in discardedCards)
            {
                if (card.CardType != CardType.Energy)
                    continue;

                if (!player.Cards.DiscardRetrieval
                    .CanRetrieveCard(
                        card.InstanceId,
                        DrawPolicy.Unrestricted))
                {
                    continue;
                }

                eligibleCards.Add(card);
            }

            return eligibleCards.AsReadOnly();
        }

        internal bool CanResolveCyrusRetrieval()
        {
            return GetEligibleCyrusRetrievalCards()
                .Count > 0;
        }

        internal bool CanResolveCyrusRetrieval(
            int instanceId)
        {
            if (GetOperationBlockReason().HasValue)
                return false;

            if (!player.AbilityResolver
                .CanResolveDiscardedEnergyRetrieval())
            {
                return false;
            }

            if (!player.Cards.Discard
                .ContainsCard(instanceId))
            {
                return false;
            }

            CardInstance card =
                player.ZoneManager.GetCard(instanceId);

            if (card.CardType != CardType.Energy)
                return false;

            return player.Cards.DiscardRetrieval
                .CanRetrieveCard(
                    instanceId,
                    DrawPolicy.Unrestricted);
        }

        internal DiscardRetrievalResult ResolveCyrusRetrieval(
            int? selectedInstanceId)
        {
            DiscardRetrievalResult Finish(
                PlayerCardOperationOutcome outcome,
                CardInstance card = null,
                bool abilityConsumed = false)
            {
                return new DiscardRetrievalResult(
                    OwnerId,
                    outcome,
                    card,
                    abilityConsumed);
            }

            var blockReason =
                GetOperationBlockReason();

            if (blockReason.HasValue)
                return Finish(blockReason.Value);

            if (!player.AbilityResolver
                .CanResolveDiscardedEnergyRetrieval())
            {
                return Finish(
                    PlayerCardOperationOutcome
                        .AbilityUnavailable);
            }

            if (!selectedInstanceId.HasValue)
            {
                return Finish(
                    PlayerCardOperationOutcome.Cancelled);
            }

            int instanceId =
                selectedInstanceId.Value;

            if (!player.Cards.Discard
                .ContainsCard(instanceId))
            {
                return Finish(
                    PlayerCardOperationOutcome
                        .InvalidCardSelection);
            }

            CardInstance candidate =
                player.ZoneManager.GetCard(instanceId);

            if (candidate.CardType != CardType.Energy)
            {
                return Finish(
                    PlayerCardOperationOutcome
                        .InvalidCardSelection);
            }

            isResolving = true;

            try
            {
                CardInstance retrievedCard = null;

                bool resolved =
                    player.AbilityResolver
                        .TryResolveDiscardedEnergyRetrieval(
                            () =>
                            {
                                return player.Cards
                                    .DiscardRetrieval
                                    .TryRetrieveCard(
                                        instanceId,
                                        DrawPolicy.Unrestricted,
                                        out retrievedCard);
                            });

                if (!resolved)
                {
                    return Finish(
                        PlayerCardOperationOutcome
                            .TransactionRejected);
                }

                OnFighterAbilityCommitted?.Invoke(this,
                    FighterAbilityType.RetrieveDiscardedEnergy,
                    retrievedCard, null);

                return Finish(
                    PlayerCardOperationOutcome.Completed,
                    retrievedCard,
                    true);
            }
            finally
            {
                isResolving = false;
            }
        }

        internal IReadOnlyList<CardInstance>
    GetEligibleCleanupExchangeCards(
        int turnNumber,
        bool failedNowOrNever)
        {
            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            var eligibleCards =
                new List<CardInstance>();

            if (GetOperationBlockReason().HasValue)
                return eligibleCards.AsReadOnly();

            if (failedNowOrNever)
                return eligibleCards.AsReadOnly();

            if (turnNumber <= lastResolvedCleanupExchangeTurn)
                return eligibleCards.AsReadOnly();

            var handCards =
                player.GetCardsInZone(CardZone.Hand);

            foreach (CardInstance card in handCards)
            {
                if (!player.ZoneManager.CanTransferCards(
                    new[]
                    {
                new CardTransferRequest(
                    card.InstanceId,
                    CardZone.Hand,
                    CardZone.DiscardPile)
                    }))
                {
                    continue;
                }

                eligibleCards.Add(card);
            }

            return eligibleCards.AsReadOnly();
        }

        internal bool CanResolveCleanupExchange(
            int turnNumber,
            bool failedNowOrNever)
        {
            return GetEligibleCleanupExchangeCards(
                turnNumber,
                failedNowOrNever).Count > 0;
        }

        internal CleanupExchangeResult ResolveCleanupExchange(
    int turnNumber,
    int? selectedInstanceId,
    bool failedNowOrNever)
        {
            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            CleanupExchangeResult Finish(
                PlayerCardOperationOutcome outcome,
                CardInstance discardedCard = null,
                DrawSequenceResult drawResult = null)
            {
                return new CleanupExchangeResult(
                    OwnerId,
                    turnNumber,
                    outcome,
                    discardedCard,
                    drawResult);
            }

            var blockReason =
                GetOperationBlockReason();

            if (blockReason.HasValue)
                return Finish(blockReason.Value);

            if (turnNumber <= lastResolvedCleanupExchangeTurn)
            {
                return Finish(
                    PlayerCardOperationOutcome.AlreadyResolved);
            }

            // V12: A failed Now or Never attempt skips
            // the optional exchange, not mandatory cleanup.
            if (failedNowOrNever)
            {
                lastResolvedCleanupExchangeTurn =
                    turnNumber;

                return Finish(
                    PlayerCardOperationOutcome.Skipped);
            }

            // Declining closes the optional exchange
            // opportunity for this turn.
            if (!selectedInstanceId.HasValue)
            {
                lastResolvedCleanupExchangeTurn =
                    turnNumber;

                return Finish(
                    PlayerCardOperationOutcome.Cancelled);
            }

            int instanceId =
                selectedInstanceId.Value;

            if (!player.Cards.Hand.ContainsCard(instanceId))
            {
                return Finish(
                    PlayerCardOperationOutcome
                        .InvalidCardSelection);
            }

            CardInstance candidate =
                player.ZoneManager.GetCard(instanceId);

            isResolving = true;

            try
            {
                bool discarded =
                    player.ZoneManager.TryTransferCard(
                        instanceId,
                        CardZone.Hand,
                        CardZone.DiscardPile,
                        GameplayEventType.CardDiscarded);

                if (!discarded)
                {
                    return Finish(
                        PlayerCardOperationOutcome
                            .TransactionRejected);
                }

                // Once the discard commits, the exchange
                // cannot be attempted again this turn.
                lastResolvedCleanupExchangeTurn =
                    turnNumber;

                DrawSequenceResult drawResult =
                    player.Cards.DrawSequence.DrawCards(
                        1,
                        DrawPolicy.Unrestricted);

                PlayerCardOperationOutcome outcome =
                    ConvertDrawOutcome(drawResult);

                return Finish(
                    outcome,
                    candidate,
                    drawResult);
            }
            finally
            {
                isResolving = false;
            }
        }
        public bool IsCleanupExchangeResolved(
    int turnNumber)
        {
            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            return lastResolvedCleanupExchangeTurn ==
                turnNumber;
        }

        public bool IsMandatoryCleanupResolved(
            int turnNumber)
        {
            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            return lastResolvedMandatoryCleanupTurn ==
                turnNumber;
        }

        public bool IsCardCleanupComplete(
            int turnNumber)
        {
            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            if (GetOperationBlockReason().HasValue)
                return false;

            return IsCleanupExchangeResolved(turnNumber) &&
                IsMandatoryCleanupResolved(turnNumber) &&
                !player.RequiresHandCleanup;
        }

        internal bool CanResolveMandatoryCleanup(
    int turnNumber)
        {
            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            if (GetOperationBlockReason().HasValue)
                return false;

            if (turnNumber <= lastResolvedMandatoryCleanupTurn)
                return false;

            if (!IsCleanupExchangeResolved(turnNumber))
                return false;

            return true;
        }

        internal bool CanResolveMandatoryCleanup(
            int turnNumber,
            IReadOnlyList<int> selectedInstanceIds)
        {
            if (!CanResolveMandatoryCleanup(turnNumber))
                return false;

            return player.Cards.HandCleanup
                .CanResolveCleanup(selectedInstanceIds);
        }

        internal IReadOnlyList<CardInstance>
            GetEligibleMandatoryCleanupCards(
                int turnNumber)
        {
            if (!CanResolveMandatoryCleanup(turnNumber))
                return Array.Empty<CardInstance>();

            if (!player.RequiresHandCleanup)
                return Array.Empty<CardInstance>();

            return player.GetCardsInZone(CardZone.Hand);
        }

        internal PlayerCleanupResult ResolveMandatoryCleanup(
    int turnNumber,
    IReadOnlyList<int> selectedInstanceIds)
        {
            if (turnNumber < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(turnNumber));
            }

            int handCountBefore = player.HandCount;
            int handLimit = player.HandLimit;

            PlayerCleanupResult Finish(
                PlayerCardOperationOutcome outcome,
                HandCleanupResult cleanupResult = null)
            {
                return new PlayerCleanupResult(
                    OwnerId,
                    turnNumber,
                    outcome,
                    handCountBefore,
                    player.HandCount,
                    handLimit,
                    cleanupResult);
            }

            var blockReason =
                GetOperationBlockReason();

            if (blockReason.HasValue)
                return Finish(blockReason.Value);

            if (turnNumber <= lastResolvedMandatoryCleanupTurn)
            {
                return Finish(
                    PlayerCardOperationOutcome.AlreadyResolved);
            }

            if (!IsCleanupExchangeResolved(turnNumber))
            {
                return Finish(
                    PlayerCardOperationOutcome.PrerequisiteNotMet);
            }

            isResolving = true;

            try
            {
                HandCleanupResult cleanupResult =
                    player.Cards.HandCleanup.ResolveCleanup(
                        selectedInstanceIds);

                switch (cleanupResult.Outcome)
                {
                    case HandCleanupOutcome.Completed:
                    case HandCleanupOutcome.NoCleanupRequired:

                        lastResolvedMandatoryCleanupTurn =
                            turnNumber;

                        // Compare against the ordinary five-card limit under
                        // the SAME capacity modifiers. A query or temporary
                        // over-capacity hand does not constitute ability use.
                        if (player.Fighter.AbilityType ==
                                FighterAbilityType.IncreasedHandLimit &&
                            player.HandCount > player.Cards.Hand.CapacityModifiers
                                .CalculateEffectiveLimit(5))
                        {
                            OnFighterAbilityCommitted?.Invoke(this,
                                FighterAbilityType.IncreasedHandLimit, null, turnNumber);
                        }

                        return Finish(
                            PlayerCardOperationOutcome.Completed,
                            cleanupResult);

                    case HandCleanupOutcome.InvalidSelection:

                        return Finish(
                            PlayerCardOperationOutcome
                                .InvalidCardSelection,
                            cleanupResult);

                    case HandCleanupOutcome.TransactionRejected:

                        return Finish(
                            PlayerCardOperationOutcome
                                .TransactionRejected,
                            cleanupResult);

                    default:

                        throw new InvalidOperationException(
                            "Unsupported hand cleanup outcome.");
                }
            }
            finally
            {
                isResolving = false;
            }
        }
    }
}
