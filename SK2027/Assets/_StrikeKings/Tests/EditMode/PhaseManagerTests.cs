using System;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class PhaseManagerTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchSettings settings;
    private MatchState match;

    private TurnManager turnManager;
    private PhaseManager phaseManager;

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        var zones = new CardZoneManager();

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

        settings = new MatchSettings(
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
    }

    [TearDown]
    public void TearDown()
    {
        playerOne.Dispose();
        playerTwo.Dispose();

        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
    }

    private void ActivateMatch(
        int openingPlayerId = 4,
        bool initializeTurn = false)
    {
        Assert.IsTrue(
            match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayerId));

        if (initializeTurn)
        {
            Assert.IsTrue(
                turnManager.TryInitializeCurrentTurn());
        }
    }

    private void AdvanceToPhase(
        MatchPhase targetPhase)
    {
        if (targetPhase == MatchPhase.BeginDraw)
            return;

        var phases = new[]
        {
            MatchPhase.EnergyPlacement,
            MatchPhase.Attack,
            MatchPhase.Cleanup,
            MatchPhase.End
        };

        foreach (MatchPhase phase in phases)
        {
            Assert.IsTrue(
                match.TryAdvancePhase(phase));

            if (phase == targetPhase)
                return;
        }
    }

    #region Constructor Tests

    [Test]
    public void Constructor_RejectsNullMatch()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PhaseManager(
                null,
                turnManager));
    }

    [Test]
    public void Constructor_RejectsNullTurnManager()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PhaseManager(
                match,
                null));
    }

    [Test]
    public void Constructor_RejectsDifferentMatch()
    {
        var otherMatch = new MatchState(
            settings,
            playerOne,
            playerTwo);

        var otherTurnManager =
            new TurnManager(otherMatch);

        Assert.Throws<ArgumentException>(() =>
            new PhaseManager(
                match,
                otherTurnManager));
    }

    [Test]
    public void Constructor_StoresSharedDependencies()
    {
        Assert.AreSame(
            match,
            phaseManager.Match);

        Assert.AreSame(
            turnManager,
            phaseManager.TurnManager);
    }

    #endregion

    #region Phase Query Tests

    [Test]
    public void IsCurrentPhase_RejectsInactiveMatch()
    {
        Assert.IsFalse(
            phaseManager.IsCurrentPhase(
                MatchPhase.None));

        Assert.IsFalse(
            phaseManager.IsCurrentPhase(
                MatchPhase.BeginDraw));

        Assert.IsTrue(
            match.TryBeginInitialization());

        Assert.IsFalse(
            phaseManager.IsCurrentPhase(
                MatchPhase.BeginDraw));
    }

    [TestCase(MatchPhase.BeginDraw)]
    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Attack)]
    [TestCase(MatchPhase.Cleanup)]
    [TestCase(MatchPhase.End)]
    public void IsCurrentPhase_RecognizesCurrentPhase(
        MatchPhase phase)
    {
        ActivateMatch(initializeTurn: true);

        AdvanceToPhase(phase);

        Assert.IsTrue(
            phaseManager.IsCurrentPhase(phase));
    }

    [TestCase(MatchPhase.None)]
    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase((MatchPhase)99)]
    public void IsCurrentPhase_RejectsInvalidOrDifferentPhase(
        MatchPhase phase)
    {
        ActivateMatch();

        Assert.IsFalse(
            phaseManager.IsCurrentPhase(phase));
    }

    #endregion

    #region Participant Authorization Tests

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void OwnTurnPhase_RecognizesActiveParticipant(
        int openingPlayerId,
        int opposingPlayerId)
    {
        ActivateMatch(openingPlayerId);

        Assert.IsTrue(
            phaseManager.CanProcessOwnTurnPhase(
                openingPlayerId,
                MatchPhase.BeginDraw));

        Assert.IsFalse(
            phaseManager.CanProcessOwnTurnPhase(
                opposingPlayerId,
                MatchPhase.BeginDraw));
    }

    [TestCase(9)]
    [TestCase(-1)]
    [TestCase(99)]
    public void OwnTurnPhase_RejectsUnauthorizedParticipant(
        int playerId)
    {
        ActivateMatch();

        Assert.IsFalse(
            phaseManager.CanProcessOwnTurnPhase(
                playerId,
                MatchPhase.BeginDraw));
    }

    [TestCase(MatchPhase.None)]
    [TestCase(MatchPhase.Attack)]
    [TestCase((MatchPhase)99)]
    public void OwnTurnPhase_RejectsIncorrectPhase(
        MatchPhase phase)
    {
        ActivateMatch();

        Assert.IsFalse(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                phase));
    }

    [Test]
    public void OwnTurnPhase_RejectsInactiveMatch()
    {
        Assert.IsFalse(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.BeginDraw));

        Assert.IsTrue(
            match.TryBeginInitialization());

        Assert.IsFalse(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.BeginDraw));
    }

    #endregion

    #region Turn Initialization Tests

    [Test]
    public void OwnTurnPhase_AllowsBeginDrawBeforeInitialization()
    {
        ActivateMatch();

        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);

        Assert.IsTrue(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.BeginDraw));

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        Assert.IsTrue(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.BeginDraw));
    }

    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Attack)]
    [TestCase(MatchPhase.Cleanup)]
    [TestCase(MatchPhase.End)]
    public void OwnTurnPhase_RequiresInitializationForLaterPhases(
        MatchPhase phase)
    {
        ActivateMatch();

        AdvanceToPhase(phase);

        Assert.IsFalse(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                phase));
    }

    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Attack)]
    [TestCase(MatchPhase.Cleanup)]
    [TestCase(MatchPhase.End)]
    public void OwnTurnPhase_AcceptsInitializedLaterPhase(
        MatchPhase phase)
    {
        ActivateMatch(initializeTurn: true);

        AdvanceToPhase(phase);

        Assert.IsTrue(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                phase));
    }

    #endregion

    #region Resolution Protection Tests

    [Test]
    public void OwnTurnPhase_RejectsActiveResolution()
    {
        ActivateMatch(initializeTurn: true);

        Assert.IsTrue(
            match.TryBeginResolution());

        Assert.IsTrue(
            phaseManager.IsCurrentPhase(
                MatchPhase.BeginDraw));

        Assert.IsFalse(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.BeginDraw));

        Assert.IsTrue(
            match.TryEndResolution());

        Assert.IsTrue(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.BeginDraw));
    }

    #endregion

    #region Participant Availability Tests

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void OwnTurnPhase_RejectsUnavailableParticipant(
        int unavailableType)
    {
        ActivateMatch();

        switch (unavailableType)
        {
            case 0:

                playerTwo.Durability.ApplyDamage(
                    playerTwo.Durability.CurrentDurability);

                break;

            case 1:

                playerTwo.Dispose();

                break;

            case 2:

                playerTwo.Cards.Dispose();

                break;

            case 3:

                playerTwo.Cards.Deck.Dispose();

                break;
        }

        Assert.IsFalse(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.BeginDraw));
    }

    #endregion

    #region Terminal Protection Tests

    [TestCase(false)]
    [TestCase(true)]
    public void OwnTurnPhase_RejectsTerminalMatch(
        bool completed)
    {
        ActivateMatch(initializeTurn: true);

        if (completed)
        {
            AdvanceToPhase(MatchPhase.Attack);

            Assert.IsTrue(
                match.TryCompleteMatch(
                    4,
                    VictoryReason.NowOrNever));
        }
        else
        {
            Assert.IsTrue(
                match.TryAbortMatch());
        }

        Assert.IsFalse(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.BeginDraw));

        Assert.IsFalse(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.Attack));

        Assert.IsFalse(
            phaseManager.IsCurrentPhase(
                MatchPhase.None));
    }

    #endregion

    #region Query Isolation Tests

    [Test]
    public void OwnTurnPhase_DoesNotMutateMatchState()
    {
        ActivateMatch();

        Assert.IsTrue(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.BeginDraw));

        Assert.IsTrue(
            phaseManager.CanProcessOwnTurnPhase(
                4,
                MatchPhase.BeginDraw));

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);

        Assert.IsFalse(match.IsResolving);

        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);

        Assert.AreEqual(
            0,
            turnManager.LastInitializedTurnNumber);
    }

    #endregion
}