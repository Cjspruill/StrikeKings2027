using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class TurnManagerLifecycleTests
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

    private void ActivateMatch(int openingPlayerId = 4)
    {
        Assert.IsTrue(
            match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayerId));
    }

    private void AdvanceToPhase(
        MatchPhase targetPhase)
    {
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

    private void AdvanceTurn()
    {
        AdvanceToPhase(MatchPhase.End);

        Assert.IsTrue(
            turnManager.TryAdvanceTurn());
    }

    private void SeedUsage(
        PlayerState player,
        int instanceId)
    {
        player.Fighter.RecordAbilityUse();

        var card = new CardInstance(
            instanceId,
            player.PlayerId,
            energyDefinition);

        zones.RegisterCard(
            card,
            CardZone.Hand);

        Assert.IsTrue(
            player.Energy.TryPlaceEnergy(instanceId));

        player.Energy.SetPlacementAllowance(1);
    }

    #region Initialization State Tests

    [Test]
    public void Constructor_InitializesLifecycleTracking()
    {
        Assert.AreEqual(
            0,
            turnManager.LastInitializedTurnNumber);

        Assert.AreEqual(
            0,
            turnManager.LastInitializedRoundNumber);

        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);
    }

    [Test]
    public void InitializeTurn_RequiresActiveMatch()
    {
        Assert.IsFalse(
            turnManager.TryInitializeCurrentTurn());

        Assert.IsTrue(
            match.TryBeginInitialization());

        Assert.IsFalse(
            turnManager.TryInitializeCurrentTurn());
    }

    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Attack)]
    [TestCase(MatchPhase.Cleanup)]
    [TestCase(MatchPhase.End)]
    public void InitializeTurn_RequiresBeginDrawPhase(
        MatchPhase phase)
    {
        ActivateMatch();

        AdvanceToPhase(phase);

        Assert.IsFalse(
            turnManager.TryInitializeCurrentTurn());

        Assert.AreEqual(
            0,
            turnManager.LastInitializedTurnNumber);
    }

    [Test]
    public void InitializeTurn_RejectsActiveResolution()
    {
        ActivateMatch();

        Assert.IsTrue(
            match.TryBeginResolution());

        Assert.IsFalse(
            turnManager.TryInitializeCurrentTurn());

        Assert.IsTrue(
            match.TryEndResolution());

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());
    }

    [TestCase(false)]
    [TestCase(true)]
    public void InitializeTurn_RejectsUnavailableParticipant(
        bool disposed)
    {
        ActivateMatch();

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
            turnManager.TryInitializeCurrentTurn());

        Assert.AreEqual(
            0,
            turnManager.LastInitializedTurnNumber);

        Assert.AreEqual(
            0,
            turnManager.LastInitializedRoundNumber);
    }

    #endregion

    #region Opening Turn Tests

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void InitializeTurn_ResetsOpeningParticipant(
        int openingPlayerId,
        int opposingPlayerId)
    {
        ActivateMatch(openingPlayerId);

        SeedUsage(playerOne, 1);
        SeedUsage(playerTwo, 2);

        PlayerState openingPlayer =
            match.GetPlayer(openingPlayerId);

        PlayerState opposingPlayer =
            match.GetPlayer(opposingPlayerId);

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        Assert.AreEqual(
            0,
            openingPlayer.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            1,
            opposingPlayer.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            0,
            openingPlayer.Fighter.RoundAbilityUses);

        Assert.AreEqual(
            0,
            opposingPlayer.Fighter.RoundAbilityUses);

        Assert.AreEqual(
            1,
            openingPlayer.Fighter.AttackAbilityUses);

        Assert.AreEqual(
            1,
            openingPlayer.Fighter.MatchAbilityUses);

        Assert.AreEqual(
            1,
            opposingPlayer.Fighter.MatchAbilityUses);

        Assert.AreEqual(
            0,
            openingPlayer.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            EnergySystem.BasePlacementAllowance,
            openingPlayer.Energy.PlacementAllowance);

        Assert.AreEqual(
            1,
            opposingPlayer.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            1,
            opposingPlayer.Energy.PlacementAllowance);

        // Existing Energy cards must remain in play.
        Assert.AreEqual(
            1,
            openingPlayer.Energy.AvailableEnergy);

        Assert.AreEqual(
            1,
            opposingPlayer.Energy.AvailableEnergy);

        Assert.AreEqual(
            1,
            turnManager.LastInitializedTurnNumber);

        Assert.AreEqual(
            1,
            turnManager.LastInitializedRoundNumber);

        Assert.IsTrue(
            turnManager.IsCurrentTurnInitialized);
    }

    [Test]
    public void InitializeTurn_RejectsDuplicateInitialization()
    {
        ActivateMatch();

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        SeedUsage(playerOne, 1);

        Assert.IsFalse(
            turnManager.TryInitializeCurrentTurn());

        Assert.AreEqual(
            1,
            playerOne.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            1,
            playerOne.Fighter.RoundAbilityUses);

        Assert.AreEqual(
            1,
            playerOne.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            1,
            playerOne.Energy.PlacementAllowance);
    }

    #endregion

    #region Subsequent Turn Tests

    [Test]
    public void InitializeTurn_ResetsOnlyNewOwnerWithinSameRound()
    {
        ActivateMatch();

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        SeedUsage(playerOne, 1);
        SeedUsage(playerTwo, 2);

        AdvanceTurn();

        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        Assert.AreSame(
            playerTwo,
            match.ActivePlayer);

        Assert.AreEqual(
            1,
            playerOne.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            0,
            playerTwo.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            1,
            playerOne.Fighter.RoundAbilityUses);

        Assert.AreEqual(
            1,
            playerTwo.Fighter.RoundAbilityUses);

        Assert.AreEqual(
            1,
            playerOne.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            0,
            playerTwo.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            1,
            playerTwo.Energy.AvailableEnergy);

        Assert.AreEqual(
            2,
            turnManager.LastInitializedTurnNumber);

        Assert.AreEqual(
            1,
            turnManager.LastInitializedRoundNumber);
    }

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void InitializeTurn_NewRoundResetsBothParticipants(
        int openingPlayerId,
        int opposingPlayerId)
    {
        ActivateMatch(openingPlayerId);

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        AdvanceTurn();

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        SeedUsage(playerOne, 1);
        SeedUsage(playerTwo, 2);

        AdvanceTurn();

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        PlayerState openingPlayer =
            match.GetPlayer(openingPlayerId);

        PlayerState opposingPlayer =
            match.GetPlayer(opposingPlayerId);

        Assert.AreEqual(
            0,
            playerOne.Fighter.RoundAbilityUses);

        Assert.AreEqual(
            0,
            playerTwo.Fighter.RoundAbilityUses);

        Assert.AreEqual(
            0,
            openingPlayer.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            1,
            opposingPlayer.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            1,
            playerOne.Fighter.MatchAbilityUses);

        Assert.AreEqual(
            1,
            playerTwo.Fighter.MatchAbilityUses);

        Assert.AreEqual(
            1,
            playerOne.Fighter.AttackAbilityUses);

        Assert.AreEqual(
            1,
            playerTwo.Fighter.AttackAbilityUses);

        Assert.AreEqual(
            3,
            turnManager.LastInitializedTurnNumber);

        Assert.AreEqual(
            2,
            turnManager.LastInitializedRoundNumber);

        Assert.IsTrue(
            turnManager.IsCurrentTurnInitialized);
    }

    [Test]
    public void InitializeTurn_RejectsSkippedInitialization()
    {
        ActivateMatch();

        AdvanceToPhase(MatchPhase.End);

        Assert.IsTrue(
            match.TryBeginNextTurn(
                9,
                2,
                1));

        Assert.IsFalse(
            turnManager.TryInitializeCurrentTurn());

        Assert.AreEqual(
            0,
            turnManager.LastInitializedTurnNumber);
    }

    #endregion

    #region Terminal Protection Tests

    [TestCase(false)]
    [TestCase(true)]
    public void InitializeTurn_RejectsTerminalMatch(
        bool completed)
    {
        ActivateMatch();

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
            turnManager.TryInitializeCurrentTurn());

        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);
    }

    #endregion
}