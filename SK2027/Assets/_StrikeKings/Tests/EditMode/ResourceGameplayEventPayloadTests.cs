using System;
using NUnit.Framework;
using StrikeKings.Core;

public class ResourceGameplayEventPayloadTests
{
    [TestCase(5, 10)]
    [TestCase(10, 5)]
    [TestCase(0, 10)]
    [TestCase(10, 0)]
    public void Constructor_PreservesValues(
        int previous,
        int current)
    {
        var payload =
            new ResourceGameplayEventPayload(
                previous, current);

        Assert.That(
            payload.PreviousValue,
            Is.EqualTo(previous));

        Assert.That(
            payload.CurrentValue,
            Is.EqualTo(current));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativePreviousValue(
        int value)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new ResourceGameplayEventPayload(value, 5));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("previousValue"));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_RejectsNegativeCurrentValue(
        int value)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new ResourceGameplayEventPayload(5, value));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("currentValue"));
    }

    [TestCase(0)]
    [TestCase(5)]
    [TestCase(int.MaxValue)]
    public void Constructor_RejectsUnchangedValue(int value)
    {
        Assert.Throws<ArgumentException>(() =>
            new ResourceGameplayEventPayload(value, value));
    }

    [TestCase(5, 10, 5)]
    [TestCase(10, 5, 5)]
    [TestCase(0, 10, 10)]
    [TestCase(10, 0, 10)]
    [TestCase(0, int.MaxValue, int.MaxValue)]
    [TestCase(int.MaxValue, 0, int.MaxValue)]
    public void AmountChanged_ReturnsAbsoluteDifference(
        int previous,
        int current,
        int expected)
    {
        var payload =
            new ResourceGameplayEventPayload(
                previous, current);

        Assert.That(
            payload.AmountChanged,
            Is.EqualTo(expected));
    }

    [TestCase(0, 1)]
    [TestCase(5, 10)]
    public void IncreasingResource_ReportsIncrease(
        int previous,
        int current)
    {
        var payload =
            new ResourceGameplayEventPayload(
                previous, current);

        Assert.That(payload.IsIncrease, Is.True);
        Assert.That(payload.IsDecrease, Is.False);
    }

    [TestCase(1, 0)]
    [TestCase(10, 5)]
    public void DecreasingResource_ReportsDecrease(
        int previous,
        int current)
    {
        var payload =
            new ResourceGameplayEventPayload(
                previous, current);

        Assert.That(payload.IsIncrease, Is.False);
        Assert.That(payload.IsDecrease, Is.True);
    }

    [Test]
    public void Payload_IsImmutable()
    {
        var type = typeof(ResourceGameplayEventPayload);

        Assert.That(type.IsSealed, Is.True);

        foreach (var property in type.GetProperties())
            Assert.That(property.CanWrite, Is.False);
    }

    [Test]
    public void Payload_InheritsBaseContract()
    {
        GameplayEventPayload payload =
            new ResourceGameplayEventPayload(5, 10);

        Assert.That(
            payload,
            Is.TypeOf<ResourceGameplayEventPayload>());
    }
}