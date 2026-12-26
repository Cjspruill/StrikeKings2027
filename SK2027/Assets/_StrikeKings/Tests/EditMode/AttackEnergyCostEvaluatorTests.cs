using System;
using NUnit.Framework;
using StrikeKings.Core;

public class AttackEnergyCostEvaluatorTests
{
    [TestCase(0, 0, true)]
    [TestCase(0, 5, true)]
    [TestCase(1, 0, false)]
    [TestCase(1, 1, true)]
    [TestCase(2, 1, false)]
    [TestCase(2, 2, true)]
    [TestCase(3, 5, true)]
    public void Evaluate_BaseCost_DeterminesAffordability(
        int baseCost,
        int availableEnergy,
        bool expectedAffordability)
    {
        var result = AttackEnergyCostEvaluator.Evaluate(
            baseCost,
            availableEnergy);

        Assert.That(
            result.EffectiveCost,
            Is.EqualTo(baseCost));

        Assert.That(
            result.CanAfford,
            Is.EqualTo(expectedAffordability));

        Assert.That(
            result.IsFree,
            Is.EqualTo(baseCost == 0));

        Assert.That(
            result.EnergyShortfall,
            Is.EqualTo(Math.Max(0, baseCost - availableEnergy)));

        if (expectedAffordability)
        {
            Assert.That(
                result.AffordableCost,
                Is.EqualTo(baseCost));
        }
        else
        {
            Assert.That(result.AffordableCost, Is.Null);
        }
    }

    [TestCase(0, 0, 1, false)]
    [TestCase(0, 1, 1, true)]
    [TestCase(2, 2, 3, false)]
    [TestCase(2, 3, 3, true)]
    [TestCase(2, 4, 3, true)]
    public void Evaluate_TitanCostModifier_IncreasesRequiredEnergy(
        int baseCost,
        int availableEnergy,
        int expectedCost,
        bool expectedAffordability)
    {
        var result = AttackEnergyCostEvaluator.Evaluate(
            baseCost,
            availableEnergy,
            fighterCostModifier: 1);

        Assert.That(
            result.FighterCostModifier,
            Is.EqualTo(1));

        Assert.That(
            result.EffectiveCost,
            Is.EqualTo(expectedCost));

        Assert.That(
            result.CanAfford,
            Is.EqualTo(expectedAffordability));
    }

    [TestCase(2, 1, 1, 4L)]
    [TestCase(2, 1, -1, 2L)]
    [TestCase(2, 1, -3, 0L)]
    [TestCase(0, 0, -1, 0L)]
    [TestCase(5, -1, -2, 2L)]
    [TestCase(0, int.MaxValue, int.MaxValue, 4294967294L)]
    [TestCase(
        int.MaxValue,
        int.MaxValue,
        int.MaxValue,
        6442450941L)]
    [TestCase(
        int.MaxValue,
        int.MinValue,
        int.MinValue,
        0L)]
    public void Evaluate_CombinedModifiers_CalculateCorrectCost(
        int baseCost,
        int fighterModifier,
        int effectModifier,
        long expectedCost)
    {
        var result = AttackEnergyCostEvaluator.Evaluate(
            baseCost,
            availableEnergy: 5,
            fighterCostModifier: fighterModifier,
            effectCostModifier: effectModifier);

        Assert.That(
            result.EffectiveCost,
            Is.EqualTo(expectedCost));

        Assert.That(
            result.CanAfford,
            Is.EqualTo(expectedCost <= 5));

        Assert.That(
            result.IsFree,
            Is.EqualTo(expectedCost == 0));
    }

    [Test]
    public void Evaluate_CostBeyondIntegerLimit_CannotBeAfforded()
    {
        var result = AttackEnergyCostEvaluator.Evaluate(
            int.MaxValue,
            int.MaxValue,
            fighterCostModifier: 1);

        Assert.That(
            result.EffectiveCost,
            Is.EqualTo(2147483648L));

        Assert.That(result.CanAfford, Is.False);
        Assert.That(result.AffordableCost, Is.Null);
        Assert.That(result.EnergyShortfall, Is.EqualTo(1));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Evaluate_NegativeBaseCost_Throws(int baseCost)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => AttackEnergyCostEvaluator.Evaluate(
                baseCost,
                5));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Evaluate_NegativeAvailableEnergy_Throws(
        int availableEnergy)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => AttackEnergyCostEvaluator.Evaluate(
                2,
                availableEnergy));
    }

    [Test]
    public void Evaluate_PreservesOriginalInputs()
    {
        var result = AttackEnergyCostEvaluator.Evaluate(
            baseCost: 2,
            availableEnergy: 4,
            fighterCostModifier: 1,
            effectCostModifier: -5);

        Assert.That(result.BaseCost, Is.EqualTo(2));
        Assert.That(result.AvailableEnergy, Is.EqualTo(4));
        Assert.That(result.FighterCostModifier, Is.EqualTo(1));
        Assert.That(result.EffectCostModifier, Is.EqualTo(-5));

        Assert.That(result.RawCost, Is.EqualTo(-2));
        Assert.That(result.EffectiveCost, Is.Zero);
        Assert.That(result.IsFree, Is.True);
        Assert.That(result.CanAfford, Is.True);
    }
}