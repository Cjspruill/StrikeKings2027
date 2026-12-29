using System;

namespace StrikeKings.Core
{
    public sealed partial class SpecialCardResolver
    {
        private bool isResolvingSpecial;

        public bool IsResolvingSpecial =>
            isResolvingSpecial;

        internal SpecialCardResolutionResult
            TryResolveOpenPhaseSpecial(
                int playerId,
                int cardInstanceId,
                int expectedTurnNumber,
                int expectedRoundNumber,
                SpecialActivationTiming timing,
                EffectData definition,
                FightOrFlightChoice choice =
                    FightOrFlightChoice.None)
        {
            return ResolveSpecialCore(
                cardInstanceId,
                definition,
                choice,
                () => TryCommitOpenPhaseSpecial(
                    playerId,
                    cardInstanceId,
                    expectedTurnNumber,
                    expectedRoundNumber,
                    timing,
                    choice));
        }

        internal SpecialCardResolutionResult
            TryResolveLiveAttackSpecial(
                int playerId,
                int cardInstanceId,
                int expectedTurnNumber,
                int expectedRoundNumber,
                SpecialActivationTiming timing,
                AttackChainResolutionSession session,
                int expectedAttemptIndex,
                EffectData definition,
                AttackAttemptExecution execution = null,
                AttackResult attack = null,
                FightOrFlightChoice choice =
                    FightOrFlightChoice.None)
        {
            return ResolveSpecialCore(
                cardInstanceId,
                definition,
                choice,
                () => TryCommitLiveAttackSpecial(
                    playerId,
                    cardInstanceId,
                    expectedTurnNumber,
                    expectedRoundNumber,
                    timing,
                    session,
                    expectedAttemptIndex,
                    execution,
                    attack,
                    choice));
        }

        private SpecialCardResolutionResult ResolveSpecialCore(
            int cardInstanceId,
            EffectData definition,
            FightOrFlightChoice choice,
            Func<SpecialCardCommitmentResult> commit)
        {
            if (isResolvingSpecial ||
                isCommittingSpecial ||
                isExecutingSpecial ||
                isFinalizingSpecial ||
                effects.IsResolvingResourceEffect ||
                effects.IsResolvingCardEffect ||
                Match.ZoneManager.IsPublishingChanges ||
                Match.PlayerOne.ResourceResolver
                    .IsResolvingTransaction ||
                Match.PlayerTwo.ResourceResolver
                    .IsResolvingTransaction)
            {
                return new SpecialCardResolutionResult(
                    SpecialCardResolutionOutcome
                        .ResolutionInProgress);
            }

            if (!HasMatchingSpecialResolutionDefinition(
                cardInstanceId,
                definition,
                choice))
            {
                return new SpecialCardResolutionResult(
                    SpecialCardResolutionOutcome
                        .InvalidEffectDefinition);
            }

            isResolvingSpecial = true;

            try
            {
                SpecialCardCommitmentResult committed =
                    commit();

                if (!committed.Success)
                {
                    return new SpecialCardResolutionResult(
                        SpecialCardResolutionOutcome
                            .CommitmentRejected,
                        committed);
                }

                SpecialCardCommitment commitment =
                    committed.Commitment;

                SpecialCardExecutionResult executed;

                try
                {
                    executed =
                        TryExecuteCommittedSpecial(
                            commitment,
                            definition);
                }
                catch (Exception executionException)
                {
                    try
                    {
                        RecoverFailedSpecialExecution(
                            commitment);
                    }
                    catch (Exception finalizationException)
                    {
                        throw new AggregateException(
                            "Special execution and recovery " +
                            "both failed.",
                            executionException,
                            finalizationException);
                    }

                    throw;
                }

                if (!executed.Success &&
                    commitment.State ==
                        SpecialCardCommitmentState.Committed)
                {
                    commitment
                        .TryMarkUnexecutedEffectFailed();
                }

                SpecialCardFinalizationResult finalized =
                    TryFinalizeCommittedSpecial(commitment);

                if (!finalized.Success)
                {
                    return new SpecialCardResolutionResult(
                        SpecialCardResolutionOutcome
                            .FinalizationRejected,
                        committed,
                        executed,
                        finalized);
                }

                return new SpecialCardResolutionResult(
                    executed.Success &&
                    finalized.WasEffectResolved

                        ? SpecialCardResolutionOutcome
                            .Resolved

                        : SpecialCardResolutionOutcome
                            .FinalizedWithoutSuccessfulEffect,

                    committed,
                    executed,
                    finalized);
            }
            finally
            {
                isResolvingSpecial = false;
            }
        }

        private void RecoverFailedSpecialExecution(
            SpecialCardCommitment commitment)
        {
            if (commitment.State ==
                SpecialCardCommitmentState.Committed)
            {
                commitment.TryMarkUnexecutedEffectFailed();
            }

            if (commitment.State ==
                SpecialCardCommitmentState.Failed)
            {
                TryFinalizeCommittedSpecial(commitment);
            }
        }

        private bool HasMatchingSpecialResolutionDefinition(
            int cardInstanceId,
            EffectData definition,
            FightOrFlightChoice choice)
        {
            if (definition == null ||
                !definition.IsValidDefinition ||
                definition.Group != EffectGroup.Special ||
                definition.Choice != choice)
            {
                return false;
            }

            // Card existence, ownership, zone and activation
            // eligibility remain the commitment validator's
            // responsibility.

            if (!Match.ZoneManager.IsRegistered(
                cardInstanceId))
            {
                return true;
            }

            CardInstance card =
                Match.ZoneManager.GetCard(
                    cardInstanceId);

            if (!(card.Definition is SpecialCardData special))
            {
                return true;
            }

            return definition.Special ==
                special.SpecialType;
        }
    }
}