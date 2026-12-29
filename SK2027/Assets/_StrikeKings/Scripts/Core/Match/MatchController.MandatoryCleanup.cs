using System;
using System.Collections.Generic;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        public int? GetRequiredCleanupDiscardCount(
            int playerId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
                return null;

            return PhaseManager.GetRequiredCleanupDiscardCount(
                playerId);
        }

        public IReadOnlyList<CardInstance>
            GetEligibleMandatoryCleanupCards(int playerId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
            {
                return Array.Empty<CardInstance>();
            }

            return PhaseManager.GetEligibleMandatoryCleanupCards(
                playerId);
        }

        public bool CanResolveMandatoryCleanup(
            int playerId)
        {
            if (GetGameplayCommandBlockReason().HasValue)
                return false;

            return PhaseManager.CanResolveMandatoryCleanup(
                playerId);
        }

        public bool CanResolveMandatoryCleanup(
            int playerId,
            IReadOnlyList<int> selectedInstanceIds)
        {
            if (GetGameplayCommandBlockReason().HasValue)
                return false;

            return PhaseManager.CanResolveMandatoryCleanup(
                playerId,
                selectedInstanceIds);
        }

        public MandatoryCleanupCommandResult ResolveMandatoryCleanup(
            int playerId,
            IReadOnlyList<int> selectedInstanceIds)
        {
            MatchPhase phaseBefore =
                Match.CurrentPhase;

            MatchCommandOutcome? blockReason =
                GetAuthorizedGameplayCommandBlockReason(
                    ReactionDispatchAction.MandatoryCleanup);

            if (blockReason.HasValue)
            {
                return new MandatoryCleanupCommandResult(
                    playerId,
                    blockReason.Value,
                    phaseBefore,
                    Match.CurrentPhase);
            }

            isExecutingCommand = true;

            try
            {
                IReadOnlyList<int> selection =
                    selectedInstanceIds == null
                        ? null
                        : new List<int>(selectedInstanceIds)
                            .AsReadOnly();

                MandatoryCleanupPhaseResult phaseResult =
                    PhaseManager.ResolveMandatoryCleanup(
                        playerId,
                        selection);

                bool completed =
                    phaseBefore == MatchPhase.Cleanup &&
                    Match.CurrentPhase == MatchPhase.End;

                return new MandatoryCleanupCommandResult(
                    playerId,
                    completed
                        ? MatchCommandOutcome.Completed
                        : MatchCommandOutcome.PhaseRejected,
                    phaseBefore,
                    Match.CurrentPhase,
                    phaseResult);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }
    }
}
