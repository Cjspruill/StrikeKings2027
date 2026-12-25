using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class HandManagerTests
{
    private CardZoneManager zoneManager;
    private EnergyCardData cardDefinition;
    private FighterData fighterDefinition;

    [SetUp]
    public void SetUp()
    {
        zoneManager = new CardZoneManager();

        cardDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(
            cardDefinition);

        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);
    }

    private FighterAbilityResolver CreateResolver(
        FighterAbilityType ability =
            FighterAbilityType.None,
        int ownerId = 0)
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

        return new FighterAbilityResolver(controller);
    }

    private HandManager CreateHand(
        FighterAbilityType ability =
            FighterAbilityType.None,
        int ownerId = 0)
    {
        return new HandManager(
            zoneManager,
            CreateResolver(ability, ownerId));
    }

    private CardInstance RegisterCard(
        int instanceId,
        int ownerId = 0,
        CardZone zone = CardZone.Hand)
    {
        var card = new CardInstance(
            instanceId,
            ownerId,
            cardDefinition);

        zoneManager.RegisterCard(card, zone);

        return card;
    }

    private void PopulateHand(int count)
    {
        for (int i = 1; i <= count; i++)
        {
            RegisterCard(i);
        }
    }

    #region Constructor Tests

    [Test]
    public void Constructor_RejectsNullZoneManager()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new HandManager(
                null,
                CreateResolver()));
    }

    [Test]
    public void Constructor_RejectsNullAbilityResolver()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new HandManager(
                zoneManager,
                null));
    }

    [Test]
    public void OwnerId_MatchesFighterOwner()
    {
        var hand = CreateHand(ownerId: 3);

        Assert.AreEqual(3, hand.OwnerId);
    }

    #endregion

    #region Capacity Tests

    [Test]
    public void StandardFighter_HasFiveCardLimit()
    {
        var hand = CreateHand();

        Assert.AreEqual(5, hand.BaseHandLimit);
        Assert.AreEqual(5, hand.HandLimit);
    }

    [Test]
    public void Abraxas_HasSevenCardLimit()
    {
        var hand = CreateHand(
            FighterAbilityType.IncreasedHandLimit);

        Assert.AreEqual(7, hand.BaseHandLimit);
        Assert.AreEqual(7, hand.HandLimit);
    }

    [Test]
    public void EmptyHand_HasFullAvailableCapacity()
    {
        var hand = CreateHand();

        Assert.AreEqual(0, hand.Count);
        Assert.AreEqual(5, hand.AvailableCapacity);

        Assert.IsTrue(hand.IsEmpty);
        Assert.IsFalse(hand.IsFull);
        Assert.IsFalse(hand.IsOverCapacity);
    }

    [Test]
    public void PartialHand_ReturnsRemainingCapacity()
    {
        PopulateHand(3);

        var hand = CreateHand();

        Assert.AreEqual(3, hand.Count);
        Assert.AreEqual(2, hand.AvailableCapacity);

        Assert.IsFalse(hand.IsEmpty);
        Assert.IsFalse(hand.IsFull);
    }

    [Test]
    public void FullHand_HasZeroAvailableCapacity()
    {
        PopulateHand(5);

        var hand = CreateHand();

        Assert.AreEqual(0, hand.AvailableCapacity);
        Assert.AreEqual(0, hand.ExcessCount);

        Assert.IsTrue(hand.IsFull);
        Assert.IsFalse(hand.IsOverCapacity);
    }

    [Test]
    public void OverCapacityHand_ReportsExcess()
    {
        PopulateHand(7);

        var hand = CreateHand();

        Assert.AreEqual(7, hand.Count);
        Assert.AreEqual(0, hand.AvailableCapacity);
        Assert.AreEqual(2, hand.ExcessCount);

        Assert.IsTrue(hand.IsFull);
        Assert.IsTrue(hand.IsOverCapacity);
    }

    [Test]
    public void Abraxas_FiveCards_IsNotFull()
    {
        PopulateHand(5);

        var hand = CreateHand(
            FighterAbilityType.IncreasedHandLimit);

        Assert.AreEqual(2, hand.AvailableCapacity);
        Assert.IsFalse(hand.IsFull);
    }

    [Test]
    public void Abraxas_SevenCards_IsFull()
    {
        PopulateHand(7);

        var hand = CreateHand(
            FighterAbilityType.IncreasedHandLimit);

        Assert.AreEqual(0, hand.AvailableCapacity);
        Assert.IsTrue(hand.IsFull);
        Assert.IsFalse(hand.IsOverCapacity);
    }

    #endregion

    #region Membership Tests

    [Test]
    public void Hand_ExcludesOtherOwners()
    {
        RegisterCard(1, 0);
        RegisterCard(2, 1);
        RegisterCard(3, 0);

        var hand = CreateHand();

        Assert.AreEqual(2, hand.Count);

        CollectionAssert.AreEqual(
            new[] { 1, 3 },
            hand.GetCards()
                .Select(card => card.InstanceId)
                .ToArray());
    }

    [Test]
    public void Hand_ExcludesOtherZones()
    {
        RegisterCard(1);

        RegisterCard(
            2, 0, CardZone.DrawPile);

        RegisterCard(
            3, 0, CardZone.DiscardPile);

        var hand = CreateHand();

        Assert.AreEqual(1, hand.Count);
        Assert.AreEqual(1, hand.GetCards().Count);
    }

    [Test]
    public void ContainsCard_ReturnsTrueForOwnedCard()
    {
        RegisterCard(1);

        var hand = CreateHand();

        Assert.IsTrue(hand.ContainsCard(1));
    }

    [Test]
    public void ContainsCard_RejectsOtherOwner()
    {
        RegisterCard(1, 1);

        var hand = CreateHand();

        Assert.IsFalse(hand.ContainsCard(1));
    }

    [Test]
    public void ContainsCard_RejectsOtherZone()
    {
        RegisterCard(
            1, 0, CardZone.DrawPile);

        var hand = CreateHand();

        Assert.IsFalse(hand.ContainsCard(1));
    }

    [Test]
    public void ContainsCard_RejectsUnknownCard()
    {
        var hand = CreateHand();

        Assert.IsFalse(hand.ContainsCard(999));
    }

    [Test]
    public void GetCards_ReturnsIndependentSnapshot()
    {
        RegisterCard(1);

        var hand = CreateHand();

        var snapshot = hand.GetCards();

        RegisterCard(2);

        Assert.AreEqual(1, snapshot.Count);
        Assert.AreEqual(2, hand.GetCards().Count);
    }

    #endregion

    #region Capacity Validation Tests

    [Test]
    public void CanAcceptCards_RejectsNegativeQuantity()
    {
        var hand = CreateHand();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            hand.CanAcceptCards(-1));
    }

    [Test]
    public void CanAcceptCards_ZeroQuantity_ReturnsTrue()
    {
        PopulateHand(5);

        var hand = CreateHand();

        Assert.IsTrue(hand.CanAcceptCards(0));
    }

    [Test]
    public void CanAcceptCards_WithinCapacity_ReturnsTrue()
    {
        PopulateHand(3);

        var hand = CreateHand();

        Assert.IsTrue(hand.CanAcceptCards(2));
    }

    [Test]
    public void CanAcceptCards_ExceedsCapacity_ReturnsFalse()
    {
        PopulateHand(3);

        var hand = CreateHand();

        Assert.IsFalse(hand.CanAcceptCards(3));
    }

    [Test]
    public void GetAcceptableCardCount_RejectsNegativeQuantity()
    {
        var hand = CreateHand();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            hand.GetAcceptableCardCount(-1));
    }

    [Test]
    public void GetAcceptableCardCount_ClampsToCapacity()
    {
        PopulateHand(3);

        var hand = CreateHand();

        Assert.AreEqual(
            2,
            hand.GetAcceptableCardCount(5));
    }

    [Test]
    public void GetAcceptableCardCount_PreservesSmallerRequest()
    {
        var hand = CreateHand();

        Assert.AreEqual(
            2,
            hand.GetAcceptableCardCount(2));
    }

    [Test]
    public void GetAcceptableCardCount_FullHand_ReturnsZero()
    {
        PopulateHand(5);

        var hand = CreateHand();

        Assert.AreEqual(
            0,
            hand.GetAcceptableCardCount(2));
    }

    [Test]
    public void GetAcceptableCardCount_OverCapacity_ReturnsZero()
    {
        PopulateHand(7);

        var hand = CreateHand();

        Assert.AreEqual(
            0,
            hand.GetAcceptableCardCount(2));
    }

    #endregion

    #region Synchronization Tests

    [Test]
    public void Hand_RecognizesIncomingTransfer()
    {
        RegisterCard(
            1, 0, CardZone.DrawPile);

        var hand = CreateHand();

        Assert.IsTrue(
            zoneManager.TryTransferCard(
                1,
                CardZone.DrawPile,
                CardZone.Hand));

        Assert.AreEqual(1, hand.Count);
        Assert.IsTrue(hand.ContainsCard(1));
    }

    [Test]
    public void Hand_RecognizesOutgoingTransfer()
    {
        RegisterCard(1);

        var hand = CreateHand();

        Assert.IsTrue(
            zoneManager.TryTransferCard(
                1,
                CardZone.Hand,
                CardZone.DiscardPile));

        Assert.AreEqual(0, hand.Count);
        Assert.IsFalse(hand.ContainsCard(1));
    }

    [Test]
    public void Hand_RecognizesDeckDrawTransaction()
    {
        RegisterCard(
            1, 0, CardZone.DrawPile);

        RegisterCard(
            2, 0, CardZone.DrawPile);

        var hand = CreateHand();

        using var deck = new DeckManager(
            0,
            zoneManager,
            new System.Random(42));

        DrawResult result = deck.DrawCards(2);

        Assert.IsTrue(result.IsComplete);

        Assert.AreEqual(2, hand.Count);
        Assert.AreEqual(3, hand.AvailableCapacity);
        Assert.AreEqual(0, deck.Count);
    }

    #endregion

    #region Capacity Modifier Integration Tests

    [Test]
    public void Modifier_DoesNotChangeBaseHandLimit()
    {
        var hand = CreateHand();

        hand.CapacityModifiers.SetModifier(
            "effect_a", -2);

        Assert.AreEqual(5, hand.BaseHandLimit);
        Assert.AreEqual(3, hand.HandLimit);
    }

    [Test]
    public void Abraxas_ModifierUsesSevenCardBase()
    {
        var hand = CreateHand(
            FighterAbilityType.IncreasedHandLimit);

        hand.CapacityModifiers.SetModifier(
            "effect_a", -2);

        Assert.AreEqual(7, hand.BaseHandLimit);
        Assert.AreEqual(5, hand.HandLimit);
    }

    [Test]
    public void Modifier_UpdatesAvailableCapacity()
    {
        PopulateHand(3);

        var hand = CreateHand();

        hand.CapacityModifiers.SetModifier(
            "effect_a", -1);

        Assert.AreEqual(4, hand.HandLimit);
        Assert.AreEqual(1, hand.AvailableCapacity);
    }

    [Test]
    public void ReducedCapacity_DoesNotDiscardCards()
    {
        PopulateHand(5);

        var hand = CreateHand();

        hand.CapacityModifiers.SetModifier(
            "effect_a", -2);

        Assert.AreEqual(3, hand.HandLimit);
        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(2, hand.ExcessCount);

        Assert.AreEqual(
            0,
            zoneManager.GetZoneCount(
                0,
                CardZone.DiscardPile));
    }

    [Test]
    public void ReducedCapacity_ReportsOverCapacity()
    {
        PopulateHand(5);

        var hand = CreateHand();

        hand.CapacityModifiers.SetModifier(
            "effect_a", -2);

        Assert.IsTrue(hand.IsFull);
        Assert.IsTrue(hand.IsOverCapacity);

        Assert.AreEqual(0, hand.AvailableCapacity);
    }

    [Test]
    public void RemovingModifier_RestoresBaseCapacity()
    {
        var hand = CreateHand(
            FighterAbilityType.IncreasedHandLimit);

        hand.CapacityModifiers.SetModifier(
            "effect_a", -3);

        Assert.AreEqual(4, hand.HandLimit);

        hand.CapacityModifiers.RemoveModifier(
            "effect_a");

        Assert.AreEqual(7, hand.HandLimit);
    }

    [Test]
    public void ZeroEffectiveLimit_RejectsIncomingCards()
    {
        var hand = CreateHand();

        hand.CapacityModifiers.SetModifier(
            "effect_a", -10);

        Assert.AreEqual(0, hand.HandLimit);

        Assert.IsTrue(hand.IsEmpty);
        Assert.IsTrue(hand.IsFull);

        Assert.IsFalse(hand.CanAcceptCards(1));
    }

    [Test]
    public void PositiveModifier_AllowsAdditionalCards()
    {
        PopulateHand(5);

        var hand = CreateHand();

        hand.CapacityModifiers.SetModifier(
            "effect_a", 2);

        Assert.AreEqual(7, hand.HandLimit);
        Assert.AreEqual(2, hand.AvailableCapacity);

        Assert.IsTrue(hand.CanAcceptCards(2));
    }

    [Test]
    public void AcceptableCardCount_UsesEffectiveLimit()
    {
        PopulateHand(2);

        var hand = CreateHand();

        hand.CapacityModifiers.SetModifier(
            "effect_a", -2);

        Assert.AreEqual(
            1,
            hand.GetAcceptableCardCount(5));
    }

    [Test]
    public void CapacityModifiers_AreIsolatedPerHand()
    {
        var first = CreateHand(ownerId: 0);
        var second = CreateHand(ownerId: 1);

        first.CapacityModifiers.SetModifier(
            "effect_a", -2);

        Assert.AreEqual(3, first.HandLimit);
        Assert.AreEqual(5, second.HandLimit);

        Assert.AreEqual(
            0,
            second.CapacityModifiers.Count);
    }

    #endregion
}