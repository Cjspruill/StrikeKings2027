using System;

namespace StrikeKings.Core
{
    public sealed class NowOrNeverExecutionResolver
    {
        private readonly NowOrNeverCommitmentResolver
            commitments;

        private readonly DiceService dice;

        public MatchState Match =>
            commitments.Match;

        internal NowOrNeverExecutionResolver(
            NowOrNeverCommitmentResolver commitments,
            DiceService dice)
        {
            this.commitments = commitments ??
                throw new ArgumentNullException(
                    nameof(commitments));

            this.dice = dice ??
                throw new ArgumentNullException(
                    nameof(dice));
        }

        internal NowOrNeverExecutionResult TryExecute(
            NowOrNeverCommitment commitment)
        {
            if (!commitments.OwnsCurrentCommitment(
                commitment))
            {
                return Reject(
                    NowOrNeverExecutionOutcome
                        .InvalidCommitment);
            }

            if (commitment.State !=
                NowOrNeverExecutionState.Committed)
            {
                return Reject(
                    NowOrNeverExecutionOutcome.InvalidState);
            }

            if (!AreParticipantsAvailable())
            {
                return Reject(
                    NowOrNeverExecutionOutcome
                        .ParticipantUnavailable);
            }

            PlayerState player =
                Match.GetPlayer(commitment.PlayerId);

            CardZoneManager zones =
                Match.ZoneManager;

            if (!zones.IsRegistered(
                    commitment.CardInstanceId) ||
                !ReferenceEquals(
                    zones.GetCard(
                        commitment.CardInstanceId),
                    commitment.Card) ||
                zones.GetZone(
                    commitment.CardInstanceId) !=
                    CardZone.CommittedAttack)
            {
                return Reject(
                    NowOrNeverExecutionOutcome
                        .CardNotCommitted);
            }

            if (CountCards(CardZone.CommittedAttack) != 1 ||
                CountCards(CardZone.Resolving) != 0)
            {
                return Reject(
                    NowOrNeverExecutionOutcome
                        .OtherResolutionPending);
            }

            if (player.ResourceResolver.AvailableEnergy < 2)
            {
                return Reject(
                    NowOrNeverExecutionOutcome
                        .InsufficientEnergy);
            }

            if (!commitment.TryClaimExecution())
            {
                return Reject(
                    NowOrNeverExecutionOutcome.InvalidState);
            }

            try
            {
                bool transferred = zones.TryTransferCards(
                    new[]
                    {
                        new CardTransferRequest(
                            commitment.CardInstanceId,
                            CardZone.CommittedAttack,
                            CardZone.Resolving)
                    },
                    commitment.BeginExecution);

                if (!transferred)
                {
                    commitment.ReleaseExecutionClaim();

                    return Reject(
                        NowOrNeverExecutionOutcome
                            .TransferRejected);
                }

                // Revalidate after card-zone notifications.

                if (!commitments.OwnsCurrentCommitment(
                    commitment))
                {
                    commitment.MarkExecutionFailed();

                    return Reject(
                        NowOrNeverExecutionOutcome
                            .InvalidCommitment);
                }

                if (!AreParticipantsAvailable())
                {
                    commitment.MarkExecutionFailed();

                    return Reject(
                        NowOrNeverExecutionOutcome
                            .ParticipantUnavailable);
                }

                ResourceTransactionResult cost =
                    player.ResourceResolver
                        .TrySpendNowOrNeverCost();

                commitment.RecordExecutionCost(cost);

                if (!NowOrNeverExecution.IsValidCost(
                        commitment,
                        cost) ||
                    player.Energy.AvailableEnergy != 0)
                {
                    commitment.MarkExecutionFailed();

                    return new NowOrNeverExecutionResult(
                        NowOrNeverExecutionOutcome
                            .CostRejected,
                        costTransaction: cost);
                }

                DiceRollResult roll =
                    dice.RollTwoD6();

                var execution =
                    new NowOrNeverExecution(
                        commitment,
                        cost,
                        roll);

                commitment.RecordExecution(execution);

                return new NowOrNeverExecutionResult(
                    NowOrNeverExecutionOutcome.Executed,
                    execution,
                    cost);
            }
            catch
            {
                // Never permit a second expenditure or roll
                // following an unexpected execution failure.

                commitment.MarkExecutionFailed();

                throw;
            }
        }

        private int CountCards(CardZone zone)
        {
            return Match.PlayerOne.GetZoneCount(zone) +
                Match.PlayerTwo.GetZoneCount(zone);
        }

        private bool AreParticipantsAvailable()
        {
            return IsParticipantAvailable(
                Match.PlayerOne) &&
                IsParticipantAvailable(
                    Match.PlayerTwo);
        }

        private static bool IsParticipantAvailable(
            PlayerState player)
        {
            return player != null &&
                !player.IsDisposed &&
                player.IsActive &&
                !player.Cards.IsDisposed &&
                !player.Cards.Deck.IsDisposed;
        }

        private static NowOrNeverExecutionResult Reject(
            NowOrNeverExecutionOutcome outcome)
        {
            return new NowOrNeverExecutionResult(outcome);
        }
    }
}