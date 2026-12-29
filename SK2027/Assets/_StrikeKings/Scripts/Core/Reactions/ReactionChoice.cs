using System;

namespace StrikeKings.Core
{
    public readonly struct ReactionChoice :
        IEquatable<ReactionChoice>
    {
        public int CardInstanceId { get; }

        public FightOrFlightChoice Choice { get; }

        public bool IsValid =>
            CardInstanceId > 0 &&
            IsValidChoice(Choice);

        public ReactionChoice(
            int cardInstanceId,
            FightOrFlightChoice choice =
                FightOrFlightChoice.None)
        {
            if (cardInstanceId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(cardInstanceId));
            }

            if (!IsValidChoice(choice))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(choice));
            }

            CardInstanceId = cardInstanceId;
            Choice = choice;
        }

        private static bool IsValidChoice(
            FightOrFlightChoice choice)
        {
            return choice == FightOrFlightChoice.None ||
                   choice == FightOrFlightChoice.Fight ||
                   choice == FightOrFlightChoice.Flight;
        }

        public bool Equals(ReactionChoice other)
        {
            return CardInstanceId == other.CardInstanceId &&
                   Choice == other.Choice;
        }

        public override bool Equals(object obj)
        {
            return obj is ReactionChoice other &&
                   Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (CardInstanceId * 397) ^
                       (int)Choice;
            }
        }

        public static bool operator ==(
            ReactionChoice left,
            ReactionChoice right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(
            ReactionChoice left,
            ReactionChoice right)
        {
            return !left.Equals(right);
        }
    }
}