using NUnit.Framework;
using StrikeKings.Core;

public class AIResourceEvaluationTests
{
    [TestCase(0, 60)]
    [TestCase(3, 36)]
    [TestCase(6, 12)]
    [TestCase(-1, 60)]
    [TestCase(7, 12)]
    public void EnergyGain_ValuesScarcity(int available, int expected)
    {
        Assert.That(AIResourceEvaluation.EnergyGain(available), Is.EqualTo(expected));
    }

    [TestCase(0, 0)]
    [TestCase(2, 16)]
    [TestCase(6, 48)]
    [TestCase(int.MaxValue, 48)]
    public void PrintedCostPenalty_IsBounded(int cost, int expected)
    {
        Assert.That(AIResourceEvaluation.PrintedCostPenalty(cost), Is.EqualTo(expected));
    }

    [TestCase(2, 20)]
    [TestCase(6, 60)]
    public void AllEnergyRisk_ReflectsReserve(int available, int expected)
    {
        Assert.That(AIResourceEvaluation.AllEnergyRisk(available), Is.EqualTo(expected));
    }

    [Test]
    public void ResourcePenalty_UsesProfileWeight()
    {
        var score = new AIDecisionScore(400, energy: -16);
        Assert.That(score.Total(AIDifficultyProfile.GetDefault(AIDifficulty.Easy)), Is.EqualTo(396m));
        Assert.That(score.Total(AIDifficultyProfile.GetDefault(AIDifficulty.Hard)), Is.EqualTo(384m));
    }
}
