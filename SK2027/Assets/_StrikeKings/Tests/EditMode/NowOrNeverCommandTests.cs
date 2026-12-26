using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class NowOrNeverCommandTests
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

    private void EnterAttack(PlayerState player)
    {
        Activate(player);

        RegisterCard(player, CardZone.DrawPile);
        RegisterCard(player, CardZone.DrawPile);

        Assert.IsTrue(
            controller.ResolveBeginDraw(player.PlayerId).Success);

        Assert.IsTrue(
            controller.CompleteEnergyPhase(player.PlayerId).Success);
    }

    private NowOrNeverVictoryEvidence CreateEvidence(
     PlayerState player,
     int firstDie = 3,
     int secondDie = 3,
     int energyCount = 2,
     bool discardCard = true,
     CardData definition = null)
    {
        CardInstance card = RegisterCard(
            player,
            CardZone.Hand,
            definition ?? nowOrNeverDefinition);

        for (int i = 0; i < energyCount; i++)
        {
            RegisterCard(player, CardZone.Energy);
        }

        if (NowOrNeverTestAttempt.CanCreateFinalized(
            controller.Match,
            player,
            card,
            firstDie,
            secondDie,
            discardCard))
        {
            return NowOrNeverTestAttempt.CreateFinalized(
                controller,
                player,
                card,
                firstDie,
                secondDie);
        }

        var cost =
            player.ResourceResolver.TrySpendNowOrNeverCost();

        if (discardCard)
        {
            Assert.IsTrue(
                zones.TryTransferCard(
                    card.InstanceId,
                    CardZone.Hand,
                    CardZone.DiscardPile));
        }

        return new NowOrNeverVictoryEvidence(
            controller.Match,
            player.PlayerId,
            controller.TurnNumber,
            card,
            cost,
            firstDie,
            secondDie);
    }
    private void AssertSuccessfulAttempt(
        NowOrNeverCommandResult result,
        PlayerState winner)
    {
        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.IsMatchCompleted);

        Assert.AreEqual(
            MatchCommandOutcome.MatchCompleted,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.Completed,
            result.VictoryResult.Outcome);

        Assert.AreSame(winner, controller.Winner);

        Assert.AreEqual(
            VictoryReason.NowOrNever,
            controller.VictoryReason);

        Assert.AreEqual(
            MatchStatus.Completed,
            controller.Status);

        Assert.AreEqual(
            MatchPhase.None,
            controller.CurrentPhase);

        Assert.IsFalse(controller.HasPendingVictory);
    }

    private void AssertFailedAttemptCompleted(
        NowOrNeverCommandResult result)
    {
        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.FailedAttemptCompleted);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.VictoryResult.Outcome);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);

        Assert.AreEqual(
            AttackPhaseCompletionReason.FailedNowOrNever,
            controller.PhaseManager.LastAttackCompletionReason);

        Assert.IsTrue(
            controller.PhaseManager.FailedNowOrNeverThisTurn);

        Assert.IsTrue(controller.IsActive);
        Assert.IsNull(controller.Winner);

        Assert.IsFalse(controller.HasPendingVictory);
    }

    private void AssertInvalidEvidence(
        NowOrNeverCommandResult result)
    {
        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.VictoryResult.Outcome);

        Assert.IsNull(controller.Winner);
        Assert.IsFalse(controller.HasPendingVictory);
    }

    #endregion

    #region Automatic Outcome Resolution

    [TestCase(true, 1, 1)]
    [TestCase(false, 6, 6)]
    [TestCase(true, 1, 2)]
    [TestCase(false, 5, 4)]
    public void ValidAttempt_ResolvesCorrectOutcome(
        bool playerOneStarts,
        int firstDie,
        int secondDie)
    {
        PlayerState player =
            playerOneStarts ? playerOne : playerTwo;

        EnterAttack(player);

        var evidence = CreateEvidence(
            player,
            firstDie,
            secondDie);

        var result =
            controller.ResolveNowOrNeverOutcome(evidence);

        if (firstDie == secondDie)
        {
            AssertSuccessfulAttempt(result, player);
        }
        else
        {
            AssertFailedAttemptCompleted(result);
        }

        Assert.AreEqual(
            0,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(
            55,
            playerOne.Durability.CurrentDurability);

        Assert.AreEqual(
            55,
            playerTwo.Durability.CurrentDurability);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zones.GetZone(evidence.Card.InstanceId));

        Assert.IsFalse(controller.IsExecutingCommand);
    }

    [Test]
    public void FailedAttempt_AllowsCleanupAndTurnAdvancement()
    {
        EnterAttack(playerOne);

        var evidence =
            CreateEvidence(playerOne, 1, 2);

        AssertFailedAttemptCompleted(
            controller.ResolveNowOrNeverOutcome(evidence));

        var exchange =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                null);

        Assert.IsTrue(exchange.Success);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Skipped,
            exchange.PhaseResult.Outcome);

        Assert.IsTrue(
            controller.ResolveMandatoryCleanup(
                playerOne.PlayerId,
                Array.Empty<int>()).Success);

        Assert.IsTrue(
            controller.CompleteEndPhase(playerOne.PlayerId).Success);

        Assert.AreSame(
            playerTwo,
            controller.ActivePlayer);

        Assert.AreEqual(2, controller.TurnNumber);
    }

    #endregion

    #region Evidence Validation

    [Test]
    public void MissingEvidence_IsRejected()
    {
        EnterAttack(playerOne);

        AssertInvalidEvidence(
            controller.ResolveNowOrNeverOutcome(null));
    }

    [TestCase(0, 1)]
    [TestCase(7, 1)]
    [TestCase(1, 0)]
    [TestCase(1, 7)]
    public void InvalidDice_AreRejected(
        int firstDie,
        int secondDie)
    {
        EnterAttack(playerOne);

        AssertInvalidEvidence(
            controller.ResolveNowOrNeverOutcome(
                CreateEvidence(
                    playerOne,
                    firstDie,
                    secondDie)));
    }

    [Test]
    public void InactivePlayerEvidence_IsRejected()
    {
        EnterAttack(playerOne);

        AssertInvalidEvidence(
            controller.ResolveNowOrNeverOutcome(
                CreateEvidence(playerTwo)));
    }

    [Test]
    public void ForeignMatchEvidence_IsRejected()
    {
        var foreignMatch = new MatchState(
            controller.Settings,
            playerOne,
            playerTwo);

        EnterAttack(playerOne);

        var attempt = CreateEvidence(playerOne);

        var evidence = new NowOrNeverVictoryEvidence(
            foreignMatch,
            playerOne.PlayerId,
            controller.TurnNumber,
            attempt.Card,
            attempt.CostResult,
            3,
            3);

        AssertInvalidEvidence(
            controller.ResolveNowOrNeverOutcome(evidence));
    }

    [Test]
    public void IncorrectTurnEvidence_IsRejected()
    {
        EnterAttack(playerOne);

        var attempt = CreateEvidence(playerOne);

        var evidence = new NowOrNeverVictoryEvidence(
            controller.Match,
            playerOne.PlayerId,
            controller.TurnNumber + 1,
            attempt.Card,
            attempt.CostResult,
            3,
            3);

        AssertInvalidEvidence(
            controller.ResolveNowOrNeverOutcome(evidence));
    }

    [Test]
    public void CardRemainingInHand_IsRejected()
    {
        EnterAttack(playerOne);

        AssertInvalidEvidence(
            controller.ResolveNowOrNeverOutcome(
                CreateEvidence(
                    playerOne,
                    discardCard: false)));
    }

    [Test]
    public void InsufficientEnergy_IsRejected()
    {
        EnterAttack(playerOne);

        var evidence = CreateEvidence(
            playerOne,
            energyCount: 1);

        Assert.IsFalse(evidence.CostResult.Success);

        AssertInvalidEvidence(
            controller.ResolveNowOrNeverOutcome(evidence));
    }

    [Test]
    public void IncorrectCardType_IsRejected()
    {
        EnterAttack(playerOne);

        AssertInvalidEvidence(
            controller.ResolveNowOrNeverOutcome(
                CreateEvidence(
                    playerOne,
                    definition: attackDefinition)));
    }

    [Test]
    public void IncorrectResourceTransactionType_IsRejected()
    {
        EnterAttack(playerOne);

        CardInstance card = RegisterCard(
            playerOne,
            CardZone.DiscardPile,
            nowOrNeverDefinition);

        RegisterCard(playerOne, CardZone.Energy);
        RegisterCard(playerOne, CardZone.Energy);

        var cost =
            playerOne.ResourceResolver.TrySpendEnergy(2);

        var evidence = new NowOrNeverVictoryEvidence(
            controller.Match,
            playerOne.PlayerId,
            controller.TurnNumber,
            card,
            cost,
            3,
            3);

        AssertInvalidEvidence(
            controller.ResolveNowOrNeverOutcome(evidence));
    }

    #endregion

    #region Phase Validation

    [TestCase(MatchPhase.BeginDraw)]
    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Cleanup)]
    public void OutsideAttackPhase_IsRejected(MatchPhase phase)
    {
        Activate(playerOne);

        if (phase != MatchPhase.BeginDraw)
        {
            RegisterCard(playerOne, CardZone.DrawPile);
            RegisterCard(playerOne, CardZone.DrawPile);

            Assert.IsTrue(
                controller.ResolveBeginDraw(playerOne.PlayerId).Success);
        }

        if (phase == MatchPhase.Cleanup)
        {
            Assert.IsTrue(
                controller.CompleteEnergyPhase(
                    playerOne.PlayerId).Success);

            Assert.IsTrue(
                controller.CompleteAttackPhase(
                    playerOne.PlayerId).Success);
        }

        var evidence =
            CreateEvidence(playerOne);

        var result =
            controller.ResolveNowOrNeverOutcome(evidence);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            result.VictoryResult.Outcome);

        Assert.AreEqual(
            phase,
            controller.CurrentPhase);
    }

    #endregion

    #region Pending Outcome Resolution

    [TestCase(CardZone.CommittedAttack, true)]
    [TestCase(CardZone.CommittedAttack, false)]
    [TestCase(CardZone.Resolving, true)]
    [TestCase(CardZone.Resolving, false)]
    public void UnresolvedCards_RetainAttemptEvidence(
        CardZone unresolvedZone,
        bool matchingDice)
    {
        EnterAttack(playerOne);

        var evidence = CreateEvidence(
            playerOne,
            3,
            matchingDice ? 3 : 4);

        CardInstance unresolved = RegisterCard(
            playerTwo,
            unresolvedZone,
            attackDefinition);

        var initial =
            controller.ResolveNowOrNeverOutcome(evidence);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            initial.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.ResolutionCleanupRequired,
            initial.VictoryResult.Outcome);

        Assert.IsTrue(
            controller.HasPendingNowOrNeverResolution);

        Assert.IsTrue(controller.HasPendingVictory);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.CompleteAttackPhase(
                playerOne.PlayerId).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveNowOrNeverOutcome(evidence).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.RetryPendingNowOrNeverResolution(
                playerTwo.PlayerId).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            controller.RetryPendingNowOrNeverResolution(
                playerOne.PlayerId).Outcome);

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolved.InstanceId,
                unresolvedZone,
                CardZone.DiscardPile));

        var retry =
            controller.RetryPendingNowOrNeverResolution(
                playerOne.PlayerId);

        Assert.AreSame(evidence, retry.Evidence);

        if (matchingDice)
        {
            AssertSuccessfulAttempt(
                retry,
                playerOne);
        }
        else
        {
            AssertFailedAttemptCompleted(retry);
        }

        Assert.AreEqual(
            0,
            playerOne.Energy.AvailableEnergy);
    }

    [Test]
    public void RetryWithoutPendingAttempt_IsRejected()
    {
        EnterAttack(playerOne);

        var result =
            controller.RetryPendingNowOrNeverResolution(
                playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void AbortedPendingAttempt_CannotBeRetried()
    {
        EnterAttack(playerOne);

        var evidence =
            CreateEvidence(playerOne);

        RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            controller.ResolveNowOrNeverOutcome(evidence).Outcome);

        Assert.IsTrue(controller.HasPendingVictory);

        Assert.IsTrue(
            controller.Match.TryAbortMatch());

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.RetryPendingNowOrNeverResolution(
                playerOne.PlayerId).Outcome);

        Assert.IsFalse(controller.HasPendingVictory);
    }

    #endregion

    #region Duplicate Outcomes

    [Test]
    public void DuplicateSuccessfulAttempt_IsRejected()
    {
        EnterAttack(playerOne);

        var evidence =
            CreateEvidence(playerOne);

        AssertSuccessfulAttempt(
            controller.ResolveNowOrNeverOutcome(evidence),
            playerOne);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.ResolveNowOrNeverOutcome(evidence).Outcome);

        Assert.AreSame(playerOne, controller.Winner);
    }

    [Test]
    public void DuplicateFailedAttempt_IsRejected()
    {
        EnterAttack(playerOne);

        var evidence =
            CreateEvidence(playerOne, 1, 2);

        AssertFailedAttemptCompleted(
            controller.ResolveNowOrNeverOutcome(evidence));

        var duplicate =
            controller.ResolveNowOrNeverOutcome(evidence);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            duplicate.Outcome);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);
    }

    #endregion

    #region Other Pending Victories

    [Test]
    public void PendingBeginDrawVictory_BlocksAttemptResolution()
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
            controller.ResolveBeginDraw(playerOne.PlayerId).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveNowOrNeverOutcome(null).Outcome);
    }

    [Test]
    public void PendingCleanupVictory_BlocksAttemptResolution()
    {
        EnterAttack(playerOne);

        Assert.IsTrue(
            controller.CompleteAttackPhase(playerOne.PlayerId).Success);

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

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveNowOrNeverOutcome(null).Outcome);
    }

    [Test]
    public void PendingResourceVictory_BlocksAttemptResolution()
    {
        EnterAttack(playerOne);

        RegisterCard(
            playerOne,
            CardZone.CommittedAttack,
            attackDefinition);

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(55);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            controller.ResolveResourceVictory(
                playerTwo,
                damage).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveNowOrNeverOutcome(null).Outcome);
    }

    #endregion

    #region Command Boundaries

    [Test]
    public void ResolutionLock_BlocksOutcomeDispatch()
    {
        EnterAttack(playerOne);

        var evidence =
            CreateEvidence(playerOne);

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        try
        {
            Assert.AreEqual(
                MatchCommandOutcome.ResolutionInProgress,
                controller.ResolveNowOrNeverOutcome(evidence)
                    .Outcome);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }

        AssertSuccessfulAttempt(
            controller.ResolveNowOrNeverOutcome(evidence),
            playerOne);
    }

    [Test]
    public void ReentrantAttemptResolution_IsRejected()
    {
        Activate(playerOne);

        RegisterCard(playerOne, CardZone.DrawPile);
        RegisterCard(playerOne, CardZone.DrawPile);

        NowOrNeverCommandResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                controller.ResolveNowOrNeverOutcome(null);
        };

        Assert.IsTrue(
            controller.ResolveBeginDraw(playerOne.PlayerId).Success);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nested.Outcome);
    }

    [Test]
    public void UnstartedMatch_IsRejected()
    {
        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.ResolveNowOrNeverOutcome(null).Outcome);
    }

    [Test]
    public void DisposedController_IsRejected()
    {
        controller.Dispose();

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.ResolveNowOrNeverOutcome(null).Outcome);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void UnmarkedEvidence_CannotCompleteCommand(
    bool matchingDice)
    {
        EnterAttack(playerOne);

        CardInstance card =
            RegisterCard(
                playerOne,
                CardZone.DiscardPile,
                nowOrNeverDefinition);

        RegisterCard(playerOne, CardZone.Energy);
        RegisterCard(playerOne, CardZone.Energy);

        var cost =
            playerOne.ResourceResolver
                .TrySpendNowOrNeverCost();

        Assert.IsTrue(cost.Success);

        var evidence =
            new NowOrNeverVictoryEvidence(
                controller.Match,
                playerOne.PlayerId,
                controller.TurnNumber,
                card,
                cost,
                3,
                matchingDice ? 3 : 4);

        var result =
            controller.ResolveNowOrNeverOutcome(
                evidence);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.VictoryResult.Outcome);

        Assert.IsFalse(
            controller.HasPendingNowOrNeverResolution);

        Assert.IsFalse(controller.IsResolving);
        Assert.IsTrue(controller.IsActive);

        Assert.IsNull(controller.Winner);

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);
    }

    #endregion
}