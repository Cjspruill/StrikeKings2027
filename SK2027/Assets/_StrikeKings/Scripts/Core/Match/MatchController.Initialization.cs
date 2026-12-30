using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private bool isInitializingMatch;

        public bool IsInitializingMatch =>
            isInitializingMatch;

        public MatchInitializationResult InitializeMatch()
        {
            PlayerDeckInitializationResult playerOneDeck = null;
            PlayerDeckInitializationResult playerTwoDeck = null;

            StartingHandInitializationResult playerOneHand = null;
            StartingHandInitializationResult playerTwoHand = null;

            MatchInitializationResult Finish(
                MatchInitializationOutcome outcome,
                int? openingPlayerId = null,
                string errorMessage = null)
            {
                return new MatchInitializationResult(
                    outcome,
                    playerOneDeck,
                    playerTwoDeck,
                    playerOneHand,
                    playerTwoHand,
                    openingPlayerId,
                    errorMessage);
            }

            MatchInitializationResult Abort(
                MatchInitializationOutcome outcome)
            {
                Match.TryAbortMatch();

                return Finish(outcome);
            }

            if (IsDisposed)
            {
                return Finish(
                    MatchInitializationOutcome.InvalidContext);
            }

            if (isInitializingMatch || GameplayObserverMutationGuard.IsActive)
            {
                return Finish(
                    MatchInitializationOutcome.InitializationInProgress);
            }

            if (Match.Status != MatchStatus.NotStarted)
            {
                return Finish(
                    MatchInitializationOutcome.InvalidContext);
            }

            if (!HasValidInitializationState())
            {
                return Finish(
                    MatchInitializationOutcome.InvalidStartingState);
            }

            isInitializingMatch = true;

            try
            {
                // Validate the authoritative catalog before
                // registering cards or beginning the match.
                try
                {
                    var builder = new DeckBuilder(
                        Settings.CardDatabase,
                        StrikeKingsDeckManifest.CreateRules());

                    builder.Build();
                }
                catch (InvalidOperationException exception)
                {
                    return Finish(
                        MatchInitializationOutcome.InvalidCatalog,
                        errorMessage: exception.Message);
                }

                if (!Match.TryBeginInitialization())
                {
                    return Finish(
                        MatchInitializationOutcome.InvalidContext);
                }

                var allocator =
                    new CardInstanceIdAllocator();

                var deckInitializer =
                    new PlayerDeckInitializer(
                        Settings.CardDatabase,
                        allocator,
                        ZoneManager);

                var handInitializer =
                    new StartingHandInitializer();

                playerOneDeck =
                    deckInitializer.Initialize(PlayerOne);

                if (!playerOneDeck.Success)
                {
                    return Abort(
                        MatchInitializationOutcome.DeckInitializationFailed);
                }

                if (Match.Status != MatchStatus.Initializing)
                {
                    return Abort(
                        MatchInitializationOutcome.InitializationInterrupted);
                }

                playerTwoDeck =
                    deckInitializer.Initialize(PlayerTwo);

                if (!playerTwoDeck.Success)
                {
                    return Abort(
                        MatchInitializationOutcome.DeckInitializationFailed);
                }

                if (Match.Status != MatchStatus.Initializing)
                {
                    return Abort(
                        MatchInitializationOutcome.InitializationInterrupted);
                }

                if (!TryApplyDevelopmentOpeningHands())
                {
                    return Abort(MatchInitializationOutcome.StartingHandInitializationFailed);
                }

                playerOneHand =
                    handInitializer.Initialize(PlayerOne);

                if (!playerOneHand.Success)
                {
                    return Abort(
                        MatchInitializationOutcome
                            .StartingHandInitializationFailed);
                }

                if (Match.Status != MatchStatus.Initializing)
                {
                    return Abort(
                        MatchInitializationOutcome.InitializationInterrupted);
                }

                playerTwoHand =
                    handInitializer.Initialize(PlayerTwo);

                if (!playerTwoHand.Success)
                {
                    return Abort(
                        MatchInitializationOutcome
                            .StartingHandInitializationFailed);
                }

                if (Match.Status != MatchStatus.Initializing)
                {
                    return Abort(
                        MatchInitializationOutcome.InitializationInterrupted);
                }

                NotifyDevelopmentOpeningEvidence(playerOneHand, playerTwoHand);

                int openingPlayerId =
                    ResolveOpeningPlayerId();

                if (!Match.TryActivate(openingPlayerId))
                {
                    return Abort(
                        MatchInitializationOutcome.ActivationRejected);
                }

                return Finish(
                    MatchInitializationOutcome.Initialized,
                    openingPlayerId);
            }
            catch
            {
                if (Match.Status == MatchStatus.Initializing)
                {
                    Match.TryAbortMatch();
                }

                throw;
            }
            finally
            {
                ClearDevelopmentOpeningEvidenceObserver();
                isInitializingMatch = false;
            }
        }

        private bool HasValidInitializationState()
        {
            if (Match.IsResolving ||
                !TurnManager.AreParticipantsAvailable())
            {
                return false;
            }

            if (ZoneManager.RegisteredCardCount != 0)
                return false;

            if (PlayerOne.Cards.IsStartingHandInitialized ||
                PlayerTwo.Cards.IsStartingHandInitialized)
            {
                return false;
            }

            if (!PlayerOne.Durability.IsAtMaximum ||
                !PlayerTwo.Durability.IsAtMaximum)
            {
                return false;
            }

            return PlayerOne.Energy.AvailableEnergy == 0 &&
                PlayerTwo.Energy.AvailableEnergy == 0;
        }

        private int ResolveOpeningPlayerId()
        {
            return Randomness.OpeningPlayerIndex == 0
                ? PlayerOne.PlayerId
                : PlayerTwo.PlayerId;
        }
    }
}
