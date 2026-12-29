namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        internal bool TryExpireFinalizedAttackEffects(
            AttackChainResolutionSession session,
            AttackResult expectedAttack,
            out EffectExpirationResult attackExpiration,
            out EffectExpirationResult chainExpiration)
        {
            attackExpiration = default;
            chainExpiration = default;

            if (!TryValidateAttackExpirationSession(
                    session,
                    out PlayerState defender) ||
                expectedAttack == null ||
                !session.LastFinalization.HasValue)
            {
                return false;
            }

            bool validState =
                session.State ==
                    AttackChainResolutionState.Ready
                    ? Match.IsResolving
                    : IsSuccessfullyTerminated(session);

            if (!validState)
            {
                return false;
            }

            AttackAttemptFinalizationResult finalization =
                session.LastFinalization.Value;

            AttackChain chain = session.Chain;

            if (!finalization.Success ||
                !ReferenceEquals(
                    finalization.Attack,
                    expectedAttack) ||
                session.FinalizedAttacks.Count == 0 ||
                finalization.ResolvedAttemptCount !=
                    chain.ResolvedAttemptCount ||
                session.FinalizedAttacks.Count !=
                    chain.ResolvedAttemptCount ||
                !ReferenceEquals(
                    session.FinalizedAttacks[
                        session.FinalizedAttacks.Count - 1],
                    expectedAttack))
            {
                return false;
            }

            AttackContext context =
                expectedAttack.Context;

            if (context.TurnNumber != Match.TurnNumber ||
                context.RoundNumber != Match.RoundNumber ||
                context.SequenceId != chain.SequenceId ||
                context.AttackerId != chain.AttackerId ||
                context.DefenderId != chain.DefenderId ||
                context.AttemptIndex !=
                    chain.ResolvedAttemptCount - 1 ||
                !ReferenceEquals(
                    context.Sequence,
                    chain.Sequence))
            {
                return false;
            }

            if (!Match.ZoneManager.TryGetZone(
                    context.Card.InstanceId,
                    out CardZone zone) ||
                zone != CardZone.DiscardPile ||
                !ReferenceEquals(
                    Match.ZoneManager.GetCard(
                        context.Card.InstanceId),
                    context.Card))
            {
                return false;
            }

            var attackContext =
                new EffectExpirationContext(
                    EffectExpirationBoundary.AttackEnd,
                    context.TurnNumber,
                    context.RoundNumber,
                    context.AttackerId,
                    context.SequenceId,
                    context.AttemptIndex);

            if (!attackContext.IsValid)
            {
                return false;
            }

            EffectExpirationContext? chainContext = null;

            if (finalization.ClosedChainId.HasValue)
            {
                if (context.ChainId !=
                        finalization.ClosedChainId ||
                    chain.ActiveChainId ==
                        finalization.ClosedChainId)
                {
                    return false;
                }

                var expiration =
                    new EffectExpirationContext(
                        EffectExpirationBoundary.ChainEnd,
                        context.TurnNumber,
                        context.RoundNumber,
                        context.AttackerId,
                        context.SequenceId,
                        chainId:
                            finalization.ClosedChainId);

                if (!expiration.IsValid)
                {
                    return false;
                }

                chainContext = expiration;
            }

            attackExpiration =
                defender.Effects.ExpireAtBoundary(
                    attackContext);

            if (chainContext.HasValue)
            {
                chainExpiration =
                    defender.Effects.ExpireAtBoundary(
                        chainContext.Value);
            }

            return true;
        }

        internal bool TryExpireSequenceCleanupEffects(
            AttackChainResolutionSession session,
            AttackSequenceResolutionResult expectedResult,
            out EffectExpirationResult chainExpiration)
        {
            chainExpiration = default;

            if (!TryValidateAttackExpirationSession(
                    session,
                    out PlayerState defender) ||
                !IsSuccessfullyTerminated(session) ||
                expectedResult == null ||
                !ReferenceEquals(
                    session.SequenceResult,
                    expectedResult))
            {
                return false;
            }

            AttackChain chain = session.Chain;

            if (!ReferenceEquals(
                    expectedResult.Match,
                    Match) ||
                expectedResult.SequenceId !=
                    chain.SequenceId ||
                expectedResult.TurnNumber !=
                    Match.TurnNumber ||
                expectedResult.RoundNumber !=
                    Match.RoundNumber ||
                expectedResult.AttackerId !=
                    chain.AttackerId ||
                expectedResult.DefenderId !=
                    chain.DefenderId ||
                expectedResult.FinalizedAttackCount !=
                    chain.ResolvedAttemptCount ||
                chain.HasActiveChain)
            {
                return false;
            }

            AttackSequenceCleanupResult cleanup =
                expectedResult.Cleanup;

            if (!cleanup.Success ||
                !cleanup.ResolutionReleased)
            {
                return false;
            }

            if (!cleanup.ClosedChainId.HasValue)
            {
                return true;
            }

            var context =
                new EffectExpirationContext(
                    EffectExpirationBoundary.ChainEnd,
                    chain.TurnNumber,
                    chain.RoundNumber,
                    chain.AttackerId,
                    chain.SequenceId,
                    chainId: cleanup.ClosedChainId);

            if (!context.IsValid)
            {
                return false;
            }

            chainExpiration =
                defender.Effects.ExpireAtBoundary(
                    context);

            return true;
        }

        private bool TryValidateAttackExpirationSession(
            AttackChainResolutionSession session,
            out PlayerState defender)
        {
            defender = null;

            if (IsResolvingEffectOperation ||
                attacks == null ||
                attacks.IsDeclaringSequence ||
                attacks.IsExecutingAttemptOperation ||
                !Match.IsActive ||
                !Match.HasCommittedOrdinaryAttackThisTurn ||
                Match.CurrentPhase != MatchPhase.Attack ||
                session == null ||
                !ReferenceEquals(
                    attacks.ActiveSession,
                    session))
            {
                return false;
            }

            if (!CanExpireParticipantEffects(
                    Match.PlayerOne) ||
                !CanExpireParticipantEffects(
                    Match.PlayerTwo))
            {
                return false;
            }

            AttackChain chain = session.Chain;

            if (chain == null ||
                chain.TurnNumber != Match.TurnNumber ||
                chain.RoundNumber != Match.RoundNumber ||
                chain.AttackerId != Match.ActivePlayerId ||
                chain.AttackerId == chain.DefenderId ||
                chain.SequenceId !=
                    Match.LastAttackCommitmentTurnNumber)
            {
                return false;
            }

            return Match.TryGetPlayer(
                chain.DefenderId,
                out defender);
        }

        private bool IsSuccessfullyTerminated(
            AttackChainResolutionSession session)
        {
            return !Match.IsResolving &&
                   session.SequenceResult != null &&
                   (
                       session.State ==
                           AttackChainResolutionState.Completed ||
                       session.State ==
                           AttackChainResolutionState.Interrupted
                   ) &&
                   session.SequenceResult.Cleanup.Success &&
                   session.SequenceResult.Cleanup.ResolutionReleased;
        }
    }
}