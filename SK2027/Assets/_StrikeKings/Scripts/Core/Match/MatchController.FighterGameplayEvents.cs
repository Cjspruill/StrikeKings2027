using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private void PublishCommittedFighterAbility(
            PlayerState owner, FighterAbilityType ability, CardInstance card = null,
            PlayerState target = null)
        {
            if (IsDisposed || !Match.IsActive || owner == null ||
                owner.Fighter.AbilityType != ability || ability == FighterAbilityType.None ||
                (!ReferenceEquals(owner, PlayerOne) && !ReferenceEquals(owner, PlayerTwo)) ||
                (card != null && card.OwnerId != owner.PlayerId))
                return;

            PublishGameplayRecord(GameplayEventType.FighterAbilityTriggered,
                turnNumber: TurnNumber, roundNumber: RoundNumber,
                sourcePlayerIndex: GetGameplayEventPlayerIndex(owner),
                targetPlayerIndex: target == null ? (int?)null : GetGameplayEventPlayerIndex(target),
                payload: new FighterAbilityGameplayEventPayload(
                    GetGameplayEventFighterId(owner), ability.ToString(),
                    card == null ? null : GetAttackEventCardId(card),
                    card == null ? (long?)null : card.InstanceId));
        }

        private void PublishCommittedCardAbility(PlayerCardOperationResolver resolver,
            FighterAbilityType ability, CardInstance card, int? operationTurn)
        {
            if (!Match.TryGetPlayer(resolver.OwnerId, out PlayerState owner) ||
                !ReferenceEquals(owner.CardOperations, resolver) ||
                !ReferenceEquals(ActivePlayer, owner) ||
                (operationTurn.HasValue && operationTurn.Value != TurnNumber))
                return;

            if (ability == FighterAbilityType.AdditionalTurnDraw &&
                CurrentPhase != MatchPhase.BeginDraw)
                return;
            if (ability == FighterAbilityType.IncreasedHandLimit &&
                CurrentPhase != MatchPhase.Cleanup)
                return;

            PublishCommittedFighterAbility(owner, ability, card);
        }

        private void PublishCommittedAdditionalSpecial(SpecialCardCommitment commitment)
        {
            if (!ReferenceEquals(commitment.Match, Match) ||
                !ReferenceEquals(SpecialCards.ActiveCommitment, commitment) ||
                !Match.TryGetPlayer(commitment.PlayerId, out PlayerState owner))
                return;

            PublishCommittedFighterAbility(owner,
                FighterAbilityType.AdditionalSpecialAllowance, commitment.Card);
        }

        private void PublishCommittedAttackStartAbility(AttackAttemptExecution execution)
        {
            var context = execution.Context;
            var owner = Match.GetPlayer(context.AttackerId);
            var target = Match.GetPlayer(context.DefenderId);

            // One event for Titan's combined cost/damage passive at the
            // authorized attempt boundary, not separate cost/damage events.
            if (execution.CostAuthorization.Cost.FighterCostModifier > 0)
                PublishCommittedFighterAbility(owner,
                    FighterAbilityType.IncreasedDamageAndCost, context.Card, target);

            if (execution.TierSubstitutionAuthorized)
                PublishCommittedFighterAbility(owner,
                    FighterAbilityType.AttackTierSubstitution, context.Card, target);

            // Bypassed and forced-miss accuracy never roll the die.
            if (context.Definition.IsKick && execution.Accuracy.WasRolled)
                PublishCommittedFighterAbility(owner,
                    FighterAbilityType.IncreasedKickAccuracy, context.Card, target);
        }

        private void PublishCommittedAttackContactAbility(AttackResult attack)
        {
            // Includes both rolled and forced misses, but not free attacks.
            // AttackResult guarantees actual positive cost was preserved.
            if (attack.EnergyPreserved)
                PublishCommittedFighterAbility(Match.GetPlayer(attack.AttackerId),
                    FighterAbilityType.PreserveEnergyOnMiss, attack.Context.Card);
        }
    }
}
