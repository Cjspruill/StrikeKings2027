using System;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EnergySystemTests
{
    private CardZoneManager zoneManager;
    private EnergySystem energySystem;

    private EnergyCardData energyDefinition;
    private AttackCardData attackDefinition;

    private int nextInstanceId;

    [SetUp]
    public void SetUp()
    {
        zoneManager = new CardZoneManager();

        energySystem = new EnergySystem(
            0,
            zoneManager);

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        nextInstanceId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(
            energyDefinition);

        UnityEngine.Object.DestroyImmediate(
            attackDefinition);
    }

    private CardInstance RegisterEnergy(
        CardZone zone = CardZone.Hand,
        int ownerId = 0)
    {
        var card = new CardInstance(
            nextInstanceId++,
            ownerId,
            energyDefinition);

        zoneManager.RegisterCard(card, zone);

        return card;
    }

    [Test]
    public void Constructor_RejectsNegativeOwner()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new EnergySystem(-1, zoneManager));
    }

    [Test]
    public void Constructor_RejectsNullZoneManager()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new EnergySystem(0, null));
    }

    [Test]
    public void InitialState_HasZeroEnergy()
    {
        Assert.AreEqual(0, energySystem.AvailableEnergy);
        Assert.AreEqual(6, energySystem.RemainingCapacity);
        Assert.AreEqual(2, energySystem.PlacementAllowance);
        Assert.AreEqual(0, energySystem.EnergyPlacedThisTurn);
    }

    [Test]
    public void AvailableEnergy_DerivesFromCardZone()
    {
        var card = RegisterEnergy(CardZone.Energy);

        Assert.AreEqual(1, energySystem.AvailableEnergy);

        zoneManager.TryTransferCard(
            card.InstanceId,
            CardZone.Energy,
            CardZone.DiscardPile);

        Assert.AreEqual(0, energySystem.AvailableEnergy);
    }

    [Test]
    public void AvailableEnergy_ExcludesOpponentCards()
    {
        RegisterEnergy(CardZone.Energy, 0);
        RegisterEnergy(CardZone.Energy, 1);

        Assert.AreEqual(1, energySystem.AvailableEnergy);
    }

    [Test]
    public void TryPlaceEnergy_TransfersCardFromHand()
    {
        var card = RegisterEnergy();

        Assert.IsTrue(
            energySystem.TryPlaceEnergy(card.InstanceId));

        Assert.AreEqual(
            CardZone.Energy,
            zoneManager.GetZone(card.InstanceId));

        Assert.AreEqual(1, energySystem.AvailableEnergy);
        Assert.AreEqual(1, energySystem.EnergyPlacedThisTurn);
    }

    [Test]
    public void TryPlaceEnergy_EnforcesPlacementAllowance()
    {
        var first = RegisterEnergy();
        var second = RegisterEnergy();
        var third = RegisterEnergy();

        Assert.IsTrue(
            energySystem.TryPlaceEnergy(first.InstanceId));

        Assert.IsTrue(
            energySystem.TryPlaceEnergy(second.InstanceId));

        Assert.IsFalse(
            energySystem.TryPlaceEnergy(third.InstanceId));

        Assert.AreEqual(2, energySystem.AvailableEnergy);
        Assert.AreEqual(0,
            energySystem.RemainingPlacementAllowance);
    }

    [Test]
    public void TryPlaceEnergy_EnforcesMaximumCapacity()
    {
        for (int i = 0; i < 6; i++)
        {
            RegisterEnergy(CardZone.Energy);
        }

        var card = RegisterEnergy();

        Assert.IsTrue(energySystem.IsFull);

        Assert.IsFalse(
            energySystem.TryPlaceEnergy(card.InstanceId));

        Assert.AreEqual(6, energySystem.AvailableEnergy);
        Assert.AreEqual(0, energySystem.EnergyPlacedThisTurn);
    }

    [Test]
    public void TryPlaceEnergy_RejectsOpponentCard()
    {
        var card = RegisterEnergy(CardZone.Hand, 1);

        Assert.IsFalse(
            energySystem.TryPlaceEnergy(card.InstanceId));
    }

    [Test]
    public void TryPlaceEnergy_RejectsNonEnergyCard()
    {
        var card = new CardInstance(
            nextInstanceId++,
            0,
            attackDefinition);

        zoneManager.RegisterCard(card, CardZone.Hand);

        Assert.IsFalse(
            energySystem.TryPlaceEnergy(card.InstanceId));
    }

    [Test]
    public void TryPlaceEnergy_RejectsIncorrectSource()
    {
        var card = RegisterEnergy(CardZone.DiscardPile);

        Assert.IsFalse(
            energySystem.TryPlaceEnergy(card.InstanceId));
    }

    [Test]
    public void TryPlaceEnergy_RejectsUnknownInstance()
    {
        Assert.IsFalse(
            energySystem.TryPlaceEnergy(999));
    }

    [Test]
    public void FailedPlacement_DoesNotConsumeAllowance()
    {
        energySystem.TryPlaceEnergy(999);

        Assert.AreEqual(0, energySystem.EnergyPlacedThisTurn);
        Assert.AreEqual(2,
            energySystem.RemainingPlacementAllowance);
    }

    [TestCase(-1, false)]
    [TestCase(0, true)]
    [TestCase(1, true)]
    [TestCase(2, true)]
    [TestCase(3, false)]
    public void CanAfford_ValidatesAvailableEnergy(
        int amount,
        bool expected)
    {
        RegisterEnergy(CardZone.Energy);
        RegisterEnergy(CardZone.Energy);

        Assert.AreEqual(
            expected,
            energySystem.CanAfford(amount));
    }

    [Test]
    public void OwnerTurnStart_PreservesAvailableEnergy()
    {
        var card = RegisterEnergy();

        energySystem.TryPlaceEnergy(card.InstanceId);
        energySystem.OnOwnerTurnStarted();

        Assert.AreEqual(1, energySystem.AvailableEnergy);
        Assert.AreEqual(0, energySystem.EnergyPlacedThisTurn);
        Assert.AreEqual(2,
            energySystem.RemainingPlacementAllowance);
    }

    [Test]
    public void PlacementAllowance_CanBeIncreased()
    {
        energySystem.SetPlacementAllowance(3);

        for (int i = 0; i < 3; i++)
        {
            var card = RegisterEnergy();

            Assert.IsTrue(
                energySystem.TryPlaceEnergy(card.InstanceId));
        }

        Assert.AreEqual(3, energySystem.AvailableEnergy);
        Assert.AreEqual(0,
            energySystem.RemainingPlacementAllowance);
    }

    [Test]
    public void PlacementAllowance_CanBeDisabled()
    {
        energySystem.SetPlacementAllowance(0);

        var card = RegisterEnergy();

        Assert.IsFalse(
            energySystem.TryPlaceEnergy(card.InstanceId));
    }

    [Test]
    public void PlacementAllowance_RejectsNegativeValue()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            energySystem.SetPlacementAllowance(-1));
    }

    [Test]
    public void OwnerTurnStart_RestoresBaseAllowance()
    {
        energySystem.SetPlacementAllowance(0);

        energySystem.OnOwnerTurnStarted();

        Assert.AreEqual(2, energySystem.PlacementAllowance);
    }

    [Test]
    public void GetEnergyCards_ReturnsOnlyOwnedEnergyZone()
    {
        var card = RegisterEnergy(CardZone.Energy);

        RegisterEnergy(CardZone.Hand);
        RegisterEnergy(CardZone.Energy, 1);

        var result = energySystem.GetEnergyCards();

        Assert.AreEqual(1, result.Count);
        Assert.AreSame(card, result[0]);
    }

    [Test]
    public void IncreasedAllowance_CannotExceedCapacity()
    {
        for (int i = 0; i < 5; i++)
        {
            RegisterEnergy(CardZone.Energy);
        }

        energySystem.SetPlacementAllowance(4);

        var first = RegisterEnergy();
        var second = RegisterEnergy();

        Assert.IsTrue(
            energySystem.TryPlaceEnergy(first.InstanceId));

        Assert.IsFalse(
            energySystem.TryPlaceEnergy(second.InstanceId));

        Assert.AreEqual(6, energySystem.AvailableEnergy);
    }
}