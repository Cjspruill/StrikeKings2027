using System;

namespace StrikeKings.Core
{
    public sealed partial class MatchController : IDisposable
    {
        public const int DefaultPlayerOneId = 0;
        public const int DefaultPlayerTwoId = 1;

        private readonly bool ownsParticipants;

        private bool isDisposed;

        public bool OwnsParticipants =>
            ownsParticipants;

        public bool IsDisposed =>
            isDisposed;

        private MatchController(
            MatchSettings settings,
            PlayerState playerOne,
            PlayerState playerTwo,
            bool ownsParticipants)
            : this(settings, playerOne, playerTwo)
        {
            this.ownsParticipants = ownsParticipants;
        }

        public static MatchController Create(
            MatchSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(
                    nameof(settings));
            }

            var zones = new CardZoneManager();

            var seedSource =
                new System.Random(settings.Seed);

            // Reserve the first random selection for the
            // existing seeded opening-player policy.
            seedSource.Next(0, 2);

            var playerOneRandom =
                new System.Random(seedSource.Next());

            var playerTwoRandom =
                new System.Random(seedSource.Next());

            PlayerState playerOne = null;
            PlayerState playerTwo = null;

            try
            {
                playerOne = new PlayerState(
                    DefaultPlayerOneId,
                    settings.PlayerOneFighter,
                    zones,
                    playerOneRandom);

                playerTwo = new PlayerState(
                    DefaultPlayerTwoId,
                    settings.PlayerTwoFighter,
                    zones,
                    playerTwoRandom);

                return new MatchController(
                    settings,
                    playerOne,
                    playerTwo,
                    true);
            }
            catch
            {
                playerTwo?.Dispose();
                playerOne?.Dispose();

                throw;
            }
        }

        public void Dispose()
        {
            if (isDisposed)
                return;

            if (IsInitializingMatch ||
                IsExecutingCommand ||
                Match.IsResolving)
            {
                throw new InvalidOperationException(
                    "Cannot dispose a match during command execution, " +
                    "resolution, or initialization.");
            }

            if (Match.Status == MatchStatus.Active ||
                Match.Status == MatchStatus.Initializing)
            {
                MatchAbortCommandResult abortion =
                    AbortMatch();

                if (!abortion.Success)
                {
                    throw new InvalidOperationException(
                        "Unable to abort match before disposal.");
                }
            }

            isDisposed = true;

            ClearPendingOutcomeEvidence();

            if (!ownsParticipants)
                return;

            try
            {
                PlayerOne.Dispose();
            }
            finally
            {
                PlayerTwo.Dispose();
            }
        }
    }
}