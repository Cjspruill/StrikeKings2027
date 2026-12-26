using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class MandatoryCleanupPhaseTests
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
    private PhaseManager phaseManager;

    private int nextInstanceId;

    private readonly System.Collections.Generic.List<CardData>
    nowOrNeverTestDefinitions =
        new System.Collections.Generic.List<CardData>();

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

        phaseManager = new PhaseManager(
            match,
            turnManager);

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

        NowOrNeverTestAttempt.DestroyDefinitions(
    nowOrNeverTestDefinitions);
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

    private void ActivateMatch(
        int openingPlayerId = 4)
    {
        Assert.IsTrue(
            match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayerId));
    }

    private void EnterCleanupForCurrentTurn(
        bool failedNowOrNever = false)
    {
        PlayerState player = match.ActivePlayer;

        RegisterCard(player, CardZone.DrawPile);
        RegisterCard(player, CardZone.DrawPile);

        Assert.IsTrue(
            phaseManager.ResolveBeginDraw(
                player.PlayerId).Success);

        Assert.IsTrue(
            phaseManager.TryCompleteEnergyPhase(
                player.PlayerId));

        if (failedNowOrNever)
        {
            NowOrNeverTestAttempt.CreateSyntheticFinalized(
    phaseManager,
    ref nextInstanceId,
    nowOrNeverTestDefinitions);

            Assert.IsTrue(
                phaseManager
                    .TryCompleteAttackPhaseAfterFailedNowOrNever(
                        player.PlayerId));
        }
        else
        {
            Assert.IsTrue(
                phaseManager.TryCompleteAttackPhase(
                    player.PlayerId));
        }
    }

    private void EnterCleanup(
        int openingPlayerId = 4,
        bool completeExchange = true,
        bool failedNowOrNever = false)
    {
        ActivateMatch(openingPlayerId);

        EnterCleanupForCurrentTurn(
            failedNowOrNever);

        if (completeExchange)
        {
            Assert.IsTrue(
                phaseManager.ResolveCleanupExchange(
                    openingPlayerId,
                    null).Success);
        }
    }

    private void PopulateHand(
        PlayerState player,
        int handCount)
    {
        while (player.HandCount < handCount)
        {
            RegisterCard(
                player,
                CardZone.Hand);
        }
    }

    private List<int> SelectDiscards(
        PlayerState player,
        int count)
    {
        var selection = new List<int>();

        var cards =
            player.GetCardsInZone(CardZone.Hand);

        for (int i = 0; i < count; i++)
        {
            selection.Add(
                cards[i].InstanceId);
        }

        return selection;
    }

    #region Context And Prerequisite Tests

    [Test]
    public void InitialState_HasNoCompletedCleanup()
    {
        Assert.AreEqual(
            0,
            phaseManager
                .LastCompletedMandatoryCleanupTurnNumber);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupCompleted);

        Assert.IsNull(
            phaseManager.GetRequiredCleanupDiscardCount(4));
    }

    [TestCase(9)]
    [TestCase(-1)]
    [TestCase(99)]
    public void Resolve_RejectsUnauthorizedParticipant(
        int playerId)
    {
        EnterCleanup();

        var result =
            phaseManager.ResolveMandatoryCleanup(
                playerId,
                Array.Empty<int>());

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.InvalidContext,
            result.Outcome);

        Assert.IsFalse(
            phaseManager.CanResolveMandatoryCleanup(
                playerId));

        Assert.IsNull(
            phaseManager.GetRequiredCleanupDiscardCount(
                playerId));
    }

    [Test]
    public void Resolve_RejectsIncorrectPhase()
    {
        ActivateMatch();

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                Array.Empty<int>());

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void Resolve_RequiresCompletedExchange()
    {
        EnterCleanup(
            completeExchange: false);

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                Array.Empty<int>());

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.ExchangeIncomplete,
            result.Outcome);

        Assert.IsFalse(
            phaseManager.CanResolveMandatoryCleanup(4));

        Assert.IsEmpty(
            phaseManager.GetEligibleMandatoryCleanupCards(4));

        Assert.IsTrue(
            phaseManager.ResolveCleanupExchange(
                4,
                null).Success);

        Assert.IsTrue(
            phaseManager.CanResolveMandatoryCleanup(4));
    }

    [Test]
    public void Resolve_RejectsUnacceptedExternalExchange()
    {
        EnterCleanup(
            completeExchange: false);

        Assert.IsTrue(
            playerOne.CardOperations.ResolveCleanupExchange(
                1,
                null,
                false).WasCancelled);

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                Array.Empty<int>());

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.ExchangeIncomplete,
            result.Outcome);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupCompleted);
    }

    #endregion

    #region Hand Limit Tests

    [TestCase(4)]
    [TestCase(9)]
    public void Resolve_EmptySelectionCompletesLegalHand(
        int openingPlayerId)
    {
        EnterCleanup(openingPlayerId);

        var player =
            match.GetPlayer(openingPlayerId);

        Assert.AreEqual(
            0,
            phaseManager.GetRequiredCleanupDiscardCount(
                openingPlayerId));

        Assert.IsEmpty(
            phaseManager.GetEligibleMandatoryCleanupCards(
                openingPlayerId));

        int handBefore = player.HandCount;

        var result =
            phaseManager.ResolveMandatoryCleanup(
                openingPlayerId,
                Array.Empty<int>());

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.CleanupRecorded);
        Assert.IsTrue(result.PhaseAdvanced);

        Assert.AreEqual(
            handBefore,
            player.HandCount);

        Assert.AreEqual(
            0,
            result.CleanupResult.DiscardedCount);

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupCompleted);
    }

    [TestCase(6)]
    [TestCase(8)]
    [TestCase(10)]
    public void Resolve_StandardFighterCleansToFive(
        int handCount)
    {
        EnterCleanup();

        PopulateHand(
            playerOne,
            handCount);

        int required = handCount - 5;

        Assert.AreEqual(
            required,
            phaseManager.GetRequiredCleanupDiscardCount(4));

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                SelectDiscards(playerOne, required));

        Assert.IsTrue(result.Success);

        Assert.AreEqual(5, playerOne.HandCount);
        Assert.AreEqual(required, playerOne.DiscardCount);

        Assert.AreEqual(
            required,
            result.CleanupResult.DiscardedCount);

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);
    }

    [TestCase(6)]
    [TestCase(7)]
    [TestCase(8)]
    [TestCase(10)]
    public void Resolve_AbraxasUsesSevenCardLimit(
        int handCount)
    {
        var serialized =
            new SerializedObject(fighterOne);

        serialized.FindProperty("abilityType").intValue =
            (int)FighterAbilityType.IncreasedHandLimit;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        EnterCleanup();

        PopulateHand(
            playerOne,
            handCount);

        int required =
            Math.Max(0, handCount - 7);

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                SelectDiscards(playerOne, required));

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            7,
            playerOne.HandLimit);

        Assert.AreEqual(
            Math.Min(7, handCount),
            playerOne.HandCount);
    }

    [TestCase(-5, 0)]
    [TestCase(-2, 3)]
    [TestCase(2, 7)]
    public void Resolve_RespectsEffectiveHandLimit(
        int modifier,
        int expectedLimit)
    {
        EnterCleanup();

        PopulateHand(playerOne, 8);

        playerOne.Cards.Hand.CapacityModifiers
            .SetModifier("test", modifier);

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                SelectDiscards(
                    playerOne,
                    8 - expectedLimit));

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            expectedLimit,
            playerOne.HandCount);

        Assert.AreEqual(
            expectedLimit,
            result.CleanupResult.HandLimit);
    }

    [Test]
    public void Resolve_FailedNowOrNeverRequiresMandatoryCleanup()
    {
        EnterCleanup(
            failedNowOrNever: true);

        PopulateHand(playerOne, 8);

        Assert.IsTrue(
            phaseManager.FailedNowOrNeverThisTurn);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                SelectDiscards(playerOne, 3));

        Assert.IsTrue(result.Success);
        Assert.AreEqual(5, playerOne.HandCount);

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);
    }

    #endregion

    #region Selection Validation Tests

    [Test]
    public void Eligibility_ReturnsOnlyOwnedHandCards()
    {
        EnterCleanup();

        PopulateHand(playerOne, 8);

        RegisterCard(playerOne, CardZone.DrawPile);
        RegisterCard(playerOne, CardZone.DiscardPile);
        RegisterCard(playerOne, CardZone.Energy);
        RegisterCard(playerTwo, CardZone.Hand);

        var eligible =
            phaseManager.GetEligibleMandatoryCleanupCards(4);

        CollectionAssert.AreEquivalent(
            playerOne.GetCardsInZone(CardZone.Hand),
            eligible);

        Assert.IsTrue(
            phaseManager.CanResolveMandatoryCleanup(
                4,
                SelectDiscards(playerOne, 3)));

        Assert.AreEqual(8, playerOne.HandCount);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    public void Resolve_InvalidSelectionAllowsRetry(
        int invalidType)
    {
        EnterCleanup();

        PopulateHand(playerOne, 8);

        var valid = SelectDiscards(
            playerOne,
            3);

        IReadOnlyList<int> invalid;

        switch (invalidType)
        {
            case 0:

                invalid = null;
                break;

            case 1:

                invalid = SelectDiscards(playerOne, 2);
                break;

            case 2:

                invalid = SelectDiscards(playerOne, 4);
                break;

            case 3:

                invalid = new[]
                {
                    valid[0],
                    valid[0],
                    valid[1]
                };

                break;

            case 4:

                invalid = new[]
                {
                    valid[0],
                    valid[1],
                    999
                };

                break;

            default:

                var opponentCard =
                    RegisterCard(
                        playerTwo,
                        CardZone.Hand);

                invalid = new[]
                {
                    valid[0],
                    valid[1],
                    opponentCard.InstanceId
                };

                break;
        }

        Assert.IsFalse(
            phaseManager.CanResolveMandatoryCleanup(
                4,
                invalid));

        var rejected =
            phaseManager.ResolveMandatoryCleanup(
                4,
                invalid);

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.InvalidCardSelection,
            rejected.Outcome);

        Assert.IsFalse(rejected.CleanupRecorded);

        Assert.AreEqual(8, playerOne.HandCount);
        Assert.AreEqual(0, playerOne.DiscardCount);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupCompleted);

        var retry =
            phaseManager.ResolveMandatoryCleanup(
                4,
                valid);

        Assert.IsTrue(retry.Success);
        Assert.AreEqual(5, playerOne.HandCount);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Resolve_NoExcessRejectsInvalidSelection(
        bool selectCard)
    {
        EnterCleanup();

        IReadOnlyList<int> selection =
            selectCard
                ? SelectDiscards(playerOne, 1)
                : null;

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                selection);

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.InvalidCardSelection,
            result.Outcome);

        Assert.IsTrue(
            phaseManager.ResolveMandatoryCleanup(
                4,
                Array.Empty<int>()).Success);
    }

    #endregion

    #region Completion Protection Tests

    [Test]
    public void Resolve_RejectsDuplicateCleanup()
    {
        EnterCleanup();

        Assert.IsTrue(
            phaseManager.ResolveMandatoryCleanup(
                4,
                Array.Empty<int>()).Success);

        var duplicate =
            phaseManager.ResolveMandatoryCleanup(
                4,
                Array.Empty<int>());

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.InvalidContext,
            duplicate.Outcome);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupCompleted);

        Assert.AreEqual(
            1,
            phaseManager.LastCompletedMandatoryCleanupTurnNumber);
    }

    [Test]
    public void Resolve_RejectsExternallyRecordedCleanup()
    {
        EnterCleanup();

        Assert.IsTrue(
            playerOne.CardOperations.ResolveMandatoryCleanup(
                1,
                Array.Empty<int>()).Success);

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                Array.Empty<int>());

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.AlreadyResolved,
            result.Outcome);

        Assert.IsTrue(result.CleanupRecorded);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupCompleted);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            match.CurrentPhase);
    }

    [Test]
    public void CompletedCleanup_IsInvalidatedByNewHandOverage()
    {
        EnterCleanup();

        PopulateHand(playerOne, 5);

        Assert.IsTrue(
            phaseManager.ResolveMandatoryCleanup(
                4,
                Array.Empty<int>()).Success);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupCompleted);

        RegisterCard(
            playerOne,
            CardZone.Hand);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupCompleted);
    }

    #endregion

    #region Transaction Protection Tests

    [Test]
    public void Resolve_AllowsRetryAfterRejectedTransaction()
    {
        EnterCleanup();

        PopulateHand(playerOne, 8);

        var selection =
            SelectDiscards(playerOne, 3);

        var otherCard =
            RegisterCard(
                playerTwo,
                CardZone.Hand);

        MandatoryCleanupPhaseResult rejected = null;

        bool attempted = false;

        zones.OnTransactionCommitted += changes =>
        {
            if (attempted)
                return;

            attempted = true;

            rejected =
                phaseManager.ResolveMandatoryCleanup(
                    4,
                    selection);
        };

        Assert.IsTrue(
            zones.TryTransferCard(
                otherCard.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        Assert.IsNotNull(rejected);

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.TransactionRejected,
            rejected.Outcome);

        Assert.IsFalse(rejected.CleanupRecorded);
        Assert.AreEqual(8, playerOne.HandCount);
        Assert.IsFalse(match.IsResolving);

        Assert.IsTrue(
            phaseManager.ResolveMandatoryCleanup(
                4,
                selection).Success);
    }

    [Test]
    public void Resolve_RejectsReentrantCleanup()
    {
        EnterCleanup();

        PopulateHand(playerOne, 8);

        MandatoryCleanupPhaseResult nested = null;

        bool resolutionObserved = false;

        int transactions = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactions++;

            resolutionObserved = match.IsResolving;

            nested =
                phaseManager.ResolveMandatoryCleanup(
                    4,
                    Array.Empty<int>());
        };

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                SelectDiscards(playerOne, 3));

        Assert.IsTrue(result.Success);
        Assert.IsTrue(resolutionObserved);

        Assert.AreEqual(1, transactions);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.InvalidContext,
            nested.Outcome);

        Assert.AreEqual(5, playerOne.HandCount);
        Assert.IsFalse(match.IsResolving);
    }

    [Test]
    public void Resolve_PreservesCleanupWhenPhaseTransitionFails()
    {
        EnterCleanup();

        PopulateHand(playerOne, 8);

        zones.OnTransactionCommitted += changes =>
        {
            playerTwo.Dispose();
        };

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                SelectDiscards(playerOne, 3));

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.PhaseTransitionRejected,
            result.Outcome);

        Assert.IsTrue(result.CleanupRecorded);

        Assert.AreEqual(5, playerOne.HandCount);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupCompleted);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);
    }

    #endregion

    #region Lifecycle Tests

    [Test]
    public void CompletedCleanup_DoesNotCarryToNextTurn()
    {
        EnterCleanup();

        Assert.IsTrue(
            phaseManager.ResolveMandatoryCleanup(
                4,
                Array.Empty<int>()).Success);

        Assert.IsTrue(
            turnManager.TryAdvanceTurn());

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupCompleted);

        EnterCleanupForCurrentTurn();

        Assert.IsTrue(
            phaseManager.ResolveCleanupExchange(
                9,
                null).Success);

        Assert.IsTrue(
            phaseManager.ResolveMandatoryCleanup(
                9,
                Array.Empty<int>()).Success);

        Assert.AreEqual(
            2,
            phaseManager
                .LastCompletedMandatoryCleanupTurnNumber);
    }

    [Test]
    public void Resolve_RejectsTerminalMatch()
    {
        EnterCleanup();

        Assert.IsTrue(
            match.TryAbortMatch());

        var result =
            phaseManager.ResolveMandatoryCleanup(
                4,
                Array.Empty<int>());

        Assert.AreEqual(
            MandatoryCleanupPhaseOutcome.InvalidContext,
            result.Outcome);
    }

    #endregion
}