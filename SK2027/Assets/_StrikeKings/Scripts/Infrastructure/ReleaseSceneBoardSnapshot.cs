using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;

namespace StrikeKings.Infrastructure
{
    // Public information only. Never contains a runtime object or a private zone.
    public sealed class ReleaseSceneEnergyCard
    {
        public int InstanceId { get; }
        public string CardId { get; }
        public string DisplayName { get; }

        internal ReleaseSceneEnergyCard(CardInstance card)
        {
            InstanceId = card.InstanceId;
            CardId = card.CardId;
            DisplayName = card.Definition.DisplayName;
        }
    }

    public sealed class ReleaseSceneBoardParticipant
    {
        public int PlayerId { get; }
        public string FighterId { get; }
        public string FighterName { get; }
        public int Durability { get; }
        public int MaxDurability { get; }
        public int HandCount { get; }
        public int DeckCount { get; }
        public int DiscardCount { get; }
        public SpecialType? ActiveSpecial { get; }
        public FinisherType? ActiveFinisher { get; }
        public IReadOnlyList<ReleaseSceneEnergyCard> EnergyCards { get; }
        public int AvailableEnergy => EnergyCards.Count;
        // Only identities known from previously public energy that still
        // belong to this actual discard pile. NOT the full pile or its order.
        public IReadOnlyList<ReleaseSceneEnergyCard> ObservedDiscardEnergyCards { get; }

        internal ReleaseSceneBoardParticipant(PlayerState player, ReleaseSceneBoardParticipant previous = null)
        {
            var state = new PlayerDecisionPublicState(player);
            PlayerId = state.PlayerId;
            FighterId = state.FighterId;
            FighterName = state.FighterName;
            Durability = state.Durability;
            MaxDurability = state.MaxDurability;
            HandCount = state.HandCount;
            DeckCount = state.DeckCount;
            DiscardCount = state.DiscardCount;
            ActiveSpecial = state.ActiveSpecial != null && state.ActiveSpecial.IsActive
                ? (SpecialType?)state.ActiveSpecial.Special : null;
            ActiveFinisher = state.ActiveFinisher != null && state.ActiveFinisher.IsActive
                ? (FinisherType?)state.ActiveFinisher.Finisher : null;
            // The zone is authoritative. Stable visual ordering, not a spend policy.
            EnergyCards = Array.AsReadOnly(player.Energy.GetEnergyCards()
                .OrderBy(card => card.InstanceId)
                .Select(card => new ReleaseSceneEnergyCard(card)).ToArray());

            // Intersect the current discard zone with already public energy
            // identities. Never publish an unrelated discard card or a card
            // that has returned to a concealed zone. A fresh snapshot has no
            // historical knowledge. Returned cards do not carry zone order.
            if (previous == null || previous.PlayerId != PlayerId)
            {
                ObservedDiscardEnergyCards = Array.Empty<ReleaseSceneEnergyCard>();
            }
            else
            {
                var known = new HashSet<int>(previous.EnergyCards.Concat(previous.ObservedDiscardEnergyCards)
                    .Select(card => card.InstanceId));
                ObservedDiscardEnergyCards = Array.AsReadOnly(known.Count == 0
                    ? Array.Empty<ReleaseSceneEnergyCard>()
                    : player.GetCardsInZone(CardZone.DiscardPile)
                        .Where(card => known.Contains(card.InstanceId))
                        .OrderBy(card => card.InstanceId)
                        .Select(card => new ReleaseSceneEnergyCard(card)).ToArray());
            }
        }
    }

    // Main-thread historical snapshot. Capture after the host tick, never
    // inside gameplay event callbacks. Does not confer authority to submit input.
    public sealed class ReleaseSceneBoardSnapshot
    {
        public Guid MatchId { get; }
        public MatchStatus Status { get; }
        public MatchPhase Phase { get; }
        public int TurnNumber { get; }
        public int RoundNumber { get; }
        public int? ActivePlayerId { get; }
        public int? WinnerPlayerId { get; }
        public ReleaseSceneBoardParticipant PlayerOne { get; }
        public ReleaseSceneBoardParticipant PlayerTwo { get; }

        private ReleaseSceneBoardSnapshot(MatchController controller, ReleaseSceneBoardSnapshot previous)
        {
            MatchId = controller.MatchId;
            Status = controller.Status;
            Phase = controller.CurrentPhase;
            TurnNumber = controller.TurnNumber;
            RoundNumber = controller.RoundNumber;
            ActivePlayerId = controller.ActivePlayer?.PlayerId;
            WinnerPlayerId = controller.Winner?.PlayerId;
            bool sameMatch = previous != null && previous.MatchId == MatchId;
            PlayerOne = new ReleaseSceneBoardParticipant(controller.PlayerOne, sameMatch ? previous.PlayerOne : null);
            PlayerTwo = new ReleaseSceneBoardParticipant(controller.PlayerTwo, sameMatch ? previous.PlayerTwo : null);
        }

        // No session, pending stop, or disposed session means no usable board.
        // The host's private decision projection remains a separate boundary.
        public static ReleaseSceneBoardSnapshot Capture(ReleaseMatchSceneHost host)
            => Capture(host, null);

        // Pass only the immediately preceding public capture in the same
        // continuous visual generation. Resync callers must pass null.
        public static ReleaseSceneBoardSnapshot Capture(ReleaseMatchSceneHost host,
            ReleaseSceneBoardSnapshot previous)
        {
            if (host == null || host.StopPending) return null;
            var owned = host.OwnedSession;
            if (owned == null || owned.Session.IsDisposed) return null;
            var controller = owned.Session.Controller;
            if (controller.Status != MatchStatus.Active &&
                controller.Status != MatchStatus.Completed &&
                controller.Status != MatchStatus.Aborted) return null;
            return new ReleaseSceneBoardSnapshot(controller, previous);
        }
    }
}
