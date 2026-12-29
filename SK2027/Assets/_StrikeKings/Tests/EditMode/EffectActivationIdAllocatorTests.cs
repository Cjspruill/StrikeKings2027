using System;
using NUnit.Framework;
using StrikeKings.Core;

public class EffectActivationIdAllocatorTests
{
    [TestCase(0)]
    [TestCase(-1)]
    public void InvalidStartingId_IsRejected(int id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new EffectActivationIdAllocator(id));
    }

    [Test]
    public void Allocate_ReturnsSequentialIds()
    {
        var allocator =
            new EffectActivationIdAllocator();

        Assert.IsTrue(
            allocator.TryAllocate(out int first));

        Assert.IsTrue(
            allocator.TryAllocate(out int second));

        Assert.AreEqual(1, first);
        Assert.AreEqual(2, second);
        Assert.AreEqual(2L, allocator.AllocatedCount);
    }

    [Test]
    public void ExhaustedAllocator_RejectsFurtherAllocation()
    {
        var allocator =
            new EffectActivationIdAllocator(int.MaxValue);

        Assert.IsTrue(
            allocator.TryAllocate(out int last));

        Assert.AreEqual(int.MaxValue, last);
        Assert.IsTrue(allocator.IsExhausted);
        Assert.AreEqual(0L, allocator.RemainingCapacity);

        Assert.IsFalse(
            allocator.TryAllocate(out int rejected));

        Assert.AreEqual(0, rejected);
        Assert.AreEqual(1L, allocator.AllocatedCount);
    }

    [Test]
    public void IndependentAllocators_HaveIndependentSequences()
    {
        var first = new EffectActivationIdAllocator();
        var second = new EffectActivationIdAllocator();

        first.TryAllocate(out _);
        first.TryAllocate(out _);

        Assert.IsTrue(
            second.TryAllocate(out int id));

        Assert.AreEqual(1, id);
        Assert.AreEqual(2L, first.AllocatedCount);
        Assert.AreEqual(1L, second.AllocatedCount);
    }
}