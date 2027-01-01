using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;
using StrikeKings.Infrastructure;

namespace StrikeKings.Presentation
{
    public sealed class PresentationEnergyCard
    {
        public PresentationCardIdentity Identity { get; }
        public string CardId { get; }
        public string DisplayName { get; }
        public int OwnerId { get; }
        public PresentationZone Zone { get; }

        internal PresentationEnergyCard(Guid matchId, int ownerId, ReleaseSceneEnergyCard card,
            PresentationZone zone = PresentationZone.Energy)
        {
            Identity = new PresentationCardIdentity(matchId, card.InstanceId);
            OwnerId = ownerId;
            CardId = card.CardId;
            DisplayName = card.DisplayName;
            Zone = zone;
        }
    }

    public sealed class PresentationBoardParticipant
    {
        // Source contains only detached, publicly observable values.
        public ReleaseSceneBoardParticipant PublicState { get; }
        public int PlayerId => PublicState.PlayerId;
        public int AvailableEnergy => EnergyCards.Count;
        public IReadOnlyList<PresentationEnergyCard> EnergyCards { get; }
        // Publicly observed energy subset only; not full discard contents.
        public IReadOnlyList<PresentationEnergyCard> ObservedDiscardEnergyCards { get; }

        internal PresentationBoardParticipant(Guid matchId, ReleaseSceneBoardParticipant source)
        {
            PublicState = source;
            EnergyCards = Array.AsReadOnly(source.EnergyCards
                .Select(card => new PresentationEnergyCard(matchId, source.PlayerId, card)).ToArray());
            ObservedDiscardEnergyCards = Array.AsReadOnly(source.ObservedDiscardEnergyCards
                .Select(card => new PresentationEnergyCard(matchId, source.PlayerId, card,
                    PresentationZone.DeckAndDiscard)).ToArray());
        }
    }

    // Seat-neutral until an authorized viewer is chosen by later integration.
    // No private cards, interaction permissions, runtime objects or commands.
    public sealed class PresentationBoardSnapshot
    {
        public Guid MatchId { get; }
        public MatchStatus Status { get; }
        public MatchPhase Phase { get; }
        public int TurnNumber { get; }
        public int RoundNumber { get; }
        public int? ActivePlayerId { get; }
        public int? WinnerPlayerId { get; }
        public PresentationBoardParticipant PlayerOne { get; }
        public PresentationBoardParticipant PlayerTwo { get; }

        private PresentationBoardSnapshot(ReleaseSceneBoardSnapshot source)
        {
            MatchId = source.MatchId;
            Status = source.Status;
            Phase = source.Phase;
            TurnNumber = source.TurnNumber;
            RoundNumber = source.RoundNumber;
            ActivePlayerId = source.ActivePlayerId;
            WinnerPlayerId = source.WinnerPlayerId;
            PlayerOne = new PresentationBoardParticipant(MatchId, source.PlayerOne);
            PlayerTwo = new PresentationBoardParticipant(MatchId, source.PlayerTwo);
        }

        public static PresentationBoardSnapshot FromPublicState(ReleaseSceneBoardSnapshot source)
            => source == null ? null : new PresentationBoardSnapshot(source);

        public PresentationBoardParticipant FindParticipant(int playerId)
            => PlayerOne.PlayerId == playerId ? PlayerOne :
                PlayerTwo.PlayerId == playerId ? PlayerTwo : null;
    }
}
