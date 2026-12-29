namespace StrikeKings.Core
{
    public sealed partial class EffectResolver
    {
        internal bool TryExpireChainClosedDuringPreparation(
            AttackChainResolutionSession session,
            out EffectExpirationResult expiration)
        {
            expiration = default;

            if (!TryGetAttackBoundaryDefender(
                    session,
                    out PlayerState defender) ||
                !session.CurrentPreparation.HasValue)
            {
                return false;
            }

            AttackAttemptPreparationResult preparation =
                session.CurrentPreparation.Value;

            AttackContext context =
                preparation.Context;

            if (!preparation.Success ||
                !preparation.ClosedChainId.HasValue ||
                !MatchesAttackBoundaryContext(
                    session,
                    context))
            {
                return false;
            }

            if (preparation.ClosedChainId.Value !=
                    session.Chain.InitialChainId ||
                session.Chain.HasActiveChain ||
                context.HasChain ||
                context.IsLinkedAttempt)
            {
                return false;
            }

            if (session.State ==
                AttackChainResolutionState.AwaitingContact)
            {
                if (!Match.IsResolving ||
                    session.CurrentExecution == null ||
                    !ReferenceEquals(
                        session.CurrentExecution.Context,
                        context) ||
                    Match.ZoneManager.GetZone(
                        context.Card.InstanceId) !=
                            CardZone.Resolving)
                {
                    return false;
                }
            }
            else if (IsCleanedAttackBoundarySession(
                session))
            {
                if (Match.ZoneManager.GetZone(
                    context.Card.InstanceId) !=
                        CardZone.DiscardPile)
                {
                    return false;
                }
            }
            else
            {
                return false;
            }

            expiration =
                defender.Effects.ExpireAtBoundary(
                    new EffectExpirationContext(
                        EffectExpirationBoundary.ChainEnd,
                        context.TurnNumber,
                        context.RoundNumber,
                        context.AttackerId,
                        context.SequenceId,
                        chainId:
                            preparation.ClosedChainId.Value));

            return true;
        }

        internal bool TryExpireDiscardedAttemptEffects(
            AttackChainResolutionSession session,
            out EffectExpirationResult expiration)
        {
            expiration = default;

            if (!TryGetAttackBoundaryDefender(
                    session,
                    out PlayerState defender) ||
                !IsCleanedAttackBoundarySession(
                    session))
            {
                return false;
            }

            AttackContext context =
                session.CurrentExecution?.Context ??
                session.CurrentPreparation?.Context;

            if (context == null)
                return true;

            // This attempt was already finalized.
            if (context.AttemptIndex <
                session.Chain.ResolvedAttemptCount)
            {
                return true;
            }

            if (!MatchesAttackBoundaryContext(
                session,
                context))
            {
                return false;
            }

            bool discardedByCleanup = false;

            foreach (int instanceId in
                session.SequenceResult
                    .DiscardedUnresolvedCardInstanceIds)
            {
                if (instanceId ==
                    context.Card.InstanceId)
                {
                    discardedByCleanup = true;
                    break;
                }
            }

            if (!discardedByCleanup ||
                Match.ZoneManager.GetZone(
                    context.Card.InstanceId) !=
                        CardZone.DiscardPile)
            {
                return false;
            }

            expiration =
                defender.Effects.ExpireAtBoundary(
                    new EffectExpirationContext(
                        EffectExpirationBoundary.AttackEnd,
                        context.TurnNumber,
                        context.RoundNumber,
                        context.AttackerId,
                        context.SequenceId,
                        context.AttemptIndex));

            return true;
        }

        private bool TryGetAttackBoundaryDefender(
            AttackChainResolutionSession session,
            out PlayerState defender)
        {
            defender = null;

            if (attacks == null ||
                attacks.IsDeclaringSequence ||
                attacks.IsExecutingAttemptOperation ||
                Match.ZoneManager.IsPublishingChanges ||
                !Match.IsActive ||
                Match.CurrentPhase != MatchPhase.Attack ||
                !Match.HasCommittedOrdinaryAttackThisTurn ||
                session == null ||
                !ReferenceEquals(
                    attacks.ActiveSession,
                    session))
            {
                return false;
            }

            AttackChain chain = session.Chain;

            if (chain.TurnNumber != Match.TurnNumber ||
                chain.RoundNumber != Match.RoundNumber ||
                chain.AttackerId != Match.ActivePlayerId ||
                chain.SequenceId !=
                    Match.LastAttackCommitmentTurnNumber)
            {
                return false;
            }

            if (!Match.TryGetPlayer(
                chain.DefenderId,
                out defender))
            {
                return false;
            }

            return defender != null &&
                   !defender.IsDisposed &&
                   !defender.Effects.IsDisposed;
        }

        private bool MatchesAttackBoundaryContext(
            AttackChainResolutionSession session,
            AttackContext context)
        {
            if (context == null)
                return false;

            AttackChain chain = session.Chain;

            if (context.AttackerId != chain.AttackerId ||
                context.DefenderId != chain.DefenderId ||
                context.SequenceId != chain.SequenceId ||
                context.TurnNumber != chain.TurnNumber ||
                context.RoundNumber != chain.RoundNumber ||
                context.AttemptIndex !=
                    chain.ResolvedAttemptCount ||
                !ReferenceEquals(
                    context.Sequence,
                    chain.Sequence))
            {
                return false;
            }

            return Match.ZoneManager.IsRegistered(
                       context.Card.InstanceId) &&
                   ReferenceEquals(
                       Match.ZoneManager.GetCard(
                           context.Card.InstanceId),
                       context.Card);
        }

        private bool IsCleanedAttackBoundarySession(
            AttackChainResolutionSession session)
        {
            return !Match.IsResolving &&
                   (
                       session.State ==
                           AttackChainResolutionState.Completed ||
                       session.State ==
                           AttackChainResolutionState.Interrupted
                   ) &&
                   session.SequenceResult != null &&
                   session.LastCleanup.HasValue &&
                   session.LastCleanup.Value.Success &&
                   session.LastCleanup.Value.ResolutionReleased &&
                   !session.Chain.HasActiveChain;
        }
    }
}