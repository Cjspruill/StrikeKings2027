using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class TurnManagerIntegrationTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private EnergyCardData energyDefinition;

    private CardZoneManager zones;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;
    private TurnManager turnManager;

    private int nextInstanceId;

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        ConfigureAbility(
            fighterOne,
            FighterAbilityType.AdditionalTurnDraw);

        ConfigureAbility(
            fighterTwo,
            FighterAbilityType.RetrieveDiscardedEnergy);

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

        nextInstanceId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        playerOne.Dispose();
        playerTwo.Dispose();

        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(energyDefinition);
    }

    private static void ConfigureAbility(
        FighterData definition,
        FighterAbilityType ability)
    {
        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("abilityType")
            .intValue = (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private void ActivateMatch(int openingPlayerId = 4)
    {
        Assert.IsTrue(
            match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayerId));
    }

    private void InitializeTurn()
    {
        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());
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

    private void CompleteTurn()
    {
        AdvanceToEnd();

        Assert.IsTrue(
            turnManager.TryAdvanceTurn());
    }

    private CardInstance RegisterCard(
        PlayerState player,
        CardZone zone)
    {
        var card = new CardInstance(
            nextInstanceId++,
            player.PlayerId,
            energyDefinition);

        zones.RegisterCard(card, zone);

        return card;
    }

    private void RegisterCards(
        PlayerState player,
        CardZone zone,
        int count)
    {
        for (int i = 0; i < count; i++)
        {
            RegisterCard(player, zone);
        }
    }

    #region Initialization Integration Tests

    [Test]
    public void AdvanceTurn_RejectsUninitializedOpeningTurn()
    {
        ActivateMatch();

        AdvanceToEnd();

        Assert.IsFalse(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);

        Assert.AreSame(
            playerOne,
            match.ActivePlayer);
    }

    [Test]
    public void AdvanceTurn_RejectsUninitializedSubsequentTurn()
    {
        ActivateMatch();

        InitializeTurn();

        CompleteTurn();

        Assert.AreEqual(2, match.TurnNumber);

        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);

        AdvanceToEnd();

        Assert.IsFalse(
            turnManager.TryAdvanceTurn());

        Assert.AreEqual(2, match.TurnNumber);

        Assert.AreSame(
            playerTwo,
            match.ActivePlayer);
    }

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void AdvanceTurn_RequiresNewOwnerInitialization(
        int openingPlayerId,
        int opposingPlayerId)
    {
        ActivateMatch(openingPlayerId);

        InitializeTurn();

        Assert.IsTrue(
            turnManager.IsCurrentTurnInitialized);

        CompleteTurn();

        Assert.AreEqual(
            opposingPlayerId,
            match.ActivePlayerId);

        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);

        Assert.AreEqual(
            1,
            turnManager.LastInitializedTurnNumber);

        InitializeTurn();

        Assert.IsTrue(
            turnManager.IsCurrentTurnInitialized);

        Assert.AreEqual(
            2,
            turnManager.LastInitializedTurnNumber);
    }

    [TestCase(1)]
    [TestCase(2)]
    public void InitializeTurn_RejectsPreviouslyResolvedDraw(
        int resolvedTurnNumber)
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            6);

        var drawResult =
            playerOne.CardOperations.ResolveTurnDraw(
                resolvedTurnNumber);

        Assert.IsTrue(drawResult.Success);

        Assert.IsFalse(
            turnManager.TryInitializeCurrentTurn());

        Assert.AreEqual(
            0,
            turnManager.LastInitializedTurnNumber);

        Assert.AreEqual(
            1,
            playerOne.Fighter.TurnAbilityUses);
    }

    #endregion

    #region Fighter Ability Integration Tests

    [Test]
    public void Bones_AdditionalDrawRestoredOnNextOwnTurn()
    {
        ActivateMatch(4);

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            10);

        InitializeTurn();

        var firstDraw =
            playerOne.CardOperations.ResolveTurnDraw(
                match.TurnNumber);

        Assert.IsTrue(firstDraw.Success);
        Assert.AreEqual(3, firstDraw.DrawnCount);

        Assert.AreEqual(
            1,
            playerOne.Fighter.TurnAbilityUses);

        Assert.IsFalse(
            turnManager.TryInitializeCurrentTurn());

        CompleteTurn();

        InitializeTurn();

        Assert.AreSame(
            playerTwo,
            match.ActivePlayer);

        Assert.AreEqual(
            1,
            playerOne.Fighter.TurnAbilityUses);

        CompleteTurn();

        InitializeTurn();

        Assert.AreSame(
            playerOne,
            match.ActivePlayer);

        Assert.AreEqual(
            0,
            playerOne.Fighter.TurnAbilityUses);

        var secondDraw =
            playerOne.CardOperations.ResolveTurnDraw(
                match.TurnNumber);

        Assert.IsTrue(secondDraw.Success);
        Assert.AreEqual(3, secondDraw.DrawnCount);

        Assert.AreEqual(
            6,
            playerOne.HandCount);

        Assert.AreEqual(
            1,
            playerOne.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            2,
            playerOne.Fighter.MatchAbilityUses);

        Assert.AreEqual(2, match.RoundNumber);
    }

    [Test]
    public void Cyrus_RetrievalRestoredOnNextOwnTurn()
    {
        ActivateMatch(9);

        CardInstance firstEnergy =
            RegisterCard(
                playerTwo,
                CardZone.DiscardPile);

        CardInstance secondEnergy =
            RegisterCard(
                playerTwo,
                CardZone.DiscardPile);

        InitializeTurn();

        var firstRetrieval =
            playerTwo.CardOperations.ResolveCyrusRetrieval(
                firstEnergy.InstanceId);

        Assert.IsTrue(firstRetrieval.Success);
        Assert.IsTrue(firstRetrieval.AbilityConsumed);

        Assert.AreEqual(
            1,
            playerTwo.Fighter.TurnAbilityUses);

        Assert.IsFalse(
            playerTwo.CardOperations
                .CanResolveCyrusRetrieval());

        CompleteTurn();

        InitializeTurn();

        Assert.AreEqual(
            1,
            playerTwo.Fighter.TurnAbilityUses);

        CompleteTurn();

        InitializeTurn();

        Assert.AreEqual(
            0,
            playerTwo.Fighter.TurnAbilityUses);

        var secondRetrieval =
            playerTwo.CardOperations.ResolveCyrusRetrieval(
                secondEnergy.InstanceId);

        Assert.IsTrue(secondRetrieval.Success);
        Assert.IsTrue(secondRetrieval.AbilityConsumed);

        Assert.AreEqual(2, playerTwo.HandCount);
        Assert.AreEqual(0, playerTwo.DiscardCount);

        Assert.AreEqual(
            2,
            playerTwo.Fighter.MatchAbilityUses);

        Assert.AreEqual(2, match.RoundNumber);
    }

    #endregion

    #region Subsystem Protection Tests

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void Lifecycle_RejectsDisposedCardSubsystem(
        bool atEndPhase,
        bool disposeDeckOnly)
    {
        ActivateMatch();

        if (atEndPhase)
        {
            InitializeTurn();

            AdvanceToEnd();
        }

        if (disposeDeckOnly)
        {
            playerTwo.Cards.Deck.Dispose();
        }
        else
        {
            playerTwo.Cards.Dispose();
        }

        if (atEndPhase)
        {
            Assert.IsFalse(
                turnManager.TryAdvanceTurn());

            Assert.AreEqual(
                MatchPhase.End,
                match.CurrentPhase);
        }
        else
        {
            Assert.IsFalse(
                turnManager.TryInitializeCurrentTurn());

            Assert.AreEqual(
                0,
                turnManager.LastInitializedTurnNumber);
        }

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);

        Assert.AreSame(
            playerOne,
            match.ActivePlayer);
    }

    #endregion
}