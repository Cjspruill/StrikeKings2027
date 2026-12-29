using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(AIDifficulty.Easy, 1)]
    [TestCase(AIDifficulty.Medium, 2)]
    [TestCase(AIDifficulty.Hard, 3)]
    public void AIPipeline_DefaultControllerSubmitsRankedLegalDeclaration(
        AIDifficulty difficulty, int cap)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, difficulty: difficulty);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, owner);
        ClearSchedulingFixtureHandSpecials(controller);
        var sequence = PrepareSequence(controller, owner, 0,
            AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        ConfigureRankingAttack(controller, sequence.Selections[0].CardInstanceId, AttackTier.Tier1, 0, 6);
        ConfigureRankingAttack(controller, sequence.Selections[1].CardInstanceId, AttackTier.Tier2, 0, 6);
        ConfigureRankingAttack(controller, sequence.Selections[2].CardInstanceId, AttackTier.Tier3, 0, 6);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var snapshot = CaptureParticipantDecision(processor, owner.PlayerId);
        var profile = AIDifficultyProfile.GetDefault(difficulty);
        var ai = new AIPlayerController(owner.PlayerId, processor.MatchId, profile);
        var opponent = controller.Match.GetOpponent(owner.PlayerId);
        var other = new AIPlayerController(opponent.PlayerId, processor.MatchId, profile);
        Assert.That(other.SelectCommand(snapshot), Is.Null);
        var expected = new AIDecisionEngine().Select(snapshot, profile, snapshot.LegalActions.Commands);
        var selected = ai.SelectCommand(snapshot);
        Assert.That(selected, Is.Not.Null);
        Assert.That(selected, Is.SameAs(expected));
        Assert.That(selected.Type, Is.EqualTo(GameCommandType.DeclareAttackSequence));
        Assert.That(selected.AttackSequence.Count, Is.EqualTo(cap));
        Assert.That(snapshot.LegalActions.Commands.Contains(selected), Is.True);
        Assert.That(ai.SelectCommand(snapshot), Is.Null);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(processor.Submit(owner.PlayerId, selected, 102d).Success, Is.True);
        Assert.That(processor.Submit(owner.PlayerId, selected, 102d).Success, Is.False);

        // Complete the committed sequence before the fixture disposes the match.
        double time = 103d;
        for (int i = 0; i < selected.AttackSequence.Count && controller.IsResolving; i++)
        {
            AssertAutomaticTick(processor, time++, AutomaticResolutionOperation.BeginAttackAttempt);
            AssertAutomaticTick(processor, time++, AutomaticResolutionOperation.ResolveAttackContact);
            AssertAutomaticTick(processor, time++, AutomaticResolutionOperation.FinalizeAttackAttempt);
        }
        Assert.That(controller.IsResolving, Is.False);
    }
}
