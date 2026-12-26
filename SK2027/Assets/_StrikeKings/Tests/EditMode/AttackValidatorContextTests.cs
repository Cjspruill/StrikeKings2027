using System;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class AttackValidatorContextTests
{
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private CardDatabase database;
    private AttackCardData attackDefinition;

    private CardZoneManager zones;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;
    private TurnManager turnManager;
    private PhaseManager phaseManager;

    private AttackValidator validator;

    [SetUp]
    public void SetUp()
    {
        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        zones = new CardZoneManager();

        playerOne = new PlayerState(
            4,
            fighterOne,
            zones,
            new System.Random(100));

        playerTwo = new PlayerState(
            9,
            fighterTwo,
            zones,
            new System.Random(200));

        var settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse,
            AIDifficulty.Medium,
            12345,
            database,
            fighterOne,
            fighterTwo);

        match = new MatchState(
            settings,
            playerOne,
            playerTwo);

        turnManager = new TurnManager(match);

        phaseManager = new PhaseManager(
            match,
            turnManager);

        validator = new AttackValidator(phaseManager);
    }

    [TearDown]
    public void TearDown()
    {
        playerOne.Dispose();
        playerTwo.Dispose();

        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(attackDefinition);
    }

    private void Activate(
        int openingPlayerId = 4,
        bool initializeTurn = true)
    {
        Assert.That(match.TryBeginInitialization(), Is.True);

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.That(
            match.TryActivate(openingPlayerId),
            Is.True);

        if (initializeTurn)
        {
            Assert.That(
                turnManager.TryInitializeCurrentTurn(),
                Is.True);
        }
    }

    private void EnterAttack(
        int openingPlayerId = 4,
        bool initializeTurn = true)
    {
        Activate(openingPlayerId, initializeTurn);

        Assert.That(
            match.TryAdvancePhase(MatchPhase.EnergyPlacement),
            Is.True);

        Assert.That(
            match.TryAdvancePhase(MatchPhase.Attack),
            Is.True);
    }

    [Test]
    public void Constructor_NullPhaseManager_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AttackValidator(null));
    }

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void Validate_ActivePlayerAgainstOpponent_IsValid(
        int attackerId,
        int defenderId)
    {
        EnterAttack(attackerId);

        var result = validator.ValidateDeclarationContext(
            attackerId,
            defenderId);

        Assert.That(result.IsValid, Is.True);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.Valid));

        Assert.That(result.AttackerId, Is.EqualTo(attackerId));
        Assert.That(result.DefenderId, Is.EqualTo(defenderId));
        Assert.That(result.TurnNumber, Is.EqualTo(1));
        Assert.That(result.RoundNumber, Is.EqualTo(1));
    }

    [TestCase(MatchStatus.NotStarted)]
    [TestCase(MatchStatus.Initializing)]
    [TestCase(MatchStatus.Aborted)]
    [TestCase(MatchStatus.Completed)]
    public void Validate_InactiveMatch_IsRejected(
        MatchStatus status)
    {
        switch (status)
        {
            case MatchStatus.Initializing:
                Assert.That(
                    match.TryBeginInitialization(),
                    Is.True);
                break;

            case MatchStatus.Aborted:
                Activate();

                Assert.That(
                    match.TryAbortMatch(),
                    Is.True);
                break;

            case MatchStatus.Completed:
                EnterAttack();

                playerTwo.ResourceResolver.TryApplyDamage(
                    playerTwo.Durability.CurrentDurability);

                Assert.That(
                    match.TryCompleteMatch(
                        4,
                        VictoryReason.DurabilityDepleted),
                    Is.True);
                break;
        }

        Assert.That(match.Status, Is.EqualTo(status));

        var result = validator.ValidateDeclarationContext(4, 9);

        Assert.That(result.IsValid, Is.False);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.MatchInactive));
    }

    [TestCase(MatchPhase.BeginDraw)]
    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Cleanup)]
    [TestCase(MatchPhase.End)]
    public void Validate_IncorrectPhase_IsRejected(
        MatchPhase phase)
    {
        Activate();

        if (phase != MatchPhase.BeginDraw)
        {
            Assert.That(
                match.TryAdvancePhase(MatchPhase.EnergyPlacement),
                Is.True);
        }

        if (phase == MatchPhase.Cleanup ||
            phase == MatchPhase.End)
        {
            Assert.That(
                match.TryAdvancePhase(MatchPhase.Attack),
                Is.True);

            Assert.That(
                match.TryAdvancePhase(MatchPhase.Cleanup),
                Is.True);
        }

        if (phase == MatchPhase.End)
        {
            Assert.That(
                match.TryAdvancePhase(MatchPhase.End),
                Is.True);
        }

        Assert.That(match.CurrentPhase, Is.EqualTo(phase));

        var result = validator.ValidateDeclarationContext(4, 9);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.IncorrectPhase));
    }

    [Test]
    public void Validate_ResolutionInProgress_IsRejected()
    {
        EnterAttack();

        Assert.That(match.TryBeginResolution(), Is.True);

        var result = validator.ValidateDeclarationContext(4, 9);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.ResolutionInProgress));

        Assert.That(match.IsResolving, Is.True);
    }

    [TestCase(-1)]
    [TestCase(99)]
    public void Validate_UnknownAttacker_IsRejected(int attackerId)
    {
        EnterAttack();

        var result = validator.ValidateDeclarationContext(
            attackerId,
            9);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.UnknownAttacker));
    }

    [TestCase(-1)]
    [TestCase(99)]
    public void Validate_UnknownDefender_IsRejected(int defenderId)
    {
        EnterAttack();

        var result = validator.ValidateDeclarationContext(
            4,
            defenderId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.UnknownDefender));
    }

    [TestCase(4)]
    [TestCase(9)]
    public void Validate_SelfTarget_IsRejected(int playerId)
    {
        EnterAttack(playerId);

        var result = validator.ValidateDeclarationContext(
            playerId,
            playerId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.SelfTarget));
    }

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void Validate_NonActivePlayer_IsRejected(
        int openingPlayerId,
        int attackerId)
    {
        EnterAttack(openingPlayerId);

        var result = validator.ValidateDeclarationContext(
            attackerId,
            openingPlayerId);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.AttackerNotActivePlayer));
    }

    [TestCase(4, 0)]
    [TestCase(9, 0)]
    [TestCase(4, 1)]
    [TestCase(9, 1)]
    [TestCase(4, 2)]
    [TestCase(9, 2)]
    public void Validate_UnavailableParticipant_IsRejected(
        int playerId,
        int unavailableState)
    {
        EnterAttack();

        PlayerState player = match.GetPlayer(playerId);

        switch (unavailableState)
        {
            case 0:
                player.Dispose();
                break;

            case 1:
                player.Durability.ApplyDamage(
                    player.Durability.CurrentDurability);
                break;

            case 2:
                player.ResourceResolver.TryApplyDamage(
                    player.Durability.CurrentDurability);
                break;
        }

        var result = validator.ValidateDeclarationContext(4, 9);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.ParticipantUnavailable));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Validate_DisposedCardSubsystem_IsRejected(
        bool disposeManager)
    {
        EnterAttack();

        if (disposeManager)
        {
            playerOne.Cards.Dispose();
        }
        else
        {
            playerOne.Cards.Deck.Dispose();
        }

        var result = validator.ValidateDeclarationContext(4, 9);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.ParticipantUnavailable));
    }

    [Test]
    public void Validate_UninitializedTurn_IsRejected()
    {
        EnterAttack(initializeTurn: false);

        var result = validator.ValidateDeclarationContext(4, 9);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.TurnUninitialized));
    }

    [TestCase(4, CardZone.CommittedAttack)]
    [TestCase(9, CardZone.CommittedAttack)]
    [TestCase(4, CardZone.Resolving)]
    [TestCase(9, CardZone.Resolving)]
    public void Validate_UnresolvedCards_IsRejected(
        int ownerId,
        CardZone zone)
    {
        EnterAttack();

        zones.RegisterCard(
            new CardInstance(
                1,
                ownerId,
                attackDefinition),
            zone);

        var result = validator.ValidateDeclarationContext(4, 9);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.UnresolvedAttackCards));
    }

    [Test]
    public void Validate_RepeatedEvaluation_DoesNotMutateMatch()
    {
        EnterAttack();

        int attackerDurability =
            playerOne.Durability.CurrentDurability;

        int defenderDurability =
            playerTwo.Durability.CurrentDurability;

        int registeredCards = zones.RegisteredCardCount;

        for (int i = 0; i < 10; i++)
        {
            Assert.That(
                validator.ValidateDeclarationContext(4, 9).IsValid,
                Is.True);
        }

        Assert.That(match.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.TurnNumber, Is.EqualTo(1));
        Assert.That(match.RoundNumber, Is.EqualTo(1));

        Assert.That(
            playerOne.Durability.CurrentDurability,
            Is.EqualTo(attackerDurability));

        Assert.That(
            playerTwo.Durability.CurrentDurability,
            Is.EqualTo(defenderDurability));

        Assert.That(
            zones.RegisteredCardCount,
            Is.EqualTo(registeredCards));
    }

    [Test]
    public void DefaultResult_IsNotValid()
    {
        AttackValidationResult result = default;

        Assert.That(result.IsValid, Is.False);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackValidationOutcome.None));
    }
}