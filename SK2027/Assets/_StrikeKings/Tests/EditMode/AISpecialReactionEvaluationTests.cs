using NUnit.Framework;
using StrikeKings.Core;

public class AISpecialReactionEvaluationTests
{
    [TestCase(55,55,0)]
    [TestCase(54,55,4)]
    [TestCase(45,55,40)]
    [TestCase(1,55,40)]
    [TestCase(60,55,0)]
    public void MissingDurabilityBenefit_IsBounded(int current,int maximum,int expected)
    {
        Assert.That(AISpecialReactionEvaluation.MissingDurabilityBenefit(current,maximum), Is.EqualTo(expected));
    }
    [TestCase(false,0)]
    [TestCase(true,35)]
    public void ReplacementRisk_IsNonnegative(bool active,int expected)
    {
        Assert.That(AISpecialReactionEvaluation.ReplacementRisk(active), Is.EqualTo(expected));
    }
}
