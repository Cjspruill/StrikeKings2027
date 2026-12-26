namespace StrikeKings.Core
{
    public sealed class MatchInitializationResult
    {
        public MatchInitializationOutcome Outcome { get; }

        public PlayerDeckInitializationResult PlayerOneDeckResult
        {
            get;
        }

        public PlayerDeckInitializationResult PlayerTwoDeckResult
        {
            get;
        }

        public StartingHandInitializationResult PlayerOneHandResult
        {
            get;
        }

        public StartingHandInitializationResult PlayerTwoHandResult
        {
            get;
        }

        public int? OpeningPlayerId { get; }

        public string ErrorMessage { get; }

        public bool Success =>
            Outcome == MatchInitializationOutcome.Initialized;

        internal MatchInitializationResult(
            MatchInitializationOutcome outcome,
            PlayerDeckInitializationResult playerOneDeckResult = null,
            PlayerDeckInitializationResult playerTwoDeckResult = null,
            StartingHandInitializationResult playerOneHandResult = null,
            StartingHandInitializationResult playerTwoHandResult = null,
            int? openingPlayerId = null,
            string errorMessage = null)
        {
            Outcome = outcome;

            PlayerOneDeckResult = playerOneDeckResult;
            PlayerTwoDeckResult = playerTwoDeckResult;

            PlayerOneHandResult = playerOneHandResult;
            PlayerTwoHandResult = playerTwoHandResult;

            OpeningPlayerId = openingPlayerId;
            ErrorMessage = errorMessage;
        }
    }
}