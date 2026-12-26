using System;

namespace StrikeKings.Core
{
    public sealed class NowOrNeverExecution
    {
        public NowOrNeverCommitment Commitment { get; }

        public ResourceTransactionResult CostTransaction { get; }

        public DiceRollResult Roll { get; }

        public int PlayerId =>
            Commitment.PlayerId;

        public int CardInstanceId =>
            Commitment.CardInstanceId;

        public int TurnNumber =>
            Commitment.TurnNumber;

        public int RoundNumber =>
            Commitment.RoundNumber;

        public int FirstDie =>
            Roll.FirstDie;

        public int SecondDie =>
            Roll.SecondDie.Value;

        public int EnergySpent =>
            CostTransaction.EnergySpent;

        public bool HasMatchingDice =>
            FirstDie == SecondDie;

        internal NowOrNeverExecution(
            NowOrNeverCommitment commitment,
            ResourceTransactionResult costTransaction,
            DiceRollResult roll)
        {
            Commitment = commitment ??
                throw new ArgumentNullException(
                    nameof(commitment));

            Roll = roll ??
                throw new ArgumentNullException(
                    nameof(roll));

            if (!IsValidCost(
                commitment,
                costTransaction))
            {
                throw new ArgumentException(
                    "Invalid Now or Never cost transaction.",
                    nameof(costTransaction));
            }

            if (roll.DiceCount != 2 ||
                !roll.SecondDie.HasValue ||
                roll.FirstDie < 1 ||
                roll.FirstDie > 6 ||
                roll.SecondDie.Value < 1 ||
                roll.SecondDie.Value > 6)
            {
                throw new ArgumentException(
                    "Now or Never requires two valid dice.",
                    nameof(roll));
            }

            CostTransaction = costTransaction;
        }

        internal static bool IsValidCost(
            NowOrNeverCommitment commitment,
            ResourceTransactionResult transaction)
        {
            return commitment != null &&
                transaction.Success &&
                transaction.Type ==
                    ResourceTransactionType.NowOrNeverCost &&
                transaction.OwnerId ==
                    commitment.PlayerId &&
                transaction.EnergyBefore >= 2 &&
                transaction.EnergyBefore <=
                    EnergySystem.MaxEnergy &&
                transaction.EnergyAfter == 0 &&
                transaction.EnergySpent ==
                    transaction.EnergyBefore &&
                transaction.DurabilityBefore ==
                    transaction.DurabilityAfter &&
                !transaction.DefeatPrevented &&
                !transaction.IsDefeated;
        }
    }
}