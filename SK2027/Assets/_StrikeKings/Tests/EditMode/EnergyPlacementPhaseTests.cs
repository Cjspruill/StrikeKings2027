using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EnergyPlacementPhaseTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;

    private EnergyCardData energyDefinition;
    private AttackCardData attackDefinition;

    private CardZoneManager zones;

    private PlayerState playerOne;
    private PlayerState playerTwo;

    private MatchState match;
    private TurnManager turnManager;
    private PhaseManager phaseManager;

    private int nextInstanceId;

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

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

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
        UnityEngine.Object.DestroyImmediate(attackDefinition);
    }

    private CardInstance RegisterCard(
        PlayerState player,
        CardZone zone,
        CardData definition = null)
    {
        var card = new CardInstance(
            nextInstanceId++,
            player.PlayerId,
            definition ?? energyDefinition);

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

    private void EnterEnergyPhase(
        int openingPlayerId = 4)
    {
        ActivateMatch(openingPlayerId);

        PlayerState player =
            match.GetPlayer(openingPlayerId);

        RegisterCard(
            player,
            CardZone.DrawPile,
            attackDefinition);

        RegisterCard(
            player,
            CardZone.DrawPile,
            attackDefinition);

        Assert.IsTrue(
            phaseManager.ResolveBeginDraw(
                openingPlayerId).Success);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            match.CurrentPhase);
    }

    #region Eligibility Tests

    [Test]
    public void GetEligibleEnergyCards_FiltersOwnedHandEnergy()
    {
        EnterEnergyPhase();

        var first = RegisterCard(
            playerOne,
            CardZone.Hand);

        var second = RegisterCard(
            playerOne,
            CardZone.Hand);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        RegisterCard(
            playerTwo,
            CardZone.Hand);

        var eligible =
            phaseManager.GetEligibleEnergyCards(4);

        CollectionAssert.AreEquivalent(
            new[] { first, second },
            eligible);

        Assert.AreEqual(
            0,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            0,
            playerOne.Energy.EnergyPlacedThisTurn);

        Assert.IsEmpty(
            phaseManager.GetEligibleEnergyCards(9));
    }

    [TestCase(9)]
    [TestCase(-1)]
    [TestCase(99)]
    public void Placement_RejectsUnauthorizedParticipant(
        int playerId)
    {
        EnterEnergyPhase();

        var card = RegisterCard(
            playerOne,
            CardZone.Hand);

        Assert.IsFalse(
            phaseManager.CanPlaceEnergy(
                playerId,
                card.InstanceId));

        var result =
            phaseManager.ResolveEnergyPlacement(
                playerId,
                card.InstanceId);

        Assert.AreEqual(
            EnergyPlacementPhaseOutcome.InvalidContext,
            result.Outcome);

        Assert.AreEqual(
            0,
            playerOne.Energy.AvailableEnergy);
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.DiscardPile)]
    [TestCase(CardZone.Energy)]
    public void CanPlaceEnergy_RejectsIncorrectZone(
        CardZone zone)
    {
        EnterEnergyPhase();

        var card = RegisterCard(
            playerOne,
            zone);

        Assert.IsFalse(
            phaseManager.CanPlaceEnergy(
                4,
                card.InstanceId));
    }

    [Test]
    public void CanPlaceEnergy_RejectsOpponentCard()
    {
        EnterEnergyPhase();

        var card = RegisterCard(
            playerTwo,
            CardZone.Hand);

        Assert.IsFalse(
            phaseManager.CanPlaceEnergy(
                4,
                card.InstanceId));
    }

    [Test]
    public void CanPlaceEnergy_RejectsAttackCard()
    {
        EnterEnergyPhase();

        var card = RegisterCard(
            playerOne,
            CardZone.Hand,
            attackDefinition);

        Assert.IsFalse(
            phaseManager.CanPlaceEnergy(
                4,
                card.InstanceId));
    }

    [TestCase(-1)]
    [TestCase(999)]
    public void CanPlaceEnergy_RejectsUnknownCard(
        int instanceId)
    {
        EnterEnergyPhase();

        Assert.IsFalse(
            phaseManager.CanPlaceEnergy(
                4,
                instanceId));
    }

    [Test]
    public void Placement_RejectsIncorrectPhase()
    {
        ActivateMatch();

        var card = RegisterCard(
            playerOne,
            CardZone.Hand);

        Assert.IsFalse(
            phaseManager.CanPlaceEnergy(
                4,
                card.InstanceId));

        Assert.IsFalse(
            phaseManager.TryCompleteEnergyPhase(4));

        var result =
            phaseManager.ResolveEnergyPlacement(
                4,
                card.InstanceId);

        Assert.AreEqual(
            EnergyPlacementPhaseOutcome.InvalidContext,
            result.Outcome);
    }

    #endregion

    #region Placement Resolution Tests

    [TestCase(4)]
    [TestCase(9)]
    public void Resolve_PlacesEnergyForActiveParticipant(
        int openingPlayerId)
    {
        EnterEnergyPhase(openingPlayerId);

        PlayerState player =
            match.GetPlayer(openingPlayerId);

        var card = RegisterCard(
            player,
            CardZone.Hand);

        int previousHandCount =
            player.HandCount;

        var result =
            phaseManager.ResolveEnergyPlacement(
                openingPlayerId,
                card.InstanceId);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.TransactionCommitted);

        Assert.IsTrue(
            result.TransactionResult.HasValue);

        Assert.AreEqual(
            1,
            result.TransactionResult.Value.EnergyGained);

        Assert.AreEqual(
            previousHandCount - 1,
            player.HandCount);

        Assert.AreEqual(
            1,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(
            1,
            player.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            CardZone.Energy,
            GetZone(card.InstanceId));

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);
    }

    [Test]
    public void Resolve_RejectsDuplicatePlacement()
    {
        EnterEnergyPhase();

        var card = RegisterCard(
            playerOne,
            CardZone.Hand);

        Assert.IsTrue(
            phaseManager.ResolveEnergyPlacement(
                4,
                card.InstanceId).Success);

        var duplicate =
            phaseManager.ResolveEnergyPlacement(
                4,
                card.InstanceId);

        Assert.AreEqual(
            EnergyPlacementPhaseOutcome.CardNotEligible,
            duplicate.Outcome);

        Assert.AreEqual(
            1,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            1,
            playerOne.Energy.EnergyPlacedThisTurn);
    }

    [Test]
    public void Resolve_EnforcesBasePlacementAllowance()
    {
        EnterEnergyPhase();

        for (int i = 0; i < 3; i++)
        {
            var card = RegisterCard(
                playerOne,
                CardZone.Hand);

            var result =
                phaseManager.ResolveEnergyPlacement(
                    4,
                    card.InstanceId);

            Assert.AreEqual(
                i < 2,
                result.Success);
        }

        Assert.AreEqual(
            2,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            2,
            playerOne.Energy.EnergyPlacedThisTurn);

        Assert.IsEmpty(
            phaseManager.GetEligibleEnergyCards(4));
    }

    [TestCase(5)]
    [TestCase(6)]
    public void Resolve_EnforcesEnergyCapacity(
        int startingEnergy)
    {
        EnterEnergyPhase();

        for (int i = 0; i < startingEnergy; i++)
        {
            RegisterCard(
                playerOne,
                CardZone.Energy);
        }

        var card = RegisterCard(
            playerOne,
            CardZone.Hand);

        var result =
            phaseManager.ResolveEnergyPlacement(
                4,
                card.InstanceId);

        Assert.AreEqual(
            startingEnergy < 6,
            result.Success);

        Assert.AreEqual(
            6,
            playerOne.Energy.AvailableEnergy);

        Assert.IsFalse(
            phaseManager.CanPlaceEnergy(
                4,
                card.InstanceId));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(3)]
    public void Resolve_RespectsModifiedPlacementAllowance(
        int allowance)
    {
        EnterEnergyPhase();

        playerOne.Energy.SetPlacementAllowance(
            allowance);

        for (int i = 0; i < 4; i++)
        {
            var card = RegisterCard(
                playerOne,
                CardZone.Hand);

            var result =
                phaseManager.ResolveEnergyPlacement(
                    4,
                    card.InstanceId);

            Assert.AreEqual(
                i < allowance,
                result.Success);
        }

        Assert.AreEqual(
            allowance,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            allowance,
            playerOne.Energy.EnergyPlacedThisTurn);
    }

    #endregion

    #region Phase Completion Tests

    [Test]
    public void CompleteEnergyPhase_AllowsSkippingPlacement()
    {
        EnterEnergyPhase();

        RegisterCard(
            playerOne,
            CardZone.Hand);

        Assert.IsNotEmpty(
            phaseManager.GetEligibleEnergyCards(4));

        Assert.IsTrue(
            phaseManager.TryCompleteEnergyPhase(4));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);

        Assert.AreEqual(
            0,
            playerOne.Energy.AvailableEnergy);

        Assert.IsFalse(
            phaseManager.TryCompleteEnergyPhase(4));
    }

    [Test]
    public void CompleteEnergyPhase_PreservesPlacedEnergy()
    {
        EnterEnergyPhase();

        var card = RegisterCard(
            playerOne,
            CardZone.Hand);

        Assert.IsTrue(
            phaseManager.ResolveEnergyPlacement(
                4,
                card.InstanceId).Success);

        Assert.IsTrue(
            phaseManager.TryCompleteEnergyPhase(4));

        Assert.AreEqual(
            1,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);
    }

    [TestCase(9)]
    [TestCase(-1)]
    [TestCase(99)]
    public void CompleteEnergyPhase_RejectsUnauthorizedParticipant(
        int playerId)
    {
        EnterEnergyPhase();

        Assert.IsFalse(
            phaseManager.TryCompleteEnergyPhase(
                playerId));

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            match.CurrentPhase);
    }

    [Test]
    public void EnergyPhase_RequiresResolvedTurnDraw()
    {
        ActivateMatch();

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        var card = RegisterCard(
            playerOne,
            CardZone.Hand);

        Assert.IsFalse(
            phaseManager.CanPlaceEnergy(
                4,
                card.InstanceId));

        Assert.IsEmpty(
            phaseManager.GetEligibleEnergyCards(4));

        Assert.IsFalse(
            phaseManager.TryCompleteEnergyPhase(4));

        var result =
            phaseManager.ResolveEnergyPlacement(
                4,
                card.InstanceId);

        Assert.AreEqual(
            EnergyPlacementPhaseOutcome.InvalidContext,
            result.Outcome);
    }

    #endregion

    #region Resolution Protection Tests

    [Test]
    public void Resolve_BlocksReentrantPlacementAndPhaseCompletion()
    {
        EnterEnergyPhase();

        var first = RegisterCard(
            playerOne,
            CardZone.Hand);

        var second = RegisterCard(
            playerOne,
            CardZone.Hand);

        EnergyPlacementPhaseResult nestedResult = null;

        bool phaseCompleted = false;
        bool resolutionObserved = false;

        zones.OnTransactionCommitted += changes =>
        {
            resolutionObserved = match.IsResolving;

            nestedResult =
                phaseManager.ResolveEnergyPlacement(
                    4,
                    second.InstanceId);

            phaseCompleted =
                phaseManager.TryCompleteEnergyPhase(4);
        };

        var result =
            phaseManager.ResolveEnergyPlacement(
                4,
                first.InstanceId);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(resolutionObserved);

        Assert.IsNotNull(nestedResult);

        Assert.AreEqual(
            EnergyPlacementPhaseOutcome.InvalidContext,
            nestedResult.Outcome);

        Assert.IsFalse(phaseCompleted);

        Assert.AreEqual(
            1,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);
    }

    [Test]
    public void Resolve_AllowsRetryAfterRejectedTransaction()
    {
        EnterEnergyPhase();

        var energyCard = RegisterCard(
            playerOne,
            CardZone.Hand);

        var otherCard = RegisterCard(
            playerTwo,
            CardZone.Hand);

        EnergyPlacementPhaseResult rejection = null;

        bool attempted = false;

        zones.OnTransactionCommitted += changes =>
        {
            if (attempted)
                return;

            attempted = true;

            rejection =
                phaseManager.ResolveEnergyPlacement(
                    4,
                    energyCard.InstanceId);
        };

        Assert.IsTrue(
            zones.TryTransferCard(
                otherCard.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        Assert.IsNotNull(rejection);

        Assert.AreEqual(
            EnergyPlacementPhaseOutcome.TransactionRejected,
            rejection.Outcome);

        Assert.IsFalse(
            rejection.TransactionCommitted);

        Assert.AreEqual(
            0,
            playerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            CardZone.Hand,
            GetZone(energyCard.InstanceId));

        Assert.IsFalse(match.IsResolving);

        var retry =
            phaseManager.ResolveEnergyPlacement(
                4,
                energyCard.InstanceId);

        Assert.IsTrue(retry.Success);

        Assert.AreEqual(
            1,
            playerOne.Energy.AvailableEnergy);
    }

    #endregion

    private CardZone GetZone(int instanceId)
    {
        Assert.IsTrue(
            zones.TryGetZone(
                instanceId,
                out CardZone zone));

        return zone;
    }
}