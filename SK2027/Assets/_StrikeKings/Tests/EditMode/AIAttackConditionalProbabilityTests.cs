using System;
using NUnit.Framework;
using StrikeKings.Core;

public class AIAttackConditionalProbabilityTests
{
    [TestCase(0, 0, true, 6)]
    [TestCase(4, 0, true, 3)]
    [TestCase(4, 1, true, 4)]
    [TestCase(4, 1, false, 3)]
    public void ConditionalContact_UsesPreviousContactOnlyForEligibleLink(int accuracy, int previous, bool link, int successes)
    {
        Assert.That(AIAttackPlanner.ConditionalContactProbability(accuracy, previous, link), Is.EqualTo(successes / 6m));
    }

    [Test]
    public void ConditionalContact_MixesIndependentAndLinkedBranches()
    {
        var expected = 0.5m * (4m / 6m) + 0.5m * (3m / 6m);
        Assert.That(AIAttackPlanner.ConditionalContactProbability(4, 0.5m, true), Is.EqualTo(expected));
    }

    [Test]
    public void ConditionalContact_RejectsInvalidProbability()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackPlanner.ConditionalContactProbability(4, -0.1m, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackPlanner.ConditionalContactProbability(4, 1.1m, true));
    }
}
