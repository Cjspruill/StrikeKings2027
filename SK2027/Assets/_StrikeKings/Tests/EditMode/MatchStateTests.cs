using System;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class MatchStateTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;

    private CardZoneManager zoneManager;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchSettings settings;

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        zoneManager = new CardZoneManager();

        playerOne = new PlayerState(
            4,
            fighterOne,
            zoneManager,
            new System.Random(100));

        playerTwo = new PlayerState(
            9,
            fighterTwo,
            zoneManager,
            new System.Random(200));

        settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse,
            AIDifficulty.Medium,
            12345,
            database,
            fighterOne,
            fighterTwo);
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

    private MatchState CreateMatch()
    {
        return new MatchState(
            settings,
            playerOne,
            playerTwo);
    }

    #region Initialization Tests

    [Test]
    public void Constructor_StoresSettingsAndParticipants()
    {
        var match = CreateMatch();

        Assert.AreSame(settings, match.Settings);
        Assert.AreSame(playerOne, match.PlayerOne);
        Assert.AreSame(playerTwo, match.PlayerTwo);
        Assert.AreSame(zoneManager, match.ZoneManager);

        Assert.AreEqual(
            MatchMode.PlayerVsAI,
            match.Mode);
    }

    [Test]
    public void Constructor_InitializesUnstartedState()
    {
        var match = CreateMatch();

        Assert.AreEqual(
            MatchStatus.NotStarted,
            match.Status);

        Assert.AreEqual(
            MatchPhase.None,
            match.CurrentPhase);

        Assert.AreEqual(0, match.TurnNumber);
        Assert.AreEqual(0, match.RoundNumber);

        Assert.IsNull(match.OpeningPlayer);
        Assert.IsNull(match.ActivePlayer);
        Assert.IsNull(match.Winner);

        Assert.IsNull(match.OpeningPlayerId);
        Assert.IsNull(match.ActivePlayerId);
        Assert.IsNull(match.WinnerId);

        Assert.AreEqual(
            VictoryReason.None,
            match.VictoryReason);

        Assert.IsFalse(match.IsResolving);
        Assert.IsFalse(match.IsActive);
        Assert.IsFalse(match.IsTerminal);
    }

    [Test]
    public void Constructor_RejectsNullSettings()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new MatchState(
                null,
                playerOne,
                playerTwo));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Constructor_RejectsNullParticipant(
        bool firstParticipant)
    {
        Assert.Throws<ArgumentNullException>(() =>
            new MatchState(
                settings,
                firstParticipant ? null : playerOne,
                firstParticipant ? playerTwo : null));
    }

    #endregion

    #region Participant Validation Tests

    [Test]
    public void Constructor_RejectsDuplicatePlayerIds()
    {
        using var duplicate = new PlayerState(
            playerOne.PlayerId,
            fighterTwo,
            zoneManager,
            new System.Random(300));

        Assert.Throws<ArgumentException>(() =>
            new MatchState(
                settings,
                playerOne,
                duplicate));
    }

    [Test]
    public void Constructor_RejectsSeparateZoneManagers()
    {
        using var otherPlayer = new PlayerState(
            playerTwo.PlayerId,
            fighterTwo,
            new CardZoneManager(),
            new System.Random(300));

        Assert.Throws<ArgumentException>(() =>
            new MatchState(
                settings,
                playerOne,
                otherPlayer));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Constructor_RejectsMismatchedFighter(
        bool firstParticipant)
    {
        using var mismatchedPlayer = new PlayerState(
            firstParticipant
                ? playerOne.PlayerId
                : playerTwo.PlayerId,

            firstParticipant
                ? fighterTwo
                : fighterOne,

            zoneManager,
            new System.Random(300));

        Assert.Throws<ArgumentException>(() =>
            new MatchState(
                settings,

                firstParticipant
                    ? mismatchedPlayer
                    : playerOne,

                firstParticipant
                    ? playerTwo
                    : mismatchedPlayer));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Constructor_RejectsDisposedParticipant(
        bool firstParticipant)
    {
        var participant = firstParticipant
            ? playerOne
            : playerTwo;

        participant.Dispose();

        Assert.Throws<ArgumentException>(() =>
            CreateMatch());
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Constructor_RejectsInactiveParticipant(
        bool finalizeDefeat)
    {
        playerOne.Durability.ApplyDamage(
            playerOne.Durability.MaxDurability);

        if (finalizeDefeat)
        {
            playerOne.Durability.TryFinalizeDefeat();
        }

        Assert.Throws<ArgumentException>(() =>
            CreateMatch());
    }

    [Test]
    public void Constructor_AllowsMirrorMatch()
    {
        var mirrorSettings = new MatchSettings(
            MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse,
            AIDifficulty.Medium,
            12345,
            database,
            fighterOne,
            fighterOne);

        using var mirrorPlayer = new PlayerState(
            playerTwo.PlayerId,
            fighterOne,
            zoneManager,
            new System.Random(300));

        var match = new MatchState(
            mirrorSettings,
            playerOne,
            mirrorPlayer);

        Assert.AreSame(
            match.PlayerOne.Fighter.Definition,
            match.PlayerTwo.Fighter.Definition);

        Assert.AreNotSame(
            match.PlayerOne.Fighter,
            match.PlayerTwo.Fighter);
    }

    #endregion

    #region Participant Lookup Tests

    [TestCase(4)]
    [TestCase(9)]
    public void ContainsPlayer_RecognizesParticipant(
        int playerId)
    {
        var match = CreateMatch();

        Assert.IsTrue(
            match.ContainsPlayer(playerId));
    }

    [TestCase(4)]
    [TestCase(9)]
    public void TryGetPlayer_ReturnsCorrectParticipant(
        int playerId)
    {
        var match = CreateMatch();

        bool found = match.TryGetPlayer(
            playerId,
            out var participant);

        Assert.IsTrue(found);
        Assert.AreEqual(
            playerId,
            participant.PlayerId);
    }

    [TestCase(4)]
    [TestCase(9)]
    public void GetPlayer_ReturnsCorrectParticipant(
        int playerId)
    {
        var match = CreateMatch();

        Assert.AreSame(
            playerId == 4 ? playerOne : playerTwo,
            match.GetPlayer(playerId));
    }

    [TestCase(-1)]
    [TestCase(99)]
    public void Lookup_RejectsUnknownParticipant(
        int playerId)
    {
        var match = CreateMatch();

        Assert.IsFalse(
            match.ContainsPlayer(playerId));

        Assert.IsFalse(
            match.TryGetPlayer(
                playerId,
                out var participant));

        Assert.IsNull(participant);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            match.GetPlayer(playerId));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            match.GetOpponent(playerId));
    }

    [TestCase(4)]
    [TestCase(9)]
    public void GetOpponent_ReturnsOpposingParticipant(
        int playerId)
    {
        var match = CreateMatch();

        Assert.AreSame(
            playerId == 4 ? playerTwo : playerOne,
            match.GetOpponent(playerId));
    }

    #endregion
}