using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class HandDrawPolicyTests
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
            ScriptableObject
                .CreateInstance<EnergyCardData>();

        fighterDefinition =
            ScriptableObject
                .CreateInstance<FighterData>();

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

    private void Initialize(
        int handCount = 0,
        int deckCount = 0,
        FighterAbilityType ability =
            FighterAbilityType.None)
    {
        var serialized =
            new SerializedObject(fighterDefinition);

        serialized.FindProperty("abilityType")
            .intValue = (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var fighter =
            new FighterInstance(
                0,
                fighterDefinition);

        var abilityController =
            new FighterAbilityController(fighter);

        var abilityResolver =
            new FighterAbilityResolver(
                abilityController);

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

        hand = new HandManager(
            zoneManager,
            abilityResolver);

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

    #region Policy Validation

    [Test]
    public void Policy_InvalidValue_Throws()
    {
        Initialize(deckCount: 5);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            resolver.DrawCards(
                2,
                (DrawPolicy)999));

        Assert.AreEqual(5, deck.Count);
        Assert.AreEqual(0, hand.Count);
    }

    [TestCase(DrawPolicy.RespectHandLimit)]
    [TestCase(DrawPolicy.Unrestricted)]
    public void Policy_NegativeRequest_Throws(
        DrawPolicy policy)
    {
        Initialize(deckCount: 5);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            resolver.DrawCards(-1, policy));
    }

    [TestCase(DrawPolicy.RespectHandLimit)]
    [TestCase(DrawPolicy.Unrestricted)]
    public void Policy_ZeroRequest_Completes(
        DrawPolicy policy)
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        var result = resolver.DrawCards(
            0,
            policy);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(5, deck.Count);
    }

    #endregion

    #region Allowed Count Tests

    [Test]
    public void AllowedCount_Restricted_UsesCapacity()
    {
        Initialize(handCount: 4);

        int allowed =
            resolver.GetAllowedDrawCount(
                3,
                DrawPolicy.RespectHandLimit);

        Assert.AreEqual(1, allowed);
    }

    [Test]
    public void AllowedCount_Unrestricted_UsesRequest()
    {
        Initialize(handCount: 5);

        int allowed =
            resolver.GetAllowedDrawCount(
                3,
                DrawPolicy.Unrestricted);

        Assert.AreEqual(3, allowed);
    }

    [Test]
    public void AllowedCount_DoesNotModifyState()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        resolver.GetAllowedDrawCount(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(5, deck.Count);
    }

    #endregion

    #region Unrestricted Draw Tests

    [Test]
    public void Unrestricted_EmptyHand_DrawsNormally()
    {
        Initialize(deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(2, hand.Count);
        Assert.AreEqual(3, deck.Count);
    }

    [Test]
    public void Unrestricted_FullHand_CanDraw()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(7, hand.Count);
    }

    [Test]
    public void Unrestricted_OverCapacityHand_CanDraw()
    {
        Initialize(
            handCount: 7,
            deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(9, hand.Count);
        Assert.AreEqual(4, hand.ExcessCount);
    }

    [Test]
    public void Unrestricted_Abraxas_CanExceedSeven()
    {
        Initialize(
            handCount: 7,
            deckCount: 5,
            ability:
                FighterAbilityType.IncreasedHandLimit);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(9, hand.Count);
        Assert.AreEqual(7, hand.HandLimit);
        Assert.AreEqual(2, hand.ExcessCount);
    }

    [Test]
    public void Unrestricted_ReducedLimit_DoesNotBlockDraw()
    {
        Initialize(
            handCount: 3,
            deckCount: 5);

        hand.CapacityModifiers.SetModifier(
            "test",
            -2);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(3, hand.HandLimit);
        Assert.AreEqual(2, hand.ExcessCount);
    }

    [Test]
    public void Unrestricted_ZeroLimit_DoesNotBlockDraw()
    {
        Initialize(deckCount: 5);

        hand.CapacityModifiers.SetModifier(
            "test",
            -5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(2, hand.Count);
        Assert.AreEqual(0, hand.HandLimit);
    }

    [Test]
    public void Unrestricted_NoCapacityBlockedCards()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(
            0,
            result.CapacityBlockedCount);

        Assert.IsFalse(
            result.WasCapacityLimited);

        Assert.AreEqual(
            2,
            result.AllowedCount);
    }

    [Test]
    public void Unrestricted_DoesNotAutomaticallyDiscard()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(7, hand.Count);

        Assert.AreEqual(
            0,
            zoneManager.GetZoneCount(
                0,
                CardZone.DiscardPile));
    }

    #endregion

    #region Restricted Draw Regression Tests

    [Test]
    public void Restricted_FullHand_BlocksDraw()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.RespectHandLimit);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(2, result.CapacityBlockedCount);
        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(5, deck.Count);
    }

    [Test]
    public void Restricted_PartialCapacity_ClampsDraw()
    {
        Initialize(
            handCount: 4,
            deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.RespectHandLimit);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(1, result.CapacityBlockedCount);
        Assert.AreEqual(5, hand.Count);
    }

    [Test]
    public void Restricted_OverCapacity_BlocksDraw()
    {
        Initialize(
            handCount: 7,
            deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.RespectHandLimit);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(7, hand.Count);
    }

    [Test]
    public void Restricted_Abraxas_UsesSevenCardLimit()
    {
        Initialize(
            handCount: 6,
            deckCount: 5,
            ability:
                FighterAbilityType.IncreasedHandLimit);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.RespectHandLimit);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(7, hand.Count);
    }

    [Test]
    public void LegacyOverload_RemainsCapacityAware()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.IsTrue(result.WasCapacityLimited);
    }

    #endregion

    #region Exhaustion Tests

    [Test]
    public void Unrestricted_EmptyDeck_RequiresRefresh()
    {
        Initialize(handCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(2, result.RemainingDeckDemand);
        Assert.AreEqual(0, result.CapacityBlockedCount);
        Assert.IsTrue(result.RequiresDeckRefresh);
    }

    [Test]
    public void Unrestricted_PartialDeck_RequiresRefresh()
    {
        Initialize(
            handCount: 5,
            deckCount: 1);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(1, result.RemainingDeckDemand);
        Assert.IsTrue(result.RequiresDeckRefresh);
        Assert.AreEqual(6, hand.Count);
    }

    [Test]
    public void Restricted_FullHand_DoesNotRequireRefresh()
    {
        Initialize(handCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.RespectHandLimit);

        Assert.IsFalse(result.RequiresDeckRefresh);
        Assert.AreEqual(0, result.RemainingDeckDemand);
    }

    [Test]
    public void Unrestricted_ExactDeckQuantity_Completes()
    {
        Initialize(
            handCount: 5,
            deckCount: 2);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.IsFalse(result.RequiresDeckRefresh);
        Assert.AreEqual(0, deck.Count);
        Assert.AreEqual(7, hand.Count);
    }

    #endregion

    #region Transaction Tests

    [Test]
    public void Unrestricted_PreservesDeckOrder()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        deck.Shuffle();

        var expected = deck.GetOrderedCards()
            .Take(2)
            .Select(card => card.InstanceId)
            .ToArray();

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        CollectionAssert.AreEqual(
            expected,
            result.DrawnCards
                .Select(card => card.InstanceId)
                .ToArray());
    }

    [Test]
    public void Unrestricted_DoesNotAffectOpponent()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        RegisterCards(
            5,
            CardZone.Hand,
            ownerId: 1);

        RegisterCards(
            5,
            CardZone.DrawPile,
            ownerId: 1);

        resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(
            5,
            zoneManager.GetZoneCount(
                1,
                CardZone.Hand));

        Assert.AreEqual(
            5,
            zoneManager.GetZoneCount(
                1,
                CardZone.DrawPile));
    }

    [Test]
    public void Unrestricted_ConsecutiveDraws_Accumulate()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(9, hand.Count);
        Assert.AreEqual(1, deck.Count);
    }

    [Test]
    public void MixedPolicies_RespectCurrentHandState()
    {
        Initialize(
            handCount: 4,
            deckCount: 5);

        var unrestricted = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        var restricted = resolver.DrawCards(
            2,
            DrawPolicy.RespectHandLimit);

        Assert.AreEqual(2, unrestricted.DrawnCount);
        Assert.AreEqual(0, restricted.DrawnCount);
        Assert.AreEqual(6, hand.Count);
        Assert.AreEqual(3, deck.Count);
    }

    #endregion
}