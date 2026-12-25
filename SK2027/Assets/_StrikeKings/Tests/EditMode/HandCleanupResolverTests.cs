using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class HandCleanupResolverTests
{
    private CardZoneManager zones;

    private FighterData fighterDefinition;
    private EnergyCardData cardDefinition;

    private PlayerState player;

    private HandManager hand;
    private DiscardManager discard;
    private HandCleanupResolver resolver;

    private int nextId;

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        cardDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);

        UnityEngine.Object.DestroyImmediate(
            cardDefinition);
    }

    private void Initialize(
        int handCount = 0,
        FighterAbilityType ability =
            FighterAbilityType.None)
    {
        var serialized =
            new SerializedObject(fighterDefinition);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        player = new PlayerState(
            0,
            fighterDefinition,
            zones);

        for (int i = 0; i < handCount; i++)
        {
            RegisterCard(CardZone.Hand);
        }

        hand = new HandManager(
            zones,
            player.AbilityResolver);

        discard = new DiscardManager(
            0,
            zones);

        resolver = new HandCleanupResolver(
            hand,
            discard);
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

    private int[] SelectCards(int count)
    {
        return hand.GetCards()
            .Take(count)
            .Select(card => card.InstanceId)
            .ToArray();
    }

    #region Constructor Tests

    [Test]
    public void Constructor_NullHand_Throws()
    {
        Initialize();

        Assert.Throws<ArgumentNullException>(() =>
            new HandCleanupResolver(null, discard));
    }

    [Test]
    public void Constructor_NullDiscard_Throws()
    {
        Initialize();

        Assert.Throws<ArgumentNullException>(() =>
            new HandCleanupResolver(hand, null));
    }

    [Test]
    public void Constructor_DifferentOwners_Throws()
    {
        Initialize();

        var otherDiscard =
            new DiscardManager(1, zones);

        Assert.Throws<ArgumentException>(() =>
            new HandCleanupResolver(
                hand,
                otherDiscard));
    }

    [Test]
    public void Constructor_DifferentRegistries_Throws()
    {
        Initialize();

        var otherDiscard =
            new DiscardManager(
                0,
                new CardZoneManager());

        Assert.Throws<ArgumentException>(() =>
            new HandCleanupResolver(
                hand,
                otherDiscard));
    }

    [Test]
    public void OwnerId_MatchesHandOwner()
    {
        Initialize();

        Assert.AreEqual(0, resolver.OwnerId);
    }

    #endregion

    #region Cleanup Requirement Tests

    [TestCase(0, 0)]
    [TestCase(4, 0)]
    [TestCase(5, 0)]
    [TestCase(6, 1)]
    [TestCase(8, 3)]
    [TestCase(10, 5)]
    public void StandardFighter_RequiredDiscardCount(
        int handCount,
        int expected)
    {
        Initialize(handCount);

        Assert.AreEqual(
            expected,
            resolver.RequiredDiscardCount);

        Assert.AreEqual(
            expected > 0,
            resolver.RequiresCleanup);
    }

    [TestCase(5, 0)]
    [TestCase(7, 0)]
    [TestCase(8, 1)]
    [TestCase(10, 3)]
    public void Abraxas_RequiredDiscardCount(
        int handCount,
        int expected)
    {
        Initialize(
            handCount,
            FighterAbilityType.IncreasedHandLimit);

        Assert.AreEqual(7, resolver.HandLimit);

        Assert.AreEqual(
            expected,
            resolver.RequiredDiscardCount);
    }

    [Test]
    public void ReducedHandLimit_IncreasesRequiredDiscard()
    {
        Initialize(5);

        hand.CapacityModifiers.SetModifier(
            "test",
            -2);

        Assert.AreEqual(3, resolver.HandLimit);
        Assert.AreEqual(2, resolver.RequiredDiscardCount);
    }

    [Test]
    public void IncreasedHandLimit_ReducesRequiredDiscard()
    {
        Initialize(8);

        hand.CapacityModifiers.SetModifier(
            "test",
            2);

        Assert.AreEqual(7, resolver.HandLimit);
        Assert.AreEqual(1, resolver.RequiredDiscardCount);
    }

    [Test]
    public void RemovedModifier_RecalculatesRequirement()
    {
        Initialize(7);

        hand.CapacityModifiers.SetModifier(
            "test",
            2);

        Assert.IsFalse(resolver.RequiresCleanup);

        hand.CapacityModifiers.RemoveModifier("test");

        Assert.IsTrue(resolver.RequiresCleanup);
        Assert.AreEqual(2, resolver.RequiredDiscardCount);
    }

    #endregion

    #region No Cleanup Required

    [TestCase(0)]
    [TestCase(4)]
    [TestCase(5)]
    public void NoExcess_EmptySelection_Completes(
        int handCount)
    {
        Initialize(handCount);

        var result = resolver.ResolveCleanup(
            Array.Empty<int>());

        Assert.AreEqual(
            HandCleanupOutcome.NoCleanupRequired,
            result.Outcome);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(0, result.DiscardedCount);
        Assert.AreEqual(handCount, hand.Count);
    }

    [Test]
    public void NoExcess_NonEmptySelection_IsRejected()
    {
        Initialize(5);

        var result = resolver.ResolveCleanup(
            SelectCards(1));

        Assert.IsTrue(result.SelectionRejected);
        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(0, discard.Count);
    }

    #endregion

    #region Selection Validation Tests

    [Test]
    public void NullSelection_IsRejected()
    {
        Initialize(7);

        Assert.IsFalse(
            resolver.CanResolveCleanup(null));

        var result =
            resolver.ResolveCleanup(null);

        Assert.IsTrue(result.SelectionRejected);
        Assert.AreEqual(7, hand.Count);
    }

    [Test]
    public void EmptySelection_WithExcess_IsRejected()
    {
        Initialize(7);

        var result = resolver.ResolveCleanup(
            Array.Empty<int>());

        Assert.IsTrue(result.SelectionRejected);
        Assert.AreEqual(7, hand.Count);
    }

    [Test]
    public void InsufficientSelection_IsRejected()
    {
        Initialize(8);

        var result = resolver.ResolveCleanup(
            SelectCards(2));

        Assert.IsTrue(result.SelectionRejected);
        Assert.AreEqual(8, hand.Count);
        Assert.AreEqual(0, discard.Count);
    }

    [Test]
    public void ExcessiveSelection_IsRejected()
    {
        Initialize(8);

        var result = resolver.ResolveCleanup(
            SelectCards(4));

        Assert.IsTrue(result.SelectionRejected);
        Assert.AreEqual(8, hand.Count);
        Assert.AreEqual(0, discard.Count);
    }

    [Test]
    public void DuplicateSelection_IsRejected()
    {
        Initialize(7);

        int id = SelectCards(1)[0];

        var result = resolver.ResolveCleanup(
            new[] { id, id });

        Assert.IsTrue(result.SelectionRejected);
        Assert.AreEqual(7, hand.Count);
        Assert.AreEqual(0, discard.Count);
    }

    [Test]
    public void UnknownCard_IsRejected()
    {
        Initialize(6);

        var result = resolver.ResolveCleanup(
            new[] { int.MaxValue });

        Assert.IsTrue(result.SelectionRejected);
        Assert.AreEqual(6, hand.Count);
    }

    [Test]
    public void OpponentCard_IsRejected()
    {
        Initialize(6);

        var opponentCard =
            RegisterCard(CardZone.Hand, 1);

        var result = resolver.ResolveCleanup(
            new[] { opponentCard.InstanceId });

        Assert.IsTrue(result.SelectionRejected);
        Assert.AreEqual(6, hand.Count);
        Assert.AreEqual(0, discard.Count);
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.DiscardPile)]
    [TestCase(CardZone.Energy)]
    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void CardOutsideHand_IsRejected(
        CardZone zone)
    {
        Initialize(6);

        var card = RegisterCard(zone);

        var result = resolver.ResolveCleanup(
            new[] { card.InstanceId });

        Assert.IsTrue(result.SelectionRejected);
        Assert.AreEqual(6, hand.Count);
        Assert.AreEqual(zone, zones.GetZone(card.InstanceId));
    }

    [Test]
    public void MixedValidAndInvalidSelection_IsAtomic()
    {
        Initialize(7);

        int validId = SelectCards(1)[0];

        var result = resolver.ResolveCleanup(
            new[] { validId, int.MaxValue });

        Assert.IsTrue(result.SelectionRejected);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(validId));

        Assert.AreEqual(7, hand.Count);
        Assert.AreEqual(0, discard.Count);
    }

    [Test]
    public void CanResolveCleanup_DoesNotModifyState()
    {
        Initialize(8);

        Assert.IsTrue(
            resolver.CanResolveCleanup(
                SelectCards(3)));

        Assert.AreEqual(8, hand.Count);
        Assert.AreEqual(0, discard.Count);
    }

    #endregion

    #region Successful Cleanup Tests

    [Test]
    public void Cleanup_StandardFighter_ReducesHandToFive()
    {
        Initialize(8);

        var result = resolver.ResolveCleanup(
            SelectCards(3));

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(3, discard.Count);
    }

    [Test]
    public void Cleanup_Abraxas_ReducesHandToSeven()
    {
        Initialize(
            10,
            FighterAbilityType.IncreasedHandLimit);

        var result = resolver.ResolveCleanup(
            SelectCards(3));

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(7, hand.Count);
        Assert.AreEqual(3, discard.Count);
    }

    [Test]
    public void Cleanup_ModifiedLimit_IsRespected()
    {
        Initialize(7);

        hand.CapacityModifiers.SetModifier(
            "test",
            -2);

        var result = resolver.ResolveCleanup(
            SelectCards(4));

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(3, hand.Count);
        Assert.AreEqual(4, discard.Count);
    }

    [Test]
    public void Cleanup_ZeroLimit_DiscardsEntireHand()
    {
        Initialize(5);

        hand.CapacityModifiers.SetModifier(
            "test",
            -5);

        var result = resolver.ResolveCleanup(
            SelectCards(5));

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(0, hand.Count);
        Assert.AreEqual(5, discard.Count);
    }

    [Test]
    public void Cleanup_OnlySelectedCardsAreDiscarded()
    {
        Initialize(8);

        var selectedIds = SelectCards(3);

        var unselectedIds = hand.GetCards()
            .Select(card => card.InstanceId)
            .Except(selectedIds)
            .ToArray();

        resolver.ResolveCleanup(selectedIds);

        foreach (int id in selectedIds)
        {
            Assert.AreEqual(
                CardZone.DiscardPile,
                zones.GetZone(id));
        }

        foreach (int id in unselectedIds)
        {
            Assert.AreEqual(
                CardZone.Hand,
                zones.GetZone(id));
        }
    }

    [Test]
    public void Cleanup_PreservesExistingDiscardCards()
    {
        Initialize(7);

        var existing =
            RegisterCard(CardZone.DiscardPile);

        resolver.ResolveCleanup(
            SelectCards(2));

        Assert.AreEqual(3, discard.Count);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zones.GetZone(existing.InstanceId));
    }

    [Test]
    public void Cleanup_OpponentHandIsUnaffected()
    {
        Initialize(7);

        RegisterCard(CardZone.Hand, 1);
        RegisterCard(CardZone.Hand, 1);

        resolver.ResolveCleanup(
            SelectCards(2));

        Assert.AreEqual(
            2,
            zones.GetZoneCount(
                1,
                CardZone.Hand));
    }

    [Test]
    public void Cleanup_RepeatedRequest_DoesNotDiscardAgain()
    {
        Initialize(7);

        var selection = SelectCards(2);

        var first =
            resolver.ResolveCleanup(selection);

        var second =
            resolver.ResolveCleanup(selection);

        Assert.IsTrue(first.IsComplete);
        Assert.IsTrue(second.SelectionRejected);
        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(2, discard.Count);
    }

    #endregion

    #region Result Tests

    [Test]
    public void Result_ReportsCorrectCounts()
    {
        Initialize(8);

        var result = resolver.ResolveCleanup(
            SelectCards(3));

        Assert.AreEqual(8, result.HandCountBefore);
        Assert.AreEqual(5, result.HandCountAfter);
        Assert.AreEqual(5, result.HandLimit);
        Assert.AreEqual(3, result.RequiredDiscardCount);
        Assert.AreEqual(3, result.DiscardedCount);
        Assert.AreEqual(0, result.RemainingExcessCount);
    }

    [Test]
    public void Result_InvalidSelection_ReportsRemainingExcess()
    {
        Initialize(8);

        var result = resolver.ResolveCleanup(
            SelectCards(1));

        Assert.IsFalse(result.IsComplete);
        Assert.AreEqual(3, result.RemainingExcessCount);
        Assert.AreEqual(0, result.DiscardedCount);
    }

    [Test]
    public void Result_DiscardedCards_MatchSelection()
    {
        Initialize(8);

        var selectedIds = SelectCards(3);

        var result =
            resolver.ResolveCleanup(selectedIds);

        CollectionAssert.AreEqual(
            selectedIds,
            result.DiscardedCards
                .Select(card => card.InstanceId)
                .ToArray());
    }

    [Test]
    public void Result_DiscardedCards_AreReadOnly()
    {
        Initialize(7);

        var result = resolver.ResolveCleanup(
            SelectCards(2));

        var collection =
            (IList<CardInstance>)result.DiscardedCards;

        Assert.Throws<NotSupportedException>(() =>
            collection.Clear());
    }

    [Test]
    public void Result_PreviousCounts_RemainUnchanged()
    {
        Initialize(7);

        var result = resolver.ResolveCleanup(
            SelectCards(2));

        RegisterCard(CardZone.Hand);

        Assert.AreEqual(5, result.HandCountAfter);
        Assert.AreEqual(6, hand.Count);
        Assert.IsTrue(result.IsComplete);
    }

    #endregion

    #region Transaction Tests

    [Test]
    public void Cleanup_PublishesSingleTransaction()
    {
        Initialize(8);

        int transactionCount = 0;
        int changedCardCount = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactionCount++;
            changedCardCount = changes.Count;
        };

        resolver.ResolveCleanup(
            SelectCards(3));

        Assert.AreEqual(1, transactionCount);
        Assert.AreEqual(3, changedCardCount);
    }

    [Test]
    public void Cleanup_Notification_ObservesCommittedState()
    {
        Initialize(8);

        int observedHandCount = -1;
        int observedDiscardCount = -1;

        zones.OnTransactionCommitted += changes =>
        {
            observedHandCount = hand.Count;
            observedDiscardCount = discard.Count;
        };

        resolver.ResolveCleanup(
            SelectCards(3));

        Assert.AreEqual(5, observedHandCount);
        Assert.AreEqual(3, observedDiscardCount);
    }

    [Test]
    public void InvalidCleanup_DoesNotPublishTransaction()
    {
        Initialize(8);

        int transactionCount = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactionCount++;
        };

        resolver.ResolveCleanup(
            SelectCards(1));

        Assert.AreEqual(0, transactionCount);
    }

    [Test]
    public void Cleanup_DuringPublication_IsRejected()
    {
        Initialize(8);

        var selection = SelectCards(3);

        var trigger =
            RegisterCard(CardZone.DrawPile);

        HandCleanupResult nestedResult = null;

        zones.OnTransactionCommitted += changes =>
        {
            nestedResult =
                resolver.ResolveCleanup(selection);
        };

        bool committed = zones.TryTransferCard(
            trigger.InstanceId,
            CardZone.DrawPile,
            CardZone.DiscardPile);

        Assert.IsTrue(committed);
        Assert.IsNotNull(nestedResult);
        Assert.IsTrue(nestedResult.TransactionRejected);
        Assert.AreEqual(8, hand.Count);
        Assert.AreEqual(1, discard.Count);
    }

    [Test]
    public void Cleanup_AfterRejectedTransaction_CanRetry()
    {
        Initialize(7);

        var selection = SelectCards(2);

        var trigger =
            RegisterCard(CardZone.DrawPile);

        Action<IReadOnlyList<CardZoneChange>> callback =
            changes =>
            {
                resolver.ResolveCleanup(selection);
            };

        zones.OnTransactionCommitted += callback;

        zones.TryTransferCard(
            trigger.InstanceId,
            CardZone.DrawPile,
            CardZone.DiscardPile);

        zones.OnTransactionCommitted -= callback;

        var result =
            resolver.ResolveCleanup(selection);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(5, hand.Count);
    }

    #endregion
}