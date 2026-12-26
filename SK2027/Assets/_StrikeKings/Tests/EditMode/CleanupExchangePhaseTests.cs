using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class CleanupExchangePhaseTests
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

    private void EnterAttackForCurrentTurn()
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
    }

    private void EnterCleanupForCurrentTurn(
        bool failedNowOrNever = false)
    {
        EnterAttackForCurrentTurn();

        int playerId =
            match.ActivePlayer.PlayerId;

        if (failedNowOrNever)
        {
            NowOrNeverTestAttempt.CreateSyntheticFinalized(
    phaseManager,
    ref nextInstanceId,
    nowOrNeverTestDefinitions);

            Assert.IsTrue(
                phaseManager
                    .TryCompleteAttackPhaseAfterFailedNowOrNever(
                        playerId));
        }
        else
        {
            Assert.IsTrue(
                phaseManager.TryCompleteAttackPhase(
                    playerId));
        }
    }

    private void EnterCleanup(
        int openingPlayerId = 4,
        bool failedNowOrNever = false)
    {
        ActivateMatch(openingPlayerId);

        EnterCleanupForCurrentTurn(
            failedNowOrNever);
    }

    private CardInstance GetFirstHandCard(
        PlayerState player)
    {
        return player.GetCardsInZone(
            CardZone.Hand)[0];
    }

    #region Initial State And Eligibility Tests

    [Test]
    public void InitialState_HasNoCompletedExchange()
    {
        Assert.AreEqual(
            0,
            phaseManager.LastCompletedCleanupExchangeTurnNumber);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);

        Assert.IsFalse(
            phaseManager.CanOfferCleanupExchange(4));
    }

    [Test]
    public void Eligibility_ReturnsOnlyOwnedHandCards()
    {
        EnterCleanup();

        RegisterCard(playerOne, CardZone.Hand);
        RegisterCard(playerOne, CardZone.DrawPile);
        RegisterCard(playerOne, CardZone.DiscardPile);
        RegisterCard(playerOne, CardZone.Energy);
        RegisterCard(playerTwo, CardZone.Hand);

        var eligible =
            phaseManager.GetEligibleCleanupExchangeCards(4);

        CollectionAssert.AreEquivalent(
            playerOne.GetCardsInZone(CardZone.Hand),
            eligible);

        Assert.IsTrue(
            phaseManager.CanOfferCleanupExchange(4));

        Assert.IsEmpty(
            phaseManager.GetEligibleCleanupExchangeCards(9));
    }

    [TestCase(9)]
    [TestCase(-1)]
    [TestCase(99)]
    public void Resolve_RejectsUnauthorizedParticipant(
        int playerId)
    {
        EnterCleanup();

        var selected =
            GetFirstHandCard(playerOne);

        var result =
            phaseManager.ResolveCleanupExchange(
                playerId,
                selected.InstanceId);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.InvalidContext,
            result.Outcome);

        Assert.IsFalse(result.ExchangeRecorded);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);
    }

    [Test]
    public void Resolve_RejectsIncorrectPhase()
    {
        ActivateMatch();

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                null);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.InvalidContext,
            result.Outcome);
    }

    [Test]
    public void Resolve_RequiresAttackPhaseCompletion()
    {
        ActivateMatch();
        EnterAttackForCurrentTurn();

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Cleanup));

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                null);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.InvalidContext,
            result.Outcome);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);
    }

    #endregion

    #region Successful Exchange Tests

    [TestCase(4)]
    [TestCase(9)]
    public void Resolve_ExchangesOneOwnedHandCard(
        int openingPlayerId)
    {
        EnterCleanup(openingPlayerId);

        PlayerState player =
            match.GetPlayer(openingPlayerId);

        CardInstance selected =
            GetFirstHandCard(player);

        CardInstance replacement =
            RegisterCard(
                player,
                CardZone.DrawPile);

        int handCountBefore = player.HandCount;

        var result =
            phaseManager.ResolveCleanupExchange(
                openingPlayerId,
                selected.InstanceId);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.ExchangeRecorded);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Completed,
            result.Outcome);

        Assert.AreSame(
            selected,
            result.ExchangeResult.DiscardedCard);

        Assert.AreSame(
            replacement,
            result.ExchangeResult.ReplacementCard);

        Assert.AreEqual(
            handCountBefore,
            player.HandCount);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zones.GetZone(selected.InstanceId));

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(replacement.InstanceId));

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);
    }

    [Test]
    public void Resolve_DeclineConsumesNoCardsOrResources()
    {
        EnterCleanup();

        int handBefore = playerOne.HandCount;

        int durabilityBefore =
            playerOne.Durability.CurrentDurability;

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                null);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Declined,
            result.Outcome);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.ExchangeRecorded);

        Assert.AreEqual(
            handBefore,
            playerOne.HandCount);

        Assert.AreEqual(
            durabilityBefore,
            playerOne.Durability.CurrentDurability);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);

        Assert.IsFalse(
            phaseManager.CanOfferCleanupExchange(4));
    }

    [Test]
    public void Resolve_EmptyHandCanDecline()
    {
        EnterCleanup();

        var handCards =
            playerOne.GetCardsInZone(CardZone.Hand);

        foreach (CardInstance card in handCards)
        {
            Assert.IsTrue(
                zones.TryTransferCard(
                    card.InstanceId,
                    CardZone.Hand,
                    CardZone.DiscardPile));
        }

        Assert.IsFalse(
            phaseManager.CanOfferCleanupExchange(4));

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                null);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Declined,
            result.Outcome);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);
    }

    #endregion

    #region Failed NowOrNever Tests

    [TestCase(false)]
    [TestCase(true)]
    public void Resolve_FailedNowOrNeverSkipsExchange(
        bool selectCard)
    {
        EnterCleanup(failedNowOrNever: true);

        var selected =
            GetFirstHandCard(playerOne);

        int handBefore = playerOne.HandCount;

        Assert.IsFalse(
            phaseManager.CanOfferCleanupExchange(4));

        Assert.IsEmpty(
            phaseManager.GetEligibleCleanupExchangeCards(4));

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                selectCard
                    ? selected.InstanceId
                    : (int?)null);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Skipped,
            result.Outcome);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.ExchangeRecorded);

        Assert.IsFalse(
            result.ExchangeResult.WasDiscarded);

        Assert.AreEqual(
            handBefore,
            playerOne.HandCount);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            match.CurrentPhase);
    }

    #endregion

    #region Invalid Selection Tests

    [TestCase(-1)]
    [TestCase(999)]
    public void Resolve_InvalidSelectionAllowsRetry(
        int instanceId)
    {
        EnterCleanup();

        var rejected =
            phaseManager.ResolveCleanupExchange(
                4,
                instanceId);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.InvalidCardSelection,
            rejected.Outcome);

        Assert.IsFalse(rejected.ExchangeRecorded);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);

        var selected =
            GetFirstHandCard(playerOne);

        RegisterCard(
            playerOne,
            CardZone.DrawPile);

        Assert.IsTrue(
            phaseManager.ResolveCleanupExchange(
                4,
                selected.InstanceId).Success);
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.DiscardPile)]
    [TestCase(CardZone.Energy)]
    public void Resolve_RejectsCardOutsideHand(
        CardZone zone)
    {
        EnterCleanup();

        var selected =
            RegisterCard(playerOne, zone);

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                selected.InstanceId);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.InvalidCardSelection,
            result.Outcome);

        Assert.AreEqual(
            zone,
            zones.GetZone(selected.InstanceId));

        Assert.IsFalse(result.ExchangeRecorded);
    }

    [Test]
    public void Resolve_RejectsOpponentHandCard()
    {
        EnterCleanup();

        var selected =
            RegisterCard(
                playerTwo,
                CardZone.Hand);

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                selected.InstanceId);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.InvalidCardSelection,
            result.Outcome);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(selected.InstanceId));
    }

    #endregion

    #region Duplicate Protection Tests

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void Resolve_RejectsDuplicateExchange(
        int completionType)
    {
        EnterCleanup(
            failedNowOrNever: completionType == 2);

        RegisterCard(
            playerOne,
            CardZone.DrawPile);

        var selected =
            GetFirstHandCard(playerOne);

        var first =
            phaseManager.ResolveCleanupExchange(
                4,
                completionType == 0
                    ? selected.InstanceId
                    : (int?)null);

        Assert.IsTrue(first.Success);

        int handBefore = playerOne.HandCount;

        var duplicate =
            phaseManager.ResolveCleanupExchange(
                4,
                null);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.AlreadyResolved,
            duplicate.Outcome);

        Assert.AreEqual(
            handBefore,
            playerOne.HandCount);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);
    }

    [Test]
    public void Resolve_RejectsPreviouslyRecordedExternalExchange()
    {
        EnterCleanup();

        var external =
            playerOne.CardOperations.ResolveCleanupExchange(
                1,
                null,
                false);

        Assert.IsTrue(external.WasCancelled);

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                null);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.AlreadyResolved,
            result.Outcome);

        Assert.IsTrue(result.ExchangeRecorded);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);
    }

    #endregion

    #region Deck Exhaustion Tests

    [TestCase(false)]
    [TestCase(true)]
    public void Resolve_UsesExistingDeckRefreshRules(
        bool hasEnergy)
    {
        EnterCleanup();

        if (hasEnergy)
        {
            RegisterCard(
                playerOne,
                CardZone.Energy);
        }

        int durabilityBefore =
            playerOne.Durability.CurrentDurability;

        var selected =
            GetFirstHandCard(playerOne);

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                selected.InstanceId);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            hasEnergy ? 1 : 0,
            result.ExchangeResult.EnergySpent);

        Assert.AreEqual(
            hasEnergy ? 0 : 5,
            result.ExchangeResult.DurabilityLost);

        Assert.AreEqual(
            durabilityBefore - (hasEnergy ? 0 : 5),
            playerOne.Durability.CurrentDurability);

        Assert.AreEqual(
            1,
            result.ExchangeResult.DrawnCount);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);
    }

    [Test]
    public void Resolve_StopsOnDeckExhaustionDefeat()
    {
        EnterCleanup();

        playerOne.Durability.ApplyDamage(
            playerOne.Durability.CurrentDurability - 5);

        var selected =
            GetFirstHandCard(playerOne);

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                selected.InstanceId);

        Assert.IsTrue(result.IsDefeated);
        Assert.IsTrue(result.ExchangeRecorded);
        Assert.IsFalse(result.Success);

        Assert.IsTrue(playerOne.IsDefeated);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zones.GetZone(selected.InstanceId));

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            match.CurrentPhase);

        Assert.IsFalse(match.IsResolving);
    }

    #endregion

    #region Resolution Protection Tests

    [Test]
    public void Resolve_RejectsReentrantExchange()
    {
        EnterCleanup();

        var selected =
            GetFirstHandCard(playerOne);

        RegisterCard(
            playerOne,
            CardZone.DrawPile);

        CleanupExchangePhaseResult nested = null;

        bool resolutionObserved = false;

        zones.OnTransactionCommitted += changes =>
        {
            resolutionObserved = match.IsResolving;

            nested =
                phaseManager.ResolveCleanupExchange(
                    4,
                    null);
        };

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                selected.InstanceId);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(resolutionObserved);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.InvalidContext,
            nested.Outcome);

        Assert.IsFalse(match.IsResolving);
    }

    [Test]
    public void Resolve_AllowsRetryAfterUncommittedRejection()
    {
        EnterCleanup();

        var selected =
            GetFirstHandCard(playerOne);

        RegisterCard(
            playerOne,
            CardZone.DrawPile);

        var otherCard =
            RegisterCard(
                playerTwo,
                CardZone.Hand);

        CleanupExchangePhaseResult rejected = null;

        bool attempted = false;

        zones.OnTransactionCommitted += changes =>
        {
            if (attempted)
                return;

            attempted = true;

            rejected =
                phaseManager.ResolveCleanupExchange(
                    4,
                    selected.InstanceId);
        };

        Assert.IsTrue(
            zones.TryTransferCard(
                otherCard.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        Assert.IsNotNull(rejected);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.TransactionRejected,
            rejected.Outcome);

        Assert.IsFalse(rejected.ExchangeRecorded);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(selected.InstanceId));

        Assert.IsTrue(
            phaseManager.ResolveCleanupExchange(
                4,
                selected.InstanceId).Success);
    }

    [Test]
    public void Resolve_RejectsCompletionAfterCommittedFailure()
    {
        EnterCleanup();

        var selected =
            GetFirstHandCard(playerOne);

        RegisterCard(
            playerOne,
            CardZone.DrawPile);

        zones.OnTransactionCommitted += changes =>
        {
            playerOne.Cards.Deck.Dispose();
        };

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                selected.InstanceId);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.TransactionRejected,
            result.Outcome);

        Assert.IsTrue(result.ExchangeRecorded);
        Assert.IsFalse(result.Success);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zones.GetZone(selected.InstanceId));

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);

        Assert.IsFalse(match.IsResolving);
    }

    #endregion

    #region Lifecycle Tests

    [Test]
    public void CompletedExchange_DoesNotCarryToNextTurn()
    {
        EnterCleanup();

        Assert.IsTrue(
            phaseManager.ResolveCleanupExchange(
                4,
                null).Success);

        // Mandatory cleanup enforcement is implemented
        // in the next increment.
        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));

        Assert.IsTrue(
            turnManager.TryAdvanceTurn());

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupExchangeCompleted);

        EnterCleanupForCurrentTurn();

        Assert.IsTrue(
            phaseManager.ResolveCleanupExchange(
                9,
                null).Success);

        Assert.AreEqual(
            2,
            phaseManager.LastCompletedCleanupExchangeTurnNumber);
    }

    [Test]
    public void Resolve_RejectsTerminalMatch()
    {
        EnterCleanup();

        Assert.IsTrue(
            match.TryAbortMatch());

        var result =
            phaseManager.ResolveCleanupExchange(
                4,
                null);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.InvalidContext,
            result.Outcome);
    }

    #endregion
}