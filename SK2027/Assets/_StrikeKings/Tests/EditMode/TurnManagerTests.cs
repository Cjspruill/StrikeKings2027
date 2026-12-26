using System;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class TurnManagerTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;
    private TurnManager turnManager;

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

    private void ActivateMatch(int openingPlayerId = 4)
    {
        Assert.IsTrue(
            match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayerId));

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());
    }

    private void AdvanceToAttack()
    {
        if (!turnManager.IsCurrentTurnInitialized)
        {
            Assert.IsTrue(
                turnManager.TryInitializeCurrentTurn());
        }

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));
    }

    private void AdvanceToEnd()
    {
        AdvanceToAttack();

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Cleanup));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));
    }

    #region Constructor Tests

    [Test]
    public void Constructor_RejectsNullMatch()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new TurnManager(null));
    }

    [Test]
    public void Constructor_StoresAuthoritativeMatch()
    {
        Assert.AreSame(
            match,
            turnManager.Match);
    }

    #endregion

    #region Turn Ownership Tests

    [Test]
    public void IsPlayerTurn_RejectsInactiveMatch()
    {
        Assert.IsFalse(
            turnManager.IsPlayerTurn(4));

        Assert.IsFalse(
            turnManager.IsPlayerTurn(9));
    }

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void IsPlayerTurn_RecognizesActiveParticipant(
        int openingPlayerId,
        int opposingPlayerId)
    {
        ActivateMatch(openingPlayerId);

        Assert.IsTrue(
            turnManager.IsPlayerTurn(
                openingPlayerId));

        Assert.IsFalse(
            turnManager.IsPlayerTurn(
                opposingPlayerId));
    }

    [TestCase(-1)]
    [TestCase(99)]
    public void IsPlayerTurn_RejectsUnknownParticipant(
        int playerId)
    {
        ActivateMatch();

        Assert.IsFalse(
            turnManager.IsPlayerTurn(playerId));
    }

    [Test]
    public void IsPlayerTurn_PreservesOwnershipDuringResolution()
    {
        ActivateMatch();

        Assert.IsTrue(
            match.TryBeginResolution());

        Assert.IsTrue(
            turnManager.IsPlayerTurn(4));

        Assert.IsFalse(
            turnManager.IsPlayerTurn(9));
    }

    #endregion

    #region Turn Advancement Validation Tests

    [Test]
    public void AdvanceTurn_RejectsInactiveMatch()
    {
        Assert.IsFalse(
            turnManager.TryAdvanceTurn());

        Assert.IsTrue(
            match.TryBeginInitialization());

        Assert.IsFalse(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(0, match.TurnNumber);
        Assert.AreEqual(0, match.RoundNumber);
    }

    [Test]
    public void AdvanceTurn_RequiresEndPhase()
    {
        ActivateMatch();

        Assert.IsFalse(
            turnManager.TryAdvanceTurn());

        var phases = new[]
        {
            MatchPhase.EnergyPlacement,
            MatchPhase.Attack,
            MatchPhase.Cleanup
        };

        foreach (MatchPhase phase in phases)
        {
            Assert.IsTrue(
                match.TryAdvancePhase(phase));

            Assert.IsFalse(
                turnManager.TryAdvanceTurn());
        }

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);

        Assert.AreSame(
            playerOne,
            match.ActivePlayer);
    }

    [Test]
    public void AdvanceTurn_RejectsDuplicateAdvancement()
    {
        ActivateMatch();
        AdvanceToEnd();

        Assert.IsTrue(
            turnManager.TryAdvanceTurn());

        Assert.IsFalse(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(2, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);
    }

    [Test]
    public void AdvanceTurn_RejectsActiveResolution()
    {
        ActivateMatch();
        AdvanceToEnd();

        Assert.IsTrue(
            match.TryBeginResolution());

        Assert.IsFalse(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(1, match.TurnNumber);

        Assert.IsTrue(
            match.TryEndResolution());

        Assert.IsTrue(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(2, match.TurnNumber);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AdvanceTurn_RejectsUnavailableParticipant(
        bool disposed)
    {
        ActivateMatch();
        AdvanceToEnd();

        if (disposed)
        {
            playerTwo.Dispose();
        }
        else
        {
            playerTwo.Durability.ApplyDamage(
                playerTwo.Durability.CurrentDurability);
        }

        Assert.IsFalse(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);
        Assert.AreSame(playerOne, match.ActivePlayer);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AdvanceTurn_RejectsTerminalMatch(
        bool completed)
    {
        ActivateMatch();

        if (completed)
        {
            AdvanceToAttack();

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
            turnManager.TryAdvanceTurn());

        Assert.IsFalse(
            turnManager.IsPlayerTurn(4));

        Assert.IsFalse(
            turnManager.IsPlayerTurn(9));
    }

    #endregion

    #region Turn Progression Tests

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void AdvanceTurn_SwitchesActiveParticipant(
        int openingPlayerId,
        int opposingPlayerId)
    {
        ActivateMatch(openingPlayerId);
        AdvanceToEnd();

        Assert.IsTrue(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(
            opposingPlayerId,
            match.ActivePlayerId);

        Assert.AreEqual(2, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        Assert.AreEqual(
            openingPlayerId,
            match.OpeningPlayerId);

        Assert.IsTrue(
            turnManager.IsPlayerTurn(
                opposingPlayerId));

        Assert.IsFalse(
            turnManager.IsPlayerTurn(
                openingPlayerId));
    }

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void AdvanceTurn_IncrementsRoundAfterBothTurns(
        int openingPlayerId,
        int opposingPlayerId)
    {
        ActivateMatch(openingPlayerId);

        AdvanceToEnd();

        Assert.IsTrue(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(
            opposingPlayerId,
            match.ActivePlayerId);

        Assert.AreEqual(1, match.RoundNumber);

        AdvanceToEnd();

        Assert.IsTrue(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(
            openingPlayerId,
            match.ActivePlayerId);

        Assert.AreEqual(3, match.TurnNumber);
        Assert.AreEqual(2, match.RoundNumber);
    }

    [Test]
    public void AdvanceTurn_PreservesProgressionAcrossMultipleRounds()
    {
        ActivateMatch();

        for (int i = 1; i <= 10; i++)
        {
            AdvanceToEnd();

            Assert.IsTrue(
                turnManager.TryAdvanceTurn());

            int expectedTurn = i + 1;

            int expectedRound =
                (expectedTurn + 1) / 2;

            int expectedPlayerId =
                expectedTurn % 2 == 1
                    ? 4
                    : 9;

            Assert.AreEqual(
                expectedTurn,
                match.TurnNumber);

            Assert.AreEqual(
                expectedRound,
                match.RoundNumber);

            Assert.AreEqual(
                expectedPlayerId,
                match.ActivePlayerId);

            Assert.AreEqual(
                4,
                match.OpeningPlayerId);

            Assert.AreEqual(
                MatchPhase.BeginDraw,
                match.CurrentPhase);
        }
    }

    #endregion
}