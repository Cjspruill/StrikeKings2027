using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class BeginDrawPhaseTests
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
    }

    private void ActivateMatch(int openingPlayerId = 4)
    {
        Assert.IsTrue(
            match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayerId));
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

    private void RegisterCards(
        PlayerState player,
        CardZone zone,
        int count)
    {
        for (int i = 0; i < count; i++)
        {
            RegisterCard(player, zone);
        }
    }

    #region Context Validation Tests

    [Test]
    public void Resolve_RejectsInactiveMatch()
    {
        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.InvalidContext,
            result.Outcome);

        Assert.IsFalse(result.Success);

        Assert.IsTrue(
            match.TryBeginInitialization());

        result = phaseManager.ResolveBeginDraw(4);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.InvalidContext,
            result.Outcome);
    }

    [TestCase(9)]
    [TestCase(-1)]
    [TestCase(99)]
    public void Resolve_RejectsUnauthorizedParticipant(
        int playerId)
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            5);

        var result =
            phaseManager.ResolveBeginDraw(playerId);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.InvalidContext,
            result.Outcome);

        Assert.AreEqual(5, playerOne.DeckCount);
        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);
    }

    [Test]
    public void Resolve_RejectsIncorrectPhase()
    {
        ActivateMatch();

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void Resolve_RejectsActiveResolution()
    {
        ActivateMatch();

        Assert.IsTrue(
            match.TryBeginResolution());

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.InvalidContext,
            result.Outcome);

        Assert.IsTrue(match.IsResolving);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Resolve_RejectsTerminalMatch(
        bool completed)
    {
        ActivateMatch();

        if (completed)
        {
            Assert.IsTrue(
                match.TryAdvancePhase(
                    MatchPhase.EnergyPlacement));

            Assert.IsTrue(
                match.TryAdvancePhase(
                    MatchPhase.Attack));

            Assert.IsTrue(
                match.TryCompleteMatch(
                    4,
                    VictoryReason.NowOrNever));
        }
        else
        {
            Assert.IsTrue(
                match.TryAbortMatch());
        }

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.InvalidContext,
            result.Outcome);
    }

    #endregion

    #region Standard Draw Tests

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void Resolve_InitializesTurnAndDrawsForActivePlayer(
        int openingPlayerId,
        int opposingPlayerId)
    {
        ActivateMatch(openingPlayerId);

        PlayerState activePlayer =
            match.GetPlayer(openingPlayerId);

        PlayerState opposingPlayer =
            match.GetPlayer(opposingPlayerId);

        RegisterCards(
            activePlayer,
            CardZone.DrawPile,
            5);

        var result =
            phaseManager.ResolveBeginDraw(
                openingPlayerId);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.DrawRecorded);
        Assert.IsTrue(result.PhaseAdvanced);

        Assert.AreEqual(
            2,
            result.DrawResult.DrawnCount);

        Assert.AreEqual(2, activePlayer.HandCount);
        Assert.AreEqual(3, activePlayer.DeckCount);
        Assert.AreEqual(0, opposingPlayer.HandCount);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            match.CurrentPhase);

        Assert.IsTrue(
            turnManager.IsCurrentTurnInitialized);

        Assert.IsFalse(match.IsResolving);
    }

    [Test]
    public void Resolve_BonesDrawsThreeCards()
    {
        var serialized =
            new SerializedObject(fighterOne);

        serialized.FindProperty("abilityType").intValue =
            (int)FighterAbilityType.AdditionalTurnDraw;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            5);

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            3,
            result.DrawResult.DrawnCount);

        Assert.IsTrue(
            result.DrawResult.AdditionalDrawResolved);

        Assert.AreEqual(
            1,
            playerOne.Fighter.TurnAbilityUses);
    }

    [Test]
    public void Resolve_DoesNotRepeatTurnInitialization()
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            5);

        Assert.IsTrue(
            turnManager.TryInitializeCurrentTurn());

        playerOne.Fighter.RecordAbilityUse();

        playerOne.Energy.SetPlacementAllowance(1);

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            1,
            playerOne.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            1,
            playerOne.Energy.PlacementAllowance);
    }

    [Test]
    public void Resolve_RejectsDuplicatePhaseResolution()
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            5);

        Assert.IsTrue(
            phaseManager.ResolveBeginDraw(4).Success);

        var duplicate =
            phaseManager.ResolveBeginDraw(4);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.InvalidContext,
            duplicate.Outcome);

        Assert.AreEqual(2, playerOne.HandCount);
        Assert.AreEqual(3, playerOne.DeckCount);
    }

    [TestCase(1)]
    [TestCase(2)]
    public void Resolve_RejectsPreviouslyRecordedDraw(
        int resolvedTurn)
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            5);

        Assert.IsTrue(
            playerOne.CardOperations
                .ResolveTurnDraw(resolvedTurn)
                .Success);

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.DrawAlreadyResolved,
            result.Outcome);

        Assert.AreEqual(2, playerOne.HandCount);

        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);
    }

    #endregion

    #region Deck Exhaustion Tests

    [TestCase(0)]
    [TestCase(1)]
    public void Resolve_AdvancesWhenCardsAreUnavailable(
        int availableCards)
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            availableCards);

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.DrawRecorded);

        Assert.AreEqual(
            PlayerCardOperationOutcome.CardsUnavailable,
            result.DrawResult.Outcome);

        Assert.AreEqual(
            availableCards,
            result.DrawResult.DrawnCount);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);
    }

    [Test]
    public void Resolve_UsesExistingDeckRefreshRules()
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            1);

        RegisterCards(
            playerOne,
            CardZone.DiscardPile,
            2);

        int durabilityBefore =
            playerOne.Durability.CurrentDurability;

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            2,
            result.DrawResult.DrawnCount);

        Assert.AreEqual(
            5,
            result.DrawResult.DurabilityLost);

        Assert.AreEqual(
            durabilityBefore - 5,
            playerOne.Durability.CurrentDurability);

        Assert.AreEqual(1, playerOne.DeckCount);
        Assert.AreEqual(0, playerOne.DiscardCount);
    }

    [Test]
    public void Resolve_AcceptsPartialDrawAfterRefresh()
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DiscardPile,
            1);

        int durabilityBefore =
            playerOne.Durability.CurrentDurability;

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            PlayerCardOperationOutcome.CardsUnavailable,
            result.DrawResult.Outcome);

        Assert.AreEqual(
            1,
            result.DrawResult.DrawnCount);

        Assert.AreEqual(
            durabilityBefore - 5,
            playerOne.Durability.CurrentDurability);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            match.CurrentPhase);
    }

    [Test]
    public void Resolve_StopsOnDeckExhaustionDefeat()
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DiscardPile,
            2);

        playerOne.Durability.ApplyDamage(
            playerOne.Durability.CurrentDurability - 5);

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.IsFalse(result.Success);
        Assert.IsTrue(result.IsDefeated);
        Assert.IsTrue(result.DrawRecorded);

        Assert.IsTrue(playerOne.IsDefeated);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.PlayerDefeated,
            result.Outcome);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);

        // Match-level victory remains the responsibility
        // of the upcoming VictoryResolver.
        Assert.AreEqual(
            MatchStatus.Active,
            match.Status);

        Assert.IsNull(match.Winner);
    }

    #endregion

    #region Resolution Protection Tests

    [Test]
    public void Resolve_RejectsReentrantDraw()
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            5);

        BeginDrawPhaseResult nestedResult = null;
        bool resolutionObserved = false;

        zones.OnTransactionCommitted += changes =>
        {
            resolutionObserved = match.IsResolving;

            nestedResult =
                phaseManager.ResolveBeginDraw(4);
        };

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(resolutionObserved);
        Assert.IsNotNull(nestedResult);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.InvalidContext,
            nestedResult.Outcome);

        Assert.AreEqual(2, playerOne.HandCount);
        Assert.IsFalse(match.IsResolving);
    }

    [Test]
    public void Resolve_AllowsRetryAfterUncommittedRejection()
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            5);

        CardInstance otherCard =
            RegisterCard(
                playerTwo,
                CardZone.Hand);

        BeginDrawPhaseResult rejectedResult = null;

        bool attempted = false;

        zones.OnTransactionCommitted += changes =>
        {
            if (attempted)
                return;

            attempted = true;

            rejectedResult =
                phaseManager.ResolveBeginDraw(4);
        };

        Assert.IsTrue(
            zones.TryTransferCard(
                otherCard.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        Assert.IsNotNull(rejectedResult);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.DrawRejected,
            rejectedResult.Outcome);

        Assert.IsFalse(rejectedResult.DrawRecorded);

        Assert.AreEqual(0, playerOne.HandCount);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);

        var retry =
            phaseManager.ResolveBeginDraw(4);

        Assert.IsTrue(retry.Success);
        Assert.AreEqual(2, playerOne.HandCount);
    }

    [Test]
    public void Resolve_RecordsCommittedPartialRejection()
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            1);

        RegisterCards(
            playerOne,
            CardZone.DiscardPile,
            2);

        zones.OnTransactionCommitted += changes =>
        {
            playerOne.Cards.Deck.Dispose();
        };

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.DrawRejected,
            result.Outcome);

        Assert.IsTrue(result.DrawRecorded);

        Assert.AreEqual(
            1,
            result.DrawResult.DrawnCount);

        Assert.AreEqual(1, playerOne.HandCount);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);

        Assert.IsFalse(
            phaseManager.ResolveBeginDraw(4).Success);

        Assert.AreEqual(1, playerOne.HandCount);
    }

    [Test]
    public void Resolve_PreservesDrawWhenPhaseTransitionFails()
    {
        ActivateMatch();

        RegisterCards(
            playerOne,
            CardZone.DrawPile,
            5);

        zones.OnTransactionCommitted += changes =>
        {
            playerTwo.Dispose();
        };

        var result =
            phaseManager.ResolveBeginDraw(4);

        Assert.AreEqual(
            BeginDrawPhaseOutcome.PhaseTransitionRejected,
            result.Outcome);

        Assert.IsTrue(result.DrawRecorded);

        Assert.AreEqual(
            2,
            result.DrawResult.DrawnCount);

        Assert.AreEqual(2, playerOne.HandCount);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);
    }

    #endregion
}