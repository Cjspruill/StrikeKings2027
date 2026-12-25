using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class DiscardRetrievalResolverTests
{
    private CardZoneManager zoneManager;
    private EnergyCardData cardDefinition;
    private FighterData fighterDefinition;

    private HandManager hand;
    private DiscardManager discard;
    private DiscardRetrievalResolver resolver;

    [SetUp]
    public void SetUp()
    {
        zoneManager = new CardZoneManager();

        cardDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        hand = CreateHand();

        discard = new DiscardManager(
            0,
            zoneManager);

        resolver = new DiscardRetrievalResolver(
            discard,
            hand);
    }

    [TearDown]
    public void TearDown()
    {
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

    private CardInstance RegisterCard(
        int instanceId,
        int ownerId = 0,
        CardZone zone = CardZone.DiscardPile)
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
            RegisterCard(
                i,
                0,
                CardZone.Hand);
        }
    }

    #region Constructor Tests

    [Test]
    public void Constructor_RejectsNullDiscard()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DiscardRetrievalResolver(null, hand));
    }

    [Test]
    public void Constructor_RejectsNullHand()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DiscardRetrievalResolver(discard, null));
    }

    [Test]
    public void Constructor_RejectsMismatchedOwners()
    {
        var otherDiscard =
            new DiscardManager(1, zoneManager);

        Assert.Throws<ArgumentException>(() =>
            new DiscardRetrievalResolver(
                otherDiscard,
                hand));
    }

    [Test]
    public void Constructor_RejectsMismatchedRegistries()
    {
        var otherDiscard =
            new DiscardManager(
                0,
                new CardZoneManager());

        Assert.Throws<ArgumentException>(() =>
            new DiscardRetrievalResolver(
                otherDiscard,
                hand));
    }

    [Test]
    public void OwnerId_MatchesAssociatedManagers()
    {
        Assert.AreEqual(0, resolver.OwnerId);
    }

    #endregion

    #region Retrieval Tests

    [Test]
    public void CanRetrieveCard_ValidCard_ReturnsTrue()
    {
        RegisterCard(100);

        Assert.IsTrue(
            resolver.CanRetrieveCard(100));
    }

    [Test]
    public void CanRetrieveCard_DoesNotModifyState()
    {
        RegisterCard(100);

        Assert.IsTrue(
            resolver.CanRetrieveCard(100));

        Assert.AreEqual(1, discard.Count);
        Assert.AreEqual(0, hand.Count);
    }

    [Test]
    public void Retrieve_TransfersCardToHand()
    {
        var expected = RegisterCard(100);

        Assert.IsTrue(
            resolver.TryRetrieveCard(
                100,
                out var card));

        Assert.AreSame(expected, card);

        Assert.AreEqual(
            CardZone.Hand,
            zoneManager.GetZone(100));

        Assert.AreEqual(0, discard.Count);
        Assert.AreEqual(1, hand.Count);
    }

    [Test]
    public void Retrieve_RejectsUnknownCard()
    {
        Assert.IsFalse(
            resolver.TryRetrieveCard(
                999,
                out var card));

        Assert.IsNull(card);
    }

    [Test]
    public void Retrieve_RejectsOtherOwner()
    {
        RegisterCard(100, 1);

        Assert.IsFalse(
            resolver.TryRetrieveCard(
                100,
                out var card));

        Assert.IsNull(card);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zoneManager.GetZone(100));
    }

    [Test]
    public void Retrieve_RejectsOtherZone()
    {
        RegisterCard(
            100,
            0,
            CardZone.DrawPile);

        Assert.IsFalse(
            resolver.TryRetrieveCard(
                100,
                out var card));

        Assert.IsNull(card);
    }

    [Test]
    public void Retrieve_CannotRetrieveSameCardTwice()
    {
        RegisterCard(100);

        Assert.IsTrue(
            resolver.TryRetrieveCard(
                100,
                out _));

        Assert.IsFalse(
            resolver.TryRetrieveCard(
                100,
                out _));

        Assert.AreEqual(1, hand.Count);
    }

    #endregion

    #region Capacity Tests

    [Test]
    public void Retrieve_FullHand_IsRejected()
    {
        PopulateHand(5);
        RegisterCard(100);

        Assert.IsFalse(
            resolver.TryRetrieveCard(
                100,
                out var card));

        Assert.IsNull(card);
        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(1, discard.Count);
    }

    [Test]
    public void Retrieve_OverCapacityHand_IsRejected()
    {
        PopulateHand(7);
        RegisterCard(100);

        Assert.IsFalse(
            resolver.TryRetrieveCard(
                100,
                out _));

        Assert.AreEqual(7, hand.Count);
        Assert.AreEqual(1, discard.Count);
    }

    [Test]
    public void Retrieve_UsesReducedEffectiveCapacity()
    {
        PopulateHand(3);
        RegisterCard(100);

        hand.CapacityModifiers.SetModifier(
            "effect_a",
            -2);

        Assert.IsFalse(
            resolver.TryRetrieveCard(
                100,
                out _));

        Assert.AreEqual(3, hand.HandLimit);
        Assert.AreEqual(1, discard.Count);
    }

    [Test]
    public void Retrieve_UsesIncreasedEffectiveCapacity()
    {
        PopulateHand(5);
        RegisterCard(100);

        hand.CapacityModifiers.SetModifier(
            "effect_a",
            1);

        Assert.IsTrue(
            resolver.TryRetrieveCard(
                100,
                out _));

        Assert.AreEqual(6, hand.Count);
    }

    [Test]
    public void Retrieve_Abraxas_UsesSevenCardCapacity()
    {
        PopulateHand(6);
        RegisterCard(100);

        var abraxasHand = CreateHand(
            ability: FighterAbilityType.IncreasedHandLimit);

        var abraxasResolver =
            new DiscardRetrievalResolver(
                discard,
                abraxasHand);

        Assert.IsTrue(
            abraxasResolver.TryRetrieveCard(
                100,
                out _));

        Assert.AreEqual(7, abraxasHand.Count);
    }

    [Test]
    public void Retrieve_SequentialRequestsRespectCapacity()
    {
        PopulateHand(4);

        RegisterCard(100);
        RegisterCard(101);

        Assert.IsTrue(
            resolver.TryRetrieveCard(
                100,
                out _));

        Assert.IsFalse(
            resolver.TryRetrieveCard(
                101,
                out _));

        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(1, discard.Count);
    }

    #endregion

    #region Transaction Tests

    [Test]
    public void Retrieve_PublishesSingleTransaction()
    {
        RegisterCard(100);

        int transactionCount = 0;

        zoneManager.OnTransactionCommitted += changes =>
        {
            transactionCount++;
        };

        Assert.IsTrue(
            resolver.TryRetrieveCard(
                100,
                out _));

        Assert.AreEqual(1, transactionCount);
    }

    [Test]
    public void Retrieve_RejectedDuringNotification()
    {
        RegisterCard(100);

        bool attempted = false;
        bool succeeded = true;

        zoneManager.OnTransactionCommitted += changes =>
        {
            attempted = true;

            succeeded = resolver.TryRetrieveCard(
                100,
                out _);
        };

        RegisterCard(101, 1);

        Assert.IsTrue(attempted);
        Assert.IsFalse(succeeded);

        Assert.AreEqual(0, hand.Count);
        Assert.AreEqual(1, discard.Count);
    }

    [Test]
    public void Retrieve_PreservesRegisteredCardCount()
    {
        RegisterCard(100);

        int originalCount =
            zoneManager.RegisteredCardCount;

        Assert.IsTrue(
            resolver.TryRetrieveCard(
                100,
                out _));

        Assert.AreEqual(
            originalCount,
            zoneManager.RegisteredCardCount);
    }

    #endregion
}