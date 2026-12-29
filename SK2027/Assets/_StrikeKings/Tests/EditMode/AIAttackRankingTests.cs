using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class AIAttackRankingTests
{
    [Test]
    public void Score_UsesProjectedDamagePaidEnergyAndUnexecutedCards()
    {
        var score = AIAttackRanking.Score(12.5m, 1.5m, 2.25m, 3);
        Assert.That(score.BasePreference, Is.EqualTo(525));
        Assert.That(score.Energy, Is.EqualTo(-12));
        Assert.That(score.Risk, Is.EqualTo(23));
        Assert.That(score.Special, Is.Zero);
        Assert.That(score.Reaction, Is.Zero);
        Assert.That(score.Total(AIDifficultyProfile.GetDefault(AIDifficulty.Hard)), Is.EqualTo(490m));
    }

    [Test]
    public void Score_NoArtificialRewardForCommittingMoreCards()
    {
        var single = AIAttackRanking.Score(6m, 0m, 1m, 1);
        var triple = AIAttackRanking.Score(6m, 0m, 3m, 3);
        var hard = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
        Assert.That(single.Total(hard), Is.EqualTo(triple.Total(hard)));
    }

    [Test]
    public void Score_PenalizesUnexecutedCardsNotOrdinaryMisses()
    {
        var full = AIAttackRanking.Score(0m, 2m, 2m, 2);
        var stopped = AIAttackRanking.Score(0m, 2m, 1m, 2);
        Assert.That(full.Risk, Is.Zero);
        Assert.That(stopped.Risk, Is.EqualTo(30));
    }

    [Test]
    public void Score_ExpectedEnergyNotPrintedCostChangesPreference()
    {
        var hard = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
        var expensive = AIAttackRanking.Score(10m, 3m, 1m, 1);
        var cheap = AIAttackRanking.Score(10m, 1m, 1m, 1);
        Assert.That(cheap.Total(hard) - expensive.Total(hard), Is.EqualTo(16m));
    }

    [TestCase(AIDifficulty.Easy, 498)]
    [TestCase(AIDifficulty.Medium, 495)]
    [TestCase(AIDifficulty.Hard, 492)]
    public void Score_EnergyWeightAppliedExactlyOnce(AIDifficulty difficulty, int total)
    {
        var score = AIAttackRanking.Score(10m, 1m, 1m, 1);
        // Medium: 500 - 4.8 = 495.2.
        decimal expected = difficulty == AIDifficulty.Medium ? 495.2m : total;
        Assert.That(score.Total(AIDifficultyProfile.GetDefault(difficulty)), Is.EqualTo(expected));
    }

    [Test]
    public void Score_RiskWeightChangesRankWithoutChangingProjection()
    {
        var reliable = AIAttackRanking.Score(10m, 0m, 2m, 2);
        var uncertain = AIAttackRanking.Score(11m, 0m, 1m, 2);
        var noRisk = new AIDifficultyProfile(AIDifficulty.Hard, 3, 3, 100, 100, 100, 0);
        var hard = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
        Assert.That(uncertain.Total(noRisk), Is.GreaterThan(reliable.Total(noRisk)));
        Assert.That(uncertain.Total(hard), Is.LessThan(reliable.Total(hard)));
    }

    [Test]
    public void Score_ClampsBeforeMultiplicationAndToleratesDecimalResidue()
    {
        var max = AIAttackRanking.Score(decimal.MaxValue, decimal.MaxValue, 3.000000000000000000000000001m, 3);
        Assert.That(max.BasePreference, Is.EqualTo(1400));
        Assert.That(max.Energy, Is.EqualTo(-144));
        Assert.That(max.Risk, Is.Zero);
    }

    [Test]
    public void Score_InvalidInputsReject()
    {
        Assert.Throws<ArgumentNullException>(() => AIAttackRanking.Score(null));
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackRanking.Score(-1, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackRanking.Score(0, -1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackRanking.Score(0, 0, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackRanking.Score(0, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackRanking.Score(0, 0, 1, 4));
    }

    [Test]
    public void Score_NeteruUsesPreservedEnergyProjection()
    {
        var cards = new[] { new AIAttackProjectionCard(5, 6, 3, AttackTier.Tier1) };
        var baseline = AIAttackModifierProjection.Evaluate(cards, 3, default);
        var neteru = AIAttackModifierProjection.Evaluate(cards, 3,
            new AIAttackModifierProfile(FighterAbilityType.PreserveEnergyOnMiss));
        var standardScore = AIAttackRanking.Score(baseline.ExpectedDamage, baseline.ExpectedEnergySpent,
            baseline.ExpectedAttempts, 1);
        var neteruScore = AIAttackRanking.Score(neteru.ExpectedDamage, neteru.ExpectedEnergySpent,
            neteru.ExpectedAttempts, 1);
        Assert.That(neteruScore.BasePreference, Is.EqualTo(standardScore.BasePreference));
        Assert.That(standardScore.Energy, Is.EqualTo(-24));
        Assert.That(neteruScore.Energy, Is.EqualTo(-8));
    }
}
