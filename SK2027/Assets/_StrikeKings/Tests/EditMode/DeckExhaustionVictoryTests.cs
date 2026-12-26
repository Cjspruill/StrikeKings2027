using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using StrikeKings.Core;

public class DeckExhaustionVictoryTests
{
    private CardZoneManager zones;

    private FighterData fighterOne;
    private FighterData fighterTwo;
    private EnergyCardData energyDefinition;
    private CardDatabase database;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;
    private TurnManager turns;
    private PhaseManager phases;
    private VictoryResolver victory;

    private int nextId;

    private readonly System.Collections.Generic.List<CardData>
    nowOrNeverTestDefinitions =
        new System.Collections.Generic.List<CardData>();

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
            4, fighterOne, zones, new System.Random(100));

        playerTwo = new PlayerState(
            9, fighterTwo, zones, new System.Random(200));

        MatchInputScheme inputScheme =
            Enum.GetValues(typeof(MatchInputScheme))
                .Cast<MatchInputScheme>()
                .First(value => value.ToString() != "None");

        AIDifficulty difficulty =
            Enum.GetValues(typeof(AIDifficulty))
                .Cast<AIDifficulty>()
                .First(value => value.ToString() != "None");

        var settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            inputScheme,
            difficulty,
            123,
            database,
            fighterOne,
            fighterTwo);

        match = new MatchState(
            settings,
            playerOne,
            playerTwo);

        turns = new TurnManager(match);
        phases = new PhaseManager(match, turns);
        victory = new VictoryResolver(match);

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

        NowOrNeverTestAttempt.DestroyDefinitions(
    nowOrNeverTestDefinitions);
    }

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

    private void Activate(PlayerState openingPlayer)
    {
        Assert.IsTrue(match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayer.PlayerId));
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

    private void RegisterCards(
        PlayerState player,
        CardZone zone,
        int count)
    {
        for (int i = 0; i < count; i++)
            RegisterCard(player, zone);
    }

    private void ReduceDurabilityToFive(PlayerState player)
    {
        player.Durability.ApplyDamage(
            player.Durability.CurrentDurability - 5);

        Assert.AreEqual(
            5,
            player.Durability.CurrentDurability);

        Assert.IsTrue(player.IsActive);
    }

    private void EnterCleanup(
        PlayerState player,
        int deckCount = 2)
    {
        Activate(player);

        RegisterCards(
            player,
            CardZone.DrawPile,
            deckCount);

        Assert.IsTrue(
            phases.ResolveBeginDraw(player.PlayerId).Success);

        Assert.IsTrue(
            phases.TryCompleteEnergyPhase(player.PlayerId));

        Assert.IsTrue(
            phases.TryCompleteAttackPhase(player.PlayerId));

        Assert.AreEqual(
            MatchPhase.Cleanup,
            match.CurrentPhase);
    }

    private void AssertCompletedVictory(
        VictoryResolutionResult result,
        PlayerState winner,
        PlayerState loser)
    {
        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            VictoryResolutionOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            winner.PlayerId,
            result.WinnerId);

        Assert.AreEqual(
            loser.PlayerId,
            result.LosingPlayerId);

        Assert.AreEqual(
            VictoryReason.DeckExhaustion,
            result.Reason);

        Assert.AreEqual(
            MatchStatus.Completed,
            match.Status);

        Assert.AreEqual(
            winner.PlayerId,
            match.WinnerId);

        Assert.AreEqual(
            VictoryReason.DeckExhaustion,
            match.VictoryReason);

        Assert.AreEqual(
            MatchPhase.None,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);
        Assert.IsTrue(loser.IsDefeated);
        Assert.IsTrue(winner.IsActive);
    }

    #region Begin Draw

    [TestCase(true)]
    [TestCase(false)]
    public void BeginDraw_LethalRefresh_CompletesMatch(
        bool playerOneStarts)
    {
        PlayerState loser =
            playerOneStarts ? playerOne : playerTwo;

        PlayerState winner =
            playerOneStarts ? playerTwo : playerOne;

        Activate(loser);

        RegisterCard(loser, CardZone.DiscardPile);

        ReduceDurabilityToFive(loser);

        var drawResult =
            phases.ResolveBeginDraw(loser.PlayerId);

        Assert.IsTrue(drawResult.IsDefeated);
        Assert.IsTrue(drawResult.DrawRecorded);

        Assert.AreEqual(
            MatchStatus.Active,
            match.Status);

        Assert.IsFalse(match.IsResolving);

        var result =
            victory.ResolveBeginDrawVictory(drawResult);

        AssertCompletedVictory(result, winner, loser);
    }

    [Test]
    public void BeginDraw_NormalDraw_DoesNotCompleteMatch()
    {
        Activate(playerOne);

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            2);

        var drawResult =
            phases.ResolveBeginDraw(playerOne.PlayerId);

        var result =
            victory.ResolveBeginDrawVictory(drawResult);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.AreEqual(
            MatchStatus.Active,
            match.Status);

        Assert.IsNull(match.WinnerId);
    }

    [Test]
    public void BeginDraw_NonlethalRefresh_DoesNotCompleteMatch()
    {
        Activate(playerOne);

        RegisterCards(
            playerOne,
            CardZone.DiscardPile,
            2);

        int durabilityBefore =
            playerOne.Durability.CurrentDurability;

        var drawResult =
            phases.ResolveBeginDraw(playerOne.PlayerId);

        Assert.IsTrue(drawResult.Success);

        Assert.AreEqual(
            durabilityBefore - 5,
            playerOne.Durability.CurrentDurability);

        var result =
            victory.ResolveBeginDrawVictory(drawResult);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.IsTrue(match.IsActive);
    }

    [Test]
    public void BeginDraw_NoAvailableCards_IsNotVictory()
    {
        Activate(playerOne);

        var drawResult =
            phases.ResolveBeginDraw(playerOne.PlayerId);

        Assert.IsFalse(drawResult.IsDefeated);

        var result =
            victory.ResolveBeginDrawVictory(drawResult);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.IsTrue(match.IsActive);
    }

    [Test]
    public void BeginDraw_WrongPlayer_RejectsEvidence()
    {
        Activate(playerOne);

        var drawResult =
            phases.ResolveBeginDraw(playerTwo.PlayerId);

        var result =
            victory.ResolveBeginDrawVictory(drawResult);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);

        Assert.IsTrue(match.IsActive);
    }

    [Test]
    public void BeginDraw_ResultUsedInAttackPhase_IsRejected()
    {
        Activate(playerOne);

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            2);

        var drawResult =
            phases.ResolveBeginDraw(playerOne.PlayerId);

        Assert.IsTrue(
            phases.TryCompleteEnergyPhase(playerOne.PlayerId));

        var result =
            victory.ResolveBeginDrawVictory(drawResult);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            result.Outcome);
    }

    #endregion

    #region Cleanup Exchange

    [TestCase(true)]
    [TestCase(false)]
    public void CleanupExchange_LethalRefresh_CompletesMatch(
        bool playerOneStarts)
    {
        PlayerState loser =
            playerOneStarts ? playerOne : playerTwo;

        PlayerState winner =
            playerOneStarts ? playerTwo : playerOne;

        EnterCleanup(loser);

        ReduceDurabilityToFive(loser);

        CardInstance selected =
            loser.GetCardsInZone(CardZone.Hand)[0];

        var exchange =
            phases.ResolveCleanupExchange(
                loser.PlayerId,
                selected.InstanceId);

        Assert.IsTrue(exchange.IsDefeated);
        Assert.IsTrue(exchange.ExchangeRecorded);
        Assert.IsTrue(match.IsActive);
        Assert.IsFalse(match.IsResolving);

        var result =
            victory.ResolveCleanupExchangeVictory(exchange);

        AssertCompletedVictory(
            result,
            winner,
            loser);
    }

    [Test]
    public void CleanupExchange_NormalReplacement_IsNotVictory()
    {
        EnterCleanup(playerOne, 3);

        CardInstance selected =
            playerOne.GetCardsInZone(CardZone.Hand)[0];

        var exchange =
            phases.ResolveCleanupExchange(
                playerOne.PlayerId,
                selected.InstanceId);

        Assert.IsTrue(exchange.Success);

        var result =
            victory.ResolveCleanupExchangeVictory(exchange);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.IsTrue(match.IsActive);
    }

    [Test]
    public void CleanupExchange_Declined_IsNotVictory()
    {
        EnterCleanup(playerOne);

        var exchange =
            phases.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        var result =
            victory.ResolveCleanupExchangeVictory(exchange);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.IsTrue(match.IsActive);
    }

    [Test]
    public void CleanupExchange_Skipped_IsNotVictory()
    {
        Activate(playerOne);

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            2);

        Assert.IsTrue(
            phases.ResolveBeginDraw(playerOne.PlayerId).Success);

        Assert.IsTrue(
            phases.TryCompleteEnergyPhase(playerOne.PlayerId));

        // NEW: Execute and finalize an authentic failed
        // Now or Never attempt.
        NowOrNeverTestAttempt.CreateSyntheticFinalized(
            phases,
            ref nextId,
            nowOrNeverTestDefinitions);

        Assert.IsTrue(
            phases.TryCompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId));

        var exchange =
            phases.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        var result =
            victory.ResolveCleanupExchangeVictory(exchange);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.IsTrue(match.IsActive);
    }

    [Test]
    public void CleanupExchange_InvalidSelection_IsRejected()
    {
        EnterCleanup(playerOne);

        var exchange =
            phases.ResolveCleanupExchange(
                playerOne.PlayerId,
                9999);

        var result =
            victory.ResolveCleanupExchangeVictory(exchange);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);

        Assert.IsTrue(match.IsActive);
    }

    #endregion

    #region Lifecycle

    [Test]
    public void BeginDraw_DuplicateVictory_IsRejected()
    {
        Activate(playerOne);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        ReduceDurabilityToFive(playerOne);

        var drawResult =
            phases.ResolveBeginDraw(playerOne.PlayerId);

        Assert.IsTrue(
            victory.ResolveBeginDrawVictory(drawResult).Success);

        var duplicate =
            victory.ResolveBeginDrawVictory(drawResult);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            duplicate.Outcome);

        Assert.AreEqual(
            playerTwo.PlayerId,
            match.WinnerId);
    }

    [Test]
    public void BeginDraw_NullEvidence_IsRejected()
    {
        Activate(playerOne);

        var result =
            victory.ResolveBeginDrawVictory(null);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);
    }

    [Test]
    public void CleanupExchange_NullEvidence_IsRejected()
    {
        EnterCleanup(playerOne);

        var result =
            victory.ResolveCleanupExchangeVictory(null);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.Outcome);
    }

    [Test]
    public void Victory_DuringResolution_IsRejected()
    {
        Activate(playerOne);

        Assert.IsTrue(match.TryBeginResolution());

        try
        {
            var result =
                victory.ResolveBeginDrawVictory(null);

            Assert.AreEqual(
                VictoryResolutionOutcome.ResolutionInProgress,
                result.Outcome);
        }
        finally
        {
            match.TryEndResolution();
        }
    }

    #endregion
}