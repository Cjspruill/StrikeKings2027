using System;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class CardInstanceTests
{
    private EnergyCardData definition;

    [SetUp]
    public void SetUp()
    {
        definition =
            ScriptableObject.CreateInstance<EnergyCardData>();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(definition);
    }

    [Test]
    public void Constructor_AssignsExpectedValues()
    {
        var instance = new CardInstance(1, 0, definition);

        Assert.AreEqual(1, instance.InstanceId);
        Assert.AreEqual(0, instance.OwnerId);
        Assert.AreSame(definition, instance.Definition);
        Assert.AreEqual(CardType.Energy, instance.CardType);
    }

    [Test]
    public void MultipleInstances_CanShareDefinition()
    {
        var first = new CardInstance(1, 0, definition);
        var second = new CardInstance(2, 0, definition);

        Assert.AreNotSame(first, second);
        Assert.AreNotEqual(
            first.InstanceId,
            second.InstanceId);

        Assert.AreSame(
            first.Definition,
            second.Definition);
    }

    [Test]
    public void Constructor_RejectsNullDefinition()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new CardInstance(1, 0, null));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Constructor_RejectsInvalidInstanceId(int id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new CardInstance(id, 0, definition));
    }

    [Test]
    public void Constructor_RejectsNegativeOwnerId()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new CardInstance(1, -1, definition));
    }
}