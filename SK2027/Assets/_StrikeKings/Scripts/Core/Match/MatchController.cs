namespace StrikeKings.Core
{
    public sealed partial class MatchController
    {
        public MatchState Match { get; }

        public TurnManager TurnManager { get; }

        public PhaseManager PhaseManager { get; }

        public VictoryResolver VictoryResolver { get; }

        internal RandomService Randomness { get; }

        internal DiceService Dice { get; }

        internal AccuracyResolver Accuracy { get; }

        internal AttackValidator AttackValidator { get; }

        internal AttackSequenceCommitmentResolver AttackCommitment { get; }

        internal AttackAttemptPreparationResolver AttackPreparation { get; }

        internal AttackAttemptExecutionResolver AttackExecution { get; }

        internal AttackAttemptFinalizationResolver AttackFinalization { get; }

        internal AttackSequenceCleanupResolver AttackCleanup { get; }

        internal AttackChainResolver AttackChains { get; }

        internal AttackController Attacks { get; }

        internal NowOrNeverValidator NowOrNeverValidation { get; }

        public MatchSettings Settings =>
            Match.Settings;

        public CardZoneManager ZoneManager =>
            Match.ZoneManager;

        public PlayerState PlayerOne =>
            Match.PlayerOne;

        public PlayerState PlayerTwo =>
            Match.PlayerTwo;

        public MatchMode Mode =>
            Match.Mode;

        public MatchStatus Status =>
            Match.Status;

        public MatchPhase CurrentPhase =>
            Match.CurrentPhase;

        public int TurnNumber =>
            Match.TurnNumber;

        public int RoundNumber =>
            Match.RoundNumber;

        public PlayerState ActivePlayer =>
            Match.ActivePlayer;

        public PlayerState OpeningPlayer =>
            Match.OpeningPlayer;

        public PlayerState Winner =>
            Match.Winner;

        public VictoryReason VictoryReason =>
            Match.VictoryReason;

        public bool IsActive =>
            Match.IsActive;

        public bool IsTerminal =>
            Match.IsTerminal;

        public bool IsResolving =>
            Match.IsResolving;

        internal NowOrNeverCommitmentResolver NowOrNeverCommitments
        {
            get;
        }

        internal NowOrNeverExecutionResolver NowOrNeverExecutions
        {
            get;
        }

        internal NowOrNeverFinalizationResolver
    NowOrNeverFinalizations
        {
            get;
        }

        public MatchController(
      MatchSettings settings,
      PlayerState playerOne,
      PlayerState playerTwo)
      : this(
          settings,
          playerOne,
          playerTwo,
          false,
          null)
        {
        }

        private MatchController(
            MatchSettings settings,
            PlayerState playerOne,
            PlayerState playerTwo,
            bool ownsParticipants,
            RandomService randomness)
        {
            Match = new MatchState(
                settings,
                playerOne,
                playerTwo,
                PublishCommittedGameplayTransition);

            this.ownsParticipants = ownsParticipants;

            Randomness = randomness ??
                new RandomService(settings.Seed);

            Dice = new DiceService(Randomness);

            Accuracy = new AccuracyResolver(Dice);

            TurnManager =
                new TurnManager(Match);

            PhaseManager =
                new PhaseManager(
                    Match,
                    TurnManager);

            AttackValidator = new AttackValidator(PhaseManager);

            AttackCommitment = new AttackSequenceCommitmentResolver(
                AttackValidator);

            AttackPreparation = new AttackAttemptPreparationResolver(
                AttackValidator);

            AttackExecution = new AttackAttemptExecutionResolver(
                Match,
                Accuracy);

            AttackFinalization = new AttackAttemptFinalizationResolver(
                Match);

            AttackCleanup = new AttackSequenceCleanupResolver(Match);

            AttackChains = new AttackChainResolver(
                AttackPreparation,
                AttackExecution,
                AttackFinalization,
                AttackCleanup);

            Attacks = new AttackController(
                AttackCommitment,
                AttackChains);

            Effects = new EffectResolver(
    Match,
    Attacks,
    Randomness);

            TurnManager.AttachEffectLifetimes(
    Effects);

            SpecialCards = new SpecialCardResolver(
                Effects);

            FinisherEffects = new FinisherEffectResolver(
                Effects);

            EffectDefinitions =
    Settings.EffectDefinitionCatalog != null
        ? Settings.EffectDefinitionCatalog.CreateLookup()
        : null;

            NowOrNeverValidation = new NowOrNeverValidator(PhaseManager);

            NowOrNeverCommitments =
    new NowOrNeverCommitmentResolver(
        NowOrNeverValidation);

            NowOrNeverExecutions =
    new NowOrNeverExecutionResolver(
        NowOrNeverCommitments,
        Dice);

            NowOrNeverFinalizations =
    new NowOrNeverFinalizationResolver(
        NowOrNeverCommitments);

            VictoryResolver =
                new VictoryResolver(Match);

            NowOrNeverCommitments.OnGameplayAttemptCommitted += PublishNowOrNeverAttemptCommitted;
            NowOrNeverFinalizations.OnGameplayAttemptFinalized += PublishNowOrNeverAttemptFinalized;

            PlayerOne.CardOperations.OnFighterAbilityCommitted += PublishCommittedCardAbility;
            PlayerTwo.CardOperations.OnFighterAbilityCommitted += PublishCommittedCardAbility;
            SpecialCards.OnAdditionalSpecialAllowanceCommitted += PublishCommittedAdditionalSpecial;

            PlayerOne.Effects.OnGameplayEffectCommitted += PublishCommittedEffect;
            PlayerTwo.Effects.OnGameplayEffectCommitted += PublishCommittedEffect;

            AttackChains.OnSequenceDeclared += PublishAttackSequenceDeclared;
            AttackChains.OnAttemptStarted += PublishAttackAttemptStarted;
            AttackChains.OnContactResolved += PublishAttackContactResolved;
            AttackChains.OnSequenceClosed += PublishAttackSequenceClosed;

            ZoneManager.OnGameplayCardCommitted += PublishCommittedCardEvent;
            ZoneManager.OnGameplayDeckRefreshed += PublishCommittedDeckRefresh;
            PlayerOne.ResourceResolver.OnResourceTransactionCommitted += PublishCommittedResourceTransaction;
            PlayerTwo.ResourceResolver.OnResourceTransactionCommitted += PublishCommittedResourceTransaction;
        }
    }
}
