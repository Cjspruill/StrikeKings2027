using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EndPhaseTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private AttackCardData attackDefinition;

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
        UnityEngine.Object.DestroyImmediate(attackDefinition);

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
            attackDefinition);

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

    private void ResolveCurrentTurnDraw()
    {
        PlayerState player = match.ActivePlayer;

        RegisterCard(player, CardZone.DrawPile);
        RegisterCard(player, CardZone.DrawPile);

        Assert.IsTrue(
            phaseManager.ResolveBeginDraw(
                player.PlayerId).Success);
    }

    private void EnterAttackForCurrentTurn()
    {
        ResolveCurrentTurnDraw();

        Assert.IsTrue(
            phaseManager.TryCompleteEnergyPhase(
                match.ActivePlayer.PlayerId));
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

    private void CompleteCurrentCleanup()
    {
        PlayerState player = match.ActivePlayer;

        Assert.IsTrue(
            phaseManager.ResolveCleanupExchange(
                player.PlayerId,
                null).Success);

        int? required =
            phaseManager.GetRequiredCleanupDiscardCount(
                player.PlayerId);

        Assert.IsTrue(required.HasValue);

        var selection = new List<int>();

        var hand =
            player.GetCardsInZone(CardZone.Hand);

        for (int i = 0; i < required.Value; i++)
        {
            selection.Add(hand[i].InstanceId);
        }

        Assert.IsTrue(
            phaseManager.ResolveMandatoryCleanup(
                player.PlayerId,
                selection).Success);
    }

    private void EnterEndPhase(
        int openingPlayerId = 4)
    {
        ActivateMatch(openingPlayerId);

        EnterCleanupForCurrentTurn();

        CompleteCurrentCleanup();

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);
    }

    #region Context Validation Tests

    [Test]
    public void CompleteEndPhase_RejectsInactiveMatch()
    {
        Assert.IsFalse(
            phaseManager.CanCompleteEndPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(4));

        Assert.IsTrue(
            match.TryBeginInitialization());

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(4));
    }

    [TestCase(MatchPhase.BeginDraw)]
    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Attack)]
    [TestCase(MatchPhase.Cleanup)]
    public void CompleteEndPhase_RejectsIncorrectPhase(
        MatchPhase phase)
    {
        ActivateMatch();

        if (phase != MatchPhase.BeginDraw)
        {
            ResolveCurrentTurnDraw();

            if (phase != MatchPhase.EnergyPlacement)
            {
                Assert.IsTrue(
                    phaseManager.TryCompleteEnergyPhase(4));

                if (phase == MatchPhase.Cleanup)
                {
                    Assert.IsTrue(
                        phaseManager.TryCompleteAttackPhase(4));
                }
            }
        }

        Assert.AreEqual(
            phase,
            match.CurrentPhase);

        Assert.IsFalse(
            phaseManager.CanCompleteEndPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(4));

        Assert.AreEqual(1, match.TurnNumber);
    }

    [TestCase(9)]
    [TestCase(-1)]
    [TestCase(99)]
    public void CompleteEndPhase_RejectsUnauthorizedParticipant(
        int playerId)
    {
        EnterEndPhase();

        Assert.IsFalse(
            phaseManager.CanCompleteEndPhase(
                playerId));

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(
                playerId));

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreSame(playerOne, match.ActivePlayer);
    }

    [Test]
    public void CanCompleteEndPhase_DoesNotMutateState()
    {
        EnterEndPhase();

        Assert.IsTrue(
            phaseManager.CanCompleteEndPhase(4));

        Assert.IsTrue(
            phaseManager.CanCompleteEndPhase(4));

        Assert.AreEqual(1, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);

        Assert.AreSame(playerOne, match.ActivePlayer);
    }

    #endregion

    #region Cleanup Prerequisite Tests

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void CompleteEndPhase_RejectsIncompleteCleanup(
        int completedStage)
    {
        ActivateMatch();
        EnterCleanupForCurrentTurn();

        if (completedStage >= 1)
        {
            Assert.IsTrue(
                phaseManager.ResolveCleanupExchange(
                    4,
                    null).Success);
        }

        if (completedStage == 2)
        {
            // Simulate an unauthorized lower-level
            // cleanup operation.
            Assert.IsTrue(
                playerOne.CardOperations
                    .ResolveMandatoryCleanup(
                        1,
                        Array.Empty<int>()).Success);
        }

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupCompleted);

        Assert.IsFalse(
            phaseManager.CanCompleteEndPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(4));

        Assert.AreEqual(1, match.TurnNumber);
    }

    [Test]
    public void CompleteEndPhase_RejectsNewHandOverage()
    {
        EnterEndPhase();

        while (playerOne.HandCount <= playerOne.HandLimit)
        {
            RegisterCard(
                playerOne,
                CardZone.Hand);
        }

        Assert.IsTrue(
            playerOne.RequiresHandCleanup);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupCompleted);

        Assert.IsFalse(
            phaseManager.CanCompleteEndPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(4));

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);
    }

    #endregion

    #region Resolution Protection Tests

    [Test]
    public void CompleteEndPhase_RejectsActiveResolution()
    {
        EnterEndPhase();

        Assert.IsTrue(
            match.TryBeginResolution());

        Assert.IsFalse(
            phaseManager.CanCompleteEndPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(4));

        Assert.IsTrue(
            match.TryEndResolution());

        Assert.IsTrue(
            phaseManager.TryCompleteEndPhase(4));

        Assert.AreEqual(2, match.TurnNumber);
    }

    [TestCase(4, CardZone.CommittedAttack)]
    [TestCase(9, CardZone.CommittedAttack)]
    [TestCase(4, CardZone.Resolving)]
    [TestCase(9, CardZone.Resolving)]
    public void CompleteEndPhase_RejectsUnresolvedCards(
        int ownerId,
        CardZone zone)
    {
        EnterEndPhase();

        PlayerState owner =
            match.GetPlayer(ownerId);

        var unresolved =
            RegisterCard(owner, zone);

        Assert.IsFalse(
            phaseManager.CanCompleteEndPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(4));

        Assert.AreEqual(1, match.TurnNumber);

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolved.InstanceId,
                zone,
                CardZone.DiscardPile));

        Assert.IsTrue(
            phaseManager.TryCompleteEndPhase(4));
    }

    #endregion

    #region Participant Availability Tests

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void CompleteEndPhase_RejectsUnavailableParticipant(
        int unavailableType)
    {
        EnterEndPhase();

        switch (unavailableType)
        {
            case 0:

                playerTwo.Durability.ApplyDamage(
                    playerTwo.Durability.CurrentDurability);

                break;

            case 1:

                playerTwo.Dispose();

                break;

            case 2:

                playerTwo.Cards.Dispose();

                break;

            case 3:

                playerTwo.Cards.Deck.Dispose();

                break;
        }

        Assert.IsFalse(
            phaseManager.CanCompleteEndPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(4));

        Assert.AreEqual(1, match.TurnNumber);
    }

    #endregion

    #region Turn Handoff Tests

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void CompleteEndPhase_HandsOffToNextParticipant(
        int openingPlayerId,
        int opposingPlayerId)
    {
        EnterEndPhase(openingPlayerId);

        PlayerState incomingPlayer =
            match.GetPlayer(opposingPlayerId);

        int handBefore =
            incomingPlayer.HandCount;

        Assert.IsTrue(
            phaseManager.TryCompleteEndPhase(
                openingPlayerId));

        Assert.AreEqual(
            opposingPlayerId,
            match.ActivePlayerId);

        Assert.AreEqual(
            openingPlayerId,
            match.OpeningPlayerId);

        Assert.AreEqual(2, match.TurnNumber);
        Assert.AreEqual(1, match.RoundNumber);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        Assert.AreEqual(
            handBefore,
            incomingPlayer.HandCount);

        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);

        Assert.IsFalse(
            phaseManager.IsCurrentTurnCleanupCompleted);

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(
                openingPlayerId));

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(
                opposingPlayerId));
    }

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void CompleteEndPhase_AdvancesRoundAfterBothTurns(
        int openingPlayerId,
        int opposingPlayerId)
    {
        EnterEndPhase(openingPlayerId);

        Assert.IsTrue(
            phaseManager.TryCompleteEndPhase(
                openingPlayerId));

        Assert.AreEqual(1, match.RoundNumber);

        EnterCleanupForCurrentTurn();
        CompleteCurrentCleanup();

        Assert.IsTrue(
            phaseManager.TryCompleteEndPhase(
                opposingPlayerId));

        Assert.AreEqual(3, match.TurnNumber);
        Assert.AreEqual(2, match.RoundNumber);

        Assert.AreEqual(
            openingPlayerId,
            match.ActivePlayerId);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);
    }

    [Test]
    public void CompleteEndPhase_DoesNotInitializeIncomingTurn()
    {
        EnterEndPhase();

        playerTwo.Fighter.RecordAbilityUse();

        playerTwo.Energy.SetPlacementAllowance(1);

        Assert.IsTrue(
            phaseManager.TryCompleteEndPhase(4));

        Assert.AreEqual(
            1,
            playerTwo.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            1,
            playerTwo.Energy.PlacementAllowance);

        Assert.IsFalse(
            turnManager.IsCurrentTurnInitialized);

        ResolveCurrentTurnDraw();

        Assert.AreEqual(
            0,
            playerTwo.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            EnergySystem.BasePlacementAllowance,
            playerTwo.Energy.PlacementAllowance);

        Assert.AreEqual(
            1,
            playerTwo.Fighter.RoundAbilityUses);

        Assert.IsTrue(
            turnManager.IsCurrentTurnInitialized);
    }

    [Test]
    public void CompleteEndPhase_FailedNowOrNeverAllowsHandoff()
    {
        ActivateMatch();

        EnterCleanupForCurrentTurn(
            failedNowOrNever: true);

        while (playerOne.HandCount < 8)
        {
            RegisterCard(
                playerOne,
                CardZone.Hand);
        }

        CompleteCurrentCleanup();

        Assert.AreEqual(5, playerOne.HandCount);

        Assert.IsTrue(
            phaseManager.FailedNowOrNeverThisTurn);

        Assert.IsTrue(
            phaseManager.IsCurrentTurnCleanupCompleted);

        Assert.IsTrue(
            phaseManager.TryCompleteEndPhase(4));

        Assert.AreSame(playerTwo, match.ActivePlayer);

        Assert.IsFalse(
            phaseManager.FailedNowOrNeverThisTurn);

        Assert.AreEqual(2, match.TurnNumber);
    }

    #endregion

    #region Terminal Protection Tests

    [TestCase(false)]
    [TestCase(true)]
    public void CompleteEndPhase_RejectsTerminalMatch(
        bool completed)
    {
        ActivateMatch();

        if (completed)
        {
            EnterAttackForCurrentTurn();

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

        Assert.IsFalse(
            phaseManager.CanCompleteEndPhase(4));

        Assert.IsFalse(
            phaseManager.TryCompleteEndPhase(4));

        Assert.IsTrue(match.IsTerminal);
    }

    #endregion
}