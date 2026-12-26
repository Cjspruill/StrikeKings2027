using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class BeginDrawCommandTests
{
    private CardZoneManager zones;

    private FighterData fighterOne;
    private FighterData fighterTwo;

    private EnergyCardData energyDefinition;
    private AttackCardData attackDefinition;
    private CardDatabase database;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchController controller;

    private int nextId;

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        controller?.Dispose();

        playerOne?.Dispose();
        playerTwo?.Dispose();

        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(energyDefinition);
        UnityEngine.Object.DestroyImmediate(attackDefinition);
        UnityEngine.Object.DestroyImmediate(database);
    }

    #region Helpers

    private void ConfigureFighter(
        FighterData fighter,
        FighterAbilityType ability)
    {
        var serialized =
            new SerializedObject(fighter);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private void CreateController(
        FighterAbilityType abilityOne =
            FighterAbilityType.None)
    {
        ConfigureFighter(fighterOne, abilityOne);

        ConfigureFighter(
            fighterTwo,
            FighterAbilityType.None);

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

        var settings = new MatchSettings(
            MatchMode.PlayerVsAI,
            inputScheme,
            difficulty,
            123,
            database,
            fighterOne,
            fighterTwo);

        controller = new MatchController(
            settings,
            playerOne,
            playerTwo);
    }

    private void Activate(PlayerState openingPlayer)
    {
        Assert.IsTrue(
            controller.Match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            controller.Match.TryActivate(
                openingPlayer.PlayerId));
    }

    private CardInstance RegisterCard(
        PlayerState player,
        CardZone zone,
        CardData definition = null)
    {
        var card = new CardInstance(
            nextId++,
            player.PlayerId,
            definition ?? energyDefinition);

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

    private void ReduceDurabilityToFive(
        PlayerState player)
    {
        player.Durability.ApplyDamage(
            player.Durability.CurrentDurability - 5);
    }

    private void AssertNormalCompletion(
        BeginDrawCommandResult result)
    {
        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.IsTrue(result.DrawRecorded);
        Assert.IsTrue(result.PhaseAdvanced);

        Assert.IsFalse(result.IsMatchCompleted);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.VictoryResult.Outcome);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            controller.CurrentPhase);

        Assert.IsTrue(controller.IsActive);
        Assert.IsFalse(controller.IsExecutingCommand);

        Assert.IsFalse(
            controller.HasPendingBeginDrawVictory);
    }

    private void AssertVictory(
        BeginDrawCommandResult result,
        PlayerState winner,
        PlayerState loser)
    {
        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.IsMatchCompleted);
        Assert.IsTrue(result.DrawRecorded);

        Assert.AreEqual(
            MatchCommandOutcome.MatchCompleted,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.Completed,
            result.VictoryResult.Outcome);

        Assert.AreEqual(
            winner.PlayerId,
            result.VictoryResult.WinnerId);

        Assert.AreEqual(
            loser.PlayerId,
            result.VictoryResult.LosingPlayerId);

        Assert.AreSame(winner, controller.Winner);

        Assert.AreEqual(
            MatchStatus.Completed,
            controller.Status);

        Assert.AreEqual(
            VictoryReason.DeckExhaustion,
            controller.VictoryReason);

        Assert.IsFalse(controller.IsExecutingCommand);

        Assert.IsFalse(
            controller.HasPendingBeginDrawVictory);

        Assert.IsTrue(loser.IsDefeated);
    }

    #endregion

    #region Successful Commands

    [TestCase(true)]
    [TestCase(false)]
    public void NormalDraw_AdvancesToEnergyPlacement(
        bool playerOneStarts)
    {
        CreateController();

        PlayerState player =
            playerOneStarts ? playerOne : playerTwo;

        Activate(player);

        RegisterCards(
            player,
            CardZone.DrawPile,
            3);

        var result =
            controller.ResolveBeginDraw(player.PlayerId);

        AssertNormalCompletion(result);

        Assert.AreEqual(
            2,
            result.PhaseResult.DrawResult.DrawnCount);

        Assert.AreEqual(2, player.HandCount);
        Assert.AreEqual(1, player.DeckCount);
    }

    [Test]
    public void NoAvailableCards_NonlethalPenalty_DoesNotEndMatch()
    {
        CreateController();
        Activate(playerOne);

        var result =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        AssertNormalCompletion(result);

        Assert.AreEqual(0, playerOne.HandCount);

        Assert.AreEqual(
            50,
            playerOne.Durability.CurrentDurability);
    }

    [Test]
    public void NonlethalDurabilityRefresh_AdvancesPhase()
    {
        CreateController();
        Activate(playerOne);

        RegisterCards(
            playerOne,
            CardZone.DiscardPile,
            2);

        var result =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        AssertNormalCompletion(result);

        Assert.AreEqual(
            50,
            playerOne.Durability.CurrentDurability);

        Assert.AreEqual(2, playerOne.HandCount);
    }

    [Test]
    public void EnergyPaidRefresh_AdvancesPhase()
    {
        CreateController();
        Activate(playerOne);

        RegisterCard(playerOne, CardZone.Energy);

        RegisterCards(
            playerOne,
            CardZone.DiscardPile,
            2);

        var result =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        AssertNormalCompletion(result);

        Assert.AreEqual(
            0,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            55,
            playerOne.Durability.CurrentDurability);
    }

    [Test]
    public void AdditionalTurnDraw_ResolvesThreeCards()
    {
        CreateController(
            FighterAbilityType.AdditionalTurnDraw);

        Activate(playerOne);

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            3);

        var result =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        AssertNormalCompletion(result);

        Assert.AreEqual(
            3,
            result.PhaseResult.DrawResult.DrawnCount);

        Assert.AreEqual(3, playerOne.HandCount);
    }

    #endregion

    #region Automatic Victory Dispatch

    [TestCase(true)]
    [TestCase(false)]
    public void LethalRefresh_AutomaticallyCompletesMatch(
        bool playerOneStarts)
    {
        CreateController();

        PlayerState loser =
            playerOneStarts ? playerOne : playerTwo;

        PlayerState winner =
            playerOneStarts ? playerTwo : playerOne;

        Activate(loser);

        RegisterCard(
            loser,
            CardZone.DiscardPile);

        ReduceDurabilityToFive(loser);

        var result =
            controller.ResolveBeginDraw(loser.PlayerId);

        AssertVictory(result, winner, loser);
    }

    [Test]
    public void PartialDrawFollowedByLethalRefresh_CompletesMatch()
    {
        CreateController();
        Activate(playerOne);

        RegisterCard(
            playerOne,
            CardZone.DrawPile);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        ReduceDurabilityToFive(playerOne);

        var result =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        AssertVictory(
            result,
            playerTwo,
            playerOne);

        Assert.AreEqual(
            1,
            result.PhaseResult.DrawResult.DrawnCount);

        Assert.AreEqual(1, playerOne.HandCount);
    }

    #endregion

    #region Command Validation

    [Test]
    public void WrongPlayer_IsRejected()
    {
        CreateController();
        Activate(playerOne);

        var result =
            controller.ResolveBeginDraw(playerTwo.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.IsFalse(result.Success);
        Assert.IsFalse(result.DrawRecorded);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);
    }

    [Test]
    public void UnstartedMatch_IsRejected()
    {
        CreateController();

        var result =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);

        Assert.IsNull(result.PhaseResult);
    }

    [Test]
    public void DuplicateDrawAfterPhaseAdvance_IsRejected()
    {
        CreateController();
        Activate(playerOne);

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            4);

        Assert.IsTrue(
            controller.ResolveBeginDraw(playerOne.PlayerId).Success);

        var duplicate =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            duplicate.Outcome);

        Assert.AreEqual(2, playerOne.HandCount);
        Assert.AreEqual(2, playerOne.DeckCount);
    }

    [Test]
    public void DisposedController_IsRejected()
    {
        CreateController();

        controller.Dispose();

        var result =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void ExistingResolutionLock_IsRejected()
    {
        CreateController();
        Activate(playerOne);

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        try
        {
            var result =
                controller.ResolveBeginDraw(playerOne.PlayerId);

            Assert.AreEqual(
                MatchCommandOutcome.ResolutionInProgress,
                result.Outcome);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }
    }

    [Test]
    public void ReentrantDrawCommand_IsRejected()
    {
        CreateController();
        Activate(playerOne);

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            4);

        BeginDrawCommandResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            if (nested == null)
            {
                nested = controller.ResolveBeginDraw(
                    playerOne.PlayerId);
            }
        };

        var result =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        AssertNormalCompletion(result);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nested.Outcome);

        Assert.AreEqual(2, playerOne.HandCount);
    }

    [Test]
    public void DisposeDuringDraw_IsRejected()
    {
        CreateController();
        Activate(playerOne);

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            2);

        bool rejected = false;

        zones.OnTransactionCommitted += changes =>
        {
            try
            {
                controller.Dispose();
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
        };

        var result =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        AssertNormalCompletion(result);

        Assert.IsTrue(rejected);
        Assert.IsFalse(controller.IsDisposed);
    }

    [Test]
    public void CanResolveBeginDraw_ReflectsCommandAvailability()
    {
        CreateController();

        Assert.IsFalse(
            controller.CanResolveBeginDraw(playerOne.PlayerId));

        Activate(playerOne);

        Assert.IsTrue(
            controller.CanResolveBeginDraw(playerOne.PlayerId));

        Assert.IsFalse(
            controller.CanResolveBeginDraw(playerTwo.PlayerId));

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            2);

        Assert.IsTrue(
            controller.ResolveBeginDraw(playerOne.PlayerId).Success);

        Assert.IsFalse(
            controller.CanResolveBeginDraw(playerOne.PlayerId));
    }

    [Test]
    public void PreviouslyRecordedLowerDraw_CannotDrawAgain()
    {
        CreateController();
        Activate(playerOne);

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            4);

        Assert.IsTrue(
            playerOne.CardOperations.ResolveTurnDraw(
                controller.TurnNumber).Success);

        Assert.IsFalse(
            controller.CanResolveBeginDraw(playerOne.PlayerId));

        var result =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.AreEqual(2, playerOne.HandCount);
        Assert.AreEqual(2, playerOne.DeckCount);
    }

    #endregion

    #region Pending Victory

    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void BlockedVictory_CanRetryWithoutDrawingAgain(
        CardZone unresolvedZone)
    {
        CreateController();
        Activate(playerOne);

        CardInstance unresolved = RegisterCard(
            playerTwo,
            unresolvedZone,
            attackDefinition);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        ReduceDurabilityToFive(playerOne);

        var initial =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            initial.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.ResolutionCleanupRequired,
            initial.VictoryResult.Outcome);

        Assert.IsTrue(initial.DrawRecorded);

        Assert.IsTrue(
            controller.HasPendingBeginDrawVictory);

        Assert.IsFalse(
            controller.CanResolveBeginDraw(playerOne.PlayerId));

        var duplicate =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            duplicate.Outcome);

        var wrongPlayer =
            controller.RetryPendingBeginDrawVictory(
                playerTwo.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            wrongPlayer.Outcome);

        var stillBlocked =
            controller.RetryPendingBeginDrawVictory(
                playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            stillBlocked.Outcome);

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolved.InstanceId,
                unresolvedZone,
                CardZone.DiscardPile));

        var retry =
            controller.RetryPendingBeginDrawVictory(
                playerOne.PlayerId);

        AssertVictory(
            retry,
            playerTwo,
            playerOne);

        Assert.AreSame(
            initial.PhaseResult,
            retry.PhaseResult);
    }

    [Test]
    public void RetryWithoutPendingVictory_IsRejected()
    {
        CreateController();
        Activate(playerOne);

        var result =
            controller.RetryPendingBeginDrawVictory(
                playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void PendingVictory_AbortedMatch_CannotResolve()
    {
        CreateController();
        Activate(playerOne);

        RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        ReduceDurabilityToFive(playerOne);

        var initial =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            initial.Outcome);

        Assert.IsTrue(
            controller.HasPendingBeginDrawVictory);

        Assert.IsTrue(
            controller.Match.TryAbortMatch());

        Assert.IsFalse(
            controller.HasPendingBeginDrawVictory);

        var retry =
            controller.RetryPendingBeginDrawVictory(
                playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            retry.Outcome);

        Assert.IsNull(controller.Winner);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void NoAvailableCards_LethalPenalty_CompletesMatch(
    bool playerOneStarts)
    {
        CreateController();

        PlayerState loser =
            playerOneStarts ? playerOne : playerTwo;

        PlayerState winner =
            playerOneStarts ? playerTwo : playerOne;

        Activate(loser);

        ReduceDurabilityToFive(loser);

        var result =
            controller.ResolveBeginDraw(loser.PlayerId);

        AssertVictory(result, winner, loser);

        Assert.AreEqual(
            0,
            loser.Durability.CurrentDurability);

        Assert.AreEqual(0, loser.HandCount);
    }

    #endregion
}