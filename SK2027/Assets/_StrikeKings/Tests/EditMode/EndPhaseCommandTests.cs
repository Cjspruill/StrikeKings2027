using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class EndPhaseCommandTests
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

    private void EnterEnergyPlacement()
    {
        PlayerState player = controller.ActivePlayer;

        RegisterCard(player, CardZone.DrawPile);
        RegisterCard(player, CardZone.DrawPile);

        Assert.IsTrue(
            controller.ResolveBeginDraw(player.PlayerId).Success);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            controller.CurrentPhase);
    }

    private void EnterAttack()
    {
        EnterEnergyPlacement();

        Assert.IsTrue(
            controller.CompleteEnergyPhase(
                controller.ActivePlayer.PlayerId).Success);

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);
    }

    private void EnterCleanup()
    {
        EnterAttack();

        Assert.IsTrue(
            controller.CompleteAttackPhase(
                controller.ActivePlayer.PlayerId).Success);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);
    }

    private void CompleteCleanup()
    {
        PlayerState player = controller.ActivePlayer;

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                player.PlayerId,
                null).Success);

        int? required =
            controller.GetRequiredCleanupDiscardCount(
                player.PlayerId);

        Assert.IsTrue(required.HasValue);

        int[] selection =
            player.GetCardsInZone(CardZone.Hand)
                .Take(required.Value)
                .Select(card => card.InstanceId)
                .ToArray();

        Assert.IsTrue(
            controller.ResolveMandatoryCleanup(
                player.PlayerId,
                selection).Success);

        Assert.AreEqual(
            MatchPhase.End,
            controller.CurrentPhase);
    }

    private void EnterEnd()
    {
        EnterCleanup();
        CompleteCleanup();
    }

    private void AssertTurnAdvanced(
        PhaseCompletionCommandResult result,
        PlayerState expectedActivePlayer,
        int expectedTurn,
        int expectedRound)
    {
        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.IsTrue(result.PhaseAdvanced);
        Assert.IsTrue(result.TurnAdvanced);

        Assert.AreEqual(
            MatchPhase.End,
            result.PhaseBefore);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            result.PhaseAfter);

        Assert.AreEqual(
            expectedTurn - 1,
            result.TurnNumberBefore);

        Assert.AreEqual(
            expectedTurn,
            result.TurnNumberAfter);

        Assert.AreEqual(
            expectedTurn,
            controller.TurnNumber);

        Assert.AreEqual(
            expectedRound,
            controller.RoundNumber);

        Assert.AreSame(
            expectedActivePlayer,
            controller.ActivePlayer);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);

        Assert.IsFalse(
            controller.TurnManager.IsCurrentTurnInitialized);

        Assert.IsFalse(controller.IsExecutingCommand);
    }

    #endregion

    #region Turn Advancement

    [TestCase(true)]
    [TestCase(false)]
    public void CompleteEndPhase_AdvancesToOpponent(
        bool playerOneStarts)
    {
        PlayerState openingPlayer =
            playerOneStarts ? playerOne : playerTwo;

        PlayerState opponent =
            playerOneStarts ? playerTwo : playerOne;

        Activate(openingPlayer);

        EnterEnd();

        Assert.IsTrue(
            controller.CanCompleteEndPhase(
                openingPlayer.PlayerId));

        var result =
            controller.CompleteEndPhase(
                openingPlayer.PlayerId);

        AssertTurnAdvanced(
            result,
            opponent,
            2,
            1);

        Assert.AreSame(
            openingPlayer,
            controller.OpeningPlayer);

        Assert.IsFalse(
            controller.CanCompleteEndPhase(
                openingPlayer.PlayerId));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void CompleteSecondTurn_AdvancesRound(
        bool playerOneStarts)
    {
        PlayerState openingPlayer =
            playerOneStarts ? playerOne : playerTwo;

        PlayerState opponent =
            playerOneStarts ? playerTwo : playerOne;

        Activate(openingPlayer);

        EnterEnd();

        AssertTurnAdvanced(
            controller.CompleteEndPhase(
                openingPlayer.PlayerId),
            opponent,
            2,
            1);

        EnterEnd();

        AssertTurnAdvanced(
            controller.CompleteEndPhase(
                opponent.PlayerId),
            openingPlayer,
            3,
            2);
    }

    [Test]
    public void CompleteEndPhase_DoesNotAutomaticallyDrawCards()
    {
        Activate(playerOne);

        RegisterCard(playerTwo, CardZone.DrawPile);
        RegisterCard(playerTwo, CardZone.DrawPile);
        RegisterCard(playerTwo, CardZone.DrawPile);

        EnterEnd();

        AssertTurnAdvanced(
            controller.CompleteEndPhase(playerOne.PlayerId),
            playerTwo,
            2,
            1);

        Assert.AreEqual(0, playerTwo.HandCount);
        Assert.AreEqual(3, playerTwo.DeckCount);

        Assert.AreEqual(
            -1,
            playerTwo.CardOperations.LastResolvedTurnNumber);

        Assert.IsTrue(
            controller.CanResolveBeginDraw(
                playerTwo.PlayerId));

        Assert.IsTrue(
            controller.ResolveBeginDraw(playerTwo.PlayerId).Success);

        Assert.AreEqual(2, playerTwo.HandCount);
        Assert.AreEqual(1, playerTwo.DeckCount);
    }

    [Test]
    public void CompleteEndPhase_PreviousTurnMarkersAreNotCurrent()
    {
        Activate(playerOne);

        EnterEnd();

        Assert.IsTrue(
            controller.PhaseManager.IsCurrentTurnAttackPhaseCompleted);

        Assert.IsTrue(
            controller.PhaseManager.IsCurrentTurnCleanupCompleted);

        Assert.IsTrue(
            controller.CompleteEndPhase(playerOne.PlayerId).Success);

        Assert.IsFalse(
            controller.PhaseManager.IsCurrentTurnAttackPhaseCompleted);

        Assert.IsFalse(
            controller.PhaseManager
                .IsCurrentTurnCleanupExchangeCompleted);

        Assert.IsFalse(
            controller.PhaseManager.IsCurrentTurnCleanupCompleted);

        Assert.AreEqual(
            1,
            controller.TurnManager.LastInitializedTurnNumber);

        Assert.IsFalse(
            controller.TurnManager.IsCurrentTurnInitialized);
    }

    [Test]
    public void CompleteEndPhase_PreservesResourcesAndCards()
    {
        Activate(playerOne);

        EnterEnergyPlacement();

        CardInstance card =
            playerOne.GetCardsInZone(CardZone.Hand)[0];

        Assert.IsTrue(
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                card.InstanceId).Success);

        Assert.IsTrue(
            controller.CompleteEnergyPhase(playerOne.PlayerId).Success);

        Assert.IsTrue(
            controller.CompleteAttackPhase(playerOne.PlayerId).Success);

        CompleteCleanup();

        int energyBefore =
            playerOne.Energy.AvailableEnergy;

        int handBefore = playerOne.HandCount;
        int deckBefore = playerOne.DeckCount;
        int discardBefore = playerOne.DiscardCount;

        int durabilityBefore =
            playerOne.Durability.CurrentDurability;

        Assert.IsTrue(
            controller.CompleteEndPhase(playerOne.PlayerId).Success);

        Assert.AreEqual(
            energyBefore,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(handBefore, playerOne.HandCount);
        Assert.AreEqual(deckBefore, playerOne.DeckCount);
        Assert.AreEqual(discardBefore, playerOne.DiscardCount);

        Assert.AreEqual(
            durabilityBefore,
            playerOne.Durability.CurrentDurability);
    }

    [Test]
    public void TwelveConsecutiveTurns_AdvanceCorrectly()
    {
        Activate(playerOne);

        for (int turn = 1; turn <= 12; turn++)
        {
            PlayerState active =
                turn % 2 == 1 ? playerOne : playerTwo;

            PlayerState next =
                active == playerOne ? playerTwo : playerOne;

            Assert.AreSame(
                active,
                controller.ActivePlayer);

            EnterEnd();

            var result =
                controller.CompleteEndPhase(
                    active.PlayerId);

            AssertTurnAdvanced(
                result,
                next,
                turn + 1,
                (turn / 2) + 1);

            Assert.LessOrEqual(
                active.HandCount,
                active.HandLimit);
        }

        Assert.AreEqual(13, controller.TurnNumber);
        Assert.AreEqual(7, controller.RoundNumber);

        Assert.AreSame(
            playerOne,
            controller.ActivePlayer);

        Assert.IsTrue(controller.IsActive);
    }

    [Test]
    public void FailedNowOrNeverTurn_CanAdvanceNormally()
    {
        Activate(playerOne);

        EnterAttack();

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

        CompleteCleanup();

        AssertTurnAdvanced(
            controller.CompleteEndPhase(playerOne.PlayerId),
            playerTwo,
            2,
            1);

        Assert.IsFalse(
            controller.PhaseManager.FailedNowOrNeverThisTurn);
    }

    #endregion

    #region Phase Validation

    [Test]
    public void WrongPlayer_CannotCompleteEndPhase()
    {
        Activate(playerOne);

        EnterEnd();

        Assert.IsFalse(
            controller.CanCompleteEndPhase(playerTwo.PlayerId));

        var result =
            controller.CompleteEndPhase(playerTwo.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.AreSame(playerOne, controller.ActivePlayer);
        Assert.AreEqual(1, controller.TurnNumber);
    }

    [TestCase(MatchPhase.BeginDraw)]
    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Attack)]
    [TestCase(MatchPhase.Cleanup)]
    public void BeforeEndPhase_CompletionIsRejected(
        MatchPhase phase)
    {
        Activate(playerOne);

        switch (phase)
        {
            case MatchPhase.EnergyPlacement:
                EnterEnergyPlacement();
                break;

            case MatchPhase.Attack:
                EnterAttack();
                break;

            case MatchPhase.Cleanup:
                EnterCleanup();
                break;
        }

        Assert.IsFalse(
            controller.CanCompleteEndPhase(playerOne.PlayerId));

        var result =
            controller.CompleteEndPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.AreEqual(phase, controller.CurrentPhase);
        Assert.IsFalse(result.TurnAdvanced);
    }

    [Test]
    public void DuplicateEndCommand_IsRejected()
    {
        Activate(playerOne);

        EnterEnd();

        Assert.IsTrue(
            controller.CompleteEndPhase(playerOne.PlayerId).Success);

        var duplicate =
            controller.CompleteEndPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            duplicate.Outcome);

        Assert.AreEqual(2, controller.TurnNumber);
        Assert.AreSame(playerTwo, controller.ActivePlayer);
    }

    [Test]
    public void IncompleteMandatoryCleanup_BlocksTurnAdvancement()
    {
        Activate(playerOne);

        EnterCleanup();

        for (int i = 0; i < 5; i++)
            RegisterCard(playerOne, CardZone.Hand);

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null).Success);

        Assert.AreEqual(
            2,
            controller.GetRequiredCleanupDiscardCount(
                playerOne.PlayerId));

        Assert.IsFalse(
            controller.CompleteEndPhase(playerOne.PlayerId).Success);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);

        Assert.AreEqual(1, controller.TurnNumber);
    }

    #endregion

    #region State Boundaries

    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void UnresolvedCards_BlockEndPhase(
        CardZone unresolvedZone)
    {
        Activate(playerOne);

        EnterEnd();

        CardInstance unresolved = RegisterCard(
            playerTwo,
            unresolvedZone,
            attackDefinition);

        Assert.IsFalse(
            controller.CanCompleteEndPhase(playerOne.PlayerId));

        Assert.IsFalse(
            controller.CompleteEndPhase(playerOne.PlayerId).Success);

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolved.InstanceId,
                unresolvedZone,
                CardZone.DiscardPile));

        AssertTurnAdvanced(
            controller.CompleteEndPhase(playerOne.PlayerId),
            playerTwo,
            2,
            1);
    }

    [Test]
    public void HandOverflowAfterCleanup_BlocksEndPhase()
    {
        Activate(playerOne);

        EnterEnd();

        CardInstance lastAdded = null;

        while (playerOne.HandCount <= playerOne.HandLimit)
        {
            lastAdded = RegisterCard(
                playerOne,
                CardZone.Hand);
        }

        Assert.IsTrue(playerOne.RequiresHandCleanup);

        Assert.IsFalse(
            controller.CanCompleteEndPhase(playerOne.PlayerId));

        Assert.IsFalse(
            controller.CompleteEndPhase(playerOne.PlayerId).Success);

        Assert.IsTrue(
            zones.TryTransferCard(
                lastAdded.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        AssertTurnAdvanced(
            controller.CompleteEndPhase(playerOne.PlayerId),
            playerTwo,
            2,
            1);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void DisposedParticipant_BlocksTurnAdvancement(
        bool disposeActivePlayer)
    {
        Activate(playerOne);

        EnterEnd();

        PlayerState disposedPlayer =
            disposeActivePlayer ? playerOne : playerTwo;

        disposedPlayer.Dispose();

        Assert.IsFalse(
            controller.CanCompleteEndPhase(playerOne.PlayerId));

        var result =
            controller.CompleteEndPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.AreEqual(1, controller.TurnNumber);
    }

    [Test]
    public void UnstartedMatch_IsRejected()
    {
        var result =
            controller.CompleteEndPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void DisposedController_IsRejected()
    {
        controller.Dispose();

        var result =
            controller.CompleteEndPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void ResolutionLock_BlocksEndCommand()
    {
        Activate(playerOne);

        EnterEnd();

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        try
        {
            Assert.IsFalse(
                controller.CanCompleteEndPhase(playerOne.PlayerId));

            Assert.AreEqual(
                MatchCommandOutcome.ResolutionInProgress,
                controller.CompleteEndPhase(
                    playerOne.PlayerId).Outcome);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }

        Assert.IsTrue(
            controller.CompleteEndPhase(playerOne.PlayerId).Success);
    }

    #endregion

    #region Victory Boundaries

    [Test]
    public void CompletedMatch_BlocksEndCommand()
    {
        Activate(playerOne);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        playerOne.Durability.ApplyDamage(50);

        Assert.IsTrue(
            controller.ResolveBeginDraw(playerOne.PlayerId)
                .IsMatchCompleted);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.CompleteEndPhase(
                playerOne.PlayerId).Outcome);

        Assert.AreSame(playerTwo, controller.Winner);
    }

    [Test]
    public void PendingBeginDrawVictory_BlocksEndCommand()
    {
        Activate(playerOne);

        RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        playerOne.Durability.ApplyDamage(50);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            controller.ResolveBeginDraw(
                playerOne.PlayerId).Outcome);

        Assert.IsTrue(controller.HasPendingVictory);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.CompleteEndPhase(
                playerOne.PlayerId).Outcome);
    }

    [Test]
    public void PendingCleanupVictory_BlocksEndCommand()
    {
        Activate(playerOne);

        EnterCleanup();

        playerOne.Durability.ApplyDamage(50);

        zones.OnTransactionCommitted += changes =>
        {
            playerTwo.Dispose();
        };

        int selectedId =
            playerOne.GetCardsInZone(CardZone.Hand)[0]
                .InstanceId;

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                selectedId).Outcome);

        Assert.IsTrue(controller.HasPendingVictory);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.CompleteEndPhase(
                playerOne.PlayerId).Outcome);
    }

    [Test]
    public void AbortedMatch_BlocksEndCommand()
    {
        Activate(playerOne);

        EnterEnd();

        Assert.IsTrue(
            controller.Match.TryAbortMatch());

        var result =
            controller.CompleteEndPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);
    }

    #endregion

    #region Command Boundaries

    [Test]
    public void ReentrantEndCommand_DuringCleanup_IsRejected()
    {
        Activate(playerOne);

        EnterCleanup();

        for (int i = 0; i < 5; i++)
            RegisterCard(playerOne, CardZone.Hand);

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null).Success);

        int[] selection =
            playerOne.GetCardsInZone(CardZone.Hand)
                .Take(2)
                .Select(card => card.InstanceId)
                .ToArray();

        PhaseCompletionCommandResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                controller.CompleteEndPhase(
                    playerOne.PlayerId);
        };

        Assert.IsTrue(
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                selection).Success);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nested.Outcome);

        Assert.AreEqual(
            MatchPhase.End,
            controller.CurrentPhase);

        AssertTurnAdvanced(
            controller.CompleteEndPhase(playerOne.PlayerId),
            playerTwo,
            2,
            1);
    }

    #endregion
}