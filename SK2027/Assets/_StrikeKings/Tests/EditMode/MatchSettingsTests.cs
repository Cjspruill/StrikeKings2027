using System;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class MatchSettingsTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
    }

    private MatchSettings CreateSettings(
        MatchMode mode = MatchMode.PlayerVsAI,
        MatchInputScheme inputScheme =
            MatchInputScheme.KeyboardMouse,
        AIDifficulty difficulty = AIDifficulty.Medium,
        int seed = 12345,
        float reactionDuration = 3f)
    {
        return new MatchSettings(
            mode,
            inputScheme,
            difficulty,
            seed,
            database,
            fighterOne,
            fighterTwo,
            reactionDuration);
    }

    #region Configuration Tests

    [Test]
    public void Constructor_StoresConfiguration()
    {
        var settings = CreateSettings(
            seed: 98765,
            reactionDuration: 5f);

        Assert.AreEqual(
            MatchMode.PlayerVsAI, settings.Mode);

        Assert.AreEqual(
            MatchInputScheme.KeyboardMouse,
            settings.InputScheme);

        Assert.AreEqual(
            AIDifficulty.Medium,
            settings.Difficulty);

        Assert.AreEqual(98765, settings.Seed);
        Assert.AreSame(database, settings.CardDatabase);

        Assert.AreSame(
            fighterOne,
            settings.PlayerOneFighter);

        Assert.AreSame(
            fighterTwo,
            settings.PlayerTwoFighter);

        Assert.AreEqual(
            5f,
            settings.ReactionClaimDurationSeconds);
    }

    [Test]
    public void Constructor_UsesDefaultReactionDuration()
    {
        var settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse,
            AIDifficulty.Medium,
            12345,
            database,
            fighterOne,
            fighterTwo);

        Assert.AreEqual(
            3f,
            settings.ReactionClaimDurationSeconds);
    }

    [Test]
    public void Constructor_AllowsMirrorMatches()
    {
        var settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            MatchInputScheme.KeyboardMouse,
            AIDifficulty.Medium,
            12345,
            database,
            fighterOne,
            fighterOne);

        Assert.AreSame(
            settings.PlayerOneFighter,
            settings.PlayerTwoFighter);
    }

    #endregion

    #region Match Mode Tests

    [TestCase(MatchMode.None)]
    [TestCase((MatchMode)99)]
    public void Constructor_RejectsInvalidMode(
        MatchMode mode)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CreateSettings(mode: mode));
    }

    [TestCase(MatchInputScheme.KeyboardMouse)]
    [TestCase(MatchInputScheme.Gamepad)]
    public void Constructor_AcceptsPlayerVsAIInput(
        MatchInputScheme inputScheme)
    {
        var settings = CreateSettings(
            inputScheme: inputScheme);

        Assert.IsTrue(settings.IsPlayerVsAI);
        Assert.IsFalse(settings.IsLocalPlayerVsPlayer);

        Assert.AreEqual(
            inputScheme,
            settings.InputScheme);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void Constructor_AcceptsLocalVersusInput(
        MatchInputScheme inputScheme)
    {
        var settings = CreateSettings(
            MatchMode.LocalPlayerVsPlayer,
            inputScheme,
            AIDifficulty.None);

        Assert.IsTrue(settings.IsLocalPlayerVsPlayer);
        Assert.IsFalse(settings.IsPlayerVsAI);

        Assert.AreEqual(
            inputScheme,
            settings.InputScheme);
    }

    #endregion

    #region Input Validation Tests

    [TestCase(MatchInputScheme.None)]
    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    [TestCase((MatchInputScheme)99)]
    public void Constructor_RejectsInvalidPlayerVsAIInput(
        MatchInputScheme inputScheme)
    {
        Assert.Throws<ArgumentException>(() =>
            CreateSettings(inputScheme: inputScheme));
    }

    [TestCase(MatchInputScheme.None)]
    [TestCase(MatchInputScheme.KeyboardMouse)]
    [TestCase(MatchInputScheme.Gamepad)]
    [TestCase((MatchInputScheme)99)]
    public void Constructor_RejectsInvalidLocalVersusInput(
        MatchInputScheme inputScheme)
    {
        Assert.Throws<ArgumentException>(() =>
            CreateSettings(
                MatchMode.LocalPlayerVsPlayer,
                inputScheme,
                AIDifficulty.None));
    }

    #endregion

    #region AI Difficulty Tests

    [TestCase(AIDifficulty.Easy)]
    [TestCase(AIDifficulty.Medium)]
    [TestCase(AIDifficulty.Hard)]
    public void Constructor_AcceptsApprovedDifficulties(
        AIDifficulty difficulty)
    {
        var settings = CreateSettings(
            difficulty: difficulty);

        Assert.AreEqual(
            difficulty,
            settings.Difficulty);
    }

    [TestCase(AIDifficulty.None)]
    [TestCase((AIDifficulty)99)]
    public void Constructor_RejectsInvalidAIDifficulty(
        AIDifficulty difficulty)
    {
        Assert.Throws<ArgumentException>(() =>
            CreateSettings(difficulty: difficulty));
    }

    [TestCase(AIDifficulty.Easy)]
    [TestCase(AIDifficulty.Medium)]
    [TestCase(AIDifficulty.Hard)]
    [TestCase((AIDifficulty)99)]
    public void Constructor_RejectsLocalVersusAIDifficulty(
        AIDifficulty difficulty)
    {
        Assert.Throws<ArgumentException>(() =>
            CreateSettings(
                MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.TwoGamepads,
                difficulty));
    }

    #endregion

    #region Dependency Validation Tests

    [Test]
    public void Constructor_RejectsNullDatabase()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new MatchSettings(
                MatchMode.PlayerVsAI,
                MatchInputScheme.KeyboardMouse,
                AIDifficulty.Medium,
                12345,
                null,
                fighterOne,
                fighterTwo));
    }

    [Test]
    public void Constructor_RejectsNullPlayerOneFighter()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new MatchSettings(
                MatchMode.PlayerVsAI,
                MatchInputScheme.KeyboardMouse,
                AIDifficulty.Medium,
                12345,
                database,
                null,
                fighterTwo));
    }

    [Test]
    public void Constructor_RejectsNullPlayerTwoFighter()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new MatchSettings(
                MatchMode.PlayerVsAI,
                MatchInputScheme.KeyboardMouse,
                AIDifficulty.Medium,
                12345,
                database,
                fighterOne,
                null));
    }

    #endregion

    #region Reaction Duration Tests

    [TestCase(0f)]
    [TestCase(-1f)]
    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    [TestCase(float.NegativeInfinity)]
    public void Constructor_RejectsInvalidReactionDuration(
        float duration)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CreateSettings(reactionDuration: duration));
    }

    #endregion

    #region Seed Tests

    [TestCase(0)]
    [TestCase(-17)]
    [TestCase(12345)]
    [TestCase(int.MinValue)]
    [TestCase(int.MaxValue)]
    public void Constructor_PreservesSeed(int seed)
    {
        var settings = CreateSettings(seed: seed);

        Assert.AreEqual(seed, settings.Seed);
    }

    #endregion
}