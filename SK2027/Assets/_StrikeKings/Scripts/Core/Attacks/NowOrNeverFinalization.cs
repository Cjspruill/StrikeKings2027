using System;

namespace StrikeKings.Core
{
    public sealed class NowOrNeverFinalization
    {
        public NowOrNeverCommitment Commitment { get; }

        public NowOrNeverExecution Execution { get; }

        public NowOrNeverVictoryEvidence VictoryEvidence
        {
            get;
        }

        public ResourceTransactionResult? CostTransaction =>
            Commitment.ExecutionCostTransaction;

        public int PlayerId =>
            Commitment.PlayerId;

        public int CardInstanceId =>
            Commitment.CardInstanceId;

        public int TurnNumber =>
            Commitment.TurnNumber;

        public int RoundNumber =>
            Commitment.RoundNumber;

        public bool WasExecuted =>
            Execution != null;

        public bool WasAborted =>
            !WasExecuted;

        public bool HasVictoryEvidence =>
            VictoryEvidence != null;

        public bool HasMatchingDice =>
            HasVictoryEvidence &&
            VictoryEvidence.HasMatchingDice;

        internal NowOrNeverFinalization(
            NowOrNeverCommitment commitment)
        {
            Commitment = commitment ??
                throw new ArgumentNullException(
                    nameof(commitment));

            if (commitment.State !=
                NowOrNeverExecutionState
                    .AwaitingResolutionRelease)
            {
                throw new InvalidOperationException(
                    "Commitment is not ready for finalization.");
            }

            if (commitment.Match.ZoneManager.GetZone(
                    commitment.CardInstanceId) !=
                CardZone.DiscardPile)
            {
                throw new InvalidOperationException(
                    "The committed card must be discarded.");
            }

            Execution = commitment.Execution;

            if (Execution == null)
                return;

            if (!ReferenceEquals(
                    Execution.Commitment,
                    commitment))
            {
                throw new InvalidOperationException(
                    "Execution belongs to another commitment.");
            }

            VictoryEvidence =
                new NowOrNeverVictoryEvidence(
                    commitment.Match,
                    commitment.PlayerId,
                    commitment.TurnNumber,
                    commitment.Card,
                    Execution.CostTransaction,
                    Execution.FirstDie,
                    Execution.SecondDie);
        }
    }
}