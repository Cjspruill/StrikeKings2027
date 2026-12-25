using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class CardZoneTransactionTests
{
    private CardZoneManager manager;

    private EnergyCardData energyDefinition;
    private AttackCardData attackDefinition;

    private int nextId;

    [SetUp]
    public void SetUp()
    {
        manager = new CardZoneManager();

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

    private CardInstance Register(
        CardZone zone,
        int owner = 0,
        CardData definition = null)
    {
        var card = new CardInstance(
            nextId++,
            owner,
            definition ?? energyDefinition);

        manager.RegisterCard(card, zone);

        return card;
    }

    private CardTransferRequest Move(
        CardInstance card,
        CardZone source,
        CardZone destination)
    {
        return new CardTransferRequest(
            card.InstanceId,
            source,
            destination);
    }

    [Test]
    public void ValidTransaction_MovesAllCards()
    {
        var first = Register(CardZone.Energy);
        var second = Register(CardZone.Energy);

        bool result = manager.TryTransferCards(new[]
        {
            Move(first,
                CardZone.Energy,
                CardZone.DiscardPile),

            Move(second,
                CardZone.Energy,
                CardZone.DiscardPile)
        });

        Assert.IsTrue(result);

        Assert.AreEqual(
            CardZone.DiscardPile,
            manager.GetZone(first.InstanceId));

        Assert.AreEqual(
            CardZone.DiscardPile,
            manager.GetZone(second.InstanceId));
    }

    [Test]
    public void InvalidRequest_PreventsEntireTransaction()
    {
        var card = Register(CardZone.Energy);

        bool result = manager.TryTransferCards(new[]
        {
            Move(card,
                CardZone.Energy,
                CardZone.DiscardPile),

            new CardTransferRequest(
                999,
                CardZone.Energy,
                CardZone.DiscardPile)
        });

        Assert.IsFalse(result);

        Assert.AreEqual(
            CardZone.Energy,
            manager.GetZone(card.InstanceId));
    }

    [Test]
    public void DuplicateCard_RejectsTransaction()
    {
        var card = Register(CardZone.Hand);

        var request = Move(
            card,
            CardZone.Hand,
            CardZone.Energy);

        Assert.IsFalse(
            manager.TryTransferCards(new[]
            {
                request,
                request
            }));

        Assert.AreEqual(
            CardZone.Hand,
            manager.GetZone(card.InstanceId));
    }

    [Test]
    public void IncorrectSource_RejectsTransaction()
    {
        var card = Register(CardZone.Hand);

        Assert.IsFalse(
            manager.TryTransferCards(new[]
            {
                Move(card,
                    CardZone.DrawPile,
                    CardZone.Energy)
            }));
    }

    [Test]
    public void EmptyTransaction_IsRejected()
    {
        Assert.IsFalse(
            manager.TryTransferCards(
                Array.Empty<CardTransferRequest>()));
    }

    [Test]
    public void NullTransaction_IsRejected()
    {
        Assert.IsFalse(
            manager.TryTransferCards(null));
    }

    [Test]
    public void NonEnergyCard_CannotEnterEnergyZone()
    {
        var card = Register(
            CardZone.Hand,
            0,
            attackDefinition);

        Assert.IsFalse(
            manager.TryTransferCard(
                card.InstanceId,
                CardZone.Hand,
                CardZone.Energy));
    }

    [Test]
    public void NonEnergyCard_CannotRegisterInEnergyZone()
    {
        Assert.Throws<InvalidOperationException>(() =>
            Register(
                CardZone.Energy,
                0,
                attackDefinition));
    }

    [Test]
    public void Registration_EnforcesEnergyCapacity()
    {
        for (int i = 0; i < 6; i++)
        {
            Register(CardZone.Energy);
        }

        Assert.Throws<InvalidOperationException>(() =>
            Register(CardZone.Energy));

        Assert.AreEqual(
            6,
            manager.RegisteredCardCount);
    }

    [Test]
    public void Transaction_CannotExceedEnergyCapacity()
    {
        for (int i = 0; i < 5; i++)
        {
            Register(CardZone.Energy);
        }

        var first = Register(CardZone.Hand);
        var second = Register(CardZone.Hand);

        Assert.IsFalse(
            manager.TryTransferCards(new[]
            {
                Move(first,
                    CardZone.Hand,
                    CardZone.Energy),

                Move(second,
                    CardZone.Hand,
                    CardZone.Energy)
            }));

        Assert.AreEqual(
            5,
            manager.GetZoneCount(0, CardZone.Energy));

        Assert.AreEqual(
            2,
            manager.GetZoneCount(0, CardZone.Hand));
    }

    [Test]
    public void CapacityValidation_UsesFinalState()
    {
        var outgoing = Register(CardZone.Energy);

        for (int i = 0; i < 5; i++)
        {
            Register(CardZone.Energy);
        }

        var incoming = Register(CardZone.Hand);

        Assert.IsTrue(
            manager.TryTransferCards(new[]
            {
                Move(incoming,
                    CardZone.Hand,
                    CardZone.Energy),

                Move(outgoing,
                    CardZone.Energy,
                    CardZone.DiscardPile)
            }));

        Assert.AreEqual(
            6,
            manager.GetZoneCount(0, CardZone.Energy));
    }

    [Test]
    public void Capacity_IsIndependentPerOwner()
    {
        for (int i = 0; i < 6; i++)
        {
            Register(CardZone.Energy, 0);
        }

        var opponentCard = Register(CardZone.Hand, 1);

        Assert.IsTrue(
            manager.TryTransferCard(
                opponentCard.InstanceId,
                CardZone.Hand,
                CardZone.Energy));

        Assert.AreEqual(
            6,
            manager.GetZoneCount(0, CardZone.Energy));

        Assert.AreEqual(
            1,
            manager.GetZoneCount(1, CardZone.Energy));
    }

    [Test]
    public void Validation_DoesNotModifyState()
    {
        var card = Register(CardZone.Hand);

        Assert.IsTrue(
            manager.CanTransferCards(new[]
            {
                Move(card,
                    CardZone.Hand,
                    CardZone.Energy)
            }));

        Assert.AreEqual(
            CardZone.Hand,
            manager.GetZone(card.InstanceId));
    }

    [Test]
    public void SuccessfulTransaction_PublishesOnce()
    {
        var first = Register(CardZone.Energy);
        var second = Register(CardZone.Energy);

        int eventCount = 0;

        IReadOnlyList<CardZoneChange> published = null;

        manager.OnTransactionCommitted += changes =>
        {
            eventCount++;
            published = changes;
        };

        manager.TryTransferCards(new[]
        {
            Move(first,
                CardZone.Energy,
                CardZone.DiscardPile),

            Move(second,
                CardZone.Energy,
                CardZone.DiscardPile)
        });

        Assert.AreEqual(1, eventCount);
        Assert.AreEqual(2, published.Count);
    }

    [Test]
    public void FailedTransaction_PublishesNothing()
    {
        int eventCount = 0;

        manager.OnTransactionCommitted += _ =>
            eventCount++;

        manager.OnCardZoneChanged += (_, _, _) =>
            eventCount++;

        manager.TryTransferCards(new[]
        {
            new CardTransferRequest(
                999,
                CardZone.Hand,
                CardZone.Energy)
        });

        Assert.AreEqual(0, eventCount);
    }

    [Test]
    public void Observers_SeeCompleteCommittedState()
    {
        var first = Register(CardZone.Energy);
        var second = Register(CardZone.Energy);

        bool observedCompleteState = true;

        manager.OnCardZoneChanged += (_, _, _) =>
        {
            observedCompleteState &=
                manager.GetZone(first.InstanceId) ==
                    CardZone.DiscardPile &&
                manager.GetZone(second.InstanceId) ==
                    CardZone.DiscardPile;
        };

        manager.TryTransferCards(new[]
        {
            Move(first,
                CardZone.Energy,
                CardZone.DiscardPile),

            Move(second,
                CardZone.Energy,
                CardZone.DiscardPile)
        });

        Assert.IsTrue(observedCompleteState);
    }

    [Test]
    public void Notification_RejectsReentrantTransfer()
    {
        var first = Register(CardZone.Hand);
        var second = Register(CardZone.Hand);

        bool nestedResult = true;

        manager.OnTransactionCommitted += _ =>
        {
            nestedResult = manager.TryTransferCard(
                second.InstanceId,
                CardZone.Hand,
                CardZone.Energy);
        };

        Assert.IsTrue(
            manager.TryTransferCard(
                first.InstanceId,
                CardZone.Hand,
                CardZone.Energy));

        Assert.IsFalse(nestedResult);

        Assert.AreEqual(
            CardZone.Hand,
            manager.GetZone(second.InstanceId));
    }

    [Test]
    public void EnergyPlacement_AccountingPrecedesEvent()
    {
        var card = Register(CardZone.Hand);

        var energy = new EnergySystem(0, manager);

        int observedPlacementCount = -1;

        manager.OnCardZoneChanged += (_, _, _) =>
        {
            observedPlacementCount =
                energy.EnergyPlacedThisTurn;
        };

        Assert.IsTrue(
            energy.TryPlaceEnergy(card.InstanceId));

        Assert.AreEqual(1, observedPlacementCount);
    }
}