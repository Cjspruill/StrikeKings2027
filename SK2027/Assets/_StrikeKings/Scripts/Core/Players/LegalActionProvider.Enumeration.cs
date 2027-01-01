using System;
using System.Collections.Generic;
using System.Linq;

namespace StrikeKings.Core
{
    internal sealed partial class LegalActionProvider
    {
        private static readonly AttackTier[] AssignableAttackTiers =
        {
            AttackTier.Tier1,
            AttackTier.Tier2,
            AttackTier.Tier3
        };

        // The authority supplies currentContext, after advancing any due
        // reaction time. Discovery never advances timers or gameplay RNG.
        // Payload order is stable; command IDs are freshly generated.
        internal LegalActionSet GetLegalActions(
            int playerId, GameCommandContext currentContext)
        {
            var commands = new List<GameCommand>();
            int? requiredCleanupCount = null;
            IReadOnlyList<int> cleanupCardIds = Array.Empty<int>();

            LegalActionSet Snapshot() =>
                new LegalActionSet(playerId, currentContext, commands,
                    requiredCleanupCount, cleanupCardIds);

            if (!IsCurrentContext(currentContext) ||
                !controller.Match.TryGetPlayer(playerId, out PlayerState player) ||
                player.IsDisposed || !player.IsActive ||
                controller.Reactions.DecisionOwnerId != playerId)
            {
                return Snapshot();
            }

            bool Add(GameCommand command)
            {
                if (!IsLegal(command, currentContext))
                    return false;

                commands.Add(command);
                return true;
            }

            void AddTurn(GameCommandType type)
            {
                Add(GameCommand.CreateTurnAction(
                    Guid.NewGuid(), playerId, currentContext, type));
            }

            void AddCard(GameCommandType type, int cardId)
            {
                Add(GameCommand.CreateCardAction(
                    Guid.NewGuid(), playerId, currentContext, type, cardId));
            }

            // A reserved reaction exclusively owns the decision. Do not
            // read turn cards, and never expose unclaimed reaction offers.
            if (controller.HasPendingReactionDecision)
            {
                EnumerateReactionActions(playerId, currentContext, Add);
                return Snapshot();
            }

            if (!controller.Reactions.CanProcessTurnDecision(playerId))
                return Snapshot();

            switch (currentContext.Phase)
            {
                case MatchPhase.BeginDraw:
                    AddTurn(GameCommandType.BeginDraw);
                    break;

                case MatchPhase.EnergyPlacement:
                    foreach (CardInstance card in player.GetCardsInZone(CardZone.Hand)
                        .Where(item => item.CardType == CardType.Energy)
                        .OrderBy(item => item.InstanceId))
                    {
                        AddCard(GameCommandType.PlaceEnergy, card.InstanceId);
                    }

                    AddTurn(GameCommandType.CompleteEnergyPhase);
                    break;

                case MatchPhase.Attack:
                    EnumerateAttackActions(player, currentContext, Add);

                    foreach (CardInstance card in player.GetCardsInZone(CardZone.Hand)
                        .Where(item => item.CardType == CardType.NowOrNever)
                        .OrderBy(item => item.InstanceId))
                    {
                        AddCard(GameCommandType.PlayNowOrNever, card.InstanceId);
                    }

                    AddTurn(GameCommandType.CompleteAttackPhase);
                    break;

                case MatchPhase.Cleanup:
                    // A skip is a distinct decision, including when the
                    // exchange is unavailable or forbidden after a failure.
                    Add(GameCommand.ResolveCleanupExchange(
                        Guid.NewGuid(), playerId, currentContext, null));

                    foreach (CardInstance card in controller
                        .GetEligibleCleanupExchangeCards(playerId)
                        .OrderBy(item => item.InstanceId))
                    {
                        Add(GameCommand.ResolveCleanupExchange(
                            Guid.NewGuid(), playerId, currentContext, card.InstanceId));
                    }

                    // Cleanup selections are all distinct hand cards, with
                    // an exact count. Check a representative selection with
                    // the live validator before offering the selection contract.
                    int? count = controller.GetRequiredCleanupDiscardCount(playerId);
                    if (count.HasValue)
                    {
                        int[] eligible = controller.GetEligibleMandatoryCleanupCards(playerId)
                            .Select(item => item.InstanceId)
                            .OrderBy(id => id)
                            .ToArray();

                        if (count.Value >= 0 && count.Value <= eligible.Length &&
                            IsLegal(GameCommand.ResolveMandatoryCleanup(
                                Guid.NewGuid(), playerId, currentContext,
                                eligible.Take(count.Value).ToArray()), currentContext))
                        {
                            requiredCleanupCount = count;
                            cleanupCardIds = eligible;
                        }
                    }

                    break;

                case MatchPhase.End:
                    AddTurn(GameCommandType.CompleteEndPhase);
                    break;
            }

            // The fighter exception is available between resolved own-turn
            // actions only. Step 10.3.1 owns the precise phase restrictions.
            if (currentContext.Phase == MatchPhase.EnergyPlacement ||
                currentContext.Phase == MatchPhase.Attack ||
                currentContext.Phase == MatchPhase.Cleanup)
            {
                foreach (CardInstance card in player.CardOperations
                    .GetEligibleCyrusRetrievalCards()
                    .OrderBy(item => item.InstanceId))
                {
                    AddCard(GameCommandType.RetrieveDiscardedEnergy, card.InstanceId);
                }
            }

            return Snapshot();
        }

