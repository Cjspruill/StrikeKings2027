using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed class PlayerDeckInitializer
    {
        private readonly DeckBuilder deckBuilder;

        private readonly CardInstanceIdAllocator
            idAllocator;

        private readonly CardZoneManager zoneManager;

        private bool isInitializing;

        public PlayerDeckInitializer(
            CardDatabase database,
            CardInstanceIdAllocator idAllocator,
            CardZoneManager zoneManager)
        {
            if (database == null)
            {
                throw new ArgumentNullException(
                    nameof(database));
            }

            this.idAllocator = idAllocator ??
                throw new ArgumentNullException(
                    nameof(idAllocator));

            this.zoneManager = zoneManager ??
                throw new ArgumentNullException(
                    nameof(zoneManager));

            deckBuilder = new DeckBuilder(
                database,
                StrikeKingsDeckManifest.CreateRules());
        }

        internal PlayerDeckInitializationResult Initialize(
            PlayerState player)
        {
            if (player == null)
            {
                throw new ArgumentNullException(
                    nameof(player));
            }

            if (!ReferenceEquals(
                player.ZoneManager,
                zoneManager))
            {
                throw new ArgumentException(
                    "Player must share the initialization registry.",
                    nameof(player));
            }

            PlayerDeckInitializationResult Finish(
                PlayerDeckInitializationOutcome outcome,
                int registeredCount = 0)
            {
                return new PlayerDeckInitializationResult(
                    player.PlayerId,
                    outcome,
                    registeredCount);
            }

            if (isInitializing)
            {
                return Finish(
                    PlayerDeckInitializationOutcome
                        .InitializationInProgress);
            }

            if (player.IsDisposed ||
                player.Cards.IsDisposed ||
                player.Cards.Deck.IsDisposed)
            {
                return Finish(
                    PlayerDeckInitializationOutcome
                        .PlayerDisposed);
            }

            if (!player.IsActive)
            {
                return Finish(
                    PlayerDeckInitializationOutcome
                        .PlayerDefeated);
            }

            if (HasRegisteredCards(player.PlayerId))
            {
                return Finish(
                    PlayerDeckInitializationOutcome
                        .PlayerAlreadyHasCards);
            }

            isInitializing = true;

            try
            {
                // Validate the complete authoritative deck
                // before allocating runtime identities.
                IReadOnlyList<CardData> definitions =
                    deckBuilder.Build();

                if (!idAllocator.CanAllocate(
                    definitions.Count))
                {
                    return Finish(
                        PlayerDeckInitializationOutcome
                            .InsufficientInstanceIds);
                }

                IReadOnlyList<int> instanceIds =
                    idAllocator.AllocateBatch(
                        definitions.Count);

                var requests =
                    new List<CardRegistrationRequest>(
                        definitions.Count);

                for (int i = 0; i < definitions.Count; i++)
                {
                    var card = new CardInstance(
                        instanceIds[i],
                        player.PlayerId,
                        definitions[i]);

                    requests.Add(
                        new CardRegistrationRequest(
                            card,
                            CardZone.DrawPile));
                }

                bool committed =
                    zoneManager.TryRegisterCards(
                        requests);

                if (!committed)
                {
                    return Finish(
                        PlayerDeckInitializationOutcome
                            .RegistrationRejected);
                }

                player.Cards.Deck.Shuffle();

                return Finish(
                    PlayerDeckInitializationOutcome
                        .Initialized,
                    definitions.Count);
            }
            finally
            {
                isInitializing = false;
            }
        }

        private bool HasRegisteredCards(int ownerId)
        {
            foreach (CardZone zone in
                Enum.GetValues(typeof(CardZone)))
            {
                if (zone == CardZone.None)
                    continue;

                if (zoneManager.GetZoneCount(
                    ownerId,
                    zone) > 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}