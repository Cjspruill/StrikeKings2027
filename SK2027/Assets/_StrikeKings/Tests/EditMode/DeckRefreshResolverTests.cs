using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class DeckRefreshResolverTests
{
    private CardZoneManager zones;

    private FighterData fighterDefinition;
    private EnergyCardData cardDefinition;

    private FighterInstance fighter;
    private EnergySystem energy;
    private DurabilitySystem durability;

    private ResourceTransactionResolver resources;

    private DeckManager deck;
    private DiscardManager discard;
    private DeckRefreshResolver resolver;

    private int nextId;

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        cardDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        var serialized =
            new SerializedObject(fighterDefinition);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)FighterAbilityType.None;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        fighter = new FighterInstance(
            0,
            fighterDefinition);

        energy = new EnergySystem(0, zones);

        durability = new DurabilitySystem(fighter);

        var abilityResolver = new FighterAbilityResolver(
    new FighterAbilityController(fighter));

        resources = new ResourceTransactionResolver(
            abilityResolver,
            energy,
            durability);

        deck = new DeckManager(
            0,
            zones,
            new System.Random(42));

        discard = new DiscardManager(0, zones);

        resolver = new DeckRefreshResolver(
            deck,
            discard,
            resources);

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        deck?.Dispose();

        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);

        UnityEngine.Object.DestroyImmediate(
            cardDefinition);
    }

    private CardInstance RegisterCard(
        CardZone zone,
        int ownerId = 0)
    {
        var card = new CardInstance(
            nextId++,
            ownerId,
            cardDefinition);

        zones.RegisterCard(card, zone);

        return card;
    }

    private void AddCards(
        int count,
        CardZone zone,
        int ownerId = 0)
    {
        for (int i = 0; i < count; i++)
        {
            RegisterCard(zone, ownerId);
        }
    }

    #region Constructor Tests

    [Test]
    public void Constructor_RejectsNullDeck()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DeckRefreshResolver(
                null, discard, resources));
    }

    [Test]
    public void Constructor_RejectsNullDiscard()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DeckRefreshResolver(
                deck, null, resources));
    }

    [Test]
    public void Constructor_RejectsNullResources()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DeckRefreshResolver(
                deck, discard, null));
    }

    [Test]
    public void Constructor_RejectsMismatchedOwner()
    {
        var otherDiscard =
            new DiscardManager(1, zones);

        Assert.Throws<ArgumentException>(() =>
            new DeckRefreshResolver(
                deck, otherDiscard, resources));
    }

    [Test]
    public void Constructor_RejectsMismatchedRegistry()
    {
        var otherDiscard = new DiscardManager(
            0,
            new CardZoneManager());

        Assert.Throws<ArgumentException>(() =>
            new DeckRefreshResolver(
                deck, otherDiscard, resources));
    }

    [Test]
    public void OwnerId_MatchesManagers()
    {
        Assert.AreEqual(0, resolver.OwnerId);
    }

    #endregion

    #region Eligibility Tests

    [Test]
    public void Refresh_NegativeDemand_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            resolver.TryRefresh(-1));
    }

    [Test]
    public void Refresh_NoDemand_ChangesNothing()
    {
        AddCards(3, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);

        var result = resolver.TryRefresh(0);

        Assert.AreEqual(
            DeckRefreshOutcome.NotEligible,
            result.Outcome);

        Assert.IsFalse(result.CostApplied);
        Assert.AreEqual(3, discard.Count);
        Assert.AreEqual(1, energy.AvailableEnergy);
    }

    [Test]
    public void Refresh_NonEmptyDeck_IsRejected()
    {
        AddCards(1, CardZone.DrawPile);
        AddCards(3, CardZone.DiscardPile);

        var result = resolver.TryRefresh(2);

        Assert.IsFalse(result.WasRefreshed);
        Assert.IsFalse(result.CostApplied);

        Assert.AreEqual(1, deck.Count);
        Assert.AreEqual(3, discard.Count);
    }

    [Test]
    public void Refresh_EmptyDiscard_WithoutEnergy_ChargesDurability()
    {
        int zoneTransactions = 0;
        int resourceTransactions = 0;

        zones.OnTransactionCommitted += _ =>
            zoneTransactions++;

        resources.OnResourceTransactionCommitted += _ =>
            resourceTransactions++;

        var result = resolver.TryRefresh(2);

        Assert.IsTrue(result.WasRefreshed);
        Assert.IsTrue(result.CostApplied);
        Assert.IsFalse(result.IsDefeated);

        Assert.AreEqual(5, result.DurabilityLost);
        Assert.AreEqual(0, result.RecycledCardCount);
        Assert.AreEqual(50, durability.CurrentDurability);

        Assert.AreEqual(0, deck.Count);
        Assert.AreEqual(0, discard.Count);

        Assert.AreEqual(0, zoneTransactions);
        Assert.AreEqual(1, resourceTransactions);
    }

    [Test]
    public void Refresh_EmptyDiscard_RecyclesSpentEnergy()
    {
        var spentCard = RegisterCard(CardZone.Energy);

        var result = resolver.TryRefresh(2);

        Assert.IsTrue(result.WasRefreshed);
        Assert.IsTrue(result.CostApplied);

        Assert.AreEqual(1, result.EnergySpent);
        Assert.AreEqual(1, result.RecycledCardCount);

        Assert.AreEqual(0, energy.AvailableEnergy);
        Assert.AreEqual(1, deck.Count);
        Assert.AreEqual(0, discard.Count);
        Assert.AreEqual(55, durability.CurrentDurability);

        Assert.AreEqual(
            CardZone.DrawPile,
            zones.GetZone(spentCard.InstanceId));
    }

    [Test]
    public void Refresh_DefeatedPlayer_ChangesNothing()
    {
        AddCards(3, CardZone.DiscardPile);

        resources.TryApplyDamage(55);

        var result = resolver.TryRefresh(2);

        Assert.AreEqual(
            DeckRefreshStatus.PlayerDefeated,
            result.Evaluation.Status);

        Assert.IsFalse(result.CostApplied);
        Assert.AreEqual(3, discard.Count);
        Assert.AreEqual(0, deck.Count);
    }

    [Test]
    public void Evaluate_DoesNotModifyState()
    {
        AddCards(3, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);

        var evaluation = resolver.Evaluate(2);

        Assert.IsTrue(evaluation.CanRefresh);

        Assert.AreEqual(3, discard.Count);
        Assert.AreEqual(1, energy.AvailableEnergy);
        Assert.AreEqual(0, deck.Count);
    }

    #endregion

    #region Energy Refresh Tests

    [Test]
    public void Refresh_EnergyPath_SpendsOneEnergy()
    {
        AddCards(4, CardZone.DiscardPile);
        AddCards(3, CardZone.Energy);

        var result = resolver.TryRefresh(2);

        Assert.IsTrue(result.WasRefreshed);
        Assert.IsTrue(result.CostApplied);

        Assert.AreEqual(1, result.EnergySpent);
        Assert.AreEqual(2, energy.AvailableEnergy);
        Assert.AreEqual(0, result.DurabilityLost);
    }

    [Test]
    public void Refresh_IncludesSpentEnergyCard()
    {
        AddCards(4, CardZone.DiscardPile);

        var spentCard = RegisterCard(CardZone.Energy);

        var result = resolver.TryRefresh(2);

        Assert.AreEqual(5, result.RecycledCardCount);
        Assert.AreEqual(5, deck.Count);
        Assert.AreEqual(0, discard.Count);

        Assert.AreEqual(
            CardZone.DrawPile,
            zones.GetZone(spentCard.InstanceId));
    }

    [Test]
    public void Refresh_EnergyPath_PreservesDurability()
    {
        AddCards(3, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);

        resolver.TryRefresh(2);

        Assert.AreEqual(
            55,
            durability.CurrentDurability);
    }

    [Test]
    public void Refresh_EnergyPath_UsesSingleTransaction()
    {
        AddCards(4, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);

        int transactionCount = 0;
        int transferredCount = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactionCount++;
            transferredCount += changes.Count;
        };

        resolver.TryRefresh(2);

        Assert.AreEqual(1, transactionCount);
        Assert.AreEqual(5, transferredCount);
    }

    #endregion

    #region Durability Refresh Tests

    [Test]
    public void Refresh_NoEnergy_ChargesFiveDurability()
    {
        AddCards(4, CardZone.DiscardPile);

        var result = resolver.TryRefresh(2);

        Assert.IsTrue(result.WasRefreshed);
        Assert.AreEqual(5, result.DurabilityLost);
        Assert.AreEqual(0, result.EnergySpent);

        Assert.AreEqual(
            50,
            durability.CurrentDurability);
    }

    [Test]
    public void Refresh_DurabilityPath_RecyclesDiscard()
    {
        AddCards(4, CardZone.DiscardPile);

        var result = resolver.TryRefresh(2);

        Assert.AreEqual(4, result.RecycledCardCount);
        Assert.AreEqual(4, deck.Count);
        Assert.AreEqual(0, discard.Count);
    }

    [Test]
    public void Refresh_SixDurability_Survives()
    {
        AddCards(4, CardZone.DiscardPile);

        resources.TryApplyDamage(49);

        var result = resolver.TryRefresh(2);

        Assert.IsTrue(result.WasRefreshed);
        Assert.IsFalse(result.IsDefeated);

        Assert.AreEqual(
            1,
            durability.CurrentDurability);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    public void Refresh_DefeatPenalty_CancelsRecycling(
        int remainingDurability)
    {
        AddCards(4, CardZone.DiscardPile);

        resources.TryApplyDamage(
            55 - remainingDurability);

        var result = resolver.TryRefresh(2);

        Assert.IsTrue(result.IsDefeated);
        Assert.IsTrue(result.CostApplied);
        Assert.IsFalse(result.WasRefreshed);

        Assert.IsTrue(durability.IsDefeated);

        Assert.AreEqual(
            0,
            durability.CurrentDurability);

        Assert.AreEqual(0, deck.Count);
        Assert.AreEqual(4, discard.Count);
        Assert.AreEqual(0, result.RecycledCardCount);

        Assert.AreEqual(
            remainingDurability,
            result.DurabilityLost);
    }

    [Test]
    public void Refresh_DefeatPenalty_PublishesNoCardTransaction()
    {
        AddCards(4, CardZone.DiscardPile);

        resources.TryApplyDamage(50);

        int transactionCount = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactionCount++;
        };

        resolver.TryRefresh(2);

        Assert.AreEqual(0, transactionCount);
        Assert.IsTrue(durability.IsDefeated);
    }

    #endregion

    #region Atomicity Tests

    [TestCase(0)]
    [TestCase(1)]
    public void Refresh_RejectedTransaction_ChargesNothing(
        int energyCount)
    {
        AddCards(4, CardZone.DiscardPile);
        AddCards(energyCount, CardZone.Energy);

        DeckRefreshResult result = null;

        zones.OnTransactionCommitted += changes =>
        {
            result = resolver.TryRefresh(2);
        };

        RegisterCard(CardZone.Hand, ownerId: 1);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.TransactionRejected);
        Assert.IsFalse(result.CostApplied);

        Assert.AreEqual(
            energyCount,
            energy.AvailableEnergy);

        Assert.AreEqual(
            55,
            durability.CurrentDurability);

        Assert.AreEqual(4, discard.Count);
        Assert.AreEqual(0, deck.Count);
    }

    [Test]
    public void Refresh_RejectedLethalTransaction_ChargesNothing()
    {
        AddCards(4, CardZone.DiscardPile);

        resources.TryApplyDamage(50);

        DeckRefreshResult result = null;

        zones.OnTransactionCommitted += changes =>
        {
            result = resolver.TryRefresh(2);
        };

        RegisterCard(CardZone.Hand, ownerId: 1);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.TransactionRejected);
        Assert.IsFalse(durability.IsDefeated);

        Assert.AreEqual(
            5,
            durability.CurrentDurability);
    }

    [Test]
    public void Refresh_DurabilityCostVisibleDuringNotification()
    {
        AddCards(4, CardZone.DiscardPile);

        int observedDurability = -1;

        zones.OnTransactionCommitted += changes =>
        {
            observedDurability =
                durability.CurrentDurability;
        };

        resolver.TryRefresh(2);

        Assert.AreEqual(50, observedDurability);
    }

    [Test]
    public void Refresh_PublishesOneResourceResult()
    {
        AddCards(4, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);

        int notificationCount = 0;

        resources.OnResourceTransactionCommitted += result =>
        {
            notificationCount++;
        };

        resolver.TryRefresh(2);

        Assert.AreEqual(1, notificationCount);
    }

    [Test]
    public void Refresh_ReentrantRequest_IsRejected()
    {
        AddCards(4, CardZone.DiscardPile);
        AddCards(2, CardZone.Energy);

        DeckRefreshResult nestedResult = null;

        resources.OnResourceTransactionCommitted += result =>
        {
            nestedResult = resolver.TryRefresh(2);
        };

        var outerResult = resolver.TryRefresh(2);

        Assert.IsTrue(outerResult.WasRefreshed);
        Assert.IsNotNull(nestedResult);
        Assert.IsTrue(nestedResult.TransactionRejected);

        Assert.AreEqual(1, energy.AvailableEnergy);
    }

    [Test]
    public void Refresh_DisposedDeck_ChargesNothing()
    {
        AddCards(4, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);

        deck.Dispose();

        var result = resolver.TryRefresh(2);

        Assert.IsTrue(result.TransactionRejected);
        Assert.IsFalse(result.CostApplied);

        Assert.AreEqual(1, energy.AvailableEnergy);
        Assert.AreEqual(4, discard.Count);
    }

    #endregion

    #region Shuffle And Conservation Tests

    [Test]
    public void Refresh_ShufflesUsingProvidedRandom()
    {
        AddCards(8, CardZone.DiscardPile);

        var expected = discard.GetCards()
            .Select(card => card.InstanceId)
            .ToList();

        ShuffleUtility.Shuffle(
            expected,
            new System.Random(42));

        resolver.TryRefresh(2);

        var actual = deck.GetOrderedCards()
            .Select(card => card.InstanceId)
            .ToArray();

        CollectionAssert.AreEqual(expected, actual);
    }

    [Test]
    public void Refresh_ShuffledOrderVisibleDuringNotification()
    {
        AddCards(8, CardZone.DiscardPile);

        var expected = discard.GetCards()
            .Select(card => card.InstanceId)
            .ToList();

        ShuffleUtility.Shuffle(
            expected,
            new System.Random(42));

        int[] observedOrder = null;

        zones.OnTransactionCommitted += changes =>
        {
            observedOrder = deck.GetOrderedCards()
                .Select(card => card.InstanceId)
                .ToArray();
        };

        resolver.TryRefresh(2);

        CollectionAssert.AreEqual(
            expected,
            observedOrder);
    }

    [Test]
    public void Refresh_DoesNotAffectOpponent()
    {
        AddCards(4, CardZone.DiscardPile);
        AddCards(3, CardZone.DiscardPile, 1);
        AddCards(2, CardZone.Energy, 1);

        resolver.TryRefresh(2);

        Assert.AreEqual(
            3,
            zones.GetZoneCount(
                1, CardZone.DiscardPile));

        Assert.AreEqual(
            2,
            zones.GetZoneCount(
                1, CardZone.Energy));

        Assert.AreEqual(
            0,
            zones.GetZoneCount(
                1, CardZone.DrawPile));
    }

    [Test]
    public void Refresh_PreservesRegisteredCardCount()
    {
        AddCards(4, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);
        AddCards(3, CardZone.Hand);

        int originalCount =
            zones.RegisteredCardCount;

        resolver.TryRefresh(2);

        Assert.AreEqual(
            originalCount,
            zones.RegisteredCardCount);
    }

    [Test]
    public void Refresh_SecondRequest_DoesNotChargeAgain()
    {
        AddCards(4, CardZone.DiscardPile);
        AddCards(2, CardZone.Energy);

        var first = resolver.TryRefresh(2);
        var second = resolver.TryRefresh(2);

        Assert.IsTrue(first.WasRefreshed);
        Assert.IsFalse(second.WasRefreshed);
        Assert.IsFalse(second.CostApplied);

        Assert.AreEqual(1, energy.AvailableEnergy);
    }

    [TestCase(1)]
    [TestCase(5)]
    public void Refresh_EmptyDiscard_CanCauseDefeat(
    int remainingDurability)
    {
        resources.TryApplyDamage(
            55 - remainingDurability);

        var result = resolver.TryRefresh(2);

        Assert.IsTrue(result.IsDefeated);
        Assert.IsTrue(result.CostApplied);
        Assert.IsFalse(result.WasRefreshed);

        Assert.AreEqual(
            remainingDurability,
            result.DurabilityLost);

        Assert.AreEqual(
            0,
            durability.CurrentDurability);

        Assert.IsTrue(durability.IsDefeated);
        Assert.AreEqual(0, deck.Count);
    }

    #endregion
}