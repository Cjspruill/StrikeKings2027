using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class ShuffleUtilityTests
{
    [Test]
    public void Shuffle_RejectsNullCollection()
    {
        Assert.Throws<ArgumentNullException>(() =>
            ShuffleUtility.Shuffle<int>(
                null,
                new Random(42)));
    }

    [Test]
    public void Shuffle_RejectsNullRandom()
    {
        var items = new List<int> { 1, 2, 3 };

        Assert.Throws<ArgumentNullException>(() =>
            ShuffleUtility.Shuffle(items, null));
    }

    [Test]
    public void Shuffle_EmptyCollection_RemainsEmpty()
    {
        var items = new List<int>();

        ShuffleUtility.Shuffle(
            items,
            new Random(42));

        Assert.AreEqual(0, items.Count);
    }

    [Test]
    public void Shuffle_SingleItem_RemainsUnchanged()
    {
        var items = new List<int> { 1 };

        ShuffleUtility.Shuffle(
            items,
            new Random(42));

        Assert.AreEqual(1, items.Count);
        Assert.AreEqual(1, items[0]);
    }

    [Test]
    public void Shuffle_PreservesAllItems()
    {
        var original = new List<int>
        {
            1, 2, 3, 4, 5, 6, 7, 8
        };

        var shuffled = new List<int>(original);

        ShuffleUtility.Shuffle(
            shuffled,
            new Random(42));

        CollectionAssert.AreEquivalent(
            original,
            shuffled);
    }

    [Test]
    public void Shuffle_PreservesDuplicateItems()
    {
        var original = new List<int>
        {
            1, 1, 2, 2, 3, 3
        };

        var shuffled = new List<int>(original);

        ShuffleUtility.Shuffle(
            shuffled,
            new Random(42));

        CollectionAssert.AreEquivalent(
            original,
            shuffled);
    }

    [Test]
    public void Shuffle_SameSeed_ProducesSameOrder()
    {
        var first = new List<int>
        {
            1, 2, 3, 4, 5, 6, 7, 8
        };

        var second = new List<int>(first);

        ShuffleUtility.Shuffle(
            first,
            new Random(42));

        ShuffleUtility.Shuffle(
            second,
            new Random(42));

        CollectionAssert.AreEqual(
            first,
            second);
    }

    [Test]
    public void Shuffle_ChangesOriginalOrder()
    {
        var original = new List<int>
        {
            1, 2, 3, 4, 5, 6, 7, 8
        };

        var shuffled = new List<int>(original);

        ShuffleUtility.Shuffle(
            shuffled,
            new Random(42));

        CollectionAssert.AreNotEqual(
            original,
            shuffled);
    }
}