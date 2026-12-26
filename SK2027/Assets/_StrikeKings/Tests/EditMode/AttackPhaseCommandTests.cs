using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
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
        if (controller != null && controller.IsResolving)
        {
            var session = controller.Attacks.ActiveSession;

            if (session != null &&
                session.State == AttackChainResolutionState.Ready)
            {
                var interrupted =
                    controller.Attacks.TryInterruptSequence(
                        session,
                        session.Chain.ResolvedAttemptCount);

                Assert.That(
                    interrupted.Success,
                    Is.True,
                    "Failed to clean up the committed attack sequence.");
            }
        }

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
        {
            RegisterCard(
                player,
                CardZone.DrawPile);
        }

        Assert.IsTrue(
            controller.ResolveBeginDraw(player.PlayerId).Success);

        Assert.IsTrue(
            controller.CompleteEnergyPhase(player.PlayerId).Success);

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);
    }

    private NowOrNeverVictoryEvidence CreateAttempt(
    PlayerState player,
    int firstDie = 1,
    int secondDie = 2,
    int energyCount = 2,
    bool discardCard = true)
    {
        CardInstance card = RegisterCard(
            player,
            CardZone.Hand,
            nowOrNeverDefinition);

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

    private void AssertCompleted(
        PhaseCompletionCommandResult result,
        AttackPhaseCompletionReason reason)
    {
        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            MatchPhase.Attack,
            result.PhaseBefore);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            result.PhaseAfter);

        Assert.IsTrue(result.PhaseAdvanced);
        Assert.IsFalse(result.TurnAdvanced);

        Assert.AreEqual(
            result.TurnNumberBefore,
            result.TurnNumberAfter);

        Assert.AreEqual(
            reason,
            controller.PhaseManager.LastAttackCompletionReason);

        Assert.IsTrue(
            controller.PhaseManager.IsCurrentTurnAttackPhaseCompleted);

        Assert.AreEqual(
            controller.TurnNumber,
            controller.PhaseManager.LastAttackCompletionTurnNumber);

        Assert.IsFalse(controller.IsExecutingCommand);
    }

    private void AssertRejectedInAttack(
        PhaseCompletionCommandResult result)
    {
        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.IsFalse(result.Success);

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);

        Assert.IsFalse(
            controller.PhaseManager.IsCurrentTurnAttackPhaseCompleted);

        Assert.IsNull(controller.Winner);

        Assert.IsFalse(controller.IsExecutingCommand);
    }

    #endregion

    #region Normal Attack Completion

    [TestCase(true)]
    [TestCase(false)]
    public void CompleteAttackPhase_AdvancesToCleanup(
        bool playerOneStarts)
    {
        PlayerState player =
            playerOneStarts ? playerOne : playerTwo;

        EnterAttack(player);

        int handBefore = player.HandCount;

        int energyBefore =
            player.Energy.AvailableEnergy;

        int durabilityBefore =
            player.Durability.CurrentDurability;

        Assert.IsTrue(
            controller.CanCompleteAttackPhase(player.PlayerId));

        var result =
            controller.CompleteAttackPhase(player.PlayerId);

        AssertCompleted(
            result,
            AttackPhaseCompletionReason.Normal);

        Assert.AreEqual(handBefore, player.HandCount);

        Assert.AreEqual(
            energyBefore,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(
            durabilityBefore,
            player.Durability.CurrentDurability);

        Assert.IsFalse(
            controller.PhaseManager.FailedNowOrNeverThisTurn);
    }

    [Test]
    public void CompleteAttackPhase_WithNoCards_IsAllowed()
    {
        EnterAttack(playerOne, 0);

        Assert.AreEqual(0, playerOne.HandCount);

        var result =
            controller.CompleteAttackPhase(playerOne.PlayerId);

        AssertCompleted(
            result,
            AttackPhaseCompletionReason.Normal);
    }

    [Test]
    public void NormalCompletion_AllowsOptionalCleanupExchange()
    {
        EnterAttack(playerOne);

        Assert.IsTrue(
            controller.CompleteAttackPhase(playerOne.PlayerId).Success);

        Assert.IsTrue(
            controller.PhaseManager.CanOfferCleanupExchange(
                playerOne.PlayerId));

        Assert.IsFalse(
            controller.PhaseManager.FailedNowOrNeverThisTurn);
    }

    #endregion

    #region Failed Now or Never

    [TestCase(true)]
    [TestCase(false)]
    public void ValidFailedAttempt_CompletesAttackPhase(
        bool playerOneStarts)
    {
        PlayerState player =
            playerOneStarts ? playerOne : playerTwo;

        EnterAttack(player);

        var evidence =
            CreateAttempt(player);

        var result =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                player.PlayerId,
                evidence);

        AssertCompleted(
            result,
            AttackPhaseCompletionReason.FailedNowOrNever);

        Assert.IsTrue(
            controller.PhaseManager.FailedNowOrNeverThisTurn);

        Assert.IsFalse(
            controller.PhaseManager.CanOfferCleanupExchange(
                player.PlayerId));

        Assert.IsTrue(controller.IsActive);

        Assert.IsNull(controller.Winner);
    }

    [Test]
    public void MatchingDice_CannotUseFailureCompletion()
    {
        EnterAttack(playerOne);

        var evidence =
            CreateAttempt(playerOne, 3, 3);

        var result =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence);

        AssertRejectedInAttack(result);
    }

    [Test]
    public void InvalidDice_CannotUseFailureCompletion()
    {
        EnterAttack(playerOne);

        var evidence =
            CreateAttempt(playerOne, 0, 4);

        var result =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence);

        AssertRejectedInAttack(result);
    }

    [Test]
    public void MissingEvidence_IsRejected()
    {
        EnterAttack(playerOne);

        var result =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                null);

        AssertRejectedInAttack(result);
    }

    [Test]
    public void WrongPlayerEvidence_IsRejected()
    {
        EnterAttack(playerOne);

        var evidence =
            CreateAttempt(playerTwo);

        var result =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence);

        AssertRejectedInAttack(result);
    }

    [Test]
    public void IncorrectTurnEvidence_IsRejected()
    {
        EnterAttack(playerOne);

        var attempt =
            CreateAttempt(playerOne);

        var evidence = new NowOrNeverVictoryEvidence(
            controller.Match,
            playerOne.PlayerId,
            controller.TurnNumber + 1,
            attempt.Card,
            attempt.CostResult,
            1,
            2);

        var result =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence);

        AssertRejectedInAttack(result);
    }

    [Test]
    public void ForeignMatchEvidence_IsRejected()
    {
        var foreignMatch = new MatchState(
            controller.Settings,
            playerOne,
            playerTwo);

        EnterAttack(playerOne);

        var attempt =
            CreateAttempt(playerOne);

        var evidence = new NowOrNeverVictoryEvidence(
            foreignMatch,
            playerOne.PlayerId,
            controller.TurnNumber,
            attempt.Card,
            attempt.CostResult,
            1,
            2);

        var result =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence);

        AssertRejectedInAttack(result);
    }

    [Test]
    public void InsufficientEnergy_EvidenceIsRejected()
    {
        EnterAttack(playerOne);

        var evidence = CreateAttempt(
            playerOne,
            energyCount: 1);

        Assert.IsFalse(evidence.CostResult.Success);

        var result =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence);

        AssertRejectedInAttack(result);
    }

    [Test]
    public void CardRemainingInHand_EvidenceIsRejected()
    {
        EnterAttack(playerOne);

        var evidence = CreateAttempt(
            playerOne,
            discardCard: false);

        var result =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence);

        AssertRejectedInAttack(result);
    }

    #endregion

    #region Unresolved Cards

    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void UnresolvedCards_PreventNormalCompletion(
        CardZone unresolvedZone)
    {
        EnterAttack(playerOne);

        CardInstance unresolved = RegisterCard(
            playerTwo,
            unresolvedZone,
            attackDefinition);

        Assert.IsFalse(
            controller.CanCompleteAttackPhase(playerOne.PlayerId));

        AssertRejectedInAttack(
            controller.CompleteAttackPhase(playerOne.PlayerId));

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolved.InstanceId,
                unresolvedZone,
                CardZone.DiscardPile));

        var retry =
            controller.CompleteAttackPhase(playerOne.PlayerId);

        AssertCompleted(
            retry,
            AttackPhaseCompletionReason.Normal);
    }

    [Test]
    public void UnresolvedCards_PreventFailedAttemptCompletion()
    {
        EnterAttack(playerOne);

        var evidence =
            CreateAttempt(playerOne);

        CardInstance unresolved = RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        var rejected =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence);

        AssertRejectedInAttack(rejected);

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolved.InstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile));

        var retry =
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                evidence);

        AssertCompleted(
            retry,
            AttackPhaseCompletionReason.FailedNowOrNever);
    }

    #endregion

    #region Command Context

    [Test]
    public void WrongPlayer_CannotCompleteAttackPhase()
    {
        EnterAttack(playerOne);

        Assert.IsFalse(
            controller.CanCompleteAttackPhase(playerTwo.PlayerId));

        AssertRejectedInAttack(
            controller.CompleteAttackPhase(playerTwo.PlayerId));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BeforeAttackPhase_CompletionIsRejected(
        bool enterEnergyPlacement)
    {
        Activate(playerOne);

        if (enterEnergyPlacement)
        {
            RegisterCard(playerOne, CardZone.DrawPile);
            RegisterCard(playerOne, CardZone.DrawPile);

            Assert.IsTrue(
                controller.ResolveBeginDraw(playerOne.PlayerId)
                    .Success);
        }

        MatchPhase phaseBefore = controller.CurrentPhase;

        Assert.IsFalse(
            controller.CanCompleteAttackPhase(playerOne.PlayerId));

        var result =
            controller.CompleteAttackPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.AreEqual(
            phaseBefore,
            controller.CurrentPhase);
    }

    [Test]
    public void DuplicateCompletion_IsRejected()
    {
        EnterAttack(playerOne);

        Assert.IsTrue(
            controller.CompleteAttackPhase(playerOne.PlayerId).Success);

        var duplicate =
            controller.CompleteAttackPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            duplicate.Outcome);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);
    }

    [Test]
    public void UnstartedMatch_IsRejected()
    {
        var result =
            controller.CompleteAttackPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void DisposedController_IsRejected()
    {
        controller.Dispose();

        var result =
            controller.CompleteAttackPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void ResolutionLock_BlocksAttackCompletion()
    {
        EnterAttack(playerOne);

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        try
        {
            Assert.IsFalse(
                controller.CanCompleteAttackPhase(
                    playerOne.PlayerId));

            Assert.AreEqual(
                MatchCommandOutcome.ResolutionInProgress,
                controller.CompleteAttackPhase(
                    playerOne.PlayerId).Outcome);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }
    }

    [Test]
    public void PendingVictory_BlocksAttackCompletion()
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

        var draw =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            draw.Outcome);

        Assert.IsTrue(
            controller.HasPendingBeginDrawVictory);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.CompleteAttackPhase(
                playerOne.PlayerId).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.CompleteAttackPhaseAfterFailedNowOrNever(
                playerOne.PlayerId,
                null).Outcome);
    }

    [Test]
    public void CompletedMatch_BlocksAttackCompletion()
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
            controller.CompleteAttackPhase(
                playerOne.PlayerId).Outcome);

        Assert.AreSame(
            playerTwo,
            controller.Winner);
    }

    [Test]
    public void ReentrantAttackCompletion_IsRejected()
    {
        Activate(playerOne);

        RegisterCard(playerOne, CardZone.DrawPile);
        RegisterCard(playerOne, CardZone.DrawPile);

        PhaseCompletionCommandResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                controller.CompleteAttackPhase(
                    playerOne.PlayerId);
        };

        Assert.IsTrue(
            controller.ResolveBeginDraw(playerOne.PlayerId).Success);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nested.Outcome);

        Assert.IsTrue(
            controller.CompleteEnergyPhase(playerOne.PlayerId)
                .Success);

        AssertCompleted(
            controller.CompleteAttackPhase(playerOne.PlayerId),
            AttackPhaseCompletionReason.Normal);
    }

    #endregion
}