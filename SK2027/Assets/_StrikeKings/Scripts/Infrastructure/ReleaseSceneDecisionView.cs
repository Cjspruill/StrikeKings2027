using System;
using System.Collections.Generic;
using System.Linq;
using StrikeKings.Core;

namespace StrikeKings.Infrastructure
{
    public sealed class ReleaseSceneCardView
    {
        public int InstanceId { get; }
        public string CardId { get; }
        public string DisplayName { get; }
        public CardType CardType { get; }
        public int? PrintedEnergyCost { get; }
        public int? PrintedAccuracy { get; }
        public int? PrintedDamage { get; }

        internal ReleaseSceneCardView(PlayerDecisionCard card)
        {
            InstanceId = card.InstanceId;
            CardId = card.CardId;
            DisplayName = card.DisplayName;
            CardType = card.CardType;
            PrintedEnergyCost = card.PrintedEnergyCost;
            PrintedAccuracy = card.PrintedAccuracy;
            PrintedDamage = card.PrintedDamage;
        }
    }

    public sealed class ReleaseSceneParticipantView
    {
        public int PlayerId { get; }
        public string FighterName { get; }
        public int Durability { get; }
        public int MaxDurability { get; }
        public int AvailableEnergy { get; }
        public int HandCount { get; }
        public int DeckCount { get; }
        public int DiscardCount { get; }

        internal ReleaseSceneParticipantView(PlayerDecisionPublicState state)
        {
            PlayerId = state.PlayerId;
            FighterName = state.FighterName;
            Durability = state.Durability;
            MaxDurability = state.MaxDurability;
            AvailableEnergy = state.AvailableEnergy;
            HandCount = state.HandCount;
            DeckCount = state.DeckCount;
            DiscardCount = state.DiscardCount;
        }
    }

    // Read-only candidate description. No GameCommand or runtime card reference.
    public sealed class ReleaseSceneActionView
    {
        public int Index { get; }
        public GameCommandType Type { get; }
        public int? CardInstanceId { get; }
        public IReadOnlyList<AttackSelection> AttackSelections { get; }
        public ReactionChoice? ReactionChoice { get; }

        internal ReleaseSceneActionView(int index, GameCommand command, bool visible)
        {
            Index = index;
            Type = command.Type;
            CardInstanceId = visible ? command.CardInstanceId : null;
            AttackSelections = Array.AsReadOnly(visible && command.AttackSequence != null
                ? command.AttackSequence.Selections.ToArray() : Array.Empty<AttackSelection>());
            ReactionChoice = visible ? command.SelectedReactionChoice : null;
        }
    }

    // Historical, immutable projection of exactly one authorized decision.
    // Presentation must discard it when the host's CurrentDecision changes.
    public sealed class ReleaseSceneDecisionView
    {
        public GameCommandContext Context { get; }
        public int PlayerId { get; }
        public int TurnOwnerId { get; }
        public bool PrivateCardsVisible { get; }
        public ReleaseSceneParticipantView Self { get; }
        public ReleaseSceneParticipantView Opponent { get; }
        public IReadOnlyList<ReleaseSceneCardView> OwnHand { get; }
        public IReadOnlyList<ReleaseSceneCardView> OwnDiscard { get; }
        public IReadOnlyList<ReleaseSceneActionView> Actions { get; }
        public AttackCompositionCatalog AttackComposition { get; }
        public int? RequiredCleanupDiscardCount { get; }
        public IReadOnlyList<int> EligibleCleanupCardIds { get; }
        public ReactionWindowState? ReactionState { get; }
        public double? RemainingClaimSecondsAtCapture { get; }
        public double CapturedAtSeconds { get; }

        internal ReleaseSceneDecisionView(PlayerDecisionSnapshot snapshot, double now)
        {
            Context = snapshot.Context;
            PlayerId = snapshot.PlayerId;
            TurnOwnerId = snapshot.TurnOwnerId;
            PrivateCardsVisible = snapshot.PrivateCardsVisible;
            Self = new ReleaseSceneParticipantView(snapshot.Self);
            Opponent = new ReleaseSceneParticipantView(snapshot.Opponent);
            OwnHand = Copy(snapshot.OwnHand, PrivateCardsVisible);
            OwnDiscard = Copy(snapshot.OwnDiscard, PrivateCardsVisible);
            AttackComposition = snapshot.AttackComposition;
            // Preserve authority indices despite filtering unreachable
            // assignments from legacy keyboard/gamepad traversal and UI.
            Actions = Array.AsReadOnly(Enumerable.Range(0, snapshot.LegalActions.Commands.Count)
                .Where(snapshot.IsSelectableAction)
                .Select(index => new ReleaseSceneActionView(index, snapshot.LegalActions.Commands[index], PrivateCardsVisible))
                .Where(a => PrivateCardsVisible || a.Type == GameCommandType.ConfirmReactionReadiness ||
                    a.Type == GameCommandType.ClaimReaction || a.Type == GameCommandType.DeclineReaction).ToArray());
            RequiredCleanupDiscardCount = PrivateCardsVisible ? snapshot.LegalActions.RequiredCleanupDiscardCount : null;
            EligibleCleanupCardIds = Array.AsReadOnly(PrivateCardsVisible
                ? snapshot.LegalActions.EligibleMandatoryCleanupCardIds.ToArray() : Array.Empty<int>());
            ReactionState = snapshot.Reaction?.State;
            RemainingClaimSecondsAtCapture = snapshot.Reaction?.RemainingClaimSeconds;
            CapturedAtSeconds = now;
        }

        private static IReadOnlyList<ReleaseSceneCardView> Copy(
            IReadOnlyList<PlayerDecisionCard> cards, bool visible)
            => Array.AsReadOnly(visible ? cards.Select(c => new ReleaseSceneCardView(c)).ToArray()
                : Array.Empty<ReleaseSceneCardView>());
    }
}

