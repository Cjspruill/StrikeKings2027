using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class EnergyPlacementCommandTests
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

    private void EnterEnergyPlacement(PlayerState player)
    {
        Activate(player);

        RegisterCard(player, CardZone.DrawPile);
        RegisterCard(player, CardZone.DrawPile);

        Assert.IsTrue(
            controller.ResolveBeginDraw(player.PlayerId).Success);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            controller.CurrentPhase);
    }

    private void AssertPhaseCompleted(
        PhaseCompletionCommandResult result)
    {
        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            result.PhaseBefore);

        Assert.AreEqual(
            MatchPhase.Attack,
            result.PhaseAfter);

        Assert.IsTrue(result.PhaseAdvanced);
        Assert.IsFalse(result.TurnAdvanced);

        Assert.AreEqual(
            result.TurnNumberBefore,
            result.TurnNumberAfter);

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);

        Assert.IsFalse(controller.IsExecutingCommand);
    }

    #endregion

    #region Successful Placement

    [TestCase(true)]
    [TestCase(false)]
    public void PlaceEnergy_ValidCard_CommitsTransaction(
        bool playerOneStarts)
    {
        PlayerState player =
            playerOneStarts ? playerOne : playerTwo;

        EnterEnergyPlacement(player);

        CardInstance card =
            player.GetCardsInZone(CardZone.Hand)[0];

        Assert.IsTrue(
            controller.CanPlaceEnergy(
                player.PlayerId,
                card.InstanceId));

        var result = controller.ResolveEnergyPlacement(
            player.PlayerId,
            card.InstanceId);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.PhaseResult.Success);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            CardZone.Energy,
            zones.GetZone(card.InstanceId));

        Assert.AreEqual(
            1,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(
            1,
            player.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            controller.CurrentPhase);

        Assert.IsFalse(controller.IsExecutingCommand);
    }

    [Test]
    public void PlacementAllowance_RejectsThirdCard()
    {
        EnterEnergyPlacement(playerOne);

        RegisterCard(
            playerOne,
            CardZone.Hand);

        var hand =
            playerOne.GetCardsInZone(CardZone.Hand).ToArray();

        Assert.IsTrue(
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                hand[0].InstanceId).Success);

        Assert.IsTrue(
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                hand[1].InstanceId).Success);

        var rejected =
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                hand[2].InstanceId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            rejected.Outcome);

        Assert.AreEqual(
            2,
            playerOne.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            2,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(hand[2].InstanceId));

        Assert.AreEqual(
            0,
            controller.GetEligibleEnergyCards(
                playerOne.PlayerId).Count);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            controller.CurrentPhase);
    }

    [Test]
    public void EnergyCapacity_RejectsOverflow()
    {
        EnterEnergyPlacement(playerOne);

        for (int i = 0; i < EnergySystem.MaxEnergy - 1; i++)
        {
            RegisterCard(
                playerOne,
                CardZone.Energy);
        }

        var hand =
            playerOne.GetCardsInZone(CardZone.Hand).ToArray();

        Assert.IsTrue(
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                hand[0].InstanceId).Success);

        Assert.IsFalse(
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                hand[1].InstanceId).Success);

        Assert.AreEqual(
            EnergySystem.MaxEnergy,
            playerOne.Energy.AvailableEnergy);
    }

    [Test]
    public void FullEnergy_CanStillCompletePhase()
    {
        EnterEnergyPlacement(playerOne);

        for (int i = 0; i < EnergySystem.MaxEnergy; i++)
        {
            RegisterCard(
                playerOne,
                CardZone.Energy);
        }

        Assert.AreEqual(
            0,
            controller.GetEligibleEnergyCards(
                playerOne.PlayerId).Count);

        Assert.IsTrue(
            controller.CanCompleteEnergyPhase(
                playerOne.PlayerId));

        AssertPhaseCompleted(
            controller.CompleteEnergyPhase(playerOne.PlayerId));
    }

    #endregion

    #region Selection Validation

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void InvalidCardSelection_IsRejected(int scenario)
    {
        EnterEnergyPlacement(playerOne);

        int selectedId;

        switch (scenario)
        {
            case 0:
                selectedId = 9999;
                break;

            case 1:
                selectedId = RegisterCard(
                    playerOne,
                    CardZone.Hand,
                    attackDefinition).InstanceId;
                break;

            case 2:
                selectedId = RegisterCard(
                    playerTwo,
                    CardZone.Hand).InstanceId;
                break;

            case 3:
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

        int energyBefore =
            playerOne.Energy.AvailableEnergy;

        Assert.IsFalse(
            controller.CanPlaceEnergy(
                playerOne.PlayerId,
                selectedId));

        var result =
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                selectedId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.AreEqual(
            energyBefore,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            0,
            playerOne.Energy.EnergyPlacedThisTurn);
    }

    [Test]
    public void EligibleCards_ContainsOnlyLegalHandEnergy()
    {
        EnterEnergyPlacement(playerOne);

        RegisterCard(
            playerOne,
            CardZone.Hand,
            attackDefinition);

        RegisterCard(
            playerTwo,
            CardZone.Hand);

        RegisterCard(
            playerOne,
            CardZone.DrawPile);

        var eligible =
            controller.GetEligibleEnergyCards(
                playerOne.PlayerId);

        Assert.AreEqual(2, eligible.Count);

        foreach (CardInstance card in eligible)
        {
            Assert.AreEqual(
                CardType.Energy,
                card.CardType);

            Assert.AreEqual(
                playerOne.PlayerId,
                card.OwnerId);

            Assert.AreEqual(
                CardZone.Hand,
                zones.GetZone(card.InstanceId));
        }
    }

    #endregion

    #region Phase Completion

    [Test]
    public void CompletePhase_WithoutPlacement_IsAllowed()
    {
        EnterEnergyPlacement(playerOne);

        var result =
            controller.CompleteEnergyPhase(playerOne.PlayerId);

        AssertPhaseCompleted(result);

        Assert.AreEqual(
            0,
            playerOne.Energy.AvailableEnergy);
    }

    [Test]
    public void CompletePhase_AfterPlacements_PreservesEnergy()
    {
        EnterEnergyPlacement(playerOne);

        var hand =
            playerOne.GetCardsInZone(CardZone.Hand).ToArray();

        foreach (CardInstance card in hand)
        {
            Assert.IsTrue(
                controller.ResolveEnergyPlacement(
                    playerOne.PlayerId,
                    card.InstanceId).Success);
        }

        var completion =
            controller.CompleteEnergyPhase(playerOne.PlayerId);

        AssertPhaseCompleted(completion);

        Assert.AreEqual(
            2,
            playerOne.Energy.AvailableEnergy);
    }

    [Test]
    public void CompletePhase_DuplicateCommand_IsRejected()
    {
        EnterEnergyPlacement(playerOne);

        Assert.IsTrue(
            controller.CompleteEnergyPhase(playerOne.PlayerId).Success);

        var duplicate =
            controller.CompleteEnergyPhase(playerOne.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            duplicate.Outcome);

        Assert.IsFalse(duplicate.PhaseAdvanced);

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);
    }

    [Test]
    public void CanCompletePhase_ReflectsCurrentPhase()
    {
        Activate(playerOne);

        Assert.IsFalse(
            controller.CanCompleteEnergyPhase(playerOne.PlayerId));

        RegisterCard(playerOne, CardZone.DrawPile);
        RegisterCard(playerOne, CardZone.DrawPile);

        Assert.IsTrue(
            controller.ResolveBeginDraw(playerOne.PlayerId).Success);

        Assert.IsTrue(
            controller.CanCompleteEnergyPhase(playerOne.PlayerId));

        Assert.IsTrue(
            controller.CompleteEnergyPhase(playerOne.PlayerId).Success);

        Assert.IsFalse(
            controller.CanCompleteEnergyPhase(playerOne.PlayerId));
    }

    #endregion

    #region Context Validation

    [Test]
    public void WrongPlayer_CannotPlaceOrCompleteEnergyPhase()
    {
        EnterEnergyPlacement(playerOne);

        CardInstance card =
            RegisterCard(playerTwo, CardZone.Hand);

        Assert.AreEqual(
            0,
            controller.GetEligibleEnergyCards(
                playerTwo.PlayerId).Count);

        Assert.IsFalse(
            controller.CanPlaceEnergy(
                playerTwo.PlayerId,
                card.InstanceId));

        Assert.IsFalse(
            controller.CanCompleteEnergyPhase(playerTwo.PlayerId));

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            controller.ResolveEnergyPlacement(
                playerTwo.PlayerId,
                card.InstanceId).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            controller.CompleteEnergyPhase(
                playerTwo.PlayerId).Outcome);
    }

    [Test]
    public void BeforeBeginDraw_EnergyCommandsAreRejected()
    {
        Activate(playerOne);

        CardInstance card =
            RegisterCard(playerOne, CardZone.Hand);

        Assert.IsFalse(
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                card.InstanceId).Success);

        Assert.IsFalse(
            controller.CompleteEnergyPhase(
                playerOne.PlayerId).Success);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);
    }

    [Test]
    public void UnstartedMatch_EnergyCommandsAreRejected()
    {
        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                1).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.CompleteEnergyPhase(
                playerOne.PlayerId).Outcome);
    }

    [Test]
    public void DisposedController_EnergyCommandsAreRejected()
    {
        controller.Dispose();

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                1).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.CompleteEnergyPhase(
                playerOne.PlayerId).Outcome);
    }

    [Test]
    public void ResolutionLock_BlocksEnergyCommands()
    {
        EnterEnergyPlacement(playerOne);

        Assert.IsTrue(
            controller.Match.TryBeginResolution());

        try
        {
            Assert.AreEqual(
                0,
                controller.GetEligibleEnergyCards(
                    playerOne.PlayerId).Count);

            Assert.IsFalse(
                controller.CanCompleteEnergyPhase(
                    playerOne.PlayerId));

            Assert.AreEqual(
                MatchCommandOutcome.ResolutionInProgress,
                controller.ResolveEnergyPlacement(
                    playerOne.PlayerId,
                    1).Outcome);

            Assert.AreEqual(
                MatchCommandOutcome.ResolutionInProgress,
                controller.CompleteEnergyPhase(
                    playerOne.PlayerId).Outcome);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }
    }

    [Test]
    public void ReentrantCommands_AreRejectedDuringPlacement()
    {
        EnterEnergyPlacement(playerOne);

        var hand =
            playerOne.GetCardsInZone(CardZone.Hand).ToArray();

        EnergyPlacementCommandResult nestedPlacement = null;

        PhaseCompletionCommandResult nestedCompletion = null;

        zones.OnTransactionCommitted += changes =>
        {
            nestedPlacement =
                controller.ResolveEnergyPlacement(
                    playerOne.PlayerId,
                    hand[1].InstanceId);

            nestedCompletion =
                controller.CompleteEnergyPhase(
                    playerOne.PlayerId);
        };

        var result =
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                hand[0].InstanceId);

        Assert.IsTrue(result.Success);

        Assert.IsNotNull(nestedPlacement);
        Assert.IsNotNull(nestedCompletion);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nestedPlacement.Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.CommandInProgress,
            nestedCompletion.Outcome);

        Assert.AreEqual(
            1,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            controller.CurrentPhase);

        Assert.IsFalse(controller.IsExecutingCommand);
    }

    #endregion

    #region Victory Boundaries

    [Test]
    public void PendingVictory_BlocksEnergyCommands()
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
            0,
            controller.GetEligibleEnergyCards(
                playerOne.PlayerId).Count);

        Assert.IsFalse(
            controller.CanCompleteEnergyPhase(
                playerOne.PlayerId));

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                1).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.CompleteEnergyPhase(
                playerOne.PlayerId).Outcome);
    }

    [Test]
    public void CompletedMatch_BlocksEnergyCommands()
    {
        Activate(playerOne);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        playerOne.Durability.ApplyDamage(50);

        var draw =
            controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.IsTrue(draw.IsMatchCompleted);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.ResolveEnergyPlacement(
                playerOne.PlayerId,
                1).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.CompleteEnergyPhase(
                playerOne.PlayerId).Outcome);

        Assert.AreSame(
            playerTwo,
            controller.Winner);
    }

    #endregion
}