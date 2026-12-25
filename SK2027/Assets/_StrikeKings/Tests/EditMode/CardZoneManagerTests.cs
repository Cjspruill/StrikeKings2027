using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class CardZoneManagerTests
{
    private CardZoneManager manager;
    private EnergyCardData definition;
    private CardInstance card;

    [SetUp]
    public void SetUp()
    {
        manager = new CardZoneManager();

        definition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        card = new CardInstance(1, 0, definition);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(definition);
    }

    [Test]
    public void RegisterCard_AssignsInitialZone()
    {
        manager.RegisterCard(card, CardZone.DrawPile);

        Assert.IsTrue(manager.IsRegistered(1));
        Assert.AreEqual(1, manager.RegisteredCardCount);
        Assert.AreEqual(
            CardZone.DrawPile,
            manager.GetZone(1));

        Assert.AreSame(card, manager.GetCard(1));
    }

    [Test]
    public void RegisterCard_RejectsDuplicateInstanceId()
    {
        manager.RegisterCard(card, CardZone.DrawPile);

        var duplicate = new CardInstance(1, 1, definition);

        Assert.Throws<InvalidOperationException>(() =>
            manager.RegisterCard(duplicate, CardZone.Hand));

        Assert.AreEqual(1, manager.RegisteredCardCount);
    }

    [Test]
    public void RegisterCard_RejectsNullCard()
    {
        Assert.Throws<ArgumentNullException>(() =>
            manager.RegisterCard(null, CardZone.DrawPile));
    }

    [TestCase(CardZone.None)]
    [TestCase((CardZone)999)]
    public void RegisterCard_RejectsInvalidZone(CardZone zone)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            manager.RegisterCard(card, zone));
    }

    [Test]
    public void TransferCard_UpdatesAuthoritativeLocation()
    {
        manager.RegisterCard(card, CardZone.DrawPile);

        bool success = manager.TryTransferCard(
            1,
            CardZone.DrawPile,
            CardZone.Hand);

        Assert.IsTrue(success);
        Assert.AreEqual(CardZone.Hand, manager.GetZone(1));

        Assert.AreEqual(
            0,
            manager.GetZoneCount(0, CardZone.DrawPile));

        Assert.AreEqual(
            1,
            manager.GetZoneCount(0, CardZone.Hand));
    }

    [Test]
    public void TransferCard_RejectsIncorrectSource()
    {
        manager.RegisterCard(card, CardZone.DrawPile);

        bool success = manager.TryTransferCard(
            1,
            CardZone.Hand,
            CardZone.DiscardPile);

        Assert.IsFalse(success);
        Assert.AreEqual(
            CardZone.DrawPile,
            manager.GetZone(1));
    }

    [Test]
    public void TransferCard_RejectsUnknownInstance()
    {
        Assert.IsFalse(manager.TryTransferCard(
            999,
            CardZone.DrawPile,
            CardZone.Hand));
    }

    [Test]
    public void TransferCard_RejectsSameZone()
    {
        manager.RegisterCard(card, CardZone.Hand);

        Assert.IsFalse(manager.TryTransferCard(
            1,
            CardZone.Hand,
            CardZone.Hand));
    }

    [TestCase(CardZone.None)]
    [TestCase((CardZone)999)]
    public void TransferCard_RejectsInvalidDestination(
        CardZone destination)
    {
        manager.RegisterCard(card, CardZone.Hand);

        Assert.IsFalse(manager.TryTransferCard(
            1,
            CardZone.Hand,
            destination));

        Assert.AreEqual(CardZone.Hand, manager.GetZone(1));
    }

    [Test]
    public void GetCardsInZone_FiltersByOwner()
    {
        var opponentCard =
            new CardInstance(2, 1, definition);

        manager.RegisterCard(card, CardZone.Hand);

        manager.RegisterCard(
            opponentCard,
            CardZone.Hand);

        var result = manager.GetCardsInZone(
            0,
            CardZone.Hand);

        Assert.AreEqual(1, result.Count);
        Assert.AreSame(card, result[0]);
    }

    [Test]
    public void TransferCard_RaisesZoneChangedEvent()
    {
        manager.RegisterCard(card, CardZone.DrawPile);

        int eventCount = 0;

        manager.OnCardZoneChanged +=
            (changedCard, source, destination) =>
            {
                eventCount++;

                Assert.AreSame(card, changedCard);
                Assert.AreEqual(CardZone.DrawPile, source);
                Assert.AreEqual(CardZone.Hand, destination);

                Assert.AreEqual(
                    destination,
                    manager.GetZone(changedCard.InstanceId));
            };

        manager.TryTransferCard(
            1,
            CardZone.DrawPile,
            CardZone.Hand);

        Assert.AreEqual(1, eventCount);
    }

    [Test]
    public void FailedTransfer_DoesNotRaiseEvent()
    {
        manager.RegisterCard(card, CardZone.DrawPile);

        int eventCount = 0;

        manager.OnCardZoneChanged +=
            (_, _, _) => eventCount++;

        manager.TryTransferCard(
            1,
            CardZone.Hand,
            CardZone.DiscardPile);

        Assert.AreEqual(0, eventCount);
    }

    [Test]
    public void GetZone_ThrowsForUnknownInstance()
    {
        Assert.Throws<KeyNotFoundException>(() =>
            manager.GetZone(999));
    }

    [Test]
    public void ZoneSnapshot_RemainsIndependentOfTransfers()
    {
        manager.RegisterCard(card, CardZone.Hand);

        var snapshot = manager.GetCardsInZone(
            0,
            CardZone.Hand);

        manager.TryTransferCard(
            1,
            CardZone.Hand,
            CardZone.DiscardPile);

        Assert.AreEqual(1, snapshot.Count);
        Assert.AreEqual(
            0,
            manager.GetZoneCount(0, CardZone.Hand));
    }
}