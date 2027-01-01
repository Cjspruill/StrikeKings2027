using System;
using NUnit.Framework;
using StrikeKings.Core;

public class AttackSequenceEnergyEvaluatorTests
{
    [TestCase(3, 2, 1, 0, 0, 0, 3L, -1)]
    [TestCase(3, 2, 2, 0, 0, 0, 4L, 1)]
    [TestCase(3, 1, 1, 2, 0, 0, 4L, 2)]
    [TestCase(0, 1, 0, 0, 0, 0, 1L, 0)]
    [TestCase(0, 0, 0, 0, 0, 0, 0L, -1)]
    [TestCase(1, 0, 1, 3, 0, -1, 2L, 2)]
    [TestCase(3, 2, 2, 2, 0, -1, 3L, -1)]
    [TestCase(3, 0, 0, 0, 1, 0, 3L, -1)]
    [TestCase(3, 2, 1, 0, 1, -1, 3L, -1)]
    [TestCase(5, 2, 1, 1, 0, 0, 4L, -1)]
    public void Evaluate_UsesRunningBudgetAndPerCardFloor(
        int energy, int a, int b, int c, int fighter, int effect,
        long required, int firstUnaffordable)
    {
        var result = AttackSequenceEnergyEvaluator.Evaluate(
            new[] { a, b, c }, energy, fighter, effect);

        Assert.That(result.CardCount, Is.EqualTo(3));
        Assert.That(result.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(result.RequiredEnergy, Is.EqualTo(required));
        Assert.That(result.CanAfford, Is.EqualTo(firstUnaffordable < 0));
        Assert.That(result.FirstUnaffordableIndex, Is.EqualTo(
            firstUnaffordable < 0 ? (int?)null : firstUnaffordable));
        Assert.That(result.EnergyShortfall, Is.EqualTo(Math.Max(0L, required - energy)));
        Assert.That(result.RemainingEnergy, Is.EqualTo(Math.Max(0L, energy - required)));
        Assert.That(result.InitialCost.Value.EffectiveCost,
            Is.EqualTo(Math.Max(0L, (long)a + fighter + effect)));
        Assert.That(result.InitialCost.Value.AvailableEnergy, Is.EqualTo(energy));
    }

    [Test]
    public void Evaluate_EmptyDraftHasNoReservation()
    {
        var result = AttackSequenceEnergyEvaluator.Evaluate(Array.Empty<int>(), 3);
        Assert.That(result.CardCount, Is.Zero);
        Assert.That(result.RequiredEnergy, Is.Zero);
        Assert.That(result.CanAfford, Is.True);
        Assert.That(result.RemainingEnergy, Is.EqualTo(3));
        Assert.That(result.FirstUnaffordableIndex, Is.Null);
        Assert.That(result.InitialCost, Is.Null);
    }

    [Test]
    public void Evaluate_LargeCostAndModifiersNeverOverflow()
    {
        var values = new[] { int.MaxValue, int.MaxValue, int.MaxValue };
        var result = AttackSequenceEnergyEvaluator.Evaluate(
            values, int.MaxValue, int.MaxValue, int.MaxValue);
        Assert.That(result.RequiredEnergy, Is.EqualTo(9L * int.MaxValue));
        Assert.That(result.FirstUnaffordableIndex, Is.EqualTo(0));
        Assert.That(result.EnergyShortfall, Is.EqualTo(8L * int.MaxValue));
        Assert.That(result.RemainingEnergy, Is.Zero);
    }

    [Test]
    public void Evaluate_DoesNotCreditNegativeEffectiveCosts()
    {
        var result = AttackSequenceEnergyEvaluator.Evaluate(new[] { 0, 3 }, 1,
            effectCostModifier: -2);
        Assert.That(result.RequiredEnergy, Is.EqualTo(1));
        Assert.That(result.RemainingEnergy, Is.Zero);
        Assert.That(result.CanAfford, Is.True);
    }

    [Test]
    public void Evaluate_RemovingCardReleasesReservationWithoutMutatingInput()
    {
        int[] original = { 2, 1 };
        var first = AttackSequenceEnergyEvaluator.Evaluate(original, 3);
        var second = AttackSequenceEnergyEvaluator.Evaluate(new[] { original[0] }, 3);
        Assert.That(first.RemainingEnergy, Is.Zero);
        Assert.That(second.RemainingEnergy, Is.EqualTo(1));
        Assert.That(first.RequiredEnergy, Is.EqualTo(3));
        Assert.That(original, Is.EqualTo(new[] { 2, 1 }));
    }

    [Test]
    public void Evaluate_InvalidInputIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() =>
            AttackSequenceEnergyEvaluator.Evaluate(null, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AttackSequenceEnergyEvaluator.Evaluate(new[] { 0, 0, 0, 0 }, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AttackSequenceEnergyEvaluator.Evaluate(new[] { 0 }, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AttackSequenceEnergyEvaluator.Evaluate(new[] { 1, -1 }, 1));
    }
}
