using System;

namespace StrikeKings.Core
{
    public sealed class NowOrNeverGameplayEventPayload
        : GameplayEventPayload
    {
        public long AttemptId { get; }

        public int EnergySpent { get; }

        public int? FirstDiceRoll { get; }

        public int? SecondDiceRoll { get; }

        public bool HasDiceResults =>
            FirstDiceRoll.HasValue &&
            SecondDiceRoll.HasValue;

        public bool? DiceMatch =>
            HasDiceResults
                ? FirstDiceRoll.Value == SecondDiceRoll.Value
                : (bool?)null;

        public NowOrNeverGameplayEventPayload(
            long attemptId,
            int energySpent,
            int? firstDiceRoll = null,
            int? secondDiceRoll = null)
        {
            if (attemptId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(attemptId));
            }

            if (energySpent < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(energySpent));
            }

            ValidateDiceRoll(
                firstDiceRoll,
                nameof(firstDiceRoll));

            ValidateDiceRoll(
                secondDiceRoll,
                nameof(secondDiceRoll));

            if (firstDiceRoll.HasValue !=
                secondDiceRoll.HasValue)
            {
                throw new ArgumentException(
                    "Both dice results must be " +
                    "provided together.");
            }

            AttemptId = attemptId;
            EnergySpent = energySpent;

            FirstDiceRoll = firstDiceRoll;
            SecondDiceRoll = secondDiceRoll;
        }

        private static void ValidateDiceRoll(
            int? diceRoll,
            string parameterName)
        {
            if (!diceRoll.HasValue)
                return;

            if (diceRoll.Value < 1 ||
                diceRoll.Value > 6)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName);
            }
        }
    }
}