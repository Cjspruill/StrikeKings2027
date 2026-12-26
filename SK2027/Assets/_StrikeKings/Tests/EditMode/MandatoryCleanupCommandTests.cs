using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class MandatoryCleanupCommandTests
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

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        nowOrNeverDefinition =
            ScriptableObject.CreateInstance<NowOrNeverCardData>();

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
        UnityEngine.Object.DestroyImmediate(nowOrNeverDefinition);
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
        int handCount)
    {
        Activate(player);

        for (int i = 0; i < handCount; i++)
            RegisterCard(player, CardZone.Hand);

        Assert.IsTrue(
            controller.ResolveBeginDraw(player.PlayerId).Success);

        Assert.IsTrue(
            controller.CompleteEnergyPhase(player.PlayerId).Success);
    }

    private void EnterCleanup(
        PlayerState player,
        int handCount,
        bool completeExchange = true)
    {
        EnterAttack(player, handCount);

        Assert.IsTrue(
            controller.CompleteAttackPhase(player.PlayerId).Success);

        if (completeExchange)
        {
            Assert.IsTrue(
                controller.ResolveCleanupExchange(
                    player.PlayerId,
                    null).Success);
        }

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);
    }

    private int[] GetSelection(
        PlayerState player,
        int count)
    {
        return player.GetCardsInZone(CardZone.Hand)
            .Take(count)
            .Select(card => card.InstanceId)
            .ToArray();
    }

    private void AssertCompleted(
        MandatoryCleanupCommandResult result,
        PlayerState player)
    {
        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.PhaseAdvanced);

        Assert.IsNotNull(result.PhaseResult);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            result.PhaseBefore);

        Assert.AreEqual(
            MatchPhase.End,
            result.PhaseAfter);

        Assert.AreEqual(
            MatchPhase.End,
            controller.CurrentPhase);

        Assert.IsTrue(
            controller.PhaseManager.IsCurrentTurnCleanupCompleted);

        Assert.IsTrue(
            player.CardOperations.IsMandatoryCleanupResolved(
                controller.TurnNumber));

        Assert.IsFalse(player.RequiresHandCleanup);

        Assert.IsFalse(controller.IsExecutingCommand);
    }

    #endregion

    #region Standard Hand Cleanup

    [TestCase(0)]
    [TestCase(3)]
    [TestCase(5)]
    public void HandWithinLimit_EmptySelectionCompletesCleanup(
        int handCount)
    {
        CreateController();

        EnterCleanup(playerOne, handCount);

        Assert.AreEqual(
            0,
            controller.GetRequiredCleanupDiscardCount(
                playerOne.PlayerId));

        Assert.AreEqual(
            0,
            controller.GetEligibleMandatoryCleanupCards(
                playerOne.PlayerId).Count);

        Assert.IsTrue(
            controller.CanResolveMandatoryCleanup(
                playerOne.PlayerId,
                Array.Empty<int>()));

        var result =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                Array.Empty<int>());

        AssertCompleted(result, playerOne);

        Assert.AreEqual(handCount, playerOne.HandCount);
        Assert.AreEqual(0, playerOne.DiscardCount);
    }

    [TestCase(6, 1)]
    [TestCase(8, 3)]
    public void ExcessCards_ExactSelectionCompletesCleanup(
        int handCount,
        int requiredCount)
    {
        CreateController();

        EnterCleanup(playerOne, handCount);

        Assert.AreEqual(
            requiredCount,
            controller.GetRequiredCleanupDiscardCount(
                playerOne.PlayerId));

        Assert.AreEqual(
            handCount,
            controller.GetEligibleMandatoryCleanupCards(
                playerOne.PlayerId).Count);

        int[] selection =
            GetSelection(playerOne, requiredCount);

        Assert.IsTrue(
            controller.CanResolveMandatoryCleanup(
                playerOne.PlayerId,
                selection));

        var result =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                selection);

        AssertCompleted(result, playerOne);

        Assert.AreEqual(5, playerOne.HandCount);

        Assert.AreEqual(
            requiredCount,
            playerOne.DiscardCount);

        foreach (int instanceId in selection)
        {
            Assert.AreEqual(
                CardZone.DiscardPile,
                zones.GetZone(instanceId));
        }
    }

    [TestCase(7, 0)]
    [TestCase(9, 2)]
    public void IncreasedHandLimit_UsesSevenCardLimit(
        int handCount,
        int requiredCount)
    {
        CreateController(
            FighterAbilityType.IncreasedHandLimit);

        EnterCleanup(playerOne, handCount);

        Assert.AreEqual(7, playerOne.HandLimit);

        Assert.AreEqual(
            requiredCount,
            controller.GetRequiredCleanupDiscardCount(
                playerOne.PlayerId));

        var result =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                GetSelection(playerOne, requiredCount));

        AssertCompleted(result, playerOne);

        Assert.AreEqual(7, playerOne.HandCount);

        Assert.AreEqual(
            requiredCount,
            playerOne.DiscardCount);
    }

    #endregion

    #region Invalid Selections

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(6)]
    public void InvalidSelection_IsRejectedWithoutDiscarding(
        int scenario)
    {
        CreateController();

        EnterCleanup(playerOne, 7);

        int[] valid = GetSelection(playerOne, 2);

        int[] selection;

        switch (scenario)
        {
            case 0:
                selection = new[] { valid[0] };
                break;

            case 1:
                selection = GetSelection(playerOne, 3);
                break;

            case 2:
                selection = new[] { valid[0], valid[0] };
                break;

            case 3:
                selection = new[]
                {
                    valid[0],
                    RegisterCard(
                        playerTwo,
                        CardZone.Hand).InstanceId
                };
                break;

            case 4:
                selection = new[]
                {
                    valid[0],
                    RegisterCard(
                        playerOne,
                        CardZone.Energy).InstanceId
                };
                break;

            case 5:
                selection = null;
                break;

            default:
                selection = new[] { valid[0], 9999 };
                break;
        }

        Assert.IsFalse(
            controller.CanResolveMandatoryCleanup(
                playerOne.PlayerId,
                selection));

        var rejected =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                selection);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            rejected.Outcome);

        Assert.IsFalse(rejected.Success);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);

        Assert.AreEqual(7, playerOne.HandCount);
        Assert.AreEqual(0, playerOne.DiscardCount);

        Assert.IsFalse(
            playerOne.CardOperations.IsMandatoryCleanupResolved(
                controller.TurnNumber));

        Assert.AreEqual(
            2,
            controller.GetRequiredCleanupDiscardCount(
                playerOne.PlayerId));

        var retry =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                valid);

        AssertCompleted(retry, playerOne);
    }

    [Test]
    public void NullSelection_IsRejectedEvenWhenNoDiscardRequired()
    {
        CreateController();

        EnterCleanup(playerOne, 5);

        var result =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                null);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        var retry =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                Array.Empty<int>());

        AssertCompleted(retry, playerOne);
    }

    #endregion

    #region Cleanup Prerequisites

    [Test]
    public void OptionalExchangeMustBeResolvedFirst()
    {
        CreateController();

        EnterCleanup(
            playerOne,
            7,
            completeExchange: false);

        int[] selection = GetSelection(playerOne, 2);

        Assert.IsFalse(
            controller.CanResolveMandatoryCleanup(
                playerOne.PlayerId));

        Assert.IsNull(
            controller.GetRequiredCleanupDiscardCount(
                playerOne.PlayerId));

        Assert.AreEqual(
            0,
            controller.GetEligibleMandatoryCleanupCards(
                playerOne.PlayerId).Count);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                selection).Outcome);

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null).Success);

        AssertCompleted(
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                selection),
            playerOne);
    }

    [Test]
    public void FailedNowOrNever_StillRequiresMandatoryCleanup()
    {
        CreateController();

        EnterAttack(playerOne, 7);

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

        var exchange =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        Assert.IsTrue(exchange.Success);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Skipped,
            exchange.PhaseResult.Outcome);

        Assert.AreEqual(
            2,
            controller.GetRequiredCleanupDiscardCount(
                playerOne.PlayerId));

        AssertCompleted(
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                GetSelection(playerOne, 2)),
            playerOne);

        Assert.AreEqual(5, playerOne.HandCount);
    }

    #endregion

    #region Context Validation

    [Test]
    public void InactivePlayer_CannotResolveCleanup()
    {
        CreateController();

        EnterCleanup(playerOne, 7);

        Assert.IsFalse(
            controller.CanResolveMandatoryCleanup(
                playerTwo.PlayerId));

        Assert.IsNull(
            controller.GetRequiredCleanupDiscardCount(
                playerTwo.PlayerId));

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            controller.ResolveMandatoryCleanup(
                playerTwo.PlayerId,
                Array.Empty<int>()).Outcome);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BeforeCleanupPhase_IsRejected(bool enterAttack)
    {
        CreateController();

        if (enterAttack)
            EnterAttack(playerOne, 7);
        else
            Activate(playerOne);

        MatchPhase phaseBefore =
            controller.CurrentPhase;

        var result =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                Array.Empty<int>());

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.AreEqual(
            phaseBefore,
            controller.CurrentPhase);
    }

    [Test]
    public void DuplicateCleanup_IsRejected()
    {
        CreateController();

        EnterCleanup(playerOne, 7);

        int[] selection = GetSelection(playerOne, 2);

        AssertCompleted(
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                selection),
            playerOne);

        var duplicate =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                selection);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            duplicate.Outcome);

        Assert.AreEqual(5, playerOne.HandCount);
        Assert.AreEqual(2, playerOne.DiscardCount);
    }

    [Test]
    public void UnstartedMatch_IsRejected()
    {
        CreateController();

        var result =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                Array.Empty<int>());

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void DisposedController_IsRejected()
    {
        CreateController();

        controller.Dispose();

        var result =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                Array.Empty<int>());

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void ResolutionLock_BlocksMandatoryCleanup()
    {
        CreateController();

        EnterCleanup(playerOne, 7);

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        try
        {
            Assert.IsNull(
                controller.GetRequiredCleanupDiscardCount(
                    playerOne.PlayerId));

            Assert.AreEqual(
                MatchCommandOutcome.ResolutionInProgress,
                controller.ResolveMandatoryCleanup(
                    playerOne.PlayerId,
                    GetSelection(playerOne, 2)).Outcome);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }
    }

    #endregion

    #region Victory Boundaries

    [Test]
    public void PendingBeginDrawVictory_BlocksMandatoryCleanup()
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

        playerOne.Durability.ApplyDamage(50);

        var draw =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            draw.Outcome);

        Assert.IsTrue(controller.HasPendingVictory);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                Array.Empty<int>()).Outcome);
    }

    [Test]
    public void PendingCleanupVictory_BlocksMandatoryCleanup()
    {
        CreateController();

        EnterCleanup(
            playerOne,
            7,
            completeExchange: false);

        playerOne.Durability.ApplyDamage(50);

        zones.OnTransactionCommitted += changes =>
        {
            playerTwo.Dispose();
        };

        var exchange =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                GetSelection(playerOne, 1)[0]);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            exchange.Outcome);

        Assert.IsTrue(controller.HasPendingVictory);

        Assert.IsNull(
            controller.GetRequiredCleanupDiscardCount(
                playerOne.PlayerId));

        Assert.AreEqual(
            0,
            controller.GetEligibleMandatoryCleanupCards(
                playerOne.PlayerId).Count);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                Array.Empty<int>()).Outcome);
    }

    [Test]
    public void CompletedMatch_BlocksMandatoryCleanup()
    {
        CreateController();

        EnterCleanup(
            playerOne,
            7,
            completeExchange: false);

        playerOne.Durability.ApplyDamage(50);

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                GetSelection(playerOne, 1)[0])
                    .IsMatchCompleted);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                Array.Empty<int>()).Outcome);

        Assert.AreSame(playerTwo, controller.Winner);
    }

    #endregion

    #region Command Boundaries

    [Test]
    public void ReentrantMandatoryCleanup_IsRejected()
    {
        CreateController();

        EnterCleanup(playerOne, 7);

        int[] selection = GetSelection(playerOne, 2);

        MandatoryCleanupCommandResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                controller.ResolveMandatoryCleanup(
                    playerOne.PlayerId,
                    selection);
        };

        var result =
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                selection);

        AssertCompleted(result, playerOne);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nested.Outcome);

        Assert.AreEqual(5, playerOne.HandCount);
        Assert.AreEqual(2, playerOne.DiscardCount);
    }

    #endregion
}