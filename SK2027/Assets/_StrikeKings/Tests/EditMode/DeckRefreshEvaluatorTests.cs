using System;
using NUnit.Framework;
using StrikeKings.Core;

public class DeckRefreshEvaluatorTests
{
    #region Eligibility Tests

    [Test]
    public void Evaluate_NoDrawDemand_IsRejected()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            0, 0, 10, 2, 100);

        Assert.AreEqual(
            DeckRefreshStatus.NoDrawDemand,
            result.Status);

        Assert.IsFalse(result.CanRefresh);
    }

    [Test]
    public void Evaluate_DefeatedPlayer_IsRejected()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 2, 0);

        Assert.AreEqual(
            DeckRefreshStatus.PlayerDefeated,
            result.Status);

        Assert.IsFalse(result.CanRefresh);
    }

    [Test]
    public void Evaluate_NonEmptyDeck_IsRejected()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 3, 10, 2, 100);

        Assert.AreEqual(
            DeckRefreshStatus.DeckNotEmpty,
            result.Status);

        Assert.IsFalse(result.CanRefresh);
    }

    [TestCase(1)]
    [TestCase(2)]
    public void Evaluate_EmptyDiscard_WithEnergy_IsEligible(
       int energyCount)
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 0, energyCount, 100);

        Assert.AreEqual(
            DeckRefreshStatus.Eligible,
            result.Status);

        Assert.IsTrue(result.CanRefresh);

        Assert.AreEqual(
            DeckRefreshCostType.Energy,
            result.CostType);

        Assert.AreEqual(1, result.CostAmount);
        Assert.IsFalse(result.WouldCauseDefeat);
    }

    [TestCase(100, false)]
    [TestCase(5, true)]
    [TestCase(1, true)]
    public void Evaluate_EmptyDiscard_WithoutEnergy_SelectsDurability(
        int durability,
        bool wouldCauseDefeat)
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 0, 0, durability);

        Assert.IsTrue(result.CanRefresh);

        Assert.AreEqual(
            DeckRefreshStatus.Eligible,
            result.Status);

        Assert.AreEqual(
            DeckRefreshCostType.Durability,
            result.CostType);

        Assert.AreEqual(5, result.CostAmount);

        Assert.AreEqual(
            wouldCauseDefeat,
            result.WouldCauseDefeat);
    }

    [Test]
    public void Evaluate_ValidState_IsEligible()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 2, 100);

        Assert.AreEqual(
            DeckRefreshStatus.Eligible,
            result.Status);

        Assert.IsTrue(result.CanRefresh);
    }

    [Test]
    public void Evaluate_SingleDiscardCard_IsEligible()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 1, 2, 100);

        Assert.IsTrue(result.CanRefresh);
    }

    [Test]
    public void Evaluate_DemandExceedsDiscard_IsEligible()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            7, 0, 2, 2, 100);

        Assert.IsTrue(result.CanRefresh);
    }

    #endregion

    #region Cost Selection Tests

    [Test]
    public void Evaluate_EnergyAvailable_SelectsEnergy()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 3, 100);

        Assert.AreEqual(
            DeckRefreshCostType.Energy,
            result.CostType);

        Assert.AreEqual(1, result.CostAmount);
    }

    [Test]
    public void Evaluate_ExactlyOneEnergy_SelectsEnergy()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 1, 100);

        Assert.AreEqual(
            DeckRefreshCostType.Energy,
            result.CostType);

        Assert.AreEqual(1, result.CostAmount);
    }

    [Test]
    public void Evaluate_NoEnergy_SelectsDurability()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 0, 100);

        Assert.AreEqual(
            DeckRefreshCostType.Durability,
            result.CostType);

        Assert.AreEqual(5, result.CostAmount);
    }

    [Test]
    public void Evaluate_CostDoesNotScaleWithDrawDemand()
    {
        var first = DeckRefreshEvaluator.Evaluate(
            1, 0, 10, 3, 100);

        var second = DeckRefreshEvaluator.Evaluate(
            7, 0, 10, 3, 100);

        Assert.AreEqual(
            first.CostAmount,
            second.CostAmount);
    }

    [Test]
    public void Evaluate_CostDoesNotScaleWithDiscardCount()
    {
        var first = DeckRefreshEvaluator.Evaluate(
            2, 0, 1, 0, 100);

        var second = DeckRefreshEvaluator.Evaluate(
            2, 0, 40, 0, 100);

        Assert.AreEqual(
            first.CostAmount,
            second.CostAmount);
    }

    [TestCase(0, 0, 10, 2, 100)]
    [TestCase(2, 0, 10, 2, 0)]
    [TestCase(2, 3, 10, 2, 100)]
    [TestCase(2, 1, 0, 0, 100)]
    public void Evaluate_IneligibleState_HasNoCost(
        int demand,
        int deck,
        int discard,
        int energy,
        int durability)
    {
        var result = DeckRefreshEvaluator.Evaluate(
            demand,
            deck,
            discard,
            energy,
            durability);

        Assert.IsFalse(result.CanRefresh);

        Assert.AreEqual(
            DeckRefreshCostType.None,
            result.CostType);

        Assert.AreEqual(0, result.CostAmount);
        Assert.IsFalse(result.WouldCauseDefeat);
    }

    #endregion

    #region Defeat Prediction Tests

    [Test]
    public void Evaluate_SufficientDurability_IsNonLethal()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 0, 6);

        Assert.IsTrue(result.CanRefresh);
        Assert.IsFalse(result.WouldCauseDefeat);
    }

    [Test]
    public void Evaluate_ExactlyFiveDurability_PredictsDefeat()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 0, 5);

        Assert.IsTrue(result.CanRefresh);
        Assert.IsTrue(result.WouldCauseDefeat);

        Assert.AreEqual(5, result.CostAmount);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void Evaluate_LowDurability_PredictsDefeat(
        int durability)
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 0, durability);

        Assert.IsTrue(result.CanRefresh);
        Assert.IsTrue(result.WouldCauseDefeat);
    }

    [Test]
    public void Evaluate_EnergyAvailable_PreventsDurabilityCost()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 1, 1);

        Assert.IsTrue(result.CanRefresh);
        Assert.IsFalse(result.WouldCauseDefeat);

        Assert.AreEqual(
            DeckRefreshCostType.Energy,
            result.CostType);
    }

    #endregion

    #region Input Validation Tests

    [TestCase(-1, 0, 10, 2, 100, "remainingDrawDemand")]
    [TestCase(2, -1, 10, 2, 100, "deckCount")]
    [TestCase(2, 0, -1, 2, 100, "discardCount")]
    [TestCase(2, 0, 10, -1, 100, "currentEnergy")]
    [TestCase(2, 0, 10, 2, -1, "currentDurability")]
    public void Evaluate_NegativeInput_Throws(
        int demand,
        int deck,
        int discard,
        int energy,
        int durability,
        string expectedParameter)
    {
        var exception =
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                DeckRefreshEvaluator.Evaluate(
                    demand,
                    deck,
                    discard,
                    energy,
                    durability));

        Assert.AreEqual(
            expectedParameter,
            exception.ParamName);
    }

    #endregion

    #region Evaluation Consistency Tests

    [Test]
    public void Evaluate_RepeatedEvaluation_IsConsistent()
    {
        var first = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 0, 5);

        var second = DeckRefreshEvaluator.Evaluate(
            2, 0, 10, 0, 5);

        Assert.AreEqual(first.Status, second.Status);
        Assert.AreEqual(first.CostType, second.CostType);
        Assert.AreEqual(first.CostAmount, second.CostAmount);

        Assert.AreEqual(
            first.WouldCauseDefeat,
            second.WouldCauseDefeat);
    }

    [Test]
    public void Evaluate_LargeDemand_DoesNotOverflow()
    {
        var result = DeckRefreshEvaluator.Evaluate(
            int.MaxValue,
            0,
            10,
            0,
            100);

        Assert.IsTrue(result.CanRefresh);
        Assert.AreEqual(5, result.CostAmount);
    }

    #endregion
}