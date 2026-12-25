using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public class CardInstanceIdAllocatorTests
{
    private CardInstanceIdAllocator allocator;

    [SetUp]
    public void SetUp()
    {
        allocator = new CardInstanceIdAllocator();
    }

    #region Constructor Tests

    [Test]
    public void Constructor_DefaultStartsAtOne()
    {
        Assert.AreEqual(1, allocator.Allocate());
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_InvalidStartingId_Throws(
        int startingId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new CardInstanceIdAllocator(startingId));
    }

    [Test]
    public void Constructor_CustomStartingId_IsRespected()
    {
        allocator = new CardInstanceIdAllocator(100);

        Assert.AreEqual(100, allocator.Allocate());
        Assert.AreEqual(101, allocator.Allocate());
    }

    [Test]
    public void Constructor_AllocatedCountStartsAtZero()
    {
        Assert.AreEqual(0L, allocator.AllocatedCount);
    }

    [Test]
    public void Constructor_RemainingCapacityIsCorrect()
    {
        Assert.AreEqual(
            (long)int.MaxValue,
            allocator.RemainingCapacity);
    }

    [Test]
    public void Constructor_CustomStart_CapacityIsCorrect()
    {
        allocator = new CardInstanceIdAllocator(100);

        Assert.AreEqual(
            (long)int.MaxValue - 99,
            allocator.RemainingCapacity);
    }

    #endregion

    #region Individual Allocation Tests

    [Test]
    public void Allocate_ReturnsSequentialIds()
    {
        Assert.AreEqual(1, allocator.Allocate());
        Assert.AreEqual(2, allocator.Allocate());
        Assert.AreEqual(3, allocator.Allocate());
    }

    [Test]
    public void Allocate_IncrementsAllocatedCount()
    {
        allocator.Allocate();
        allocator.Allocate();

        Assert.AreEqual(2L, allocator.AllocatedCount);
    }

    [Test]
    public void Allocate_DecreasesRemainingCapacity()
    {
        allocator.Allocate();

        Assert.AreEqual(
            (long)int.MaxValue - 1,
            allocator.RemainingCapacity);
    }

    [Test]
    public void Allocate_DoesNotProduceDuplicateIds()
    {
        var ids = new HashSet<int>();

        for (int i = 0; i < 1000; i++)
        {
            Assert.IsTrue(
                ids.Add(allocator.Allocate()));
        }

        Assert.AreEqual(1000, ids.Count);
    }

    #endregion

    #region Batch Allocation Tests

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void AllocateBatch_NegativeCount_Throws(
        int count)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            allocator.AllocateBatch(count));

        Assert.AreEqual(0L, allocator.AllocatedCount);
    }

    [Test]
    public void AllocateBatch_Zero_ReturnsEmptyCollection()
    {
        var ids = allocator.AllocateBatch(0);

        Assert.AreEqual(0, ids.Count);
        Assert.AreEqual(0L, allocator.AllocatedCount);
        Assert.AreEqual(1, allocator.Allocate());
    }

    [TestCase(1)]
    [TestCase(5)]
    [TestCase(125)]
    [TestCase(250)]
    public void AllocateBatch_ReturnsRequestedQuantity(
        int count)
    {
        var ids = allocator.AllocateBatch(count);

        Assert.AreEqual(count, ids.Count);
        Assert.AreEqual(
            (long)count,
            allocator.AllocatedCount);
    }

    [Test]
    public void AllocateBatch_ReturnsContiguousIds()
    {
        var ids = allocator.AllocateBatch(5);

        CollectionAssert.AreEqual(
            new[] { 1, 2, 3, 4, 5 },
            ids);
    }

    [Test]
    public void AllocateBatch_UpdatesNextIndividualId()
    {
        allocator.AllocateBatch(125);

        Assert.AreEqual(126, allocator.Allocate());
    }

    [Test]
    public void AllocateBatch_AfterIndividualAllocation()
    {
        allocator.Allocate();

        var ids = allocator.AllocateBatch(3);

        CollectionAssert.AreEqual(
            new[] { 2, 3, 4 },
            ids);
    }

    [Test]
    public void AllocateBatch_ReturnsReadOnlyCollection()
    {
        var ids = allocator.AllocateBatch(5);

        var collection = (IList<int>)ids;

        Assert.Throws<NotSupportedException>(() =>
            collection.Clear());
    }

    [Test]
    public void AllocateBatch_PreviousResultRemainsUnchanged()
    {
        var first = allocator.AllocateBatch(3);

        allocator.AllocateBatch(10);

        CollectionAssert.AreEqual(
            new[] { 1, 2, 3 },
            first);
    }

    #endregion

    #region Capacity Tests

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void CanAllocate_NegativeCount_Throws(
        int count)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            allocator.CanAllocate(count));
    }

    [Test]
    public void CanAllocate_Zero_ReturnsTrue()
    {
        Assert.IsTrue(allocator.CanAllocate(0));
    }

    [Test]
    public void CanAllocate_ValidCount_ReturnsTrue()
    {
        Assert.IsTrue(allocator.CanAllocate(250));
    }

    [Test]
    public void CanAllocate_DoesNotConsumeIds()
    {
        allocator.CanAllocate(250);

        Assert.AreEqual(0L, allocator.AllocatedCount);
        Assert.AreEqual(1, allocator.Allocate());
    }

    [Test]
    public void CanAllocate_InsufficientCapacity_ReturnsFalse()
    {
        allocator =
            new CardInstanceIdAllocator(int.MaxValue);

        Assert.IsFalse(allocator.CanAllocate(2));
    }

    [Test]
    public void Allocate_FinalAvailableId_IsValid()
    {
        allocator =
            new CardInstanceIdAllocator(int.MaxValue);

        Assert.AreEqual(
            int.MaxValue,
            allocator.Allocate());

        Assert.IsTrue(allocator.IsExhausted);
        Assert.AreEqual(0L, allocator.RemainingCapacity);
    }

    [Test]
    public void Allocate_AfterExhaustion_Throws()
    {
        allocator =
            new CardInstanceIdAllocator(int.MaxValue);

        allocator.Allocate();

        Assert.Throws<InvalidOperationException>(() =>
            allocator.Allocate());

        Assert.AreEqual(1L, allocator.AllocatedCount);
    }

    [Test]
    public void AllocateBatch_ExactRemainingCapacity_Succeeds()
    {
        allocator =
            new CardInstanceIdAllocator(
                int.MaxValue - 2);

        var ids = allocator.AllocateBatch(3);

        CollectionAssert.AreEqual(
            new[]
            {
                int.MaxValue - 2,
                int.MaxValue - 1,
                int.MaxValue
            },
            ids);

        Assert.IsTrue(allocator.IsExhausted);
    }

    [Test]
    public void AllocateBatch_ExceedsCapacity_IsAtomic()
    {
        allocator =
            new CardInstanceIdAllocator(
                int.MaxValue - 1);

        Assert.Throws<InvalidOperationException>(() =>
            allocator.AllocateBatch(3));

        Assert.AreEqual(0L, allocator.AllocatedCount);
        Assert.AreEqual(2L, allocator.RemainingCapacity);

        Assert.AreEqual(
            int.MaxValue - 1,
            allocator.Allocate());
    }

    [Test]
    public void AllocateBatch_ZeroAfterExhaustion_Succeeds()
    {
        allocator =
            new CardInstanceIdAllocator(int.MaxValue);

        allocator.Allocate();

        var ids = allocator.AllocateBatch(0);

        Assert.AreEqual(0, ids.Count);
        Assert.IsTrue(allocator.IsExhausted);
    }

    [Test]
    public void AllocateBatch_PositiveAfterExhaustion_Throws()
    {
        allocator =
            new CardInstanceIdAllocator(int.MaxValue);

        allocator.Allocate();

        Assert.Throws<InvalidOperationException>(() =>
            allocator.AllocateBatch(1));
    }

    #endregion

    #region Match Allocation Tests

    [Test]
    public void TwoPlayerDecks_ReceiveUniqueIds()
    {
        var playerIds =
            allocator.AllocateBatch(125);

        var opponentIds =
            allocator.AllocateBatch(125);

        var combined =
            playerIds.Concat(opponentIds).ToArray();

        Assert.AreEqual(250, combined.Length);

        Assert.AreEqual(
            250,
            combined.Distinct().Count());

        Assert.AreEqual(250L, allocator.AllocatedCount);
    }

    [Test]
    public void TwoPlayerDecks_ReceiveExpectedRanges()
    {
        var playerIds =
            allocator.AllocateBatch(125);

        var opponentIds =
            allocator.AllocateBatch(125);

        Assert.AreEqual(1, playerIds[0]);
        Assert.AreEqual(125, playerIds[124]);

        Assert.AreEqual(126, opponentIds[0]);
        Assert.AreEqual(250, opponentIds[124]);
    }

    [Test]
    public void TwoPlayerDecks_NextIdIs251()
    {
        allocator.AllocateBatch(125);
        allocator.AllocateBatch(125);

        Assert.AreEqual(251, allocator.Allocate());
    }

    [Test]
    public void IndependentAllocators_HaveIndependentState()
    {
        var other = new CardInstanceIdAllocator();

        allocator.AllocateBatch(125);

        Assert.AreEqual(0L, other.AllocatedCount);
        Assert.AreEqual(1, other.Allocate());
        Assert.AreEqual(126, allocator.Allocate());
    }

    [Test]
    public void IdenticalAllocationSequences_AreDeterministic()
    {
        var other = new CardInstanceIdAllocator();

        var first = allocator.AllocateBatch(250);
        var second = other.AllocateBatch(250);

        CollectionAssert.AreEqual(first, second);
    }

    #endregion
}