using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class DeckManagerTests
{
    private CardZoneManager zoneManager;
    private EnergyCardData definition;

    [SetUp]
    public void SetUp()
    {
        zoneManager = new CardZoneManager();

        definition =
            ScriptableObject.CreateInstance<EnergyCardData>();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(definition);
    }

    private CardInstance RegisterCard(
        int instanceId,
        int ownerId = 0,
        CardZone zone = CardZone.DrawPile)
    {
        var card = new CardInstance(
            instanceId,
            ownerId,
            definition);

        zoneManager.RegisterCard(card, zone);

        return card;
    }

    private DeckManager CreateDeck(
        int ownerId = 0,
        int seed = 42)
    {
        return new DeckManager(
            ownerId,
            zoneManager,
            new System.Random(seed));
    }

    private int[] GetOrderedIds(DeckManager deck)
    {
        return deck.GetOrderedCards()
            .Select(card => card.InstanceId)
            .ToArray();
    }

    [Test]
    public void Constructor_RejectsNegativeOwner()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CreateDeck(-1));
    }

    [Test]
    public void Constructor_RejectsNullZoneManager()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DeckManager(
                0,
                null,
                new System.Random(42)));
    }

    [Test]
    public void Constructor_RejectsNullRandom()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DeckManager(
                0,
                zoneManager,
                null));
    }

    [Test]
    public void EmptyDeck_ReturnsExpectedState()
    {
        var deck = CreateDeck();

        Assert.AreEqual(0, deck.Count);
        Assert.IsTrue(deck.IsEmpty);
        Assert.AreEqual(0, deck.GetOrderedCards().Count);
    }

    [Test]
    public void Constructor_ImportsExistingDrawPile()
    {
        RegisterCard(3);
        RegisterCard(1);
        RegisterCard(2);

        var deck = CreateDeck();

        Assert.AreEqual(3, deck.Count);

        CollectionAssert.AreEqual(
            new[] { 1, 2, 3 },
            GetOrderedIds(deck));
    }

    [Test]
    public void Deck_ExcludesOtherOwners()
    {
        RegisterCard(1, 0);
        RegisterCard(2, 1);
        RegisterCard(3, 0);

        var deck = CreateDeck(0);

        CollectionAssert.AreEqual(
            new[] { 1, 3 },
            GetOrderedIds(deck));
    }

    [Test]
    public void Deck_ExcludesOtherZones()
    {
        RegisterCard(1);
        RegisterCard(2, 0, CardZone.Hand);
        RegisterCard(3, 0, CardZone.DiscardPile);

        var deck = CreateDeck();

        CollectionAssert.AreEqual(
            new[] { 1 },
            GetOrderedIds(deck));
    }

    [Test]
    public void Deck_RecognizesNewlyRegisteredCards()
    {
        RegisterCard(1);

        var deck = CreateDeck();

        RegisterCard(2);

        Assert.AreEqual(2, deck.Count);

        CollectionAssert.AreEqual(
            new[] { 1, 2 },
            GetOrderedIds(deck));
    }

    [Test]
    public void Deck_RemovesTransferredCards()
    {
        RegisterCard(1);
        RegisterCard(2);

        var deck = CreateDeck();

        Assert.IsTrue(
            zoneManager.TryTransferCard(
                1,
                CardZone.DrawPile,
                CardZone.Hand));

        Assert.AreEqual(1, deck.Count);

        CollectionAssert.AreEqual(
            new[] { 2 },
            GetOrderedIds(deck));
    }

    [Test]
    public void Deck_AppendsReturningCardsToBottom()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);

        var deck = CreateDeck();

        Assert.IsTrue(
            zoneManager.TryTransferCard(
                1,
                CardZone.DrawPile,
                CardZone.DiscardPile));

        CollectionAssert.AreEqual(
            new[] { 2, 3 },
            GetOrderedIds(deck));

        Assert.IsTrue(
            zoneManager.TryTransferCard(
                1,
                CardZone.DiscardPile,
                CardZone.DrawPile));

        CollectionAssert.AreEqual(
            new[] { 2, 3, 1 },
            GetOrderedIds(deck));
    }

    [Test]
    public void Shuffle_PreservesCardMembership()
    {
        for (int i = 1; i <= 8; i++)
        {
            RegisterCard(i);
        }

        var deck = CreateDeck();

        int[] original = GetOrderedIds(deck);

        deck.Shuffle();

        CollectionAssert.AreEquivalent(
            original,
            GetOrderedIds(deck));

        Assert.AreEqual(8, deck.Count);
    }

    [Test]
    public void Shuffle_SameSeed_ProducesSameOrder()
    {
        for (int i = 1; i <= 8; i++)
        {
            RegisterCard(i);
        }

        var first = CreateDeck(seed: 42);
        var second = CreateDeck(seed: 42);

        first.Shuffle();
        second.Shuffle();

        CollectionAssert.AreEqual(
            GetOrderedIds(first),
            GetOrderedIds(second));
    }

    [Test]
    public void Shuffle_ChangesDeckOrder()
    {
        for (int i = 1; i <= 8; i++)
        {
            RegisterCard(i);
        }

        var deck = CreateDeck();

        int[] original = GetOrderedIds(deck);

        deck.Shuffle();

        CollectionAssert.AreNotEqual(
            original,
            GetOrderedIds(deck));
    }

    [Test]
    public void Shuffle_DoesNotChangeCardZones()
    {
        for (int i = 1; i <= 8; i++)
        {
            RegisterCard(i);
        }

        var deck = CreateDeck();

        deck.Shuffle();

        for (int i = 1; i <= 8; i++)
        {
            Assert.AreEqual(
                CardZone.DrawPile,
                zoneManager.GetZone(i));
        }
    }

    [Test]
    public void Shuffle_EmptyDeck_RemainsEmpty()
    {
        var deck = CreateDeck();

        deck.Shuffle();

        Assert.IsTrue(deck.IsEmpty);
    }

    [Test]
    public void Peek_EmptyDeck_ReturnsFalse()
    {
        var deck = CreateDeck();

        Assert.IsFalse(
            deck.TryPeekTopCard(out var card));

        Assert.IsNull(card);
    }

    [Test]
    public void Peek_ReturnsTopCardWithoutRemovingIt()
    {
        RegisterCard(1);
        RegisterCard(2);

        var deck = CreateDeck();

        Assert.IsTrue(
            deck.TryPeekTopCard(out var card));

        Assert.AreEqual(1, card.InstanceId);
        Assert.AreEqual(2, deck.Count);

        Assert.AreEqual(
            CardZone.DrawPile,
            zoneManager.GetZone(card.InstanceId));
    }

    [Test]
    public void Peek_RespectsShuffledOrder()
    {
        for (int i = 1; i <= 8; i++)
        {
            RegisterCard(i);
        }

        var deck = CreateDeck();

        deck.Shuffle();

        Assert.IsTrue(
            deck.TryPeekTopCard(out var card));

        Assert.AreSame(
            deck.GetOrderedCards()[0],
            card);
    }

    [Test]
    public void OrderedCards_ReturnsIndependentSnapshot()
    {
        RegisterCard(1);

        var deck = CreateDeck();

        var snapshot = deck.GetOrderedCards();

        RegisterCard(2);

        Assert.AreEqual(
            2,
            deck.GetOrderedCards().Count);

        Assert.AreEqual(1, snapshot.Count);
    }

    [Test]
    public void Synchronization_PreservesExistingOrder()
    {
        for (int i = 1; i <= 8; i++)
        {
            RegisterCard(i);
        }

        var deck = CreateDeck();

        deck.Shuffle();

        int[] original = GetOrderedIds(deck);

        RegisterCard(9);

        CollectionAssert.AreEqual(
            original.Concat(new[] { 9 }).ToArray(),
            GetOrderedIds(deck));
    }

    #region Draw Transaction Tests

    [Test]
    public void Draw_EmptyDeck_ReturnsFalse()
    {
        using var deck = CreateDeck();

        Assert.IsFalse(
            deck.TryDrawCard(out var card));

        Assert.IsNull(card);
        Assert.AreEqual(0, deck.Count);
    }

    [Test]
    public void Draw_TransfersTopCardToHand()
    {
        var expected = RegisterCard(1);

        RegisterCard(2);

        using var deck = CreateDeck();

        Assert.IsTrue(
            deck.TryDrawCard(out var card));

        Assert.AreSame(expected, card);

        Assert.AreEqual(
            CardZone.Hand,
            zoneManager.GetZone(card.InstanceId));

        Assert.AreEqual(1, deck.Count);
    }

    [Test]
    public void Draw_RespectsShuffledOrder()
    {
        for (int i = 1; i <= 8; i++)
        {
            RegisterCard(i);
        }

        using var deck = CreateDeck();

        deck.Shuffle();

        deck.TryPeekTopCard(out var expected);

        Assert.IsTrue(
            deck.TryDrawCard(out var drawn));

        Assert.AreSame(expected, drawn);
    }

    [Test]
    public void Draw_SequentialDrawsPreserveOrder()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);

        using var deck = CreateDeck();

        for (int i = 1; i <= 3; i++)
        {
            Assert.IsTrue(
                deck.TryDrawCard(out var card));

            Assert.AreEqual(i, card.InstanceId);
        }

        Assert.IsTrue(deck.IsEmpty);
    }

    [Test]
    public void Draw_LastCard_EmptiesDeck()
    {
        RegisterCard(1);

        using var deck = CreateDeck();

        Assert.IsTrue(
            deck.TryDrawCard(out _));

        Assert.IsTrue(deck.IsEmpty);

        Assert.IsFalse(
            deck.TryDrawCard(out var remaining));

        Assert.IsNull(remaining);
    }

    [Test]
    public void Draw_PreservesTotalRegisteredCards()
    {
        RegisterCard(1);
        RegisterCard(2);

        using var deck = CreateDeck();

        int originalCount =
            zoneManager.RegisteredCardCount;

        Assert.IsTrue(
            deck.TryDrawCard(out _));

        Assert.AreEqual(
            originalCount,
            zoneManager.RegisteredCardCount);
    }

    [Test]
    public void Draw_DoesNotAffectOtherOwner()
    {
        RegisterCard(1, 0);
        RegisterCard(2, 1);

        using var first = CreateDeck(0);
        using var second = CreateDeck(1);

        Assert.IsTrue(
            first.TryDrawCard(out _));

        Assert.AreEqual(0, first.Count);
        Assert.AreEqual(1, second.Count);

        Assert.AreEqual(
            CardZone.DrawPile,
            zoneManager.GetZone(2));
    }

    [Test]
    public void Draw_RejectedDuringNotification()
    {
        RegisterCard(1);
        RegisterCard(2);

        using var deck = CreateDeck();

        bool attempted = false;
        bool succeeded = true;
        CardInstance drawn = null;

        zoneManager.OnTransactionCommitted += changes =>
        {
            attempted = true;

            succeeded =
                deck.TryDrawCard(out drawn);
        };

        RegisterCard(3, 1);

        Assert.IsTrue(attempted);
        Assert.IsFalse(succeeded);
        Assert.IsNull(drawn);

        CollectionAssert.AreEqual(
            new[] { 1, 2 },
            GetOrderedIds(deck));
    }

    #endregion

    #region Synchronization Tests

    [Test]
    public void ReturningCard_AppendsWithoutIntermediateQuery()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);

        using var deck = CreateDeck();

        Assert.IsTrue(
            zoneManager.TryTransferCard(
                1,
                CardZone.DrawPile,
                CardZone.DiscardPile));

        Assert.IsTrue(
            zoneManager.TryTransferCard(
                1,
                CardZone.DiscardPile,
                CardZone.DrawPile));

        CollectionAssert.AreEqual(
            new[] { 2, 3, 1 },
            GetOrderedIds(deck));
    }

    [Test]
    public void AtomicTransfer_RemovesMultipleCards()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);
        RegisterCard(4);

        using var deck = CreateDeck();

        var requests = new[]
        {
        new CardTransferRequest(
            1,
            CardZone.DrawPile,
            CardZone.Hand),

        new CardTransferRequest(
            3,
            CardZone.DrawPile,
            CardZone.Hand)
    };

        Assert.IsTrue(
            zoneManager.TryTransferCards(requests));

        CollectionAssert.AreEqual(
            new[] { 2, 4 },
            GetOrderedIds(deck));
    }

    #endregion

    #region Lifecycle Tests

    [Test]
    public void Dispose_RejectsOrderedOperations()
    {
        RegisterCard(1);

        var deck = CreateDeck();

        deck.Dispose();

        Assert.Throws<ObjectDisposedException>(() =>
            deck.Shuffle());

        Assert.Throws<ObjectDisposedException>(() =>
            deck.GetOrderedCards());

        Assert.Throws<ObjectDisposedException>(() =>
            deck.TryPeekTopCard(out _));

        Assert.Throws<ObjectDisposedException>(() =>
            deck.TryDrawCard(out _));
    }

    [Test]
    public void Dispose_CanBeCalledMultipleTimes()
    {
        var deck = CreateDeck();

        deck.Dispose();

        Assert.DoesNotThrow(() =>
            deck.Dispose());
    }

    #endregion

    #region Multiple Card Draw Tests

    [Test]
    public void DrawCards_RejectsNegativeCount()
    {
        using var deck = CreateDeck();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            deck.DrawCards(-1));
    }

    [Test]
    public void DrawCards_ZeroCount_IsComplete()
    {
        RegisterCard(1);

        using var deck = CreateDeck();

        DrawResult result = deck.DrawCards(0);

        Assert.IsTrue(result.IsComplete);
        Assert.IsFalse(result.IsPartial);
        Assert.IsFalse(result.HasDrawnCards);
        Assert.IsFalse(result.TransactionRejected);

        Assert.AreEqual(0, result.RequestedCount);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(0, result.RemainingCount);
        Assert.AreEqual(1, deck.Count);
    }

    [Test]
    public void DrawCards_EmptyDeck_ReturnsUnfulfilledResult()
    {
        using var deck = CreateDeck();

        DrawResult result = deck.DrawCards(3);

        Assert.IsFalse(result.IsComplete);
        Assert.IsFalse(result.IsPartial);
        Assert.IsFalse(result.HasDrawnCards);
        Assert.IsFalse(result.TransactionRejected);

        Assert.AreEqual(3, result.RequestedCount);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(3, result.RemainingCount);
    }

    [Test]
    public void DrawCards_SufficientCards_CompletesRequest()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);

        using var deck = CreateDeck();

        DrawResult result = deck.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.IsFalse(result.IsPartial);
        Assert.IsTrue(result.HasDrawnCards);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(0, result.RemainingCount);
        Assert.AreEqual(1, deck.Count);
    }

    [Test]
    public void DrawCards_InsufficientCards_ReturnsPartial()
    {
        RegisterCard(1);
        RegisterCard(2);

        using var deck = CreateDeck();

        DrawResult result = deck.DrawCards(5);

        Assert.IsFalse(result.IsComplete);
        Assert.IsTrue(result.IsPartial);
        Assert.IsTrue(result.HasDrawnCards);
        Assert.IsFalse(result.TransactionRejected);

        Assert.AreEqual(5, result.RequestedCount);
        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(3, result.RemainingCount);

        Assert.IsTrue(deck.IsEmpty);
    }

    [Test]
    public void DrawCards_ExactCount_EmptiesDeck()
    {
        RegisterCard(1);
        RegisterCard(2);

        using var deck = CreateDeck();

        DrawResult result = deck.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.IsTrue(deck.IsEmpty);
    }

    [Test]
    public void DrawCards_PreservesShuffledOrder()
    {
        for (int i = 1; i <= 8; i++)
        {
            RegisterCard(i);
        }

        using var deck = CreateDeck();

        deck.Shuffle();

        int[] expected = GetOrderedIds(deck)
            .Take(3)
            .ToArray();

        DrawResult result = deck.DrawCards(3);

        int[] actual = result.DrawnCards
            .Select(card => card.InstanceId)
            .ToArray();

        CollectionAssert.AreEqual(expected, actual);
    }

    [Test]
    public void DrawCards_TransfersAllDrawnCardsToHand()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);

        using var deck = CreateDeck();

        DrawResult result = deck.DrawCards(3);

        foreach (var card in result.DrawnCards)
        {
            Assert.AreEqual(
                CardZone.Hand,
                zoneManager.GetZone(card.InstanceId));
        }

        Assert.AreEqual(
            3,
            zoneManager.GetZoneCount(
                0,
                CardZone.Hand));
    }

    [Test]
    public void DrawCards_PublishesSingleTransaction()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);

        using var deck = CreateDeck();

        int transactionCount = 0;
        int transferredCount = 0;

        zoneManager.OnTransactionCommitted += changes =>
        {
            transactionCount++;
            transferredCount += changes.Count;
        };

        DrawResult result = deck.DrawCards(3);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(1, transactionCount);
        Assert.AreEqual(3, transferredCount);
    }

    [Test]
    public void DrawCards_RejectedTransaction_PreservesDeck()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);

        using var deck = CreateDeck();

        DrawResult result = null;

        zoneManager.OnTransactionCommitted += changes =>
        {
            result = deck.DrawCards(2);
        };

        RegisterCard(4, 1);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.TransactionRejected);
        Assert.IsFalse(result.IsComplete);
        Assert.IsFalse(result.IsPartial);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(2, result.RemainingCount);

        CollectionAssert.AreEqual(
            new[] { 1, 2, 3 },
            GetOrderedIds(deck));
    }

    [Test]
    public void DrawCards_DoesNotAffectOtherOwner()
    {
        RegisterCard(1, 0);
        RegisterCard(2, 0);
        RegisterCard(3, 1);
        RegisterCard(4, 1);

        using var first = CreateDeck(0);
        using var second = CreateDeck(1);

        DrawResult result = first.DrawCards(5);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.IsTrue(first.IsEmpty);
        Assert.AreEqual(2, second.Count);

        CollectionAssert.AreEqual(
            new[] { 3, 4 },
            GetOrderedIds(second));
    }

    [Test]
    public void DrawCards_ResultRemainsIndependent()
    {
        RegisterCard(1);
        RegisterCard(2);
        RegisterCard(3);

        using var deck = CreateDeck();

        DrawResult first = deck.DrawCards(1);

        deck.DrawCards(2);

        Assert.AreEqual(1, first.DrawnCount);
        Assert.AreEqual(
            1,
            first.DrawnCards[0].InstanceId);
    }

    [Test]
    public void DrawCards_LargeRequest_DrawsOnlyAvailableCards()
    {
        RegisterCard(1);
        RegisterCard(2);

        using var deck = CreateDeck();

        DrawResult result =
            deck.DrawCards(int.MaxValue);

        Assert.AreEqual(2, result.DrawnCount);

        Assert.AreEqual(
            int.MaxValue - 2,
            result.RemainingCount);

        Assert.IsTrue(result.IsPartial);
        Assert.IsTrue(deck.IsEmpty);
    }

    [Test]
    public void DrawCards_DisposedDeck_RejectsOperation()
    {
        var deck = CreateDeck();

        deck.Dispose();

        Assert.Throws<ObjectDisposedException>(() =>
            deck.DrawCards(2));
    }

    #endregion
}