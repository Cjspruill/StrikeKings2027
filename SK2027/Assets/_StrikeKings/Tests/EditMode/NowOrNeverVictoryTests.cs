using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using StrikeKings.Core;

public class NowOrNeverVictoryTests
{
    private CardZoneManager zones;
    private FighterData fighterOne;
    private FighterData fighterTwo;
    private EnergyCardData energyDefinition;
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

        nowOrNeverDefinition =
            ScriptableObject.CreateInstance<NowOrNeverCardData>();

        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        playerOne = new PlayerState(
            4, fighterOne, zones, new System.Random(100));

        playerTwo = new PlayerState(
            9, fighterTwo, zones, new System.Random(200));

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
        UnityEngine.Object.DestroyImmediate(nowOrNeverDefinition);
        UnityEngine.Object.DestroyImmediate(database);
    }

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

    private void Activate(PlayerState player)
    {
        Assert.IsTrue(match.TryBeginInitialization());

        playerOne.Cards.MarkStartingHandInitialized();
        playerTwo.Cards.MarkStartingHandInitialized();

        Assert.IsTrue(match.TryActivate(player.PlayerId));
    }

    private void EnterAttack(PlayerState player)
    {
        Activate(player);

        RegisterCard(
            player,
            energyDefinition,
            CardZone.DrawPile);

        RegisterCard(
            player,
            energyDefinition,
            CardZone.DrawPile);

        Assert.IsTrue(
            phases.ResolveBeginDraw(player.PlayerId).Success);

        Assert.IsTrue(
            phases.TryCompleteEnergyPhase(player.PlayerId));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);
    }

    private void AddEnergy(PlayerState player, int count)
    {
        for (int i = 0; i < count; i++)
        {
            RegisterCard(
                player,
                energyDefinition,
                CardZone.Energy);
        }
    }

    private ResourceTransactionResult PayCost(
        PlayerState player,
        int energyCount = 2)
    {
        AddEnergy(player, energyCount);

        return player.ResourceResolver.TrySpendNowOrNeverCost();
    }

    private NowOrNeverVictoryEvidence CreateAttempt(
     PlayerState player,
     int firstDie = 3,
     int secondDie = 3,
     int energyCount = 2,
     bool discardCard = true)
    {
        CardInstance card = RegisterCard(
            player,
            nowOrNeverDefinition,
            CardZone.Hand);

        AddEnergy(player, energyCount);

        if (NowOrNeverTestAttempt.CanCreateFinalized(
            match,
            player,
            card,
            firstDie,
            secondDie,
            discardCard))
        {
            return NowOrNeverTestAttempt.CreateFinalized(
                phases,
                player,
                card,
                firstDie,
                secondDie);
        }

        ResourceTransactionResult cost =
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
            match,
            player.PlayerId,
            match.TurnNumber,
            card,
            cost,
            firstDie,
            secondDie);
    }

    private void AssertRejected(
        NowOrNeverVictoryEvidence evidence,
        VictoryResolutionOutcome expected)
    {
        var result =
            victory.ResolveNowOrNeverVictory(evidence);

        Assert.AreEqual(expected, result.Outcome);
        Assert.IsFalse(result.Success);
        Assert.IsNull(match.WinnerId);
    }

    public static IEnumerable<TestCaseData> DicePairs()
    {
        for (int first = 1; first <= 6; first++)
        {
            for (int second = 1; second <= 6; second++)
            {
                yield return new TestCaseData(first, second)
                    .SetName(
                        $"Dice_{first}_{second}_ResolvesCorrectly");
            }
        }
    }

    #region Dice Resolution

    [TestCaseSource(nameof(DicePairs))]
    public void Resolve_AllDiceCombinations(
        int firstDie,
        int secondDie)
    {
        PlayerState player =
            firstDie % 2 == 0 ? playerOne : playerTwo;

        PlayerState opponent =
            player == playerOne ? playerTwo : playerOne;

        EnterAttack(player);

        int playerDurability =
            player.Durability.CurrentDurability;

        int opponentDurability =
            opponent.Durability.CurrentDurability;

        int energyCount =
            2 + ((firstDie + secondDie) % 5);

        var evidence = CreateAttempt(
            player,
            firstDie,
            secondDie,
            energyCount);

        var result =
            victory.ResolveNowOrNeverVictory(evidence);

        Assert.AreEqual(
            0,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zones.GetZone(evidence.Card.InstanceId));

        Assert.AreEqual(
            playerDurability,
            player.Durability.CurrentDurability);

        Assert.AreEqual(
            opponentDurability,
            opponent.Durability.CurrentDurability);

        if (firstDie == secondDie)
        {
            Assert.IsTrue(result.Success);

            Assert.AreEqual(
                VictoryResolutionOutcome.Completed,
                result.Outcome);

            Assert.AreEqual(
                MatchStatus.Completed,
                match.Status);

            Assert.AreEqual(
                player.PlayerId,
                match.WinnerId);

            Assert.AreEqual(
                opponent.PlayerId,
                result.LosingPlayerId);

            Assert.AreEqual(
                VictoryReason.NowOrNever,
                match.VictoryReason);

            Assert.AreEqual(
                MatchPhase.None,
                match.CurrentPhase);

            Assert.IsFalse(opponent.IsDefeated);
        }
        else
        {
            Assert.IsFalse(result.Success);

            Assert.AreEqual(
                VictoryResolutionOutcome.NoVictory,
                result.Outcome);

            Assert.AreEqual(
                MatchStatus.Active,
                match.Status);

            Assert.AreEqual(
                MatchPhase.Attack,
                match.CurrentPhase);

            Assert.IsNull(match.WinnerId);
        }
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

        var evidence = CreateAttempt(
            playerOne,
            firstDie,
            secondDie);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    #endregion

    #region Context Validation

    [Test]
    public void NullEvidence_IsRejected()
    {
        EnterAttack(playerOne);

        AssertRejected(
            null,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    [Test]
    public void InactiveMatch_IsRejected()
    {
        AssertRejected(
            null,
            VictoryResolutionOutcome.InvalidContext);
    }

    [Test]
    public void OutsideAttackPhase_IsRejected()
    {
        Activate(playerOne);

        var evidence = CreateAttempt(playerOne);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidContext);
    }

    [Test]
    public void ResolutionInProgress_IsRejected()
    {
        EnterAttack(playerOne);

        var evidence = CreateAttempt(playerOne);

        Assert.IsTrue(match.TryBeginResolution());

        try
        {
            AssertRejected(
                evidence,
                VictoryResolutionOutcome.ResolutionInProgress);
        }
        finally
        {
            match.TryEndResolution();
        }
    }

    [Test]
    public void InactivePlayerAttempt_IsRejected()
    {
        EnterAttack(playerOne);

        var evidence = CreateAttempt(playerTwo);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    [Test]
    public void ForeignMatchEvidence_IsRejected()
    {
        var foreignMatch = new MatchState(
            match.Settings,
            playerOne,
            playerTwo);

        EnterAttack(playerOne);

        var attempt = CreateAttempt(playerOne);

        var evidence = new NowOrNeverVictoryEvidence(
            foreignMatch,
            playerOne.PlayerId,
            match.TurnNumber,
            attempt.Card,
            attempt.CostResult,
            3,
            3);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    [Test]
    public void IncorrectTurnNumber_IsRejected()
    {
        EnterAttack(playerOne);

        var attempt = CreateAttempt(playerOne);

        var evidence = new NowOrNeverVictoryEvidence(
            match,
            playerOne.PlayerId,
            match.TurnNumber + 1,
            attempt.Card,
            attempt.CostResult,
            3,
            3);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    #endregion

    #region Resource Validation

    [Test]
    public void InsufficientEnergy_IsRejected()
    {
        EnterAttack(playerOne);

        var evidence = CreateAttempt(
            playerOne,
            energyCount: 1);

        Assert.IsFalse(evidence.CostResult.Success);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    [Test]
    public void IncorrectTransactionType_IsRejected()
    {
        EnterAttack(playerOne);

        CardInstance card = RegisterCard(
            playerOne,
            nowOrNeverDefinition,
            CardZone.DiscardPile);

        AddEnergy(playerOne, 2);

        var cost =
            playerOne.ResourceResolver.TrySpendEnergy(2);

        var evidence = new NowOrNeverVictoryEvidence(
            match,
            playerOne.PlayerId,
            match.TurnNumber,
            card,
            cost,
            3,
            3);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    [Test]
    public void OppositionCostTransaction_IsRejected()
    {
        EnterAttack(playerOne);

        CardInstance card = RegisterCard(
            playerOne,
            nowOrNeverDefinition,
            CardZone.DiscardPile);

        var cost = PayCost(playerTwo);

        var evidence = new NowOrNeverVictoryEvidence(
            match,
            playerOne.PlayerId,
            match.TurnNumber,
            card,
            cost,
            3,
            3);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    [Test]
    public void EnergyReplenishedAfterAttempt_IsRejected()
    {
        EnterAttack(playerOne);

        var evidence = CreateAttempt(playerOne);

        AddEnergy(playerOne, 1);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    #endregion

    #region Card Validation

    [Test]
    public void IncorrectCardType_IsRejected()
    {
        EnterAttack(playerOne);

        var cost = PayCost(playerOne);

        CardInstance card = RegisterCard(
            playerOne,
            energyDefinition,
            CardZone.DiscardPile);

        var evidence = new NowOrNeverVictoryEvidence(
            match,
            playerOne.PlayerId,
            match.TurnNumber,
            card,
            cost,
            3,
            3);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    [Test]
    public void UnregisteredCard_IsRejected()
    {
        EnterAttack(playerOne);

        var cost = PayCost(playerOne);

        var card = new CardInstance(
            nextId++,
            playerOne.PlayerId,
            nowOrNeverDefinition);

        var evidence = new NowOrNeverVictoryEvidence(
            match,
            playerOne.PlayerId,
            match.TurnNumber,
            card,
            cost,
            3,
            3);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    [Test]
    public void CardRemainingInHand_IsRejected()
    {
        EnterAttack(playerOne);

        var evidence = CreateAttempt(
            playerOne,
            discardCard: false);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);
    }

    [Test]
    public void UnresolvedCards_PreventMatchCompletion()
    {
        EnterAttack(playerOne);

        var evidence = CreateAttempt(playerOne);

        CardInstance unresolvedCard = RegisterCard(
            playerTwo,
            nowOrNeverDefinition,
            CardZone.Resolving);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.ResolutionCleanupRequired);

        Assert.IsTrue(
            zones.TryTransferCard(
                unresolvedCard.InstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile));

        var result =
            victory.ResolveNowOrNeverVictory(evidence);

        Assert.IsTrue(result.Success);
    }

    #endregion

    #region Lifecycle Validation

    [Test]
    public void DuplicateVictory_IsRejected()
    {
        EnterAttack(playerOne);

        var evidence = CreateAttempt(playerOne);

        Assert.IsTrue(
            victory.ResolveNowOrNeverVictory(evidence).Success);

        var duplicate =
            victory.ResolveNowOrNeverVictory(evidence);

        Assert.AreEqual(
            VictoryResolutionOutcome.InvalidContext,
            duplicate.Outcome);

        Assert.AreEqual(
            playerOne.PlayerId,
            match.WinnerId);

        Assert.AreEqual(
            VictoryReason.NowOrNever,
            match.VictoryReason);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void UnmarkedEvidence_CannotResolveOutcome(
    bool matchingDice)
    {
        EnterAttack(playerOne);

        CardInstance card = RegisterCard(
            playerOne,
            nowOrNeverDefinition,
            CardZone.DiscardPile);

        ResourceTransactionResult cost =
            PayCost(playerOne);

        Assert.IsTrue(cost.Success);

        var evidence =
            new NowOrNeverVictoryEvidence(
                match,
                playerOne.PlayerId,
                match.TurnNumber,
                card,
                cost,
                3,
                matchingDice ? 3 : 4);

        Assert.IsFalse(
            match.HasCommittedAttackThisTurn);

        AssertRejected(
            evidence,
            VictoryResolutionOutcome.InvalidEvidence);

        Assert.IsTrue(match.IsActive);

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);
    }

    #endregion
}