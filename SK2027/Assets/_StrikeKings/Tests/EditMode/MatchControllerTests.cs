using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using StrikeKings.Core;

public class MatchControllerTests
{
    private CardZoneManager zones;

    private FighterData fighterOne;
    private FighterData fighterTwo;
    private EnergyCardData energyDefinition;
    private CardDatabase database;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchSettings settings;

    private int nextId;

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        fighterOne = CreateFighter();
        fighterTwo = CreateFighter();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        database =
            ScriptableObject.CreateInstance<CardDatabase>();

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

        MatchInputScheme inputScheme =
            Enum.GetValues(typeof(MatchInputScheme))
                .Cast<MatchInputScheme>()
                .First(value => value.ToString() != "None");

        AIDifficulty difficulty =
            Enum.GetValues(typeof(AIDifficulty))
                .Cast<AIDifficulty>()
                .First(value => value.ToString() != "None");

        settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            inputScheme,
            difficulty,
            123,
            database,
            fighterOne,
            fighterTwo);

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        playerOne?.Dispose();
        playerTwo?.Dispose();

        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(energyDefinition);
        UnityEngine.Object.DestroyImmediate(database);
    }

    #region Helpers

    private FighterData CreateFighter()
    {
        var fighter =
            ScriptableObject.CreateInstance<FighterData>();

        var serialized = new SerializedObject(fighter);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)FighterAbilityType.None;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return fighter;
    }

    private MatchController CreateController()
    {
        return new MatchController(
            settings,
            playerOne,
            playerTwo);
    }

    private CardInstance RegisterCard(
        PlayerState player,
        CardZone zone)
    {
        var card = new CardInstance(
            nextId++,
            player.PlayerId,
            energyDefinition);

        zones.RegisterCard(card, zone);

        return card;
    }

    private void ActivateController(
        MatchController controller)
    {
        Assert.IsTrue(
            controller.Match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            controller.Match.TryActivate(playerOne.PlayerId));
    }

    private void EnterAttack(
        MatchController controller)
    {
        ActivateController(controller);

        RegisterCard(playerOne, CardZone.DrawPile);
        RegisterCard(playerOne, CardZone.DrawPile);

        Assert.IsTrue(
            controller.PhaseManager
                .ResolveBeginDraw(playerOne.PlayerId).Success);

        Assert.IsTrue(
            controller.PhaseManager
                .TryCompleteEnergyPhase(playerOne.PlayerId));

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);
    }

    #endregion

    #region Construction Validation

    [Test]
    public void Constructor_NullSettings_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new MatchController(
                null,
                playerOne,
                playerTwo));
    }

    [Test]
    public void Constructor_NullPlayerOne_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new MatchController(
                settings,
                null,
                playerTwo));
    }

    [Test]
    public void Constructor_NullPlayerTwo_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new MatchController(
                settings,
                playerOne,
                null));
    }

    [Test]
    public void Constructor_SamePlayer_IsRejected()
    {
        Assert.Catch<ArgumentException>(() =>
            new MatchController(
                settings,
                playerOne,
                playerOne));
    }

    [Test]
    public void Constructor_DuplicatePlayerIds_IsRejected()
    {
        using (var duplicate = new PlayerState(
            playerOne.PlayerId,
            fighterTwo,
            zones,
            new System.Random(300)))
        {
            Assert.Catch<ArgumentException>(() =>
                new MatchController(
                    settings,
                    playerOne,
                    duplicate));
        }
    }

    [Test]
    public void Constructor_DifferentZoneManagers_IsRejected()
    {
        using (var foreignPlayer = new PlayerState(
            playerTwo.PlayerId,
            fighterTwo,
            new CardZoneManager(),
            new System.Random(300)))
        {
            Assert.Catch<ArgumentException>(() =>
                new MatchController(
                    settings,
                    playerOne,
                    foreignPlayer));
        }
    }

    [Test]
    public void Constructor_IncorrectFighterDefinition_IsRejected()
    {
        using (var incorrectPlayer = new PlayerState(
            playerTwo.PlayerId,
            fighterOne,
            zones,
            new System.Random(300)))
        {
            Assert.Catch<ArgumentException>(() =>
                new MatchController(
                    settings,
                    playerOne,
                    incorrectPlayer));
        }
    }

    #endregion

    #region System Ownership

    [Test]
    public void Constructor_PreservesStateReferences()
    {
        var controller = CreateController();

        Assert.IsNotNull(controller.Match);

        Assert.AreSame(
            settings,
            controller.Settings);

        Assert.AreSame(
            playerOne,
            controller.PlayerOne);

        Assert.AreSame(
            playerTwo,
            controller.PlayerTwo);

        Assert.AreSame(
            zones,
            controller.ZoneManager);

        Assert.AreEqual(
            MatchMode.PlayerVsAI,
            controller.Mode);
    }

    [Test]
    public void Constructor_CoordinatorsShareMatchState()
    {
        var controller = CreateController();

        Assert.IsNotNull(controller.TurnManager);
        Assert.IsNotNull(controller.PhaseManager);
        Assert.IsNotNull(controller.VictoryResolver);

        Assert.AreSame(
            controller.Match,
            controller.TurnManager.Match);

        Assert.AreSame(
            controller.Match,
            controller.PhaseManager.Match);

        Assert.AreSame(
            controller.Match,
            controller.VictoryResolver.Match);
    }

    [Test]
    public void Constructor_DoesNotStartMatch()
    {
        var controller = CreateController();

        Assert.AreEqual(
            MatchStatus.NotStarted,
            controller.Status);

        Assert.AreEqual(
            MatchPhase.None,
            controller.CurrentPhase);

        Assert.AreEqual(
            VictoryReason.None,
            controller.VictoryReason);

        Assert.IsNull(controller.ActivePlayer);
        Assert.IsNull(controller.OpeningPlayer);
        Assert.IsNull(controller.Winner);

        Assert.IsFalse(controller.IsActive);
        Assert.IsFalse(controller.IsTerminal);
        Assert.IsFalse(controller.IsResolving);

        Assert.IsFalse(
            playerOne.Cards.IsStartingHandInitialized);

        Assert.IsFalse(
            playerTwo.Cards.IsStartingHandInitialized);

        Assert.IsFalse(
            controller.TurnManager.IsCurrentTurnInitialized);
    }

    [Test]
    public void Constructor_DoesNotModifyResourcesOrCards()
    {
        RegisterCard(playerOne, CardZone.Hand);
        RegisterCard(playerOne, CardZone.Energy);
        RegisterCard(playerTwo, CardZone.DiscardPile);

        playerOne.Durability.ApplyDamage(10);

        var controller = CreateController();

        Assert.AreEqual(
            45,
            controller.PlayerOne.Durability.CurrentDurability);

        Assert.AreEqual(
            1,
            controller.PlayerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            1,
            controller.PlayerOne.HandCount);

        Assert.AreEqual(
            1,
            controller.PlayerTwo.DiscardCount);

        Assert.AreEqual(
            3,
            controller.ZoneManager.RegisteredCardCount);
    }

    [Test]
    public void Constructor_PreservesInitializationMarkers()
    {
        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        var controller = CreateController();

        Assert.IsTrue(
            controller.PlayerOne.Cards.IsStartingHandInitialized);

        Assert.IsTrue(
            controller.PlayerTwo.Cards.IsStartingHandInitialized);

        Assert.AreEqual(
            MatchStatus.NotStarted,
            controller.Status);
    }

    [Test]
    public void IndependentControllers_HaveIndependentSystems()
    {
        var first = CreateController();

        var secondZones = new CardZoneManager();

        using (var secondPlayerOne = new PlayerState(
            4,
            fighterOne,
            secondZones,
            new System.Random(100)))
        using (var secondPlayerTwo = new PlayerState(
            9,
            fighterTwo,
            secondZones,
            new System.Random(200)))
        {
            var second = new MatchController(
                settings,
                secondPlayerOne,
                secondPlayerTwo);

            Assert.AreNotSame(
                first.Match,
                second.Match);

            Assert.AreNotSame(
                first.TurnManager,
                second.TurnManager);

            Assert.AreNotSame(
                first.PhaseManager,
                second.PhaseManager);

            Assert.AreNotSame(
                first.VictoryResolver,
                second.VictoryResolver);

            Assert.AreNotSame(
                first.ZoneManager,
                second.ZoneManager);

            ActivateController(first);

            Assert.AreEqual(
                MatchStatus.Active,
                first.Status);

            Assert.AreEqual(
                MatchStatus.NotStarted,
                second.Status);
        }
    }

    [Test]
    public void PhaseManager_UsesControllersTurnManager()
    {
        var controller = CreateController();

        ActivateController(controller);

        RegisterCard(playerOne, CardZone.DrawPile);
        RegisterCard(playerOne, CardZone.DrawPile);

        Assert.IsFalse(
            controller.TurnManager.IsCurrentTurnInitialized);

        var result =
            controller.PhaseManager.ResolveBeginDraw(
                playerOne.PlayerId);

        Assert.IsTrue(result.Success);

        Assert.IsTrue(
            controller.TurnManager.IsCurrentTurnInitialized);

        Assert.AreEqual(
            1,
            controller.TurnManager.LastInitializedTurnNumber);
    }

    #endregion

    #region State Forwarding

    [Test]
    public void Controller_ReflectsCurrentMatchState()
    {
        var controller = CreateController();

        Assert.IsTrue(
            controller.Match.TryBeginInitialization());

        Assert.AreEqual(
            MatchStatus.Initializing,
            controller.Status);

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            controller.Match.TryActivate(playerOne.PlayerId));

        Assert.AreEqual(
            MatchStatus.Active,
            controller.Status);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);

        Assert.AreEqual(
            1,
            controller.TurnNumber);

        Assert.AreEqual(
            1,
            controller.RoundNumber);

        Assert.AreSame(
            playerOne,
            controller.ActivePlayer);

        Assert.AreSame(
            playerOne,
            controller.OpeningPlayer);

        Assert.IsTrue(controller.IsActive);
        Assert.IsFalse(controller.IsTerminal);
    }

    [Test]
    public void Controller_ReflectsResolutionLock()
    {
        var controller = CreateController();

        ActivateController(controller);

        Assert.IsFalse(controller.IsResolving);

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        Assert.IsTrue(controller.IsResolving);

        controller.Match.TryEndResolution();

        Assert.IsFalse(controller.IsResolving);
    }

    [Test]
    public void Controller_ReflectsCompletedMatch()
    {
        var controller = CreateController();

        EnterAttack(controller);

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(
                playerTwo.Durability.CurrentDurability);

        var victory =
            controller.VictoryResolver.ResolveResourceVictory(
                playerTwo,
                damage);

        Assert.IsTrue(victory.Success);

        Assert.AreEqual(
            MatchStatus.Completed,
            controller.Status);

        Assert.AreEqual(
            VictoryReason.DurabilityDepleted,
            controller.VictoryReason);

        Assert.AreSame(
            playerOne,
            controller.Winner);

        Assert.AreEqual(
            MatchPhase.None,
            controller.CurrentPhase);

        Assert.IsNull(controller.ActivePlayer);

        Assert.IsFalse(controller.IsActive);
        Assert.IsTrue(controller.IsTerminal);
    }

    [Test]
    public void Controller_ReflectsAbortedMatch()
    {
        var controller = CreateController();

        ActivateController(controller);

        Assert.IsTrue(
            controller.Match.TryAbortMatch());

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);

        Assert.AreEqual(
            VictoryReason.None,
            controller.VictoryReason);

        Assert.AreEqual(
            MatchPhase.None,
            controller.CurrentPhase);

        Assert.IsFalse(controller.IsActive);
        Assert.IsTrue(controller.IsTerminal);

        Assert.IsNull(controller.ActivePlayer);
        Assert.IsNull(controller.Winner);
    }

    #endregion
}