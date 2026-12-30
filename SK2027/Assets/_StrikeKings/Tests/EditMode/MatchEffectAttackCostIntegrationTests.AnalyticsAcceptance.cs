using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void Acceptance_ActualAttackDamageCardAndParticipantTotalsReconcile()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartEffectAnalyticsMatch(catalog, r);
        var attacker = BeginTurn(c);
        var sequence = PrepareDamageSequence(c, attacker, 12);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, attack);
        if (c.IsActive) Assert.That(c.AbortMatch().Success, Is.True);
        AnalyticsRecorderAcceptanceTests.AssertTally(r, c);
        AnalyticsRecorderAcceptanceTests.AssertAggregateConsistency(r);
        int seat = EffectParticipantIndex(c, attacker);
        Assert.That(r.EventTally.GetSourceCount(GameplayEventType.AttackSequenceDeclared, seat), Is.EqualTo(1));
        Assert.That(r.EventTally.GetSourceCount(GameplayEventType.AttackAttempted, seat), Is.EqualTo(1));
        Assert.That(r.EventTally.GetSourceCount(GameplayEventType.DamageApplied, seat), Is.EqualTo(1));
        Assert.That(r.FinalizedMatch, Is.Not.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Acceptance_GregContinuationAndEffectAttributionReconcile(bool declineSecond)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r, strict: false, firstFighter: "Greg");
        var owner = PrepareGregOwnTurn(c);
        ClearSchedulingFixtureHandSpecials(c);
        var first = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(c, owner, SpecialType.Calculate);
        var m = c.Reactions;
        int id = OpenGregContinuationWindow(m, CreateManagerOwnContext(c));
        var a = m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, first));
        Assert.That(a.Success && a.WindowContinues, Is.True);
        if (declineSecond)
            Assert.That(m.TryDecline(id, owner.PlayerId, 102d), Is.True);
        else
        {
            var b = m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, second));
            Assert.That(b.Success, Is.True);
            Assert.That(b.WindowContinues, Is.False);
        }
        Assert.That(m.TryConsumeClosure(id, out _), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        AnalyticsRecorderAcceptanceTests.AssertTally(r, c);
        AnalyticsRecorderAcceptanceTests.AssertAggregateConsistency(r);
        int seat = EffectParticipantIndex(c, owner);
        var reaction = r.ReactionStatistics.Records.Single(x => x.PlayerIndex == seat);
        Assert.That(reaction.WindowsClaimed, Is.EqualTo(1));
        Assert.That(reaction.ReactionsResolved, Is.EqualTo(declineSecond ? 1 : 2));
        Assert.That(r.EventTally.GetSourceCount(GameplayEventType.ReactionWindowClaimed, seat), Is.EqualTo(1));
        Assert.That(r.EventTally.GetSourceCount(GameplayEventType.ReactionResolved, seat), Is.EqualTo(declineSecond ? 1 : 2));
        Assert.That(r.EffectAttributions.Any(x => x.SourceCardId == first.CardId), Is.True);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(-1)]
    public void Acceptance_TrustedPveHostMetadataAndVictoryProduceCompleteRecord(int humanSeat)
    {
        using var catalog = new EffectCatalogTestFixture();
        var baseline = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        using var c = MatchController.CreateReactionAware(new MatchSettings(baseline.Mode,
            MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, baseline.Seed, baseline.CardDatabase,
            baseline.PlayerOneFighter, baseline.PlayerTwoFighter, baseline.ReactionClaimDurationSeconds,
            catalog.Catalog));
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var host = humanSeat < 0 ? MatchDecisionHost.CreateDevelopmentBatch(c) : new MatchDecisionHost(c,
            new LocalInputRouter(c, humanSeat == 0 ? c.PlayerOne.PlayerId : c.PlayerTwo.PlayerId, LocalInputDevice.KeyboardMouse));
        Assert.That(r.TryInitializeParticipants(host), Is.True);
        var owner = EnterReactionAuthorityAttackPhase(c);
        var loser = c.Match.GetOpponent(owner.PlayerId);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        AnalyticsRecorderAcceptanceTests.AssertTally(r, c);
        AnalyticsRecorderAcceptanceTests.AssertAggregateConsistency(r);
        Assert.That(r.CompletedRecord, Is.Not.Null);
        Assert.That(r.CompletedRecord.Metadata.IsAutomatedPlaytest, Is.EqualTo(humanSeat < 0));
        Assert.That(r.CompletedRecord.Metadata.PlayerOne.ControllerType, Is.EqualTo(humanSeat == 0 ? "Human" : "AI"));
        Assert.That(r.CompletedRecord.Metadata.PlayerTwo.ControllerType, Is.EqualTo(humanSeat == 1 ? "Human" : "AI"));
    }

}
