using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        private CommandProcessor participantCommands;

        // Single authority for a runtime match. Legacy fixtures retain
        // the existing Phase 9 entry points without a participant processor.
        internal CommandProcessor ParticipantCommands =>
            participantCommands ?? new CommandProcessor(this);

        internal void AttachParticipantCommandProcessor(CommandProcessor candidate)
        {
            GameplayObserverMutationGuard.ThrowIfActive();
            if (candidate == null)
                throw new ArgumentNullException(nameof(candidate));

            if (!RequiresScheduledReactions || IsDisposed ||
                !candidate.BelongsTo(this) || participantCommands != null)
            {
                throw new InvalidOperationException(
                    "A runtime match owns exactly one participant command processor.");
            }

            participantCommands = candidate;
        }

        // Cyrus is a fighter operation, not a Special or attack. Supply
        // the previously missing timed match-level resolution path.
        // No unguarded public counterpart is introduced.
        internal MatchCommandOutcome RetrieveCyrusEnergyWithReactions(
            int playerId,
            int cardInstanceId,
            double nowSeconds,
            out DiscardRetrievalResult retrieval)
        {
            retrieval = null;

            MatchCommandOutcome? blocked =
                PrepareTimedReactionCommand(nowSeconds) ??
                GetGameplayCommandBlockReason();

            if (blocked.HasValue)
                return blocked.Value;

            if (!CanRetrieveCyrusEnergy(playerId, cardInstanceId))
                return MatchCommandOutcome.PhaseRejected;

            MatchCommandOutcome own = PrepareOwnTurnReaction(playerId, nowSeconds);
            if (own != MatchCommandOutcome.Completed)
                return own;

            if (!CanRetrieveCyrusEnergy(playerId, cardInstanceId))
                return MatchCommandOutcome.PhaseRejected;

            isExecutingCommand = true;
            try
            {
                if (!Match.TryBeginResolution())
                    return MatchCommandOutcome.ResolutionInProgress;

                bool released = false;
                try
                {
                    retrieval = Match.ActivePlayer.CardOperations
                        .ResolveCyrusRetrieval(cardInstanceId);
                }
                finally
                {
                    released = Match.TryEndResolution();
                }

                return released && retrieval != null && retrieval.Success
                    ? MatchCommandOutcome.Completed
                    : MatchCommandOutcome.PhaseRejected;
            }
            finally
            {
                isExecutingCommand = false;
            }
        }
    }
}

