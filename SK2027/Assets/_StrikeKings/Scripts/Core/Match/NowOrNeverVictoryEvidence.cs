namespace StrikeKings.Core
{
    public sealed class NowOrNeverVictoryEvidence
    {
        public MatchState Match { get; }

        public int PlayerId { get; }

        public int TurnNumber { get; }

        public CardInstance Card { get; }

        public ResourceTransactionResult CostResult { get; }

        public int FirstDie { get; }

        public int SecondDie { get; }

        public bool HasValidDice =>
            FirstDie >= 1 &&
            FirstDie <= 6 &&
            SecondDie >= 1 &&
            SecondDie <= 6;

        public bool HasMatchingDice =>
            HasValidDice &&
            FirstDie == SecondDie;

        internal NowOrNeverVictoryEvidence(
            MatchState match,
            int playerId,
            int turnNumber,
            CardInstance card,
            ResourceTransactionResult costResult,
            int firstDie,
            int secondDie)
        {
            Match = match;
            PlayerId = playerId;
            TurnNumber = turnNumber;
            Card = card;
            CostResult = costResult;
            FirstDie = firstDie;
            SecondDie = secondDie;
        }
    }
}