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

            var randomness =
                new RandomService(settings.Seed);

            PlayerState playerOne = null;
            PlayerState playerTwo = null;

            try
            {
                playerOne = new PlayerState(
                    DefaultPlayerOneId,
                    settings.PlayerOneFighter,
                    zones,
                    randomness.GetDeckRandom(0));

                playerTwo = new PlayerState(
                    DefaultPlayerTwoId,
                    settings.PlayerTwoFighter,
                    zones,
                    randomness.GetDeckRandom(1));

                return new MatchController(
                    settings,
                    playerOne,
                    playerTwo,
                    true,
                    randomness);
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
                Match.IsResolving ||
                HasInFlightReactionSelection)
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

            // Also verifies a terminal match has no stranded decision.
            CompleteTerminalReactionLifecycle();

            isDisposed = true;
            ClearDevelopmentOpeningEvidenceObserver();
            decisionPauseObservers = null;
            gameplayEvents.ClearObservers();

            NowOrNeverCommitments.OnGameplayAttemptCommitted -= PublishNowOrNeverAttemptCommitted;
            NowOrNeverFinalizations.OnGameplayAttemptFinalized -= PublishNowOrNeverAttemptFinalized;
            publishedNowOrNeverAttempt = null;

            PlayerOne.CardOperations.OnFighterAbilityCommitted -= PublishCommittedCardAbility;
            PlayerTwo.CardOperations.OnFighterAbilityCommitted -= PublishCommittedCardAbility;
            SpecialCards.OnAdditionalSpecialAllowanceCommitted -= PublishCommittedAdditionalSpecial;

            PlayerOne.Effects.OnGameplayEffectCommitted -= PublishCommittedEffect;
            PlayerTwo.Effects.OnGameplayEffectCommitted -= PublishCommittedEffect;

            AttackChains.OnSequenceDeclared -= PublishAttackSequenceDeclared;
            AttackChains.OnAttemptStarted -= PublishAttackAttemptStarted;
            AttackChains.OnContactResolved -= PublishAttackContactResolved;
            AttackChains.OnSequenceClosed -= PublishAttackSequenceClosed;

            ZoneManager.OnGameplayCardCommitted -= PublishCommittedCardEvent;
            ZoneManager.OnGameplayDeckRefreshed -= PublishCommittedDeckRefresh;
            PlayerOne.ResourceResolver.OnResourceTransactionCommitted -= PublishCommittedResourceTransaction;
            PlayerTwo.ResourceResolver.OnResourceTransactionCommitted -= PublishCommittedResourceTransaction;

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
