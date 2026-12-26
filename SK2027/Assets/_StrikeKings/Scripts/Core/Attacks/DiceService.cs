using System;

namespace StrikeKings.Core
{
    public sealed class DiceService
    {
        private readonly RandomService randomness;

        public DiceService(RandomService randomness)
        {
            this.randomness = randomness ??
                throw new ArgumentNullException(
                    nameof(randomness));
        }

        internal DiceRollResult RollD6()
        {
            return new DiceRollResult(
                RollSingleDie());
        }

        internal DiceRollResult RollTwoD6()
        {
            int firstDie = RollSingleDie();
            int secondDie = RollSingleDie();

            return new DiceRollResult(
                firstDie,
                secondDie);
        }

        private int RollSingleDie()
        {
            return randomness.NextGameplay(
                DiceRollResult.MinimumValue,
                DiceRollResult.MaximumValue + 1);
        }
    }
}