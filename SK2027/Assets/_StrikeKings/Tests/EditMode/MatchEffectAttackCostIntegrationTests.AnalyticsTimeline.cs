using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void AnalyticsTimeline_ActualAttackDiceDamageAndCardEvidenceRoundTrip()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true));
        using var c = StartEffectAnalyticsMatch(catalog, r);
        var attacker = BeginTurn(c);
        var sequence = PrepareDamageSequence(c, attacker, 12);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, attack);
        if (c.IsActive) Assert.That(c.AbortMatch().Success, Is.True);

        var rows = AnalyticsStorageIntegrationTests.RoundTrip(r.CaptureClosure).Capture.EventTimeline.Events;
        var attempted = rows.Single(e => e.EventType == GameplayEventType.AttackAttempted.ToString());
        var damage = rows.Single(e => e.EventType == GameplayEventType.DamageApplied.ToString());
        Assert.That(attempted.AttackSequenceId, Is.EqualTo(attack.Context.SequenceId));
        Assert.That(attempted.AttackIndex, Is.EqualTo(attack.Context.AttemptIndex));
        Assert.That(attempted.DiceRoll, Is.EqualTo(attack.Accuracy.RawRoll));
        Assert.That(attempted.EffectiveAccuracy, Is.EqualTo(attack.Accuracy.Threshold.EffectiveThreshold));
        Assert.That(attempted.PlayedCardInstance, Is.EqualTo(attack.CardInstanceId));
        Assert.That(damage.ActualDurabilityLost, Is.EqualTo(attack.DurabilityLost));
        Assert.That(damage.ResolvedDamage, Is.EqualTo(attack.Damage.SubmittedDamage));
        Assert.That(damage.PlayedCardInstance, Is.EqualTo(attempted.PlayedCardInstance));
        Assert.That(damage.SequenceNumber, Is.GreaterThan(attempted.SequenceNumber));
    }

    [Test]
    public void AnalyticsTimeline_CanceledUnattemptedAttackDoesNotInventRollOrCardIdentity()
    {
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var sequence = PrepareDamageSequence(c, attacker, 12, 12);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        Assert.That(c.InterruptAttackSequence(session, 0).Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        var rows = r.CaptureClosure.EventTimeline.Events;
        var canceled = rows.Where(e => e.EventType == GameplayEventType.AttackCanceled.ToString()).ToArray();
        Assert.That(canceled.Length, Is.EqualTo(2));
        Assert.That(canceled.All(e => e.DiceRoll == null && e.PlayedCardInstance == null && e.PlayedCardId == null), Is.True);
        Assert.That(canceled.All(e => e.EnergySpent == 0), Is.True);
        Assert.That(rows.Any(e => e.EventType == GameplayEventType.AttackAttempted.ToString()), Is.False);
    }
}
