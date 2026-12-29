using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(AIDifficulty.Easy, 1)]
    [TestCase(AIDifficulty.Medium, 2)]
    [TestCase(AIDifficulty.Hard, 3)]
    public void AIAttackSimulation_PlannerUsesDefaultDepthWithoutChangingLegalOffers(
        AIDifficulty difficulty, int depth)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: difficulty);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0,
            AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        ConfigureRankingAttack(controller, sequence.Selections[0].CardInstanceId, AttackTier.Tier1, 0, 6);
        ConfigureRankingAttack(controller, sequence.Selections[1].CardInstanceId, AttackTier.Tier2, 0, 6);
        ConfigureRankingAttack(controller, sequence.Selections[2].CardInstanceId, AttackTier.Tier3, 0, 6);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var profile = AIDifficultyProfile.GetDefault(difficulty);
        var all = EnumerationAttacks(snapshot.LegalActions);
        var results = AIAttackPlanner.Evaluate(snapshot, profile);
        Assert.That(results.Select(x => x.Command),
            Is.EqualTo(all.Where(x => x.AttackSequence.Count <= depth)));
        Assert.That(all.Max(x => x.AttackSequence.Count), Is.EqualTo(3));
        foreach (var estimate in results)
        {
            Assert.That(estimate.EvaluatedDepth, Is.EqualTo(estimate.Command.AttackSequence.Count));
            Assert.That(estimate.HorizonProbability, Is.Zero);
            Assert.That(estimate.ExpectedModifiedDamage, Is.EqualTo(6m * estimate.EvaluatedDepth));
            Assert.That(estimate.Simulation.Projection.CompletionProbability, Is.EqualTo(1m));
        }
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void AIAttackSimulation_CustomShallowDepthChangesRankingNotCommandAuthority()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: AIDifficulty.Hard);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1, AttackTier.Tier2);
        int first = sequence.Selections[0].CardInstanceId;
        int second = sequence.Selections[1].CardInstanceId;
        ConfigureRankingAttack(controller, first, AttackTier.Tier1, 0, 6);
        ConfigureRankingAttack(controller, second, AttackTier.Tier2, 0, 6);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var full = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
        var shallow = new AIDifficultyProfile(AIDifficulty.Hard, 3, 1, 100, 100, 100, 100);
        var offered = EnumerationAttacks(snapshot.LegalActions);
        var one = offered.Single(x => x.AttackSequence.Count == 1 &&
            x.AttackSequence.Selections[0].CardInstanceId == first);
        var two = offered.Single(x => x.AttackSequence.Count == 2 &&
            x.AttackSequence.Selections[0].CardInstanceId == first);
        var estimate = AIAttackPlanner.Evaluate(snapshot, shallow).Single(x => x.Command == two);
        Assert.That(estimate.EvaluatedDepth, Is.EqualTo(1));
        Assert.That(estimate.HorizonProbability, Is.EqualTo(1m));
        Assert.That(estimate.Simulation.ExpectedUnexaminedCards, Is.EqualTo(1m));
        Assert.That(estimate.Simulation.ExpectedRejectedCards, Is.Zero);
        Assert.That(estimate.ExpectedPrintedDamage, Is.EqualTo(12m));
        Assert.That(estimate.ExpectedModifiedDamage, Is.EqualTo(6m));

        var engine = new AIDecisionEngine();
        var subset = new[] { two, one };
        Assert.That(engine.Select(snapshot, shallow, subset), Is.SameAs(one));
        Assert.That(engine.Select(snapshot, full, subset), Is.SameAs(two));
        Assert.That(engine.Select(snapshot, shallow, new[] { two }), Is.SameAs(two));
        Assert.That(snapshot.LegalActions.Commands.Contains(two), Is.True);
        int[] hand = GetHandIds(owner);
        int[] deck = GetOrderedDeckIds(owner);
        int energy = owner.Energy.AvailableEnergy;
        var opponent = controller.Match.GetOpponent(owner.PlayerId);
        int durability = opponent.Durability.CurrentDurability;
        var repeated = engine.Evaluate(snapshot, shallow, subset);
        Assert.That(engine.Evaluate(snapshot, shallow, subset).Select(x => x.Total),
            Is.EqualTo(repeated.Select(x => x.Total)));
        Assert.That(GetHandIds(owner), Is.EqualTo(hand));
        Assert.That(GetOrderedDeckIds(owner), Is.EqualTo(deck));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(opponent.Durability.CurrentDurability, Is.EqualTo(durability));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
    }

    [Test]
    public void AIAttackSimulation_RepeatedPlanningDoesNotAdvanceGameplayDice()
    {
        int[] SubsequentRolls(bool evaluate)
        {
            using var catalog = new EffectCatalogTestFixture();
            using var controller = StartEnumerationMatch(catalog, difficulty: AIDifficulty.Hard);
            var owner = EnterReactionAuthorityAttackPhase(controller);
            ClearEnumerationHand(controller, owner);
            var sequence = PrepareSequence(controller, owner, 0, AttackTier.Tier1, AttackTier.Tier2);
            ConfigureRankingAttack(controller, sequence.Selections[0].CardInstanceId, AttackTier.Tier1, 5, 6);
            ConfigureRankingAttack(controller, sequence.Selections[1].CardInstanceId, AttackTier.Tier2, 4, 6);
            var processor = controller.ParticipantCommands;
            Assert.That(processor.RefreshDecision(102d), Is.True);
            var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
            if (evaluate)
            {
                var engine = new AIDecisionEngine();
                var profile = AIDifficultyProfile.GetDefault(AIDifficulty.Hard);
                for (int i = 0; i < 20; i++)
                {
                    Assert.That(AIAttackPlanner.Evaluate(snapshot, profile), Is.Not.Empty);
                    Assert.That(engine.Select(snapshot, profile, snapshot.LegalActions.Commands), Is.Not.Null);
                }
            }
            // Only the test consumes actual gameplay dice, after planning.
            return Enumerable.Range(0, 12).Select(_ => controller.Dice.RollD6().FirstDie).ToArray();
        }

        Assert.That(SubsequentRolls(true), Is.EqualTo(SubsequentRolls(false)));
    }
}
