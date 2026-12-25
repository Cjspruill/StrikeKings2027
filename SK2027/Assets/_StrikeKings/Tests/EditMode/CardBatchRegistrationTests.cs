using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class CardBatchRegistrationTests
{
    private CardZoneManager zones;

    private EnergyCardData energyDefinition;
    private AttackCardData attackDefinition;

    private int nextId;

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(
            energyDefinition);

        UnityEngine.Object.DestroyImmediate(
            attackDefinition);
    }

    private CardInstance CreateCard(
        int ownerId = 0,
        CardData definition = null)
    {
        return new CardInstance(
            nextId++,
            ownerId,
            definition ?? energyDefinition);
    }

    private CardRegistrationRequest[] CreateBatch(
        int count,
        int ownerId = 0,
        CardZone zone = CardZone.DrawPile)
    {
        var requests =
            new CardRegistrationRequest[count];

        for (int i = 0; i < count; i++)
        {
            requests[i] =
                new CardRegistrationRequest(
                    CreateCard(ownerId),
                    zone);
        }

        return requests;
    }

    #region Request Tests

    [Test]
    public void Request_PreservesCardReference()
    {
        var card = CreateCard();

        var request =
            new CardRegistrationRequest(
                card,
                CardZone.DrawPile);

        Assert.AreSame(card, request.Card);
    }

    [Test]
    public void Request_PreservesInitialZone()
    {
        var request =
            new CardRegistrationRequest(
                CreateCard(),
                CardZone.Hand);

        Assert.AreEqual(
            CardZone.Hand,
            request.InitialZone);
    }

    #endregion

    #region Validation Tests

    [Test]
    public void NullBatch_IsRejected()
    {
        Assert.IsFalse(
            zones.CanRegisterCards(null));

        Assert.IsFalse(
            zones.TryRegisterCards(null));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void EmptyBatch_IsRejected()
    {
        var requests =
            Array.Empty<CardRegistrationRequest>();

        Assert.IsFalse(
            zones.CanRegisterCards(requests));

        Assert.IsFalse(
            zones.TryRegisterCards(requests));
    }

    [Test]
    public void NullCard_IsRejected()
    {
        var requests = new[]
        {
            new CardRegistrationRequest(
                null,
                CardZone.DrawPile)
        };

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void DefaultRequest_IsRejected()
    {
        var requests = new[]
        {
            default(CardRegistrationRequest)
        };

        Assert.IsFalse(
            zones.TryRegisterCards(requests));
    }

    [TestCase(CardZone.None)]
    [TestCase((CardZone)999)]
    [TestCase((CardZone)(-1))]
    public void InvalidInitialZone_IsRejected(
        CardZone zone)
    {
        var requests = CreateBatch(
            1,
            0,
            zone);

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void DuplicateCardReference_IsRejected()
    {
        var card = CreateCard();

        var requests = new[]
        {
            new CardRegistrationRequest(
                card,
                CardZone.DrawPile),

            new CardRegistrationRequest(
                card,
                CardZone.Hand)
        };

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void DuplicateId_DifferentInstances_IsRejected()
    {
        var first = new CardInstance(
            1,
            0,
            energyDefinition);

        var second = new CardInstance(
            1,
            0,
            attackDefinition);

        var requests = new[]
        {
            new CardRegistrationRequest(
                first,
                CardZone.DrawPile),

            new CardRegistrationRequest(
                second,
                CardZone.DrawPile)
        };

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void DuplicateId_DifferentOwners_IsRejected()
    {
        var first = new CardInstance(
            1,
            0,
            energyDefinition);

        var second = new CardInstance(
            1,
            1,
            energyDefinition);

        var requests = new[]
        {
            new CardRegistrationRequest(
                first,
                CardZone.DrawPile),

            new CardRegistrationRequest(
                second,
                CardZone.DrawPile)
        };

        Assert.IsFalse(
            zones.TryRegisterCards(requests));
    }

    [Test]
    public void AlreadyRegisteredCard_IsRejected()
    {
        var card = CreateCard();

        zones.RegisterCard(
            card,
            CardZone.Hand);

        var requests = new[]
        {
            new CardRegistrationRequest(
                card,
                CardZone.DrawPile)
        };

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            1,
            zones.RegisteredCardCount);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(card.InstanceId));
    }

    [Test]
    public void ExistingId_DifferentInstance_IsRejected()
    {
        var first = CreateCard();

        zones.RegisterCard(
            first,
            CardZone.Hand);

        var duplicate = new CardInstance(
            first.InstanceId,
            1,
            energyDefinition);

        var requests = new[]
        {
            new CardRegistrationRequest(
                duplicate,
                CardZone.DrawPile)
        };

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreSame(
            first,
            zones.GetCard(first.InstanceId));
    }

    [Test]
    public void CanRegisterCards_DoesNotModifyRegistry()
    {
        var requests = CreateBatch(125);

        Assert.IsTrue(
            zones.CanRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    #endregion

    #region Successful Registration Tests

    [TestCase(1)]
    [TestCase(5)]
    [TestCase(125)]
    [TestCase(250)]
    public void ValidBatch_RegistersAllCards(int count)
    {
        var requests = CreateBatch(count);

        Assert.IsTrue(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            count,
            zones.RegisteredCardCount);

        Assert.AreEqual(
            count,
            zones.GetZoneCount(
                0,
                CardZone.DrawPile));
    }

    [Test]
    public void Registration_PreservesCardReferences()
    {
        var requests = CreateBatch(5);

        zones.TryRegisterCards(requests);

        foreach (var request in requests)
        {
            Assert.AreSame(
                request.Card,
                zones.GetCard(
                    request.Card.InstanceId));
        }
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.Hand)]
    [TestCase(CardZone.Energy)]
    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    [TestCase(CardZone.DiscardPile)]
    public void Registration_RespectsValidInitialZone(
        CardZone zone)
    {
        var requests = CreateBatch(
            1,
            0,
            zone);

        Assert.IsTrue(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            zone,
            zones.GetZone(
                requests[0].Card.InstanceId));
    }

    [Test]
    public void MixedZones_AreSupported()
    {
        var requests = new[]
        {
            new CardRegistrationRequest(
                CreateCard(),
                CardZone.DrawPile),

            new CardRegistrationRequest(
                CreateCard(),
                CardZone.Hand),

            new CardRegistrationRequest(
                CreateCard(),
                CardZone.DiscardPile)
        };

        Assert.IsTrue(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            1,
            zones.GetZoneCount(
                0,
                CardZone.DrawPile));

        Assert.AreEqual(
            1,
            zones.GetZoneCount(
                0,
                CardZone.Hand));

        Assert.AreEqual(
            1,
            zones.GetZoneCount(
                0,
                CardZone.DiscardPile));
    }

    [Test]
    public void MixedOwners_AreSupported()
    {
        var requests =
            CreateBatch(125, 0)
                .Concat(CreateBatch(125, 1))
                .ToArray();

        Assert.IsTrue(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            250,
            zones.RegisteredCardCount);

        Assert.AreEqual(
            125,
            zones.GetZoneCount(
                0,
                CardZone.DrawPile));

        Assert.AreEqual(
            125,
            zones.GetZoneCount(
                1,
                CardZone.DrawPile));
    }

    [Test]
    public void Registration_PreservesExistingCards()
    {
        var existing = CreateCard();

        zones.RegisterCard(
            existing,
            CardZone.Hand);

        zones.TryRegisterCards(
            CreateBatch(125));

        Assert.AreEqual(
            126,
            zones.RegisteredCardCount);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(existing.InstanceId));
    }

    [Test]
    public void RepeatedBatch_IsRejected()
    {
        var requests = CreateBatch(5);

        Assert.IsTrue(
            zones.TryRegisterCards(requests));

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            5,
            zones.RegisteredCardCount);
    }

    #endregion

    #region Energy Validation Tests

    [Test]
    public void EnergyBatch_ExactCapacity_Succeeds()
    {
        var requests = CreateBatch(
            CardZoneManager.EnergyZoneCapacity,
            0,
            CardZone.Energy);

        Assert.IsTrue(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            CardZoneManager.EnergyZoneCapacity,
            zones.GetZoneCount(
                0,
                CardZone.Energy));
    }

    [Test]
    public void EnergyBatch_ExceedsCapacity_IsRejected()
    {
        var requests = CreateBatch(
            CardZoneManager.EnergyZoneCapacity + 1,
            0,
            CardZone.Energy);

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void EnergyBatch_AccountsForExistingEnergy()
    {
        zones.RegisterCard(
            CreateCard(),
            CardZone.Energy);

        var requests = CreateBatch(
            CardZoneManager.EnergyZoneCapacity,
            0,
            CardZone.Energy);

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            1,
            zones.RegisteredCardCount);
    }

    [Test]
    public void EnergyBatch_FillsRemainingCapacity()
    {
        zones.RegisterCard(
            CreateCard(),
            CardZone.Energy);

        var requests = CreateBatch(
            CardZoneManager.EnergyZoneCapacity - 1,
            0,
            CardZone.Energy);

        Assert.IsTrue(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            CardZoneManager.EnergyZoneCapacity,
            zones.GetZoneCount(
                0,
                CardZone.Energy));
    }

    [Test]
    public void NonEnergyCard_InEnergyZone_IsRejected()
    {
        var requests = new[]
        {
            new CardRegistrationRequest(
                CreateCard(0, attackDefinition),
                CardZone.Energy)
        };

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void EnergyCapacity_IsIndependentPerOwner()
    {
        int capacity =
            CardZoneManager.EnergyZoneCapacity;

        var requests =
            CreateBatch(
                capacity,
                0,
                CardZone.Energy)
            .Concat(
                CreateBatch(
                    capacity,
                    1,
                    CardZone.Energy))
            .ToArray();

        Assert.IsTrue(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            capacity * 2,
            zones.RegisteredCardCount);
    }

    [Test]
    public void OneOwnerExceedsCapacity_EntireBatchRejected()
    {
        int capacity =
            CardZoneManager.EnergyZoneCapacity;

        var requests =
            CreateBatch(
                capacity,
                0,
                CardZone.Energy)
            .Concat(
                CreateBatch(
                    capacity + 1,
                    1,
                    CardZone.Energy))
            .ToArray();

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    #endregion

    #region Atomicity Tests

    [Test]
    public void InvalidFinalRequest_RejectsEntireBatch()
    {
        var requests = CreateBatch(125);

        requests[124] =
            new CardRegistrationRequest(
                null,
                CardZone.DrawPile);

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void DuplicateFinalRequest_RejectsEntireBatch()
    {
        var requests = CreateBatch(125);

        requests[124] = requests[0];

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void ExistingIdConflict_PreservesOriginalRegistry()
    {
        var existing = CreateCard();

        zones.RegisterCard(
            existing,
            CardZone.Hand);

        var requests = CreateBatch(125);

        requests[124] =
            new CardRegistrationRequest(
                existing,
                CardZone.DrawPile);

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            1,
            zones.RegisteredCardCount);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(existing.InstanceId));
    }

    [Test]
    public void InvalidEnergyRequest_RejectsOtherZones()
    {
        var requests = new[]
        {
            new CardRegistrationRequest(
                CreateCard(),
                CardZone.DrawPile),

            new CardRegistrationRequest(
                CreateCard(0, attackDefinition),
                CardZone.Energy)
        };

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void RejectedBatch_CanBeCorrectedAndRetried()
    {
        var requests = CreateBatch(5);

        var original = requests[4];

        requests[4] = requests[0];

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        requests[4] = original;

        Assert.IsTrue(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(
            5,
            zones.RegisteredCardCount);
    }

    #endregion

    #region Notification Tests

    [Test]
    public void Registration_PublishesOneEventPerCard()
    {
        int notifications = 0;

        zones.OnCardZoneChanged +=
            (card, previous, current) =>
            {
                notifications++;
            };

        zones.TryRegisterCards(
            CreateBatch(125));

        Assert.AreEqual(125, notifications);
    }

    [Test]
    public void Registration_PublishesSingleTransaction()
    {
        int notifications = 0;
        int changeCount = 0;

        zones.OnTransactionCommitted += changes =>
        {
            notifications++;
            changeCount = changes.Count;
        };

        zones.TryRegisterCards(
            CreateBatch(125));

        Assert.AreEqual(1, notifications);
        Assert.AreEqual(125, changeCount);
    }

    [Test]
    public void FirstNotification_ObservesEntireBatch()
    {
        int observedCount = -1;

        zones.OnCardZoneChanged +=
            (card, previous, current) =>
            {
                if (observedCount == -1)
                {
                    observedCount =
                        zones.RegisteredCardCount;
                }
            };

        zones.TryRegisterCards(
            CreateBatch(125));

        Assert.AreEqual(125, observedCount);
    }

    [Test]
    public void Transaction_ReportsCorrectZoneChanges()
    {
        IReadOnlyList<CardZoneChange> observed = null;

        zones.OnTransactionCommitted += changes =>
        {
            observed = changes;
        };

        var requests = CreateBatch(5);

        zones.TryRegisterCards(requests);

        Assert.IsNotNull(observed);
        Assert.AreEqual(5, observed.Count);

        for (int i = 0; i < observed.Count; i++)
        {
            Assert.AreSame(
                requests[i].Card,
                observed[i].Card);

            Assert.AreEqual(
                CardZone.None,
                observed[i].PreviousZone);

            Assert.AreEqual(
                CardZone.DrawPile,
                observed[i].CurrentZone);
        }
    }

    [Test]
    public void TransactionChanges_AreReadOnly()
    {
        IReadOnlyList<CardZoneChange> observed = null;

        zones.OnTransactionCommitted += changes =>
        {
            observed = changes;
        };

        zones.TryRegisterCards(
            CreateBatch(5));

        var collection =
            (IList<CardZoneChange>)observed;

        Assert.Throws<NotSupportedException>(() =>
            collection.Clear());
    }

    [Test]
    public void InvalidBatch_PublishesNoNotifications()
    {
        int cardEvents = 0;
        int transactionEvents = 0;

        zones.OnCardZoneChanged +=
            (card, previous, current) =>
            {
                cardEvents++;
            };

        zones.OnTransactionCommitted += changes =>
        {
            transactionEvents++;
        };

        var requests = CreateBatch(5);

        requests[4] = requests[0];

        zones.TryRegisterCards(requests);

        Assert.AreEqual(0, cardEvents);
        Assert.AreEqual(0, transactionEvents);
    }

    [Test]
    public void Validation_PublishesNoNotifications()
    {
        int notifications = 0;

        zones.OnTransactionCommitted += changes =>
        {
            notifications++;
        };

        zones.CanRegisterCards(
            CreateBatch(125));

        Assert.AreEqual(0, notifications);
    }

    #endregion

    #region Reentrancy Tests

    [Test]
    public void Registration_DuringCardNotification_IsRejected()
    {
        var nested = CreateBatch(1);

        bool nestedResult = true;

        zones.OnCardZoneChanged +=
            (card, previous, current) =>
            {
                nestedResult =
                    zones.TryRegisterCards(nested);
            };

        Assert.IsTrue(
            zones.TryRegisterCards(
                CreateBatch(5)));

        Assert.IsFalse(nestedResult);

        Assert.AreEqual(
            5,
            zones.RegisteredCardCount);
    }

    [Test]
    public void Registration_DuringTransactionNotification_IsRejected()
    {
        var nested = CreateBatch(1);

        bool nestedResult = true;

        zones.OnTransactionCommitted += changes =>
        {
            nestedResult =
                zones.TryRegisterCards(nested);
        };

        zones.TryRegisterCards(
            CreateBatch(5));

        Assert.IsFalse(nestedResult);

        Assert.AreEqual(
            5,
            zones.RegisteredCardCount);
    }

    [Test]
    public void Validation_DuringNotification_ReturnsFalse()
    {
        var nested = CreateBatch(1);

        bool canRegister = true;

        zones.OnTransactionCommitted += changes =>
        {
            canRegister =
                zones.CanRegisterCards(nested);
        };

        zones.TryRegisterCards(
            CreateBatch(5));

        Assert.IsFalse(canRegister);
    }

    [Test]
    public void Transfer_DuringRegistrationNotification_IsRejected()
    {
        bool transferResult = true;

        zones.OnCardZoneChanged +=
            (card, previous, current) =>
            {
                transferResult =
                    zones.TryTransferCard(
                        card.InstanceId,
                        CardZone.DrawPile,
                        CardZone.Hand);
            };

        zones.TryRegisterCards(
            CreateBatch(5));

        Assert.IsFalse(transferResult);

        Assert.AreEqual(
            5,
            zones.GetZoneCount(
                0,
                CardZone.DrawPile));
    }

    [Test]
    public void Registration_AfterNotification_Succeeds()
    {
        var nested = CreateBatch(1);

        Action<IReadOnlyList<CardZoneChange>> callback =
            changes =>
            {
                zones.TryRegisterCards(nested);
            };

        zones.OnTransactionCommitted += callback;

        zones.TryRegisterCards(
            CreateBatch(5));

        zones.OnTransactionCommitted -= callback;

        Assert.IsTrue(
            zones.TryRegisterCards(nested));

        Assert.AreEqual(
            6,
            zones.RegisteredCardCount);
    }

    #endregion

    #region DeckManager Integration Tests

    [Test]
    public void DeckManager_RecognizesBatchRegistration()
    {
        using var deck = new DeckManager(
            0,
            zones,
            new System.Random(42));

        zones.TryRegisterCards(
            CreateBatch(125));

        Assert.AreEqual(125, deck.Count);

        Assert.AreEqual(
            125,
            deck.GetOrderedCards().Count);
    }

    [Test]
    public void DeckManagers_RecognizeOnlyOwnedCards()
    {
        using var first = new DeckManager(
            0,
            zones,
            new System.Random(42));

        using var second = new DeckManager(
            1,
            zones,
            new System.Random(84));

        var requests =
            CreateBatch(125, 0)
                .Concat(CreateBatch(125, 1))
                .ToArray();

        zones.TryRegisterCards(requests);

        Assert.AreEqual(125, first.Count);
        Assert.AreEqual(125, second.Count);

        Assert.IsTrue(
            first.GetOrderedCards()
                .All(card => card.OwnerId == 0));

        Assert.IsTrue(
            second.GetOrderedCards()
                .All(card => card.OwnerId == 1));
    }

    [Test]
    public void RegisteredDeck_CanDrawCards()
    {
        using var deck = new DeckManager(
            0,
            zones,
            new System.Random(42));

        zones.TryRegisterCards(
            CreateBatch(125));

        var result = deck.DrawCards(5);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(120, deck.Count);

        Assert.AreEqual(
            5,
            zones.GetZoneCount(
                0,
                CardZone.Hand));
    }

    [Test]
    public void RejectedRegistration_DoesNotPopulateDeck()
    {
        using var deck = new DeckManager(
            0,
            zones,
            new System.Random(42));

        var requests = CreateBatch(125);

        requests[124] = requests[0];

        Assert.IsFalse(
            zones.TryRegisterCards(requests));

        Assert.AreEqual(0, deck.Count);

        Assert.AreEqual(
            0,
            deck.GetOrderedCards().Count);
    }

    #endregion
}