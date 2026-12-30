using System;
using NUnit.Framework;
using StrikeKings.Core;

public class GameplayEventSequenceAllocatorTests
{
    [Test]
    public void Constructor_DefaultsToZero()
    {
        var allocator =
            new GameplayEventSequenceAllocator();

        Assert.That(
            allocator.LastAllocatedSequenceNumber,
            Is.Zero);

        Assert.That(allocator.IsExhausted, Is.False);
    }

    [TestCase(0L)]
    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue)]
    public void Constructor_PreservesInitialSequence(
        long initialSequence)
    {
        var allocator =
            new GameplayEventSequenceAllocator(
                initialSequence);

        Assert.That(
            allocator.LastAllocatedSequenceNumber,
            Is.EqualTo(initialSequence));
    }

    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    public void Constructor_RejectsNegativeSequence(
        long initialSequence)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new GameplayEventSequenceAllocator(
                    initialSequence));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("lastAllocatedSequenceNumber"));
    }

    [Test]
    public void PeekNext_ReturnsOneInitially()
    {
        var allocator =
            new GameplayEventSequenceAllocator();

        Assert.That(
            allocator.PeekNext(),
            Is.EqualTo(1L));
    }

    [TestCase(0L)]
    [TestCase(1L)]
    [TestCase(100L)]
    [TestCase(long.MaxValue - 1)]
    public void PeekNext_DoesNotModifySequence(
        long initialSequence)
    {
        var allocator =
            new GameplayEventSequenceAllocator(
                initialSequence);

        Assert.That(
            allocator.PeekNext(),
            Is.EqualTo(initialSequence + 1));

        Assert.That(
            allocator.PeekNext(),
            Is.EqualTo(initialSequence + 1));

        Assert.That(
            allocator.LastAllocatedSequenceNumber,
            Is.EqualTo(initialSequence));
    }

    [Test]
    public void AllocateNext_ReturnsOneInitially()
    {
        var allocator =
            new GameplayEventSequenceAllocator();

        Assert.That(
            allocator.AllocateNext(),
            Is.EqualTo(1L));

        Assert.That(
            allocator.LastAllocatedSequenceNumber,
            Is.EqualTo(1L));
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(100)]
    [TestCase(1000)]
    public void AllocateNext_ProducesConsecutiveNumbers(
        int count)
    {
        var allocator =
            new GameplayEventSequenceAllocator();

        for (int i = 1; i <= count; i++)
        {
            Assert.That(
                allocator.AllocateNext(),
                Is.EqualTo((long)i));
        }

        Assert.That(
            allocator.LastAllocatedSequenceNumber,
            Is.EqualTo((long)count));
    }

    [Test]
    public void AllocateNext_ContinuesFromInitialSequence()
    {
        var allocator =
            new GameplayEventSequenceAllocator(100);

        Assert.That(
            allocator.AllocateNext(),
            Is.EqualTo(101L));

        Assert.That(
            allocator.AllocateNext(),
            Is.EqualTo(102L));
    }

    [Test]
    public void PeekNext_ReflectsPreviousAllocation()
    {
        var allocator =
            new GameplayEventSequenceAllocator();

        allocator.AllocateNext();

        Assert.That(
            allocator.PeekNext(),
            Is.EqualTo(2L));
    }

    [Test]
    public void AllocateNext_MatchesPreviouslyPeekedValue()
    {
        var allocator =
            new GameplayEventSequenceAllocator(10);

        long expected = allocator.PeekNext();

        Assert.That(
            allocator.AllocateNext(),
            Is.EqualTo(expected));
    }

    [Test]
    public void SeparateAllocators_MaintainIndependentSequences()
    {
        var first =
            new GameplayEventSequenceAllocator();

        var second =
            new GameplayEventSequenceAllocator();

        first.AllocateNext();
        first.AllocateNext();

        Assert.That(
            second.LastAllocatedSequenceNumber,
            Is.Zero);

        Assert.That(
            second.AllocateNext(),
            Is.EqualTo(1L));

        Assert.That(
            first.LastAllocatedSequenceNumber,
            Is.EqualTo(2L));
    }

    [TestCase(0L, false)]
    [TestCase(100L, false)]
    [TestCase(long.MaxValue - 1, false)]
    [TestCase(long.MaxValue, true)]
    public void IsExhausted_ReflectsSequenceCapacity(
        long initialSequence,
        bool expected)
    {
        var allocator =
            new GameplayEventSequenceAllocator(
                initialSequence);

        Assert.That(
            allocator.IsExhausted,
            Is.EqualTo(expected));
    }

    [Test]
    public void AllocateNext_AllowsFinalAvailableSequence()
    {
        var allocator =
            new GameplayEventSequenceAllocator(
                long.MaxValue - 1);

        Assert.That(
            allocator.AllocateNext(),
            Is.EqualTo(long.MaxValue));

        Assert.That(allocator.IsExhausted, Is.True);
    }

    [Test]
    public void PeekNext_RejectsExhaustedSequence()
    {
        var allocator =
            new GameplayEventSequenceAllocator(
                long.MaxValue);

        Assert.Throws<InvalidOperationException>(() =>
            allocator.PeekNext());
    }

    [Test]
    public void AllocateNext_RejectsExhaustedSequence()
    {
        var allocator =
            new GameplayEventSequenceAllocator(
                long.MaxValue);

        Assert.Throws<InvalidOperationException>(() =>
            allocator.AllocateNext());
    }

    [Test]
    public void FailedAllocation_DoesNotModifySequence()
    {
        var allocator =
            new GameplayEventSequenceAllocator(
                long.MaxValue);

        Assert.Throws<InvalidOperationException>(() =>
            allocator.AllocateNext());

        Assert.That(
            allocator.LastAllocatedSequenceNumber,
            Is.EqualTo(long.MaxValue));

        Assert.That(allocator.IsExhausted, Is.True);
    }

    [Test]
    public void RepeatedExhaustedAllocations_DoNotWrap()
    {
        var allocator =
            new GameplayEventSequenceAllocator(
                long.MaxValue);

        for (int i = 0; i < 10; i++)
        {
            Assert.Throws<InvalidOperationException>(() =>
                allocator.AllocateNext());
        }

        Assert.That(
            allocator.LastAllocatedSequenceNumber,
            Is.EqualTo(long.MaxValue));
    }
}