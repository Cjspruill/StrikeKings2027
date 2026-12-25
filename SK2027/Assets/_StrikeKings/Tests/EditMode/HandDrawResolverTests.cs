using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class HandDrawResolverTests
{
    private CardZoneManager zoneManager;
    private EnergyCardData cardDefinition;
    private FighterData fighterDefinition;

    private DeckManager deck;
    private HandManager hand;
    private HandDrawResolver resolver;

    private int nextInstanceId;

    [SetUp]
    public void SetUp()
    {
        zoneManager = new CardZoneManager();

        cardDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        nextInstanceId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        deck?.Dispose();

        UnityEngine.Object.DestroyImmediate(
            cardDefinition);

        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);
    }

    private HandManager CreateHand(
        int ownerId = 0,
        FighterAbilityType ability =
            FighterAbilityType.None,
        CardZoneManager registry = null)
    {
        var serialized =
            new SerializedObject(fighterDefinition);

        serialized.FindProperty("abilityType").intValue =
            (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var fighter = new FighterInstance(
            ownerId,
            fighterDefinition);

        var controller =
            new FighterAbilityController(fighter);

        var abilityResolver =
            new FighterAbilityResolver(controller);

        return new HandManager(
            registry ?? zoneManager,
            abilityResolver);
    }

    private void Initialize(
        int handCount = 0,
        int deckCount = 0,
        FighterAbilityType ability =
            FighterAbilityType.None)
    {
        RegisterCards(
            handCount,
            CardZone.Hand);

        RegisterCards(
            deckCount,
            CardZone.DrawPile);

        deck = new DeckManager(
            0,
            zoneManager,
            new System.Random(42));

        hand = CreateHand(
            ability: ability);

        resolver = new HandDrawResolver(
            deck,
            hand);
    }

    private void RegisterCards(
        int count,
        CardZone zone,
        int ownerId = 0)
    {
        for (int i = 0; i < count; i++)
        {
            var card = new CardInstance(
                nextInstanceId++,
                ownerId,
                cardDefinition);

            zoneManager.RegisterCard(
                card,
                zone);
        }
    }

    #region Constructor Tests

    [Test]
    public void Constructor_RejectsNullDeck()
    {
        Initialize();

        Assert.Throws<ArgumentNullException>(() =>
            new HandDrawResolver(null, hand));
    }

    [Test]
    public void Constructor_RejectsNullHand()
    {
        Initialize();

        Assert.Throws<ArgumentNullException>(() =>
            new HandDrawResolver(deck, null));
    }

    [Test]
    public void Constructor_RejectsMismatchedOwners()
    {
        Initialize();

        var otherHand = CreateHand(ownerId: 1);

        Assert.Throws<ArgumentException>(() =>
            new HandDrawResolver(
                deck,
                otherHand));
    }

    [Test]
    public void Constructor_RejectsMismatchedRegistries()
    {
        Initialize();

        var otherHand = CreateHand(
            registry: new CardZoneManager());

        Assert.Throws<ArgumentException>(() =>
            new HandDrawResolver(
                deck,
                otherHand));
    }

    [Test]
    public void OwnerId_MatchesAssociatedManagers()
    {
        Initialize();

        Assert.AreEqual(0, resolver.OwnerId);
    }

    #endregion

    #region Basic Draw Tests

    [Test]
    public void Draw_RejectsNegativeRequest()
    {
        Initialize();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            resolver.DrawCards(-1));
    }

    [Test]
    public void Draw_ZeroRequest_IsComplete()
    {
        Initialize(deckCount: 5);

        var result = resolver.DrawCards(0);

        Assert.IsTrue(result.IsComplete);
        Assert.IsTrue(result.IsAllowedDrawComplete);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(0, result.RemainingCount);

        Assert.AreEqual(5, deck.Count);
        Assert.AreEqual(0, hand.Count);
    }

    [Test]
    public void Draw_SufficientCapacityAndCards_Completes()
    {
        Initialize(
            handCount: 1,
            deckCount: 5);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.IsTrue(result.HasDrawnCards);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(3, hand.Count);
        Assert.AreEqual(3, deck.Count);
    }

    [Test]
    public void Draw_PreservesDeckOrder()
    {
        Initialize(deckCount: 8);

        deck.Shuffle();

        int[] expected = deck.GetOrderedCards()
            .Take(3)
            .Select(card => card.InstanceId)
            .ToArray();

        var result = resolver.DrawCards(3);

        CollectionAssert.AreEqual(
            expected,
            result.DrawnCards
                .Select(card => card.InstanceId)
                .ToArray());
    }

    #endregion

    #region Capacity Tests

    [Test]
    public void Draw_ClampsRequestToAvailableCapacity()
    {
        Initialize(
            handCount: 3,
            deckCount: 5);

        var result = resolver.DrawCards(4);

        Assert.AreEqual(4, result.RequestedCount);
        Assert.AreEqual(2, result.AllowedCount);
        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(2, result.CapacityBlockedCount);

        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(3, deck.Count);
    }

    [Test]
    public void Draw_CapacityLimited_IsNotComplete()
    {
        Initialize(
            handCount: 4,
            deckCount: 5);

        var result = resolver.DrawCards(3);

        Assert.IsFalse(result.IsComplete);
        Assert.IsTrue(result.IsAllowedDrawComplete);
        Assert.IsTrue(result.WasCapacityLimited);

        Assert.IsFalse(result.RequiresDeckRefresh);
    }

    [Test]
    public void Draw_FullHand_DoesNotDraw()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(0, result.AllowedCount);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(2, result.CapacityBlockedCount);

        Assert.AreEqual(5, deck.Count);
        Assert.IsFalse(result.RequiresDeckRefresh);
    }

    [Test]
    public void Draw_OverCapacityHand_DoesNotDraw()
    {
        Initialize(
            handCount: 7,
            deckCount: 5);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(7, hand.Count);
        Assert.AreEqual(5, deck.Count);

        Assert.IsTrue(result.WasCapacityLimited);
    }

    [Test]
    public void Draw_Abraxas_UsesSevenCardCapacity()
    {
        Initialize(
            handCount: 5,
            deckCount: 5,
            ability: FighterAbilityType.IncreasedHandLimit);

        var result = resolver.DrawCards(3);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(1, result.CapacityBlockedCount);

        Assert.AreEqual(7, hand.Count);
    }

    [Test]
    public void Draw_UsesReducedEffectiveCapacity()
    {
        Initialize(
            handCount: 2,
            deckCount: 5);

        hand.CapacityModifiers.SetModifier(
            "effect_a",
            -2);

        var result = resolver.DrawCards(3);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(3, hand.Count);
        Assert.AreEqual(2, result.CapacityBlockedCount);
    }

    [Test]
    public void Draw_UsesIncreasedEffectiveCapacity()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        hand.CapacityModifiers.SetModifier(
            "effect_a",
            2);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(7, hand.Count);
    }

    [Test]
    public void Draw_ZeroEffectiveCapacity_DoesNotDraw()
    {
        Initialize(deckCount: 5);

        hand.CapacityModifiers.SetModifier(
            "effect_a",
            -10);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(2, result.CapacityBlockedCount);

        Assert.IsFalse(result.RequiresDeckRefresh);
    }

    #endregion

    #region Deck Exhaustion Tests

    [Test]
    public void Draw_EmptyDeck_ReportsRemainingDemand()
    {
        Initialize();

        var result = resolver.DrawCards(2);

        Assert.AreEqual(2, result.AllowedCount);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(2, result.RemainingDeckDemand);

        Assert.IsTrue(result.RequiresDeckRefresh);
        Assert.IsFalse(result.TransactionRejected);
    }

    [Test]
    public void Draw_InsufficientDeck_ReturnsPartialResult()
    {
        Initialize(deckCount: 1);

        var result = resolver.DrawCards(3);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(2, result.RemainingDeckDemand);

        Assert.IsTrue(result.RequiresDeckRefresh);
        Assert.IsFalse(result.IsComplete);
    }

    [Test]
    public void Draw_FullHandAndEmptyDeck_DoesNotRequireRefresh()
    {
        Initialize(handCount: 5);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(2, result.CapacityBlockedCount);
        Assert.AreEqual(0, result.RemainingDeckDemand);

        Assert.IsFalse(result.RequiresDeckRefresh);
    }

    [Test]
    public void Draw_CapacityAndDeckShortage_AreDistinguished()
    {
        Initialize(
            handCount: 3,
            deckCount: 1);

        var result = resolver.DrawCards(5);

        Assert.AreEqual(5, result.RequestedCount);
        Assert.AreEqual(2, result.AllowedCount);
        Assert.AreEqual(1, result.DrawnCount);

        Assert.AreEqual(3, result.CapacityBlockedCount);
        Assert.AreEqual(1, result.RemainingDeckDemand);
        Assert.AreEqual(4, result.RemainingCount);

        Assert.IsTrue(result.WasCapacityLimited);
        Assert.IsTrue(result.RequiresDeckRefresh);
    }

    [Test]
    public void Draw_ExactAvailableCards_DoesNotRequireRefresh()
    {
        Initialize(deckCount: 2);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.IsTrue(deck.IsEmpty);

        Assert.IsFalse(result.RequiresDeckRefresh);
    }

    #endregion

    #region Transaction Tests

    [Test]
    public void Draw_RejectedTransaction_DoesNotRequireRefresh()
    {
        Initialize(deckCount: 5);

        HandDrawResult result = null;

        zoneManager.OnTransactionCommitted += changes =>
        {
            result = resolver.DrawCards(2);
        };

        RegisterCards(
            1,
            CardZone.DrawPile,
            ownerId: 1);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.TransactionRejected);

        Assert.IsFalse(result.RequiresDeckRefresh);
        Assert.IsFalse(result.IsComplete);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(5, deck.Count);
        Assert.AreEqual(0, hand.Count);
    }

    [Test]
    public void Draw_FullHand_PublishesNoTransaction()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        int transactionCount = 0;

        zoneManager.OnTransactionCommitted += changes =>
        {
            transactionCount++;
        };

        resolver.DrawCards(2);

        Assert.AreEqual(0, transactionCount);
    }

    [Test]
    public void Draw_DoesNotAffectOtherOwner()
    {
        Initialize(deckCount: 5);

        RegisterCards(
            3,
            CardZone.DrawPile,
            ownerId: 1);

        resolver.DrawCards(2);

        Assert.AreEqual(
            3,
            zoneManager.GetZoneCount(
                1,
                CardZone.DrawPile));

        Assert.AreEqual(
            0,
            zoneManager.GetZoneCount(
                1,
                CardZone.Hand));
    }

    [Test]
    public void Draw_SequentialRequestsRespectUpdatedCapacity()
    {
        Initialize(deckCount: 10);

        var first = resolver.DrawCards(3);
        var second = resolver.DrawCards(3);

        Assert.AreEqual(3, first.DrawnCount);
        Assert.AreEqual(2, second.DrawnCount);

        Assert.AreEqual(1, second.CapacityBlockedCount);
        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(5, deck.Count);
    }

    #endregion
}