using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(0, 6)]
    [TestCase(1, 6)]
    [TestCase(2, 5)]
    [TestCase(3, 4)]
    [TestCase(4, 3)]
    [TestCase(5, 2)]
    public void AIAttackPlanner_PrintedProbability(int accuracy, int successes)
    {
        Assert.That(AIAttackPlanner.PrintedContactProbability(accuracy), Is.EqualTo(successes / 6m));
    }

    [TestCase(-1)]
    [TestCase(6)]
    public void AIAttackPlanner_InvalidAccuracy(int accuracy)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackPlanner.PrintedContactProbability(accuracy));
    }

    [Test]
    public void AIAttackPlanner_PrintedDamageEstimate()
    {
        Assert.That(AIAttackPlanner.PrintedExpectedDamage(0, 12), Is.EqualTo(12m));
        Assert.That(AIAttackPlanner.PrintedExpectedDamage(4, 12), Is.EqualTo(6m));
        Assert.That(AIAttackPlanner.PrintedExpectedDamage(5, 0), Is.Zero);
        Assert.Throws<ArgumentOutOfRangeException>(() => AIAttackPlanner.PrintedExpectedDamage(2, -1));
    }

    [TestCase(AIDifficulty.Easy, 1)]
    [TestCase(AIDifficulty.Medium, 2)]
    [TestCase(AIDifficulty.Hard, 3)]
    public void AIAttackPlanner_OnlyOfferedSequencesWithinCap(AIDifficulty difficulty, int cap)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: difficulty);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var preparation = PrepareSequence(controller, owner, 0,
            AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        ConfigureEnumerationAttack(controller, preparation.Selections[0].CardInstanceId, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, preparation.Selections[1].CardInstanceId, AttackTier.Tier2);
        ConfigureEnumerationAttack(controller, preparation.Selections[2].CardInstanceId, AttackTier.Tier3);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var decision = CaptureParticipantDecision(processor, owner.PlayerId);
        var profile = AIDifficultyProfile.GetDefault(difficulty);
        var offered = decision.LegalActions.Commands.Where(c =>
            c.Type == GameCommandType.DeclareAttackSequence && c.AttackSequence.Count <= cap).ToArray();
        var estimates = AIAttackPlanner.Evaluate(decision, profile);
        Assert.That(estimates.Count, Is.GreaterThan(0));
        Assert.That(estimates.Select(x => x.Command), Is.EqualTo(offered));
        foreach (var estimate in estimates)
        {
            var cards = estimate.Command.AttackSequence.Selections.Select(s => decision.FindOwnCard(s.CardInstanceId)).ToArray();
            Assert.That(estimate.PrintedEnergyCost, Is.EqualTo(cards.Sum(c => (long)c.PrintedEnergyCost.Value)));
            Assert.That(estimate.ExpectedPrintedDamage, Is.EqualTo(cards.Sum(c => AIAttackPlanner.PrintedExpectedDamage(c.PrintedAccuracy.Value, c.PrintedDamage.Value))));
        }
        Assert.That(AIAttackPlanner.Evaluate(decision, profile).Select(x => x.ExpectedPrintedDamage),
            Is.EqualTo(estimates.Select(x => x.ExpectedPrintedDamage)));
        Assert.That(owner.HandCount, Is.EqualTo(3));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void AIAttackPlanner_NoSnapshotProducesNoEstimates()
    {
        Assert.That(AIAttackPlanner.Evaluate(null, AIDifficultyProfile.GetDefault(AIDifficulty.Hard)), Is.Empty);
    }
}