        private void EnumerateReactionActions(
            int playerId,
            GameCommandContext context,
            Func<GameCommand, bool> add)
        {
            ReactionManager manager = controller.Reactions;
            int? windowId = manager.CurrentWindowId;

            if (!windowId.HasValue)
                return;

            void TryAction(GameCommandType type)
            {
                add(GameCommand.CreateReactionAction(
                    Guid.NewGuid(), playerId, context, type, windowId.Value));
            }

            TryAction(GameCommandType.ConfirmReactionReadiness);
            TryAction(GameCommandType.ClaimReaction);
            TryAction(GameCommandType.DeclineReaction);

            // This API only reveals choices after the authorized player
            // claims. Submit validation is still applied to each variant.
            foreach (ReactionChoice choice in manager
                .GetClaimedChoices(windowId.Value, playerId)
                .OrderBy(item => item.CardInstanceId)
                .ThenBy(item => item.Choice))
            {
                add(GameCommand.SelectReactionChoice(
                    Guid.NewGuid(), playerId, context, windowId.Value, choice));
            }
        }

        private void EnumerateAttackActions(
            PlayerState player,
            GameCommandContext context,
            Func<GameCommand, bool> add)
        {
            int playerId = player.PlayerId;
            int defenderId = controller.Match.GetOpponent(playerId).PlayerId;

            CardInstance[] attacks = player.GetCardsInZone(CardZone.Hand)
                .Where(item => item.CardType == CardType.Attack &&
                               item.Definition is AttackCardData)
                .OrderBy(item => item.InstanceId)
                .ToArray();

            bool canSubstitute = player.AbilityResolver
                .CanResolveAttackTierSubstitution();

            var prefix = new List<AttackSelection>(
                AttackSequenceSelection.MaximumCardCount);
            var selectedIds = new HashSet<int>();

            bool AddSequence() =>
                add(GameCommand.DeclareAttackSequence(
                    Guid.NewGuid(), playerId, context, defenderId,
                    new AttackSequenceSelection(prefix)));

            void Expand()
            {
                foreach (CardInstance card in attacks)
                {
                    if (!selectedIds.Add(card.InstanceId))
                        continue;

                    var definition = (AttackCardData)card.Definition;

                    foreach (AttackTier tier in AssignableAttackTiers)
                    {
                        // Prune descending prefixes before constructing commands.
                        // The live validator independently checks the same rule.
                        if (prefix.Count > 0 && !AttackSequenceSelection.CanFollowTier(
                                prefix[prefix.Count - 1].AssignedTier, tier))
                            continue;

                        bool printed = definition.IsEligibleForTier(tier);

                        // Substitution can only be the last link, and only
                        // after a printed first card. The live validator
                        // decides if the chain can actually qualify.
                        if (!printed && (!canSubstitute || prefix.Count == 0))
                            continue;

                        prefix.Add(new AttackSelection(
                            card.InstanceId, tier, !printed));

                        bool legal = AddSequence();

                        // Declaration legality remains prefix-monotonic with
                        // nonnegative projected individual costs: appending
                        // cannot repair an over-budget or invalid prefix.
                        // Live per-attempt payment remains independently checked.
                        if (legal && printed &&
                            prefix.Count < AttackSequenceSelection.MaximumCardCount)
                        {
                            Expand();
                        }

                        prefix.RemoveAt(prefix.Count - 1);
                    }

                    selectedIds.Remove(card.InstanceId);
                }
            }

            Expand();
        }
    }
}
