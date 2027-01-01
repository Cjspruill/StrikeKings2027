using System;
using System.Collections.Generic;
using System.Linq;

namespace StrikeKings.Core
{
    // Immutable, historical view of one authorized decision. Retaining a
    // snapshot does not retain authority to act. P07 still checks the
    // participant, context, current legality, and timing at submission.
    internal sealed class PlayerDecisionSnapshot
    {
        internal int PlayerId => LegalActions.PlayerId;
        internal GameCommandContext Context => LegalActions.Context;
        internal int TurnOwnerId { get; }
        internal LegalActionSet LegalActions { get; }
        internal PlayerDecisionPublicState Self { get; }
        internal PlayerDecisionPublicState Opponent { get; }
        internal PlayerDecisionReaction Reaction { get; }

        private bool attackCompositionCaptured;
        private AttackCompositionCatalog attackComposition;

        // All selection adapters share the same immutable snapshot catalogue.
        // Lazy creation avoids doing attack work for non-attack decisions.
        internal AttackCompositionCatalog AttackComposition
        {
            get
            {
                if (!attackCompositionCaptured)
                {
                    attackComposition = AttackCompositionCatalog.FromDecision(this);
                    attackCompositionCaptured = true;
                }
                return attackComposition;
            }
        }

        // Index refers to the original authority list, never a filtered-list
        // position. Non-ordinary actions retain their existing contracts.
        internal bool IsSelectableAction(int index)
        {
            if (index < 0 || index >= LegalActions.Commands.Count) return false;
            var command = LegalActions.Commands[index];
            return command != null &&
                (command.Type != GameCommandType.DeclareAttackSequence ||
                 (AttackComposition?.IsReachableActionIndex(index) ?? false));
        }


        // In readiness/claim-only views, the participant gets action
        // controls but not their private card identities or choices.
        internal bool PrivateCardsVisible { get; }
        internal IReadOnlyList<PlayerDecisionCard> OwnHand { get; }
        internal IReadOnlyList<PlayerDecisionCard> OwnDiscard { get; }
        internal IReadOnlyList<PlayerDecisionCard> OwnCommittedAttacks { get; }
        internal IReadOnlyList<PlayerDecisionCard> OwnResolvingCards { get; }

        internal int OwnHandLimit { get; }
        internal int OwnRemainingEnergyPlacementAllowance { get; }
        internal int OwnAttackAbilityUses { get; }
        internal int OwnTurnAbilityUses { get; }
        internal int OwnRoundAbilityUses { get; }
        internal int OwnMatchAbilityUses { get; }

        internal PlayerDecisionSnapshot(
            LegalActionSet actions,
            PlayerState self,
            PlayerState opponent,
            int turnOwnerId,
            PlayerDecisionReaction reaction)
        {
            if (actions == null)
                throw new ArgumentNullException(nameof(actions));
            if (self == null)
                throw new ArgumentNullException(nameof(self));
            if (opponent == null)
                throw new ArgumentNullException(nameof(opponent));
            if (!actions.Context.IsValid || !actions.HasActions ||
                self.PlayerId != actions.PlayerId || self.PlayerId == opponent.PlayerId ||
                (turnOwnerId != self.PlayerId && turnOwnerId != opponent.PlayerId))
                throw new ArgumentException("A valid participant-scoped decision is required.");

            LegalActions = actions;
            TurnOwnerId = turnOwnerId;
            Self = new PlayerDecisionPublicState(self);
            Opponent = new PlayerDecisionPublicState(opponent);
            Reaction = reaction;

            PrivateCardsVisible = reaction == null ||
                reaction.State == ReactionWindowState.Claimed;

            OwnHand = CopyOwnZone(self, CardZone.Hand, PrivateCardsVisible);
            OwnDiscard = CopyOwnZone(self, CardZone.DiscardPile, PrivateCardsVisible);
            OwnCommittedAttacks = CopyOwnZone(self, CardZone.CommittedAttack, PrivateCardsVisible);
            OwnResolvingCards = CopyOwnZone(self, CardZone.Resolving, PrivateCardsVisible);

            OwnHandLimit = self.HandLimit;
            OwnRemainingEnergyPlacementAllowance = self.Energy.RemainingPlacementAllowance;
            OwnAttackAbilityUses = self.Fighter.AttackAbilityUses;
            OwnTurnAbilityUses = self.Fighter.TurnAbilityUses;
            OwnRoundAbilityUses = self.Fighter.RoundAbilityUses;
            OwnMatchAbilityUses = self.Fighter.MatchAbilityUses;
        }

        internal PlayerDecisionCard FindOwnCard(int instanceId)
        {
            // No live lookup and no fall-through to any hidden zone.
            return OwnHand.Concat(OwnDiscard).Concat(OwnCommittedAttacks)
                .Concat(OwnResolvingCards).FirstOrDefault(card => card.InstanceId == instanceId);
        }

        private static IReadOnlyList<PlayerDecisionCard> CopyOwnZone(
            PlayerState player, CardZone zone, bool expose)
        {
            if (!expose)
                return Array.Empty<PlayerDecisionCard>();

            // Sort by instance identity, not live list/deck/discard order.
            // The actual cleanup order remains the participant's choice.
            var result = new List<PlayerDecisionCard>();
            foreach (CardInstance card in player.GetCardsInZone(zone).OrderBy(card => card.InstanceId))
                result.Add(new PlayerDecisionCard(card, zone));

            return result.AsReadOnly();
        }
    }
}

