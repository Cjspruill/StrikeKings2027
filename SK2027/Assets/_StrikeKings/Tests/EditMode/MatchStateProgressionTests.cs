using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class MatchStateProgressionTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;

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

    private void InitializeHands()
    {
        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();
    }

    private void ActivateMatch(int openingPlayerId = 4)
    {
        Assert.IsTrue(match.TryBeginInitialization());

        InitializeHands();

        Assert.IsTrue(
            match.TryActivate(openingPlayerId));
    }

    private void AdvanceToEnd()
    {
        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Cleanup));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));
    }

    #region Initialization Tests

    [Test]
    public void BeginInitialization_TransitionsOnce()
    {
        Assert.IsTrue(match.TryBeginInitialization());

        Assert.AreEqual(
            MatchStatus.Initializing,
            match.Status);

        Assert.IsFalse(match.TryBeginInitialization());

        Assert.AreEqual(0, match.TurnNumber);
        Assert.AreEqual(0, match.RoundNumber);
        Assert.IsNull(match.ActivePlayer);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BeginInitialization_RejectsUnavailableParticipant(
        bool disposed)
    {
        if (disposed)
        {
            playerOne.Dispose();
        }
        else
        {
            playerOne.Durability.ApplyDamage(
                playerOne.Durability.MaxDurability);
        }

        Assert.IsFalse(
            match.TryBeginInitialization());

        Assert.AreEqual(
            MatchStatus.NotStarted,
            match.Status);
    }

    #endregion

    #region Activation Tests

    [Test]
    public void Activate_RequiresInitialization()
    {
        InitializeHands();

        Assert.IsFalse(match.TryActivate(4));

        Assert.AreEqual(
            MatchStatus.NotStarted,
            match.Status);
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void Activate_RequiresBothStartingHands(
        bool firstInitialized,
        bool secondInitialized)
    {
        Assert.IsTrue(match.TryBeginInitialization());

        if (firstInitialized)
            playerOne.Cards.MarkStartingHandInitialized();

        if (secondInitialized)
            playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsFalse(match.TryActivate(4));

        Assert.AreEqual(
            MatchStatus.Initializing,
            match.Status);

        Assert.AreEqual(0, match.TurnNumber);
        Assert.IsNull(match.ActivePlayer);
    }

    [TestCase(-1)]
    [TestCase(99)]
    public void Activate_RejectsUnknownOpeningPlayer(
        int playerId)
    {
        Assert.IsTrue(match.TryBeginInitialization());

        InitializeHands();

        Assert.IsFalse(
            match.TryActivate(playerId));

        Assert.IsNull(match.OpeningPlayer);
        Assert.IsNull(match.ActivePlayer);
    }

    [TestCase(4)]
    [TestCase(9)]
    public void Activate_InitializesOpeningTurn(
        int openingPlayerId)
    {
        ActivateMatch(openingPlayerId);

        Assert.AreEqual(
            MatchStatus.Active,
            match.Status);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);

        Assert.AreEqual(
            openingPlayerId,
            match.OpeningPlayerId);

        Assert.AreSame(
            match.OpeningPlayer,
            match.ActivePlayer);

        Assert.IsTrue(match.IsActive);
        Assert.IsFalse(match.IsTerminal);

        Assert.IsFalse(
            match.TryActivate(openingPlayerId));

        Assert.IsFalse(
            match.TryBeginInitialization());
    }

    #endregion

    #region Phase Progression Tests

    [Test]
    public void AdvancePhase_RejectsInactiveMatch()
    {
        Assert.IsFalse(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(match.TryBeginInitialization());

        Assert.IsFalse(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.AreEqual(
            MatchPhase.None,
            match.CurrentPhase);
    }

    [Test]
    public void AdvancePhase_FollowsApprovedSequence()
    {
        ActivateMatch();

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

            Assert.AreEqual(
                phase,
                match.CurrentPhase);

            Assert.AreEqual(1, match.TurnNumber);
            Assert.AreEqual(1, match.RoundNumber);
            Assert.AreSame(playerOne, match.ActivePlayer);
        }
    }

    [TestCase(MatchPhase.None)]
    [TestCase(MatchPhase.BeginDraw)]
    [TestCase(MatchPhase.Attack)]
    [TestCase(MatchPhase.Cleanup)]
    [TestCase(MatchPhase.End)]
    [TestCase((MatchPhase)99)]
    public void AdvancePhase_RejectsInvalidTransition(
        MatchPhase nextPhase)
    {
        ActivateMatch();

        Assert.IsFalse(
            match.TryAdvancePhase(nextPhase));

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);
    }

    [Test]
    public void AdvancePhase_RejectsBackwardAndWrappedTransitions()
    {
        ActivateMatch();

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsFalse(
            match.TryAdvancePhase(
                MatchPhase.BeginDraw));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Cleanup));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));

        Assert.IsFalse(
            match.TryAdvancePhase(
                MatchPhase.BeginDraw));

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);
    }

    #endregion

    #region Turn Progression Tests

    [Test]
    public void BeginNextTurn_RequiresActiveMatch()
    {
        Assert.IsFalse(
            match.TryBeginNextTurn(9, 2, 1));

        Assert.AreEqual(0, match.TurnNumber);
    }

    [Test]
    public void BeginNextTurn_RequiresEndPhase()
    {
        ActivateMatch();

        Assert.IsFalse(
            match.TryBeginNextTurn(9, 2, 1));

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
                match.TryBeginNextTurn(9, 2, 1));
        }

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreSame(playerOne, match.ActivePlayer);
    }

    [TestCase(4)]
    [TestCase(-1)]
    [TestCase(99)]
    public void BeginNextTurn_RejectsInvalidParticipant(
        int nextPlayerId)
    {
        ActivateMatch();
        AdvanceToEnd();

        Assert.IsFalse(
            match.TryBeginNextTurn(
                nextPlayerId,
                2,
                1));

        Assert.AreSame(playerOne, match.ActivePlayer);
        Assert.AreEqual(1, match.TurnNumber);
    }

    [TestCase(1, 1)]
    [TestCase(3, 1)]
    [TestCase(2, 0)]
    [TestCase(2, 2)]
    public void BeginNextTurn_RejectsInvalidCounters(
        int nextTurn,
        int nextRound)
    {
        ActivateMatch();
        AdvanceToEnd();

        Assert.IsFalse(
            match.TryBeginNextTurn(
                9,
                nextTurn,
                nextRound));

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);
        Assert.AreSame(playerOne, match.ActivePlayer);
    }

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void BeginNextTurn_AlternatesParticipantsAndRounds(
        int openingPlayerId,
        int opposingPlayerId)
    {
        ActivateMatch(openingPlayerId);

        AdvanceToEnd();

        Assert.IsTrue(
            match.TryBeginNextTurn(
                opposingPlayerId,
                2,
                1));

        Assert.AreEqual(2, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);

        Assert.AreEqual(
            opposingPlayerId,
            match.ActivePlayerId);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        AdvanceToEnd();

        Assert.IsFalse(
            match.TryBeginNextTurn(
                openingPlayerId,
                3,
                1));

        Assert.IsTrue(
            match.TryBeginNextTurn(
                openingPlayerId,
                3,
                2));

        Assert.AreEqual(3, match.TurnNumber);
        Assert.AreEqual(2, match.RoundNumber);

        Assert.AreEqual(
            openingPlayerId,
            match.ActivePlayerId);

        Assert.AreEqual(
            openingPlayerId,
            match.OpeningPlayerId);

        AdvanceToEnd();

        Assert.IsTrue(
            match.TryBeginNextTurn(
                opposingPlayerId,
                4,
                2));

        Assert.AreEqual(4, match.TurnNumber);
        Assert.AreEqual(2, match.RoundNumber);
    }

    #endregion

    #region Progression Protection Tests

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void Progression_RejectsUnavailableParticipant(
        bool atEndPhase,
        bool disposed)
    {
        ActivateMatch();

        if (atEndPhase)
            AdvanceToEnd();

        if (disposed)
        {
            playerTwo.Dispose();
        }
        else
        {
            playerTwo.Durability.ApplyDamage(
                playerTwo.Durability.MaxDurability);
        }

        if (atEndPhase)
        {
            Assert.IsFalse(
                match.TryBeginNextTurn(9, 2, 1));

            Assert.AreEqual(
                MatchPhase.End,
                match.CurrentPhase);
        }
        else
        {
            Assert.IsFalse(
                match.TryAdvancePhase(
                    MatchPhase.EnergyPlacement));

            Assert.AreEqual(
                MatchPhase.BeginDraw,
                match.CurrentPhase);
        }

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);
        Assert.AreSame(playerOne, match.ActivePlayer);
    }

    #endregion
}