using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class MatchTerminationCommandTests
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
    private MatchSettings settings;

    private readonly List<CardData> catalogDefinitions =
        new List<CardData>();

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

        settings = new MatchSettings(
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

        foreach (CardData definition in catalogDefinitions)
        {
            UnityEngine.Object.DestroyImmediate(definition);
        }

        catalogDefinitions.Clear();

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

    private void EnterPhase(MatchPhase target)
    {
        PlayerState player = controller.ActivePlayer;

        if (target == MatchPhase.BeginDraw)
            return;

        RegisterCard(player, CardZone.DrawPile);
        RegisterCard(player, CardZone.DrawPile);

        Assert.IsTrue(
            controller.ResolveBeginDraw(player.PlayerId).Success);

        if (target == MatchPhase.EnergyPlacement)
            return;

        Assert.IsTrue(
            controller.CompleteEnergyPhase(player.PlayerId).Success);

        if (target == MatchPhase.Attack)
            return;

        Assert.IsTrue(
            controller.CompleteAttackPhase(player.PlayerId).Success);

        if (target == MatchPhase.Cleanup)
            return;

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                player.PlayerId,
                null).Success);

        int required =
            controller.GetRequiredCleanupDiscardCount(
                player.PlayerId).Value;

        int[] selection =
            player.GetCardsInZone(CardZone.Hand)
                .Take(required)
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

    private void CreateOfficialCatalog()
    {
        foreach (DeckCompositionRule rule in
            StrikeKingsDeckManifest.CreateRules().Rules)
        {
            CardData definition;

            switch (rule.CardType)
            {
                case CardType.Attack:
                    definition = ScriptableObject
                        .CreateInstance<AttackCardData>();
                    break;

                case CardType.Energy:
                    definition = ScriptableObject
                        .CreateInstance<EnergyCardData>();
                    break;

                case CardType.Special:
                    definition = ScriptableObject
                        .CreateInstance<SpecialCardData>();
                    break;

                case CardType.NowOrNever:
                    definition = ScriptableObject
                        .CreateInstance<NowOrNeverCardData>();
                    break;

                default:
                    throw new InvalidOperationException(
                        "Unsupported card type.");
            }

            var serialized =
                new SerializedObject(definition);

            serialized.FindProperty("cardId")
                .stringValue = rule.CardId;

            serialized.ApplyModifiedPropertiesWithoutUndo();

            catalogDefinitions.Add(definition);
        }

        var databaseSerialized =
            new SerializedObject(database);

        var activeCards =
            databaseSerialized.FindProperty("activeCards");

        activeCards.arraySize =
            catalogDefinitions.Count;

        for (int i = 0; i < catalogDefinitions.Count; i++)
        {
            activeCards.GetArrayElementAtIndex(i)
                .objectReferenceValue = catalogDefinitions[i];
        }

        databaseSerialized.FindProperty("excludedCards")
            .arraySize = 0;

        databaseSerialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private void AssertAborted(
        MatchAbortCommandResult result)
    {
        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            MatchStatus.Aborted,
            result.StatusAfter);

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);

        Assert.AreEqual(
            MatchPhase.None,
            result.PhaseAfter);

        Assert.AreEqual(
            MatchPhase.None,
            controller.CurrentPhase);

        Assert.AreEqual(
            VictoryReason.None,
            controller.VictoryReason);

        Assert.IsNull(controller.Winner);
        Assert.IsNull(controller.ActivePlayer);

        Assert.IsTrue(controller.IsTerminal);
        Assert.IsFalse(controller.IsActive);
        Assert.IsFalse(controller.IsDisposed);
        Assert.IsFalse(controller.IsExecutingCommand);
        Assert.IsFalse(controller.HasPendingVictory);

        Assert.IsFalse(controller.CanAbortMatch());
    }

    #endregion

    #region Normal Abortion

    [TestCase(MatchPhase.BeginDraw)]
    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Attack)]
    [TestCase(MatchPhase.Cleanup)]
    [TestCase(MatchPhase.End)]
    public void ActiveMatch_CanAbortFromAnyPhase(
        MatchPhase phase)
    {
        Activate(playerOne);

        EnterPhase(phase);

        int registeredCards =
            zones.RegisteredCardCount;

        int handBefore = playerOne.HandCount;
        int deckBefore = playerOne.DeckCount;
        int discardBefore = playerOne.DiscardCount;

        int energyBefore =
            playerOne.Energy.AvailableEnergy;

        int durabilityBefore =
            playerOne.Durability.CurrentDurability;

        Assert.IsTrue(controller.CanAbortMatch());

        var result =
            controller.AbortMatch();

        AssertAborted(result);

        Assert.AreEqual(
            MatchStatus.Active,
            result.StatusBefore);

        Assert.AreEqual(phase, result.PhaseBefore);

        Assert.AreEqual(1, result.TurnNumber);
        Assert.AreEqual(1, result.RoundNumber);

        Assert.AreEqual(
            registeredCards,
            zones.RegisteredCardCount);

        Assert.AreEqual(handBefore, playerOne.HandCount);
        Assert.AreEqual(deckBefore, playerOne.DeckCount);
        Assert.AreEqual(discardBefore, playerOne.DiscardCount);

        Assert.AreEqual(
            energyBefore,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            durabilityBefore,
            playerOne.Durability.CurrentDurability);

        Assert.IsFalse(playerOne.IsDisposed);
        Assert.IsFalse(playerTwo.IsDisposed);
    }

    [Test]
    public void InitializingMatch_CanAbort()
    {
        Assert.IsTrue(
            controller.Match.TryBeginInitialization());

        Assert.IsTrue(controller.CanAbortMatch());

        var result = controller.AbortMatch();

        AssertAborted(result);

        Assert.AreEqual(
            MatchStatus.Initializing,
            result.StatusBefore);
    }

    [Test]
    public void AbortAfterMultipleTurns_PreservesTurnHistory()
    {
        Activate(playerOne);

        EnterPhase(MatchPhase.End);

        Assert.IsTrue(
            controller.CompleteEndPhase(playerOne.PlayerId).Success);

        EnterPhase(MatchPhase.End);

        Assert.IsTrue(
            controller.CompleteEndPhase(playerTwo.PlayerId).Success);

        var result = controller.AbortMatch();

        AssertAborted(result);

        Assert.AreEqual(3, result.TurnNumber);
        Assert.AreEqual(2, result.RoundNumber);

        Assert.AreSame(
            playerOne,
            controller.OpeningPlayer);
    }

    #endregion

    #region Invalid Context

    [Test]
    public void UnstartedMatch_CannotAbort()
    {
        Assert.IsFalse(controller.CanAbortMatch());

        var result = controller.AbortMatch();

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);

        Assert.AreEqual(
            MatchStatus.NotStarted,
            controller.Status);
    }

    [Test]
    public void DuplicateAbortion_IsRejected()
    {
        Activate(playerOne);

        AssertAborted(controller.AbortMatch());

        var duplicate =
            controller.AbortMatch();

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            duplicate.Outcome);

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);
    }

    [Test]
    public void CompletedMatch_CannotBeAborted()
    {
        Activate(playerOne);

        EnterPhase(MatchPhase.Attack);

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(55);

        Assert.IsTrue(
            controller.ResolveResourceVictory(
                playerTwo,
                damage).IsMatchCompleted);

        Assert.IsFalse(controller.CanAbortMatch());

        var result =
            controller.AbortMatch();

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            result.Outcome);

        Assert.AreEqual(
            MatchStatus.Completed,
            controller.Status);

        Assert.AreSame(playerOne, controller.Winner);

        Assert.AreEqual(
            VictoryReason.DurabilityDepleted,
            controller.VictoryReason);
    }

    [Test]
    public void DisposedController_CannotAbort()
    {
        controller.Dispose();

        Assert.IsFalse(controller.CanAbortMatch());

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.AbortMatch().Outcome);
    }

    #endregion

    #region Resolution And Command Boundaries

    [Test]
    public void ResolutionInProgress_BlocksAbortion()
    {
        Activate(playerOne);

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        try
        {
            Assert.IsFalse(controller.CanAbortMatch());

            Assert.AreEqual(
                MatchCommandOutcome.ResolutionInProgress,
                controller.AbortMatch().Outcome);

            Assert.IsTrue(controller.IsActive);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }

        AssertAborted(controller.AbortMatch());
    }

    [Test]
    public void CommandInProgress_BlocksAbortion()
    {
        Activate(playerOne);

        RegisterCard(playerOne, CardZone.DrawPile);
        RegisterCard(playerOne, CardZone.DrawPile);

        MatchAbortCommandResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested = controller.AbortMatch();
        };

        Assert.IsTrue(
            controller.ResolveBeginDraw(playerOne.PlayerId).Success);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nested.Outcome);

        Assert.IsTrue(controller.IsActive);

        AssertAborted(controller.AbortMatch());
    }

    [Test]
    public void InitializationInProgress_BlocksAbortion()
    {
        CreateOfficialCatalog();

        MatchAbortCommandResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            if (nested == null)
                nested = controller.AbortMatch();
        };

        var initialization =
            controller.InitializeMatch();

        Assert.IsTrue(initialization.Success);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nested.Outcome);

        AssertAborted(controller.AbortMatch());
    }

    #endregion

    #region Pending Outcome Abortion

    [Test]
    public void PendingBeginDrawVictory_CanAbort()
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

        Assert.IsTrue(controller.CanAbortMatch());

        AssertAborted(controller.AbortMatch());

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.RetryPendingBeginDrawVictory(
                playerOne.PlayerId).Outcome);
    }

    [Test]
    public void PendingCleanupVictory_CanAbort()
    {
        Activate(playerOne);

        EnterPhase(MatchPhase.Cleanup);

        playerOne.Durability.ApplyDamage(50);

        zones.OnTransactionCommitted += changes =>
        {
            playerTwo.Dispose();
        };

        int selectedId =
            playerOne.GetCardsInZone(CardZone.Hand)[0]
                .InstanceId;

        var exchange =
            controller.ResolveCleanupExchange(
                playerOne.PlayerId,
                selectedId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            exchange.Outcome);

        Assert.IsTrue(
            controller.HasPendingCleanupExchangeVictory);

        AssertAborted(controller.AbortMatch());

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.RetryPendingCleanupExchangeVictory(
                playerOne.PlayerId).Outcome);
    }

    [Test]
    public void PendingResourceVictory_CanAbort()
    {
        Activate(playerOne);

        EnterPhase(MatchPhase.Attack);

        RegisterCard(
            playerOne,
            CardZone.Resolving,
            attackDefinition);

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(55);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            controller.ResolveResourceVictory(
                playerTwo,
                damage).Outcome);

        Assert.IsTrue(
            controller.HasPendingResourceVictory);

        AssertAborted(controller.AbortMatch());

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.RetryPendingResourceVictory(
                playerTwo.PlayerId).Outcome);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PendingNowOrNeverOutcome_CanAbort(
        bool matchingDice)
    {
        Activate(playerOne);

        EnterPhase(MatchPhase.Attack);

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

        RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        var evidence = new NowOrNeverVictoryEvidence(
            controller.Match,
            playerOne.PlayerId,
            controller.TurnNumber,
            card,
            cost,
            3,
            matchingDice ? 3 : 4);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            controller.ResolveNowOrNeverOutcome(evidence).Outcome);

        Assert.IsTrue(
            controller.HasPendingNowOrNeverResolution);

        AssertAborted(controller.AbortMatch());

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.RetryPendingNowOrNeverResolution(
                playerOne.PlayerId).Outcome);
    }

    [Test]
    public void BothPlayersDefeated_CanAbortWithoutWinner()
    {
        Activate(playerOne);

        EnterPhase(MatchPhase.Attack);

        var damage =
            playerOne.ResourceResolver.TryApplyDamage(55);

        playerTwo.ResourceResolver.TryApplyDamage(55);

        var result =
            controller.ResolveResourceVictory(
                playerOne,
                damage);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            result.Outcome);

        Assert.IsTrue(controller.HasPendingVictory);

        AssertAborted(controller.AbortMatch());

        Assert.IsNull(controller.Winner);
    }

    #endregion

    #region Disposal Integration

    [Test]
    public void DisposeWhileVictoryPending_AbortsController()
    {
        Activate(playerOne);

        EnterPhase(MatchPhase.Attack);

        RegisterCard(
            playerOne,
            CardZone.Resolving,
            attackDefinition);

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(55);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            controller.ResolveResourceVictory(
                playerTwo,
                damage).Outcome);

        Assert.IsTrue(controller.HasPendingVictory);

        controller.Dispose();

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);

        Assert.IsTrue(controller.IsDisposed);

        Assert.IsFalse(controller.HasPendingVictory);

        Assert.IsFalse(playerOne.IsDisposed);
        Assert.IsFalse(playerTwo.IsDisposed);
    }

    [Test]
    public void AbortOwnedMatch_DoesNotDisposeParticipants()
    {
        CreateOfficialCatalog();

        using var ownedController =
            MatchController.Create(settings);

        Assert.IsTrue(
            ownedController.InitializeMatch().Success);

        Assert.IsTrue(
            ownedController.AbortMatch().Success);

        Assert.AreEqual(
            MatchStatus.Aborted,
            ownedController.Status);

        Assert.IsFalse(ownedController.IsDisposed);

        Assert.IsFalse(
            ownedController.PlayerOne.IsDisposed);

        Assert.IsFalse(
            ownedController.PlayerTwo.IsDisposed);

        ownedController.Dispose();

        Assert.IsTrue(ownedController.IsDisposed);

        Assert.IsTrue(
            ownedController.PlayerOne.IsDisposed);

        Assert.IsTrue(
            ownedController.PlayerTwo.IsDisposed);

        Assert.AreEqual(
            MatchStatus.Aborted,
            ownedController.Status);
    }

    #endregion
}