using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    [Test]
    public void DamageHistory_FinalizationPendingAndRetryDoNotRepeatContactOrDamage()
    {
        var session = CreateCommittedCommandSequence();
        var attack = ResolveCommandAttempt(session, 0);
        var before = controller.CreateGameplayHistorySnapshot();
        var damage = before.Events.Single(e => e.EventType == GameplayEventType.DamageApplied);
        var landed = before.Events.Single(e => e.EventType == GameplayEventType.AttackLanded);
        var unrelated = RegisterCard(playerTwo, CardZone.Resolving, attackDefinition);
        var pending = controller.FinalizeAttackAttempt(session, attack);
        Assert.That(pending.Success, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
        Assert.That(AttackHistory().Count(e => e.EventType == GameplayEventType.DamageApplied), Is.EqualTo(1));
        Assert.That(AttackHistory().Any(e => e.EventType == GameplayEventType.AttackSequenceCompleted), Is.False);

        Assert.That(zones.TryTransferCard(unrelated.InstanceId, CardZone.Resolving,
            CardZone.DiscardPile), Is.True);
        Assert.That(controller.FinalizeAttackAttempt(session, attack).Success, Is.True);
        var history = controller.CreateGameplayHistorySnapshot();
        Assert.That(history.Events.Single(e => e.EventType == GameplayEventType.DamageApplied)
            .SequenceNumber, Is.EqualTo(damage.SequenceNumber));
        Assert.That(history.Events.Single(e => e.EventType == GameplayEventType.AttackLanded)
            .SequenceNumber, Is.EqualTo(landed.SequenceNumber));
        Assert.That(history.Events.Single(e => e.EventType == GameplayEventType.AttackSequenceCompleted)
            .SequenceNumber, Is.GreaterThan(damage.SequenceNumber));
        Assert.That(history.Count, Is.GreaterThan(before.Count));
        Assert.That(before.Events.Any(e => e.EventType == GameplayEventType.AttackSequenceCompleted), Is.False);
    }

    [TestCase(1)]
    [TestCase(2)]
    public void DamageHistory_OverkillReportsClampedLossBeforeTerminalPhase(int remaining)
    {
        var session = CreateCommittedCommandSequence();
        playerTwo.Durability.ApplyDamage(playerTwo.Durability.CurrentDurability - remaining);
        var attack = ResolveCommandAttempt(session, 0, effectDamageModifier: 10000);
        Assert.That(controller.FinalizeAttackAttempt(session, attack).IsMatchCompleted, Is.True);
        var history = controller.CreateGameplayHistorySnapshot();
        var entry = history.Events.Single(e => e.EventType == GameplayEventType.DamageApplied);
        var payload = (DamageGameplayEventPayload)entry.Payload;
        Assert.That(payload.ResolvedDamage, Is.EqualTo(attack.Damage.SubmittedDamage));
        Assert.That(payload.ResolvedDamage, Is.GreaterThan(remaining));
        Assert.That(payload.ActualDurabilityLost, Is.EqualTo(remaining));
        var loss = (ResourceGameplayEventPayload)history.Events.Single(
            e => e.EventType == GameplayEventType.DurabilityLost).Payload;
        Assert.That(loss.PreviousValue, Is.EqualTo(remaining));
        Assert.That(loss.CurrentValue, Is.Zero);
        var phase = history.Events.Last(e => e.EventType == GameplayEventType.PhaseChanged);
        Assert.That(entry.SequenceNumber, Is.LessThan(phase.SequenceNumber));
        Assert.That(history.Events.Last().EventType, Is.EqualTo(GameplayEventType.MatchCompleted));
        Assert.That(phase.SequenceNumber, Is.LessThan(history.Events.Last().SequenceNumber));
    }
}
