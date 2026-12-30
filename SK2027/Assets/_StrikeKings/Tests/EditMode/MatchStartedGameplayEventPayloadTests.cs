using System;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchStartedGameplayEventPayloadTests
{
    private static MatchStartedGameplayEventPayload Create(
        int seed = 12345,
        string matchMode = "PvE",
        int openingPlayerIndex = 0,
        string playerOneFighterId = "FighterA",
        string playerTwoFighterId = "FighterB")
    {
        return new MatchStartedGameplayEventPayload(
            seed,
            matchMode,
            openingPlayerIndex,
            playerOneFighterId,
            playerTwoFighterId);
    }

    [Test]
    public void Constructor_PreservesAllProperties()
    {
        var payload = Create();

        Assert.That(payload.Seed, Is.EqualTo(12345));
        Assert.That(payload.MatchMode, Is.EqualTo("PvE"));
        Assert.That(payload.OpeningPlayerIndex, Is.Zero);

        Assert.That(
            payload.PlayerOneFighterId,
            Is.EqualTo("FighterA"));

        Assert.That(
            payload.PlayerTwoFighterId,
            Is.EqualTo("FighterB"));
    }

    [TestCase(0)]
    [TestCase(12345)]
    [TestCase(-12345)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Constructor_PreservesSeed(int seed)
    {
        Assert.That(
            Create(seed: seed).Seed,
            Is.EqualTo(seed));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_RejectsInvalidMatchMode(
        string mode)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(matchMode: mode));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Constructor_AcceptsOpeningPlayer(int index)
    {
        Assert.That(
            Create(openingPlayerIndex: index)
                .OpeningPlayerIndex,
            Is.EqualTo(index));
    }

    [TestCase(-1)]
    [TestCase(2)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsInvalidOpeningPlayer(
        int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Create(openingPlayerIndex: index));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_RejectsInvalidPlayerOneFighter(
        string id)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(playerOneFighterId: id));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Constructor_RejectsInvalidPlayerTwoFighter(
        string id)
    {
        Assert.Throws<ArgumentException>(() =>
            Create(playerTwoFighterId: id));
    }

    [Test]
    public void Constructor_AllowsMirrorMatch()
    {
        var payload = Create(
            playerOneFighterId: "FighterA",
            playerTwoFighterId: "FighterA");

        Assert.That(
            payload.PlayerOneFighterId,
            Is.EqualTo(payload.PlayerTwoFighterId));
    }

    [TestCase("PvE")]
    [TestCase("LocalPvP")]
    [TestCase("AutomatedPlaytest")]
    public void Constructor_PreservesModeIdentifier(
        string mode)
    {
        Assert.That(
            Create(matchMode: mode).MatchMode,
            Is.EqualTo(mode));
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type = typeof(MatchStartedGameplayEventPayload);

        Assert.That(type.IsSealed, Is.True);

        foreach (var property in type.GetProperties())
            Assert.That(property.CanWrite, Is.False);
    }

    [Test]
    public void Payload_InheritsBaseContract()
    {
        GameplayEventPayload payload = Create();

        Assert.That(
            payload,
            Is.TypeOf<MatchStartedGameplayEventPayload>());
    }
}