using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class VictoryLifecycleIntegrationTests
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

    private MatchState match;
    private TurnManager turns;
    private PhaseManager phases;
    private VictoryResolver victory;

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

        match = new MatchState(
            settings,
            playerOne,
            playerTwo);

        turns = new TurnManager(match);
        phases = new PhaseManager(match, turns);
        victory = new VictoryResolver(match);

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        playerOne?.Dispose();
        playerTwo?.Dispose();

        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
        UnityEngine.Object.DestroyImmediate(energyDefinition);
        UnityEngine.Object.DestroyImmediate(attackDefinition);
        UnityEngine.Object.DestroyImmediate(nowOrNeverDefinition);
        UnityEngine.Object.DestroyImmediate(database);
    }

    #region Setup Helpers

    private FighterData CreateFighter()
    {
        var fighter =
            ScriptableObject.CreateInstance<FighterData>();

        var serialized = new SerializedObject(fighter);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)FighterAbilityType.None;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return fighter;
    }

    private CardInstance RegisterCard(
        PlayerState player,
        CardData definition,
        CardZone zone)
    {
        var card = new CardInstance(
            nextId++,
            player.PlayerId,
            definition);

        zones.RegisterCard(card, zone);

        return card;
    }

    private void StartMatch(PlayerState openingPlayer)
    {
        Assert.IsTrue(match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(
            match.TryActivate(openingPlayer.PlayerId));
    }

    private PlayerState GetPlayer(bool firstPlayer)
    {
        return firstPlayer ? playerOne : playerTwo;
    }

    private void ReduceDurabilityToFive(PlayerState player)
    {
        player.Durability.ApplyDamage(
            player.Durability.CurrentDurability - 5);

        Assert.AreEqual(
            5,
            player.Durability.CurrentDurability);

        Assert.IsTrue(player.IsActive);
    }

    private void EnterAttack()
    {
        PlayerState player = match.ActivePlayer;

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        RegisterCard(
            player,
            energyDefinition,
            CardZone.DrawPile);

        RegisterCard(
            player,
            energyDefinition,
            CardZone.DrawPile);

        var drawResult =
            phases.ResolveBeginDraw(player.PlayerId);

        Assert.IsTrue(drawResult.Success);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            victory.ResolveBeginDrawVictory(drawResult).Outcome);

        Assert.IsTrue(
            phases.TryCompleteEnergyPhase(player.PlayerId));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);
    }

    private void CompleteNormalTurn()
    {
        PlayerState player = match.ActivePlayer;

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);

        Assert.IsTrue(
            phases.TryCompleteAttackPhase(player.PlayerId));

        var exchange =
            phases.ResolveCleanupExchange(
                player.PlayerId,
                null);

        Assert.IsTrue(exchange.Success);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            victory.ResolveCleanupExchangeVictory(exchange).Outcome);

        CompleteMandatoryCleanupAndEnd();
    }

    private void CompleteMandatoryCleanupAndEnd()
    {
        PlayerState player = match.ActivePlayer;

        phases.ResolveMandatoryCleanup(
            player.PlayerId,
            Array.Empty<int>());

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);

        Assert.IsTrue(
            phases.TryCompleteEndPhase(player.PlayerId));

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);
    }

    private NowOrNeverVictoryEvidence CreateNowOrNeverAttempt(
        PlayerState player,
        int firstDie,
        int secondDie)
    {
        CardInstance card = RegisterCard(
            player,
            nowOrNeverDefinition,
            CardZone.Hand);

        RegisterCard(
            player,
            energyDefinition,
            CardZone.Energy);

        RegisterCard(
            player,
            energyDefinition,
            CardZone.Energy);

        ResourceTransactionResult cost =
            player.ResourceResolver.TrySpendNowOrNeverCost();

        Assert.IsTrue(cost.Success);

        Assert.IsTrue(
            zones.TryTransferCard(
                card.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        return new NowOrNeverVictoryEvidence(
            match,
            player.PlayerId,
            match.TurnNumber,
            card,
            cost,
            firstDie,
            secondDie);
    }

    #endregion

    #region Terminal State Assertions

    private void AssertCompletedMatch(
        VictoryResolutionResult result,
        PlayerState expectedWinner,
        PlayerState expectedLoser,
        VictoryReason expectedReason,
        int expectedTurn,
        int expectedRound)
    {
        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            VictoryResolutionOutcome.Completed,
            result.Outcome);

        Assert.AreEqual(
            expectedWinner.PlayerId,
            result.WinnerId);

        Assert.AreEqual(
            expectedLoser.PlayerId,
            result.LosingPlayerId);

        Assert.AreEqual(
            expectedReason,
            result.Reason);

        Assert.AreEqual(
            MatchStatus.Completed,
            match.Status);

        Assert.AreSame(
            expectedWinner,
            match.Winner);

        Assert.AreEqual(
            expectedReason,
            match.VictoryReason);

        Assert.AreEqual(
            expectedTurn,
            match.TurnNumber);

        Assert.AreEqual(
            expectedRound,
            match.RoundNumber);

        Assert.IsTrue(match.IsTerminal);
        Assert.IsFalse(match.IsActive);
        Assert.IsFalse(match.IsResolving);

        Assert.IsNull(match.ActivePlayer);
        Assert.IsNull(match.ActivePlayerId);

        Assert.AreEqual(
            MatchPhase.None,
            match.CurrentPhase);

        AssertTerminalRejectsCommands();
    }

    private void AssertTerminalRejectsCommands()
    {
        MatchStatus originalStatus = match.Status;

        int? originalWinnerId = match.WinnerId;

        VictoryReason originalReason =
            match.VictoryReason;

        int originalTurn = match.TurnNumber;
        int originalRound = match.RoundNumber;

        int? originalOpeningPlayerId =
            match.OpeningPlayerId;

        int originalRegisteredCards =
            zones.RegisteredCardCount;

        foreach (PlayerState player in new[]
        {
            playerOne,
            playerTwo
        })
        {
            int durability =
                player.Durability.CurrentDurability;

            int energy =
                player.Energy.AvailableEnergy;

            int handCount = player.HandCount;
            int deckCount = player.DeckCount;
            int discardCount = player.DiscardCount;

            Assert.IsFalse(
                phases.ResolveBeginDraw(player.PlayerId).Success);

            Assert.IsFalse(
                phases.TryCompleteEnergyPhase(player.PlayerId));

            Assert.IsFalse(
                phases.TryCompleteAttackPhase(player.PlayerId));

            Assert.IsFalse(
                phases.TryCompleteAttackPhaseAfterFailedNowOrNever(
                    player.PlayerId));

            Assert.IsFalse(
                phases.ResolveCleanupExchange(
                    player.PlayerId,
                    null).Success);

            Assert.IsFalse(
                phases.CanResolveMandatoryCleanup(player.PlayerId));

            phases.ResolveMandatoryCleanup(
                player.PlayerId,
                Array.Empty<int>());

            Assert.IsFalse(
                phases.TryCompleteEndPhase(player.PlayerId));

            Assert.IsFalse(
                match.TryCompleteMatch(
                    player.PlayerId,
                    VictoryReason.NowOrNever));

            Assert.AreEqual(
                durability,
                player.Durability.CurrentDurability);

            Assert.AreEqual(
                energy,
                player.Energy.AvailableEnergy);

            Assert.AreEqual(handCount, player.HandCount);
            Assert.AreEqual(deckCount, player.DeckCount);
            Assert.AreEqual(discardCount, player.DiscardCount);
        }

        Assert.IsFalse(turns.TryAdvanceTurn());
        Assert.IsFalse(match.TryBeginResolution());
        Assert.IsFalse(match.TryAbortMatch());

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            victory.ResolveBeginDrawVictory(null).Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            victory.ResolveCleanupExchangeVictory(null).Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            victory.ResolveNowOrNeverVictory(null).Outcome);

        Assert.AreEqual(originalStatus, match.Status);
        Assert.AreEqual(originalWinnerId, match.WinnerId);
        Assert.AreEqual(originalReason, match.VictoryReason);

        Assert.AreEqual(originalTurn, match.TurnNumber);
        Assert.AreEqual(originalRound, match.RoundNumber);

        Assert.AreEqual(
            originalOpeningPlayerId,
            match.OpeningPlayerId);

        Assert.AreEqual(
            originalRegisteredCards,
            zones.RegisteredCardCount);

        Assert.AreEqual(
            MatchPhase.None,
            match.CurrentPhase);

        Assert.IsNull(match.ActivePlayer);
    }

    #endregion

    #region Durability Victory

    [TestCase(true, false)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    [TestCase(false, true)]
    public void DamageVictory_OnSecondTurn_CompletesMatch(
        bool playerOneStarts,
        bool defeatActivePlayer)
    {
        PlayerState openingPlayer =
            GetPlayer(playerOneStarts);

        StartMatch(openingPlayer);

        EnterAttack();
        CompleteNormalTurn();

        EnterAttack();

        PlayerState activePlayer = match.ActivePlayer;

        PlayerState opponent =
            match.GetOpponent(activePlayer.PlayerId);

        PlayerState loser =
            defeatActivePlayer ? activePlayer : opponent;

        PlayerState winner =
            match.GetOpponent(loser.PlayerId);

        var damage =
            loser.ResourceResolver.TryApplyDamage(
                loser.Durability.CurrentDurability);

        Assert.IsTrue(damage.IsDefeated);
        Assert.IsTrue(match.IsActive);

        var result =
            victory.ResolveResourceVictory(loser, damage);

        AssertCompletedMatch(
            result,
            winner,
            loser,
            VictoryReason.DurabilityDepleted,
            2,
            1);
    }

    [Test]
    public void NonlethalDamage_AllowsNextTurn()
    {
        StartMatch(playerOne);

        EnterAttack();

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(10);

        var result =
            victory.ResolveResourceVictory(
                playerTwo,
                damage);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.IsTrue(match.IsActive);
        Assert.IsNull(match.WinnerId);

        CompleteNormalTurn();

        Assert.AreSame(playerTwo, match.ActivePlayer);
        Assert.AreEqual(2, match.TurnNumber);
    }

    [Test]
    public void PreventedDefeat_AllowsLaterVictory()
    {
        StartMatch(playerOne);

        EnterAttack();

        var prevented =
            playerTwo.ResourceResolver.TryApplyDamage(
                playerTwo.Durability.CurrentDurability,
                true);

        Assert.IsTrue(prevented.DefeatPrevented);

        Assert.AreEqual(
            5,
            playerTwo.Durability.CurrentDurability);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            victory.ResolveResourceVictory(
                playerTwo,
                prevented).Outcome);

        CompleteNormalTurn();

        EnterAttack();

        var lethal =
            playerTwo.ResourceResolver.TryApplyDamage(5);

        var result =
            victory.ResolveResourceVictory(
                playerTwo,
                lethal);

        AssertCompletedMatch(
            result,
            playerOne,
            playerTwo,
            VictoryReason.DurabilityDepleted,
            2,
            1);
    }

    #endregion

    #region Deck Exhaustion Victory

    [TestCase(true)]
    [TestCase(false)]
    public void BeginDrawExhaustion_OnSecondTurn_CompletesMatch(
        bool playerOneStarts)
    {
        PlayerState winner =
            GetPlayer(playerOneStarts);

        StartMatch(winner);

        EnterAttack();
        CompleteNormalTurn();

        PlayerState loser = match.ActivePlayer;

        RegisterCard(
            loser,
            energyDefinition,
            CardZone.DiscardPile);

        ReduceDurabilityToFive(loser);

        var draw =
            phases.ResolveBeginDraw(loser.PlayerId);

        Assert.IsTrue(draw.IsDefeated);

        var result =
            victory.ResolveBeginDrawVictory(draw);

        AssertCompletedMatch(
            result,
            winner,
            loser,
            VictoryReason.DeckExhaustion,
            2,
            1);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void CleanupExhaustion_OnSecondTurn_CompletesMatch(
        bool playerOneStarts)
    {
        PlayerState winner =
            GetPlayer(playerOneStarts);

        StartMatch(winner);

        EnterAttack();
        CompleteNormalTurn();

        EnterAttack();

        PlayerState loser = match.ActivePlayer;

        ReduceDurabilityToFive(loser);

        Assert.IsTrue(
            phases.TryCompleteAttackPhase(loser.PlayerId));

        CardInstance selected =
            loser.GetCardsInZone(CardZone.Hand)[0];

        var exchange =
            phases.ResolveCleanupExchange(
                loser.PlayerId,
                selected.InstanceId);

        Assert.IsTrue(exchange.IsDefeated);

        var result =
            victory.ResolveCleanupExchangeVictory(exchange);

        AssertCompletedMatch(
            result,
            winner,
            loser,
            VictoryReason.DeckExhaustion,
            2,
            1);
    }

    #endregion

    #region Now or Never Victory

    [TestCase(true)]
    [TestCase(false)]
    public void NowOrNever_InSecondRound_CompletesMatch(
        bool playerOneStarts)
    {
        PlayerState winner =
            GetPlayer(playerOneStarts);

        PlayerState loser =
            match.GetOpponent(winner.PlayerId);

        StartMatch(winner);

        EnterAttack();
        CompleteNormalTurn();

        EnterAttack();
        CompleteNormalTurn();

        Assert.AreEqual(3, match.TurnNumber);
        Assert.AreEqual(2, match.RoundNumber);

        EnterAttack();

        var evidence = CreateNowOrNeverAttempt(
            winner,
            4,
            4);

        var result =
            victory.ResolveNowOrNeverVictory(evidence);

        AssertCompletedMatch(
            result,
            winner,
            loser,
            VictoryReason.NowOrNever,
            3,
            2);

        Assert.IsTrue(winner.IsActive);
        Assert.IsTrue(loser.IsActive);

        Assert.AreEqual(
            55,
            loser.Durability.CurrentDurability);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FailedNowOrNever_AllowsOpponentsVictory(
        bool playerOneStarts)
    {
        PlayerState loser =
            GetPlayer(playerOneStarts);

        PlayerState winner =
            match.GetOpponent(loser.PlayerId);

        StartMatch(loser);

        EnterAttack();

        var evidence = CreateNowOrNeverAttempt(
            loser,
            1,
            2);

        var result =
            victory.ResolveNowOrNeverVictory(evidence);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.Outcome);

        Assert.IsTrue(match.IsActive);

        Assert.IsTrue(
            phases.TryCompleteAttackPhaseAfterFailedNowOrNever(
                loser.PlayerId));

        var exchange =
            phases.ResolveCleanupExchange(
                loser.PlayerId,
                null);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Skipped,
            exchange.Outcome);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            victory.ResolveCleanupExchangeVictory(exchange).Outcome);

        CompleteMandatoryCleanupAndEnd();

        Assert.AreSame(winner, match.ActivePlayer);

        EnterAttack();

        var damage =
            loser.ResourceResolver.TryApplyDamage(
                loser.Durability.CurrentDurability);

        var finalResult =
            victory.ResolveResourceVictory(loser, damage);

        AssertCompletedMatch(
            finalResult,
            winner,
            loser,
            VictoryReason.DurabilityDepleted,
            2,
            1);
    }

    #endregion

    #region Resolution Boundaries

    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void UnresolvedCards_DelayVictory(
        CardZone unresolvedZone)
    {
        StartMatch(playerOne);

        EnterAttack();

        CardInstance unresolvedCard = RegisterCard(
            playerOne,
            attackDefinition,
            unresolvedZone);

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(
                playerTwo.Durability.CurrentDurability);

        var pending =
            victory.ResolveResourceVictory(
                playerTwo,
                damage);

        Assert.AreEqual(
            VictoryResolutionOutcome.ResolutionCleanupRequired,
            pending.Outcome);

        Assert.IsTrue(match.IsActive);
        Assert.IsNull(match.WinnerId);

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolvedCard.InstanceId,
                unresolvedZone,
                CardZone.DiscardPile));

        var result =
            victory.ResolveResourceVictory(
                playerTwo,
                damage);

        AssertCompletedMatch(
            result,
            playerOne,
            playerTwo,
            VictoryReason.DurabilityDepleted,
            1,
            1);
    }

    [Test]
    public void ResolutionLock_DelaysVictoryUntilReleased()
    {
        StartMatch(playerOne);

        EnterAttack();

        Assert.IsTrue(match.TryBeginResolution());

        ResourceTransactionResult damage;

        try
        {
            damage =
                playerTwo.ResourceResolver.TryApplyDamage(
                    playerTwo.Durability.CurrentDurability);

            Assert.AreEqual(
                VictoryResolutionOutcome.ResolutionInProgress,
                victory.ResolveResourceVictory(
                    playerTwo,
                    damage).Outcome);

            Assert.IsNull(match.WinnerId);
        }
        finally
        {
            match.TryEndResolution();
        }

        var result =
            victory.ResolveResourceVictory(
                playerTwo,
                damage);

        AssertCompletedMatch(
            result,
            playerOne,
            playerTwo,
            VictoryReason.DurabilityDepleted,
            1,
            1);
    }

    #endregion

    #region Match Abortion

    [Test]
    public void AbortedMatch_CannotDeclareVictory()
    {
        StartMatch(playerOne);

        EnterAttack();

        var damage =
            playerTwo.ResourceResolver.TryApplyDamage(10);

        Assert.IsTrue(match.TryAbortMatch());

        var result =
            victory.ResolveResourceVictory(
                playerTwo,
                damage);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            result.Outcome);

        Assert.AreEqual(
            MatchStatus.Aborted,
            match.Status);

        Assert.AreEqual(
            VictoryReason.None,
            match.VictoryReason);

        Assert.IsNull(match.WinnerId);
        Assert.IsTrue(match.IsTerminal);

        AssertTerminalRejectsCommands();
    }

    #endregion
}