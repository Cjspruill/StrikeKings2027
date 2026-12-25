using System;

namespace StrikeKings.Core
{
    public sealed class StartingHandInitializer
    {
        public const int StartingHandSize = 5;

        private bool isInitializing;

        internal StartingHandInitializationResult Initialize(
            PlayerState player)
        {
            if (player == null)
            {
                throw new ArgumentNullException(
                    nameof(player));
            }

            StartingHandInitializationResult Finish(
                StartingHandInitializationOutcome outcome)
            {
                return new StartingHandInitializationResult(
                    player.PlayerId,
                    outcome,
                    Array.Empty<CardInstance>());
            }

            if (isInitializing)
            {
                return Finish(
                    StartingHandInitializationOutcome
                        .InitializationInProgress);
            }

            if (player.IsDisposed ||
                player.Cards.IsDisposed ||
                player.Cards.Deck.IsDisposed)
            {
                return Finish(
                    StartingHandInitializationOutcome
                        .PlayerDisposed);
            }

            if (!player.IsActive)
            {
                return Finish(
                    StartingHandInitializationOutcome
                        .PlayerDefeated);
            }

            if (player.Cards.IsStartingHandInitialized)
            {
                return Finish(
                    StartingHandInitializationOutcome
                        .AlreadyInitialized);
            }

            if (!HasValidStartingState(player))
            {
                return Finish(
                    StartingHandInitializationOutcome
                        .InvalidStartingState);
            }

            isInitializing = true;

            try
            {
                // Opening draws do not use deck refresh,
                // turn abilities, or cleanup capacity.
                DrawResult result =
                    player.Cards.Deck.DrawCards(
                        StartingHandSize);

                if (!result.IsComplete)
                {
                    return Finish(
                        StartingHandInitializationOutcome
                            .TransactionRejected);
                }

                player.Cards.MarkStartingHandInitialized();

                return new StartingHandInitializationResult(
                    player.PlayerId,
                    StartingHandInitializationOutcome
                        .Initialized,
                    result.DrawnCards);
            }
            finally
            {
                isInitializing = false;
            }
        }

        private static bool HasValidStartingState(
            PlayerState player)
        {
            if (player.DeckCount !=
                StrikeKingsDeckManifest.RequiredDeckSize)
            {
                return false;
            }

            foreach (CardZone zone in
                Enum.GetValues(typeof(CardZone)))
            {
                if (zone == CardZone.None ||
                    zone == CardZone.DrawPile)
                {
                    continue;
                }

                if (player.GetZoneCount(zone) != 0)
                    return false;
            }

            return true;
        }
    }
}