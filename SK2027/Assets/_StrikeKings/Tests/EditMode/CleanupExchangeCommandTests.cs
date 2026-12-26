using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class CleanupExchangeCommandTests
{
    private CardZoneManager zones;

    private FighterData fighterOne;
    private FighterData fighterTwo;

    private EnergyCardData energyDefinition;
    private AttackCardData attackDefinition;
    private NowOrNeverCardData nowOrNeverDefinition;

    private CardDatabase database;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchController controller;

    private int nextId;

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        fighterOne = CreateFighter();
        fighterTwo = CreateFighter();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        nowOrNeverDefinition =
            ScriptableObject.CreateInstance<NowOrNeverCardData>();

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
        UnityEngine.Object.DestroyImmediate(nowOrNeverDefinition);
        UnityEngine.Object.DestroyImmediate(database);
    }

    #region Helpers

    private FighterData CreateFighter()
    {
        var fighter =
            ScriptableObject.CreateInstance<FighterData>();

        var serialized =
            new SerializedObject(fighter);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)FighterAbilityType.None;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return fighter;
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

    private void Activate(PlayerState player)
    {
        Assert.IsTrue(
            controller.Match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            controller.Match.TryActivate(player.PlayerId));
    }

    private void EnterAttack(
        PlayerState player,
        int deckCount = 2)
    {
        Activate(player);

        for (int i = 0; i < deckCount; i++)
            RegisterCard(player, CardZone.DrawPile);

        Assert.IsTrue(
            controller.ResolveBeginDraw(player.PlayerId).Success);

        Assert.IsTrue(
            controller.CompleteEnergyPhase(player.PlayerId).Success);
    }

    private void EnterCleanup(
        PlayerState player,
        int deckCount = 2)
    {
        EnterAttack(player, deckCount);

        Assert.IsTrue(
            controller.CompleteAttackPhase(player.PlayerId).Success);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);
    }

    private CardInstance GetHandCard(PlayerState player)
    {
        return player.GetCardsInZone(CardZone.Hand)[0];
    }

    private void ReduceDurabilityToFive(PlayerState player)
    {
        player.Durability.ApplyDamage(
            player.Durability.CurrentDurability - 5);
    }

    private void AssertNormalCompletion(
        CleanupExchangeCommandResult result,
        CleanupExchangePhaseOutcome phaseOutcome)
    {
        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.ExchangeRecorded);
        Assert.IsFalse(result.IsMatchCompleted);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            phaseOutcome,
            result.PhaseResult.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.VictoryResult.Outcome);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);

        Assert.IsTrue(
            controller.PhaseManager
                .IsCurrentTurnCleanupExchangeCompleted);

        Assert.IsFalse(controller.HasPendingVictory);
        Assert.IsFalse(controller.IsExecutingCommand);
    }

    #endregion

    #region Successful Exchanges

    [TestCase(true)]
    [TestCase(false)]
    public void NormalExchange_DrawsReplacement(
        bool playerOneStarts)
    {
        PlayerState player =
            playerOneStarts ? playerOne : playerTwo;

        EnterCleanup(player, 3);

        CardInstance selected = GetHandCard(player);

        var result =
            controller.ResolveCleanupExchange(
                player.PlayerId,
                selected.InstanceId);

        AssertNormalCompletion(
            result,
            CleanupExchangePhaseOutcome.Completed);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zones.GetZone(selected.InstanceId));

        Assert.AreEqual(
            1,
            result.PhaseResult.ExchangeResult.DrawnCount);

        Assert.AreEqual(2, player.HandCount);
        Assert.AreEqual(0, player.DeckCount);
    }

    [Test]
    public void DecliningExchange_CompletesOptionalCleanup()
    {
        EnterCleanup(playerOne, 3);

        var result =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        AssertNormalCompletion(
            result,
            CleanupExchangePhaseOutcome.Declined);

        Assert.AreEqual(2, playerOne.HandCount);
        Assert.AreEqual(1, playerOne.DeckCount);
        Assert.AreEqual(0, playerOne.DiscardCount);

        Assert.IsFalse(
            controller.CanOfferCleanupExchange(
                playerOne.PlayerId));
    }

    [Test]
    public void FailedNowOrNever_SkipsOptionalExchange()
    {
        EnterAttack(playerOne);

        CardInstance card = RegisterCard(
            playerOne,
            CardZone.Hand,
            nowOrNeverDefinition);

        RegisterCard(playerOne, CardZone.Energy);
        RegisterCard(playerOne, CardZone.Energy);

        var cost =
            playerOne.ResourceResolver.TrySpendNowOrNeverCost();

        Assert.IsTrue(cost.Success);

        Assert.IsTrue(
            zones.TryTransferCard(
                card.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        var evidence = new NowOrNeverVictoryEvidence(
            controller.Match,
            playerOne.PlayerId,
            controller.TurnNumber,
            card,
            cost,
            1,
            2);

        Assert.IsTrue(
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence).Success);

        Assert.IsFalse(
            controller.CanOfferCleanupExchange(
                playerOne.PlayerId));

        Assert.AreEqual(
            0,
            controller.GetEligibleCleanupExchangeCards(
                playerOne.PlayerId).Count);

        int handBefore = playerOne.HandCount;
        int discardBefore = playerOne.DiscardCount;

        var result =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        AssertNormalCompletion(
            result,
            CleanupExchangePhaseOutcome.Skipped);

        Assert.AreEqual(handBefore, playerOne.HandCount);
        Assert.AreEqual(discardBefore, playerOne.DiscardCount);
    }

    [Test]
    public void NonlethalRefresh_CompletesExchange()
    {
        EnterCleanup(playerOne);

        CardInstance selected = GetHandCard(playerOne);

        var result =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                selected.InstanceId);

        AssertNormalCompletion(
            result,
            CleanupExchangePhaseOutcome.Completed);

        Assert.AreEqual(
            50,
            playerOne.Durability.CurrentDurability);

        Assert.AreEqual(2, playerOne.HandCount);
    }

    [Test]
    public void EnergyPaidRefresh_CompletesExchange()
    {
        EnterCleanup(playerOne);

        RegisterCard(playerOne, CardZone.Energy);

        CardInstance selected = GetHandCard(playerOne);

        var result =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                selected.InstanceId);

        AssertNormalCompletion(
            result,
            CleanupExchangePhaseOutcome.Completed);

        Assert.AreEqual(
            0,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            55,
            playerOne.Durability.CurrentDurability);
    }

    #endregion

    #region Automatic Victory

    [TestCase(true)]
    [TestCase(false)]
    public void LethalExchange_AutomaticallyCompletesMatch(
        bool playerOneStarts)
    {
        PlayerState loser =
            playerOneStarts ? playerOne : playerTwo;

        PlayerState winner =
            playerOneStarts ? playerTwo : playerOne;

        EnterCleanup(loser);

        ReduceDurabilityToFive(loser);

        var result =
            controller.ResolveCleanupExchange(
                loser.PlayerId,
                GetHandCard(loser).InstanceId);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.IsMatchCompleted);
        Assert.IsTrue(result.ExchangeRecorded);

        Assert.AreEqual(
            MatchCommandOutcome.MatchCompleted,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.Completed,
            result.VictoryResult.Outcome);

        Assert.AreEqual(
            MatchStatus.Completed,
            controller.Status);

        Assert.AreEqual(
            VictoryReason.DeckExhaustion,
            controller.VictoryReason);

        Assert.AreSame(winner, controller.Winner);

        Assert.IsTrue(loser.IsDefeated);
        Assert.IsFalse(controller.HasPendingVictory);

        Assert.AreEqual(
            MatchPhase.None,
            controller.CurrentPhase);
    }

    #endregion

    #region Selection And Context Validation

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void InvalidSelection_IsRejected(int scenario)
    {
        EnterCleanup(playerOne, 3);

        int selectedId;

        switch (scenario)
        {
            case 0:
                selectedId = 9999;
                break;

            case 1:
                selectedId = RegisterCard(
                    playerTwo,
                    CardZone.Hand).InstanceId;
                break;

            case 2:
                selectedId = RegisterCard(
                    playerOne,
                    CardZone.Energy).InstanceId;
                break;

            default:
                selectedId = RegisterCard(
                    playerOne,
                    CardZone.DrawPile).InstanceId;
                break;
        }

        int handBefore = playerOne.HandCount;

        var result =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                selectedId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.IsFalse(result.ExchangeRecorded);

        Assert.AreEqual(handBefore, playerOne.HandCount);
    }

    [Test]
    public void WrongPlayer_IsRejected()
    {
        EnterCleanup(playerOne);

        Assert.IsFalse(
            controller.CanOfferCleanupExchange(
                playerTwo.PlayerId));

        Assert.AreEqual(
            0,
            controller.GetEligibleCleanupExchangeCards(
                playerTwo.PlayerId).Count);

        var result =
            controller.ResolveCleanupExchange(
                playerTwo.PlayerId,
                null);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BeforeCleanupPhase_IsRejected(bool enterAttack)
    {
        if (enterAttack)
            EnterAttack(playerOne);
        else
            Activate(playerOne);

        MatchPhase phaseBefore =
            controller.CurrentPhase;

        var result =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.AreEqual(
            phaseBefore,
            controller.CurrentPhase);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void DuplicateExchange_IsRejected(
        bool performExchange)
    {
        EnterCleanup(playerOne, 3);

        int? selectedId = performExchange
            ? GetHandCard(playerOne).InstanceId
            : (int?)null;

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                selectedId).Success);

        int handBefore = playerOne.HandCount;
        int deckBefore = playerOne.DeckCount;
        int discardBefore = playerOne.DiscardCount;

        var duplicate =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            duplicate.Outcome);

        Assert.AreEqual(handBefore, playerOne.HandCount);
        Assert.AreEqual(deckBefore, playerOne.DeckCount);
        Assert.AreEqual(discardBefore, playerOne.DiscardCount);
    }

    [Test]
    public void EligibleCards_ContainsOnlyActivePlayersHandCards()
    {
        EnterCleanup(playerOne, 3);

        RegisterCard(
            playerOne,
            CardZone.Hand,
            attackDefinition);

        RegisterCard(playerTwo, CardZone.Hand);
        RegisterCard(playerOne, CardZone.Energy);

        var eligible =
            controller.GetEligibleCleanupExchangeCards(
                playerOne.PlayerId);

        Assert.AreEqual(3, eligible.Count);

        foreach (CardInstance card in eligible)
        {
            Assert.AreEqual(
                playerOne.PlayerId,
                card.OwnerId);

            Assert.AreEqual(
                CardZone.Hand,
                zones.GetZone(card.InstanceId));
        }
    }

    [Test]
    public void UnstartedMatch_IsRejected()
    {
        var result =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void DisposedController_IsRejected()
    {
        controller.Dispose();

        var result =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void ResolutionLock_BlocksExchange()
    {
        EnterCleanup(playerOne);

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        try
        {
            var result =
                controller.ResolveCleanupExchange(
                    playerOne.PlayerId,
                    null);

            Assert.AreEqual(
                MatchCommandOutcome.ResolutionInProgress,
                result.Outcome);

            Assert.IsFalse(
                controller.CanOfferCleanupExchange(
                    playerOne.PlayerId));
        }
        finally
        {
            controller.Match.TryEndResolution();
        }
    }

    [Test]
    public void CompletedMatch_BlocksExchange()
    {
        EnterCleanup(playerOne);

        ReduceDurabilityToFive(playerOne);

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                GetHandCard(playerOne).InstanceId)
                    .IsMatchCompleted);

        var duplicate =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            duplicate.Outcome);
    }

    #endregion

    #region Command Boundaries

    [Test]
    public void ReentrantExchangeCommand_IsRejected()
    {
        EnterCleanup(playerOne, 3);

        CleanupExchangeCommandResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                controller.ResolveCleanupExchange(
                    playerOne.PlayerId,
                    null);
        };

        var result =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                GetHandCard(playerOne).InstanceId);

        AssertNormalCompletion(
            result,
            CleanupExchangePhaseOutcome.Completed);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nested.Outcome);

        Assert.AreEqual(2, playerOne.HandCount);
    }

    [Test]
    public void PendingBeginDrawVictory_BlocksCleanupExchange()
    {
        Activate(playerOne);

        RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        ReduceDurabilityToFive(playerOne);

        var draw =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            draw.Outcome);

        Assert.IsTrue(controller.HasPendingVictory);

        var exchange =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            exchange.Outcome);

        Assert.IsFalse(
            controller.CanOfferCleanupExchange(
                playerOne.PlayerId));
    }

    [Test]
    public void PendingCleanupVictory_PreventsFurtherCommands()
    {
        EnterCleanup(playerOne);

        ReduceDurabilityToFive(playerOne);

        zones.OnTransactionCommitted += changes =>
        {
            playerTwo.Dispose();
        };

        var initial =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                GetHandCard(playerOne).InstanceId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            initial.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.StateRejected,
            initial.VictoryResult.Outcome);

        Assert.IsTrue(initial.ExchangeRecorded);

        Assert.IsTrue(
            controller.HasPendingCleanupExchangeVictory);

        Assert.IsTrue(controller.HasPendingVictory);

        int handBefore = playerOne.HandCount;
        int discardBefore = playerOne.DiscardCount;

        var duplicate =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            duplicate.Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveBeginDraw(
                playerOne.PlayerId).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.CompleteAttackPhase(
                playerOne.PlayerId).Outcome);

        var wrongPlayer =
            controller.RetryPendingCleanupExchangeVictory(
                playerTwo.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            wrongPlayer.Outcome);

        var retry =
            controller.RetryPendingCleanupExchangeVictory(
                playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            retry.Outcome);

        Assert.AreSame(
            initial.PhaseResult,
            retry.PhaseResult);

        Assert.AreEqual(handBefore, playerOne.HandCount);
        Assert.AreEqual(discardBefore, playerOne.DiscardCount);

        Assert.IsTrue(
            controller.Match.TryAbortMatch());

        Assert.IsFalse(controller.HasPendingVictory);
    }

    [Test]
    public void RetryWithoutPendingCleanupVictory_IsRejected()
    {
        EnterCleanup(playerOne);

        var result =
            controller.RetryPendingCleanupExchangeVictory(
                playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    #endregion
}