using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class ResourceVictoryCommandTests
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

        fighterOne = CreateFighter();
        fighterTwo = CreateFighter();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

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

    private ResourceTransactionResult ApplyLethalDamage(
        PlayerState player)
    {
        return player.ResourceResolver.TryApplyDamage(
            player.Durability.CurrentDurability);
    }

    private void AssertCompletedVictory(
        ResourceVictoryCommandResult result,
        PlayerState winner,
        PlayerState loser,
        VictoryReason reason)
    {
        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.IsMatchCompleted);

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
            reason,
            controller.VictoryReason);

        Assert.AreEqual(
            MatchStatus.Completed,
            controller.Status);

        Assert.IsFalse(controller.IsExecutingCommand);
        Assert.IsFalse(controller.HasPendingVictory);
    }

    private void AssertInvalidEvidence(
        ResourceVictoryCommandResult result)
    {
        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidEvidence,
            result.VictoryResult.Outcome);

        Assert.IsNull(controller.Winner);

        Assert.IsFalse(
            controller.HasPendingResourceVictory);
    }

    #endregion

    #region Nonlethal Resource Transactions

    [Test]
    public void NonlethalDamage_AllowsMatchToContinue()
    {
        EnterAttack(playerOne);

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(10);

        var result =
            controller.ResolveResourceVictory(playerTwo, damage);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.VictoryResult.Outcome);

        Assert.AreEqual(
            45,
            playerTwo.Durability.CurrentDurability);

        Assert.IsTrue(controller.IsActive);

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);
    }

    [Test]
    public void PreventedDefeat_DoesNotCompleteMatch()
    {
        EnterAttack(playerOne);

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(
                55,
                true);

        Assert.IsTrue(damage.DefeatPrevented);

        var result =
            controller.ResolveResourceVictory(playerTwo, damage);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.VictoryResult.Outcome);

        Assert.AreEqual(
            5,
            playerTwo.Durability.CurrentDurability);

        Assert.IsNull(controller.Winner);
    }

    [Test]
    public void NonlethalDeckExhaustion_DoesNotCompleteMatch()
    {
        EnterAttack(playerOne);

        RegisterCard(playerTwo, CardZone.Energy);

        var transaction =
            playerTwo.ResourceResolver.TryApplyDeckExhaustion();

        var result =
            controller.ResolveResourceVictory(
                playerTwo,
                transaction);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.VictoryResult.Outcome);

        Assert.AreEqual(
            0,
            playerTwo.Energy.AvailableEnergy);
    }

    #endregion

    #region Successful Resource Victories

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(false, false)]
    public void LethalDamage_CompletesMatch(
        bool playerOneStarts,
        bool defeatActivePlayer)
    {
        PlayerState active =
            playerOneStarts ? playerOne : playerTwo;

        EnterAttack(active);

        PlayerState opponent =
            controller.Match.GetOpponent(active.PlayerId);

        PlayerState loser =
            defeatActivePlayer ? active : opponent;

        PlayerState winner =
            controller.Match.GetOpponent(loser.PlayerId);

        var damage = ApplyLethalDamage(loser);

        var result =
            controller.ResolveResourceVictory(loser, damage);

        AssertCompletedVictory(
            result,
            winner,
            loser,
            VictoryReason.DurabilityDepleted);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void LethalDeckExhaustion_CompletesMatch(
        bool playerOneLoses)
    {
        EnterAttack(playerOne);

        PlayerState loser =
            playerOneLoses ? playerOne : playerTwo;

        PlayerState winner =
            controller.Match.GetOpponent(loser.PlayerId);

        loser.Durability.ApplyDamage(50);

        var transaction =
            loser.ResourceResolver.TryApplyDeckExhaustion();

        var result =
            controller.ResolveResourceVictory(
                loser,
                transaction);

        AssertCompletedVictory(
            result,
            winner,
            loser,
            VictoryReason.DeckExhaustion);
    }

    #endregion

    #region Invalid Evidence

    [Test]
    public void RecoveryTransaction_IsRejected()
    {
        EnterAttack(playerOne);

        var recovery =
            playerTwo.ResourceResolver.TryRestoreDurability(5);

        AssertInvalidEvidence(
            controller.ResolveResourceVictory(
                playerTwo,
                recovery));
    }

    [Test]
    public void FailedResourceTransaction_IsRejected()
    {
        EnterAttack(playerOne);

        var transaction =
            playerTwo.ResourceResolver.TryApplyDamage(-1);

        Assert.IsFalse(transaction.Success);

        AssertInvalidEvidence(
            controller.ResolveResourceVictory(
                playerTwo,
                transaction));
    }

    [Test]
    public void NullAffectedPlayer_IsRejected()
    {
        EnterAttack(playerOne);

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(10);

        AssertInvalidEvidence(
            controller.ResolveResourceVictory(
                null,
                damage));
    }

    [Test]
    public void ForeignPlayerWithMatchingId_IsRejected()
    {
        EnterAttack(playerOne);

        using var foreignPlayer = new PlayerState(
            playerTwo.PlayerId,
            fighterTwo,
            new CardZoneManager(),
            new System.Random(300));

        var damage = ApplyLethalDamage(foreignPlayer);

        AssertInvalidEvidence(
            controller.ResolveResourceVictory(
                foreignPlayer,
                damage));

        Assert.IsTrue(playerTwo.IsActive);
    }

    [Test]
    public void IncorrectTransactionOwner_IsRejected()
    {
        EnterAttack(playerOne);

        var damage =
            playerOne.ResourceResolver.TryApplyDamage(10);

        AssertInvalidEvidence(
            controller.ResolveResourceVictory(
                playerTwo,
                damage));
    }

    [Test]
    public void FabricatedLethalEvidence_IsRejected()
    {
        EnterAttack(playerOne);

        var transaction = new ResourceTransactionResult(
            true,
            ResourceTransactionType.Damage,
            playerTwo.PlayerId,
            0,
            0,
            55,
            0,
            false,
            true);

        AssertInvalidEvidence(
            controller.ResolveResourceVictory(
                playerTwo,
                transaction));

        Assert.IsTrue(playerTwo.IsActive);
    }

    #endregion

    #region Pending Resource Victories

    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void UnresolvedCards_CreatePendingVictory(
        CardZone unresolvedZone)
    {
        EnterAttack(playerOne);

        CardInstance unresolved = RegisterCard(
            playerOne,
            unresolvedZone,
            attackDefinition);

        var damage = ApplyLethalDamage(playerTwo);

        var initial =
            controller.ResolveResourceVictory(
                playerTwo,
                damage);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            initial.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.ResolutionCleanupRequired,
            initial.VictoryResult.Outcome);

        Assert.IsTrue(
            controller.HasPendingResourceVictory);

        Assert.IsTrue(controller.HasPendingVictory);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.CompleteAttackPhase(
                playerOne.PlayerId).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveResourceVictory(
                playerTwo,
                damage).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.RetryPendingResourceVictory(
                playerOne.PlayerId).Outcome);

        var blockedRetry =
            controller.RetryPendingResourceVictory(
                playerTwo.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            blockedRetry.Outcome);

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolved.InstanceId,
                unresolvedZone,
                CardZone.DiscardPile));

        var retry =
            controller.RetryPendingResourceVictory(
                playerTwo.PlayerId);

        AssertCompletedVictory(
            retry,
            playerOne,
            playerTwo,
            VictoryReason.DurabilityDepleted);

        Assert.AreEqual(
            damage.DurabilityLost,
            retry.TransactionResult.Value.DurabilityLost);
    }

    [Test]
    public void BothPlayersDefeated_StateRejectedAndRetained()
    {
        EnterAttack(playerOne);

        var firstDamage =
            ApplyLethalDamage(playerOne);

        ApplyLethalDamage(playerTwo);

        var result =
            controller.ResolveResourceVictory(
                playerOne,
                firstDamage);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            result.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.StateRejected,
            result.VictoryResult.Outcome);

        Assert.IsTrue(controller.HasPendingResourceVictory);
        Assert.IsNull(controller.Winner);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            controller.RetryPendingResourceVictory(
                playerOne.PlayerId).Outcome);

        Assert.IsTrue(
            controller.Match.TryAbortMatch());

        Assert.IsFalse(controller.HasPendingVictory);
    }

    [Test]
    public void RetryWithoutPendingVictory_IsRejected()
    {
        EnterAttack(playerOne);

        var result =
            controller.RetryPendingResourceVictory(
                playerTwo.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void AbortedPendingVictory_CannotBeRetried()
    {
        EnterAttack(playerOne);

        RegisterCard(
            playerOne,
            CardZone.Resolving,
            attackDefinition);

        var damage = ApplyLethalDamage(playerTwo);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            controller.ResolveResourceVictory(
                playerTwo,
                damage).Outcome);

        Assert.IsTrue(controller.HasPendingVictory);

        Assert.IsTrue(
            controller.Match.TryAbortMatch());

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.RetryPendingResourceVictory(
                playerTwo.PlayerId).Outcome);

        Assert.IsFalse(controller.HasPendingVictory);
    }

    #endregion

    #region Other Pending Victories

    [Test]
    public void PendingBeginDrawVictory_BlocksResourceVictory()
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

        Assert.IsTrue(
            controller.HasPendingBeginDrawVictory);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveResourceVictory(
                playerOne,
                default).Outcome);
    }

    [Test]
    public void PendingCleanupVictory_BlocksResourceVictory()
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

        Assert.IsTrue(
            controller.HasPendingCleanupExchangeVictory);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveResourceVictory(
                playerOne,
                default).Outcome);
    }

    #endregion

    #region Command Boundaries

    [Test]
    public void ResolutionLock_BlocksVictoryUntilReleased()
    {
        EnterAttack(playerOne);

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        ResourceTransactionResult damage;

        try
        {
            damage = ApplyLethalDamage(playerTwo);

            var blocked =
                controller.ResolveResourceVictory(
                    playerTwo,
                    damage);

            Assert.AreEqual(
                MatchCommandOutcome.ResolutionInProgress,
                blocked.Outcome);

            Assert.IsNull(controller.Winner);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }

        AssertCompletedVictory(
            controller.ResolveResourceVictory(
                playerTwo,
                damage),
            playerOne,
            playerTwo,
            VictoryReason.DurabilityDepleted);
    }

    [Test]
    public void UnstartedMatch_IsRejected()
    {
        var result =
            controller.ResolveResourceVictory(
                playerTwo,
                default);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void DisposedController_IsRejected()
    {
        controller.Dispose();

        var result =
            controller.ResolveResourceVictory(
                playerTwo,
                default);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void DuplicateVictory_IsRejected()
    {
        EnterAttack(playerOne);

        var damage = ApplyLethalDamage(playerTwo);

        Assert.IsTrue(
            controller.ResolveResourceVictory(
                playerTwo,
                damage).Success);

        var duplicate =
            controller.ResolveResourceVictory(
                playerTwo,
                damage);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            duplicate.Outcome);

        Assert.AreSame(playerOne, controller.Winner);
    }

    [Test]
    public void ReentrantResourceVictoryCommand_IsRejected()
    {
        Activate(playerOne);

        RegisterCard(playerOne, CardZone.DrawPile);
        RegisterCard(playerOne, CardZone.DrawPile);

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(10);

        ResourceVictoryCommandResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                controller.ResolveResourceVictory(
                    playerTwo,
                    damage);
        };

        Assert.IsTrue(
            controller.ResolveBeginDraw(playerOne.PlayerId).Success);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nested.Outcome);

        Assert.IsTrue(controller.IsActive);
    }

    #endregion
}