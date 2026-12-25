using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class DiscardManagerTests
{
    private CardZoneManager zoneManager;
    private EnergyCardData cardDefinition;

    [SetUp]
    public void SetUp()
    {
        zoneManager = new CardZoneManager();

        cardDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(
            cardDefinition);
    }

    private DiscardManager CreateDiscard(
        int ownerId = 0)
    {
        return new DiscardManager(
            ownerId,
            zoneManager);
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

    #region Constructor Tests

    [Test]
    public void Constructor_RejectsNegativeOwner()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DiscardManager(-1, zoneManager));
    }

    [Test]
    public void Constructor_RejectsNullZoneManager()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DiscardManager(0, null));
    }

    [Test]
    public void OwnerId_MatchesConstructor()
    {
        var discard = CreateDiscard(3);

        Assert.AreEqual(3, discard.OwnerId);
    }

    #endregion

    #region Membership Tests

    [Test]
    public void EmptyDiscard_HasZeroCount()
    {
        var discard = CreateDiscard();

        Assert.AreEqual(0, discard.Count);
        Assert.IsTrue(discard.IsEmpty);
        Assert.AreEqual(0, discard.GetCards().Count);
    }

    [Test]
    public void Count_IncludesOwnedDiscardCards()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);
        RegisterCard(2, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        Assert.AreEqual(2, discard.Count);
        Assert.IsFalse(discard.IsEmpty);
    }

    [Test]
    public void Count_ExcludesOtherOwners()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);
        RegisterCard(2, 1, CardZone.DiscardPile);

        var discard = CreateDiscard();

        Assert.AreEqual(1, discard.Count);
    }

    [Test]
    public void Count_ExcludesOtherZones()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);
        RegisterCard(2, 0, CardZone.Hand);
        RegisterCard(3, 0, CardZone.DrawPile);

        var discard = CreateDiscard();

        Assert.AreEqual(1, discard.Count);
    }

    [Test]
    public void ContainsCard_RecognizesOwnedDiscard()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        Assert.IsTrue(discard.ContainsCard(1));
    }

    [Test]
    public void ContainsCard_RejectsOtherOwner()
    {
        RegisterCard(1, 1, CardZone.DiscardPile);

        var discard = CreateDiscard();

        Assert.IsFalse(discard.ContainsCard(1));
    }

    [Test]
    public void ContainsCard_RejectsOtherZone()
    {
        RegisterCard(1);

        var discard = CreateDiscard();

        Assert.IsFalse(discard.ContainsCard(1));
    }

    [Test]
    public void ContainsCard_RejectsUnknownCard()
    {
        var discard = CreateDiscard();

        Assert.IsFalse(discard.ContainsCard(999));
    }

    [Test]
    public void GetCards_ReturnsOwnedCardsOnly()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);
        RegisterCard(2, 1, CardZone.DiscardPile);
        RegisterCard(3, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        CollectionAssert.AreEqual(
            new[] { 1, 3 },
            discard.GetCards()
                .Select(card => card.InstanceId)
                .ToArray());
    }

    [Test]
    public void GetCards_ReturnsIndependentSnapshot()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        var snapshot = discard.GetCards();

        RegisterCard(2, 0, CardZone.DiscardPile);

        Assert.AreEqual(1, snapshot.Count);
        Assert.AreEqual(2, discard.Count);
    }

    #endregion

    #region Single Discard Tests

    [TestCase(CardZone.Hand)]
    [TestCase(CardZone.Energy)]
    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void Discard_ValidSource_TransfersCard(
        CardZone source)
    {
        RegisterCard(1, 0, source);

        var discard = CreateDiscard();

        Assert.IsTrue(
            discard.CanDiscardCard(1, source));

        Assert.IsTrue(
            discard.TryDiscardCard(1, source));

        Assert.AreEqual(
            CardZone.DiscardPile,
            zoneManager.GetZone(1));

        Assert.AreEqual(1, discard.Count);
    }

    [TestCase(CardZone.None)]
    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.DiscardPile)]
    [TestCase((CardZone)999)]
    public void Discard_InvalidSource_IsRejected(
        CardZone source)
    {
        RegisterCard(1);

        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.CanDiscardCard(1, source));

        Assert.IsFalse(
            discard.TryDiscardCard(1, source));

        Assert.AreEqual(
            CardZone.Hand,
            zoneManager.GetZone(1));
    }

    [Test]
    public void Discard_RejectsUnknownCard()
    {
        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryDiscardCard(
                999,
                CardZone.Hand));
    }

    [Test]
    public void Discard_RejectsOtherOwner()
    {
        RegisterCard(1, 1);

        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryDiscardCard(
                1,
                CardZone.Hand));

        Assert.AreEqual(
            CardZone.Hand,
            zoneManager.GetZone(1));
    }

    [Test]
    public void Discard_RejectsIncorrectSource()
    {
        RegisterCard(1, 0, CardZone.Energy);

        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryDiscardCard(
                1,
                CardZone.Hand));

        Assert.AreEqual(
            CardZone.Energy,
            zoneManager.GetZone(1));
    }

    [Test]
    public void Discard_CannotDiscardSameCardTwice()
    {
        RegisterCard(1);

        var discard = CreateDiscard();

        Assert.IsTrue(
            discard.TryDiscardCard(
                1,
                CardZone.Hand));

        Assert.IsFalse(
            discard.TryDiscardCard(
                1,
                CardZone.Hand));

        Assert.AreEqual(1, discard.Count);
    }

    #endregion

    #region Atomic Discard Tests

    [Test]
    public void DiscardCards_RejectsNullRequest()
    {
        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryDiscardCards(
                null,
                CardZone.Hand));
    }

    [Test]
    public void DiscardCards_RejectsEmptyRequest()
    {
        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryDiscardCards(
                Array.Empty<int>(),
                CardZone.Hand));
    }

    [Test]
    public void DiscardCards_TransfersAllValidCards()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);

        var discard = CreateDiscard();

        Assert.IsTrue(
            discard.TryDiscardCards(
                new[] { 1, 2, 3 },
                CardZone.Hand));

        Assert.AreEqual(3, discard.Count);

        Assert.AreEqual(
            0,
            zoneManager.GetZoneCount(
                0,
                CardZone.Hand));
    }

    [Test]
    public void DiscardCards_DuplicateRequest_RejectsAll()
    {
        RegisterCard(1);
        RegisterCard(2);

        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryDiscardCards(
                new[] { 1, 2, 1 },
                CardZone.Hand));

        Assert.AreEqual(0, discard.Count);

        Assert.AreEqual(
            2,
            zoneManager.GetZoneCount(
                0,
                CardZone.Hand));
    }

    [Test]
    public void DiscardCards_UnknownCard_RejectsAll()
    {
        RegisterCard(1);
        RegisterCard(2);

        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryDiscardCards(
                new[] { 1, 2, 999 },
                CardZone.Hand));

        Assert.AreEqual(0, discard.Count);

        Assert.AreEqual(
            CardZone.Hand,
            zoneManager.GetZone(1));
    }

    [Test]
    public void DiscardCards_OtherOwner_RejectsAll()
    {
        RegisterCard(1, 0);
        RegisterCard(2, 1);

        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryDiscardCards(
                new[] { 1, 2 },
                CardZone.Hand));

        Assert.AreEqual(0, discard.Count);

        Assert.AreEqual(
            CardZone.Hand,
            zoneManager.GetZone(1));

        Assert.AreEqual(
            CardZone.Hand,
            zoneManager.GetZone(2));
    }

    [Test]
    public void DiscardCards_IncorrectSource_RejectsAll()
    {
        RegisterCard(1);
        RegisterCard(2, 0, CardZone.Energy);

        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryDiscardCards(
                new[] { 1, 2 },
                CardZone.Hand));

        Assert.AreEqual(0, discard.Count);

        Assert.AreEqual(
            CardZone.Hand,
            zoneManager.GetZone(1));

        Assert.AreEqual(
            CardZone.Energy,
            zoneManager.GetZone(2));
    }

    [Test]
    public void DiscardCards_PublishesSingleTransaction()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);

        var discard = CreateDiscard();

        int transactionCount = 0;
        int transferredCount = 0;

        zoneManager.OnTransactionCommitted += changes =>
        {
            transactionCount++;
            transferredCount += changes.Count;
        };

        Assert.IsTrue(
            discard.TryDiscardCards(
                new[] { 1, 2, 3 },
                CardZone.Hand));

        Assert.AreEqual(1, transactionCount);
        Assert.AreEqual(3, transferredCount);
    }

    [Test]
    public void DiscardCards_RejectedDuringNotification()
    {
        RegisterCard(1);
        RegisterCard(2);

        var discard = CreateDiscard();

        bool attempted = false;
        bool succeeded = true;

        zoneManager.OnTransactionCommitted += changes =>
        {
            attempted = true;

            succeeded = discard.TryDiscardCards(
                new[] { 1, 2 },
                CardZone.Hand);
        };

        RegisterCard(3, 1);

        Assert.IsTrue(attempted);
        Assert.IsFalse(succeeded);

        Assert.AreEqual(0, discard.Count);

        Assert.AreEqual(
            2,
            zoneManager.GetZoneCount(
                0,
                CardZone.Hand));
    }

    #endregion

    #region Synchronization Tests

    [Test]
    public void Discard_RecognizesExternalIncomingTransfer()
    {
        RegisterCard(1);

        var discard = CreateDiscard();

        Assert.IsTrue(
            zoneManager.TryTransferCard(
                1,
                CardZone.Hand,
                CardZone.DiscardPile));

        Assert.AreEqual(1, discard.Count);
        Assert.IsTrue(discard.ContainsCard(1));
    }

    [Test]
    public void Discard_RecognizesExternalOutgoingTransfer()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        Assert.IsTrue(
            zoneManager.TryTransferCard(
                1,
                CardZone.DiscardPile,
                CardZone.DrawPile));

        Assert.IsTrue(discard.IsEmpty);
        Assert.IsFalse(discard.ContainsCard(1));
    }

    [Test]
    public void Discard_PreservesTotalRegisteredCards()
    {
        RegisterCard(1);
        RegisterCard(2);

        var discard = CreateDiscard();

        int originalCount =
            zoneManager.RegisteredCardCount;

        Assert.IsTrue(
            discard.TryDiscardCards(
                new[] { 1, 2 },
                CardZone.Hand));

        Assert.AreEqual(
            originalCount,
            zoneManager.RegisteredCardCount);
    }

    #endregion

    #region Filtering and Retrieval Query Tests

    [Test]
    public void GetCards_ByType_ReturnsMatchingCards()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);
        RegisterCard(2, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        var cards = discard.GetCards(CardType.Energy);

        Assert.AreEqual(2, cards.Count);

        Assert.IsTrue(
            cards.All(card =>
                card.CardType == CardType.Energy));
    }

    [Test]
    public void GetCards_ByType_ExcludesOtherOwnersAndZones()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);
        RegisterCard(2, 1, CardZone.DiscardPile);
        RegisterCard(3, 0, CardZone.Hand);

        var discard = CreateDiscard();

        var cards = discard.GetCards(CardType.Energy);

        Assert.AreEqual(1, cards.Count);
        Assert.AreEqual(1, cards[0].InstanceId);
    }

    [Test]
    public void GetCards_ByType_RejectsInvalidType()
    {
        var discard = CreateDiscard();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            discard.GetCards((CardType)999));
    }

    [Test]
    public void GetCardCount_ReturnsMatchingCount()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);
        RegisterCard(2, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        Assert.AreEqual(
            2,
            discard.GetCardCount(CardType.Energy));
    }

    [Test]
    public void TryGetCard_ReturnsOwnedDiscardCard()
    {
        var expected = RegisterCard(
            1, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        Assert.IsTrue(
            discard.TryGetCard(1, out var card));

        Assert.AreSame(expected, card);
    }

    [Test]
    public void TryGetCard_RejectsOtherOwner()
    {
        RegisterCard(1, 1, CardZone.DiscardPile);

        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryGetCard(1, out var card));

        Assert.IsNull(card);
    }

    [Test]
    public void TryGetCard_RejectsOtherZone()
    {
        RegisterCard(1, 0, CardZone.Hand);

        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryGetCard(1, out var card));

        Assert.IsNull(card);
    }

    [Test]
    public void TryGetCard_RejectsUnknownCard()
    {
        var discard = CreateDiscard();

        Assert.IsFalse(
            discard.TryGetCard(999, out var card));

        Assert.IsNull(card);
    }

    #endregion

    #region Recycling Preparation Tests

    [Test]
    public void CreateRecycleRequests_EmptyDiscard_ReturnsEmpty()
    {
        var discard = CreateDiscard();

        Assert.AreEqual(
            0,
            discard.CreateRecycleRequests().Count);
    }

    [Test]
    public void CreateRecycleRequests_UsesCorrectZones()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);
        RegisterCard(2, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        var requests = discard.CreateRecycleRequests();

        Assert.AreEqual(2, requests.Count);

        foreach (var request in requests)
        {
            Assert.AreEqual(
                CardZone.DiscardPile,
                request.ExpectedSource);

            Assert.AreEqual(
                CardZone.DrawPile,
                request.Destination);
        }
    }

    [Test]
    public void CreateRecycleRequests_ExcludesOtherOwners()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);
        RegisterCard(2, 1, CardZone.DiscardPile);
        RegisterCard(3, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        var requests = discard.CreateRecycleRequests();

        CollectionAssert.AreEqual(
            new[] { 1, 3 },
            requests
                .Select(request => request.InstanceId)
                .ToArray());
    }

    [Test]
    public void CreateRecycleRequests_DoesNotModifyZones()
    {
        RegisterCard(1, 0, CardZone.DiscardPile);
        RegisterCard(2, 0, CardZone.DiscardPile);

        var discard = CreateDiscard();

        int transactionCount = 0;

        zoneManager.OnTransactionCommitted += changes =>
        {
            transactionCount++;
        };

        discard.CreateRecycleRequests();

        Assert.AreEqual(2, discard.Count);

        Assert.AreEqual(
            0,
            zoneManager.GetZoneCount(
                0,
                CardZone.DrawPile));

        Assert.AreEqual(0, transactionCount);
    }

    #endregion
}