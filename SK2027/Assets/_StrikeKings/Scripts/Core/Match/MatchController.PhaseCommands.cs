using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        public bool HasPendingVictory =>
        HasPendingBeginDrawVictory ||
        HasPendingCleanupExchangeVictory ||
        HasPendingResourceVictory ||
        HasPendingNowOrNeverResolution;

        private MatchCommandOutcome? GetPhaseCommandBlockReason()
        {
            MatchCommandOutcome? blockReason =
                GetCommandBlockReason();

            if (blockReason.HasValue)
                return blockReason.Value;

            if (HasPendingVictory)
            {
                return MatchCommandOutcome.PendingVictory;
            }

            return null;
        }

        private PhaseCompletionCommandResult ExecutePhaseCompletion(
            int playerId,
            Func<int, bool> completePhase)
        {
            MatchPhase phaseBefore =
                Match.CurrentPhase;

            int turnBefore =
                Match.TurnNumber;

            MatchCommandOutcome? blockReason =
                GetPhaseCommandBlockReason();

            if (blockReason.HasValue)
            {
                return new PhaseCompletionCommandResult(
                    playerId,
                    blockReason.Value,
                    phaseBefore,
                    Match.CurrentPhase,
                    turnBefore,
                    Match.TurnNumber);
            }

            isExecutingCommand = true;

            try
            {
                bool completed =
                    completePhase(playerId);

                MatchCommandOutcome outcome =
                    completed
                        ? MatchCommandOutcome.Completed
                        : MatchCommandOutcome.PhaseRejected;

                return new PhaseCompletionCommandResult(
                    playerId,
                    outcome,
                    phaseBefore,
                    Match.CurrentPhase,
                    turnBefore,
                    Match.TurnNumber);
            }
            finally
            {
                isExecutingCommand = false;
            }
        }
    }
}