using System;

namespace StrikeKings.Core
{
    public sealed class DiceRollResult
    {
        public const int MinimumValue = 1;
        public const int MaximumValue = 6;

        public int FirstDie { get; }

        public int? SecondDie { get; }

        public bool IsDoubleRoll =>
            SecondDie.HasValue;

        public int DiceCount =>
            IsDoubleRoll ? 2 : 1;

        public bool HasMatchingDice =>
            SecondDie.HasValue &&
            FirstDie == SecondDie.Value;

        internal DiceRollResult(
            int firstDie,
            int? secondDie = null)
        {
            ValidateDie(
                firstDie,
                nameof(firstDie));

            if (secondDie.HasValue)
            {
                ValidateDie(
                    secondDie.Value,
                    nameof(secondDie));
            }

            FirstDie = firstDie;
            SecondDie = secondDie;
        }

        private static void ValidateDie(
            int value,
            string parameterName)
        {
            if (value < MinimumValue ||
                value > MaximumValue)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName);
            }
        }
    }
}