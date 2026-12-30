using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void ResourceHistory_RealAttackReportsPaymentAndDamageBeforePhaseTransition(bool lethal)
    {
        var session = CreateCommittedCommandSequence();
        int durability = playerTwo.Durability.CurrentDurability;
        var attack = ResolveCommandAttempt(session, 0,
            effectDamageModifier: lethal ? 10000 : 0);
        var before = controller.CreateGameplayHistorySnapshot();

        var spent = before.Events.Single(e => e.EventType == GameplayEventType.EnergySpent);
        var loss = before.Events.Single(e => e.EventType == GameplayEventType.DurabilityLost);
        Assert.That(spent.SourcePlayerIndex, Is.EqualTo(0));
        Assert.That(loss.SourcePlayerIndex, Is.EqualTo(1));
        Assert.That(spent.SequenceNumber, Is.LessThan(loss.SequenceNumber));
        var cost = (ResourceGameplayEventPayload)spent.Payload;
        Assert.That(cost.PreviousValue, Is.EqualTo(1));
        Assert.That(cost.CurrentValue, Is.Zero);
        var damage = (ResourceGameplayEventPayload)loss.Payload;
        Assert.That(damage.PreviousValue, Is.EqualTo(durability));
        Assert.That(damage.CurrentValue, Is.EqualTo(lethal ? 0 : durability - 5));

        var final = controller.FinalizeAttackAttempt(session, attack);
        Assert.That(final.Success, Is.True);
        Assert.That(final.IsMatchCompleted, Is.EqualTo(lethal));
        var history = controller.CreateGameplayHistorySnapshot();
        Assert.That(history.Events.Count(e => e.Payload is ResourceGameplayEventPayload), Is.EqualTo(2));
        var phase = history.Events.Last(e => e.EventType == GameplayEventType.PhaseChanged);
        Assert.That(loss.SequenceNumber, Is.LessThan(phase.SequenceNumber));
        Assert.That(history.Events.Last().EventType, Is.EqualTo(lethal
            ? GameplayEventType.MatchCompleted : GameplayEventType.PhaseChanged));
    }

    [TestCase(2)]
    [TestCase(6)]
    public void ResourceHistory_NowOrNeverBurnsAllEnergyInOneResourceRecord(int energyCount)
    {
        try
        {
            var card = PrepareNowOrNeverPlay(playerTwo, energyCount);
            var result = controller.PlayNowOrNever(playerTwo.PlayerId, card.InstanceId);
            Assert.That(result.Success, Is.True);
            var events = controller.CreateGameplayHistorySnapshot().Events;
            var record = events.Single(e => e.EventType == GameplayEventType.EnergySpent);
            Assert.That(record.SourcePlayerIndex, Is.EqualTo(1));
            var payload = (ResourceGameplayEventPayload)record.Payload;
            Assert.That(payload.PreviousValue, Is.EqualTo(energyCount));
            Assert.That(payload.CurrentValue, Is.Zero);
            var phase = events.Last(e => e.EventType == GameplayEventType.PhaseChanged);
            Assert.That(record.SequenceNumber, Is.LessThan(phase.SequenceNumber));
            Assert.That(events.Last().EventType, Is.EqualTo(result.IsMatchCompleted
                ? GameplayEventType.MatchCompleted : GameplayEventType.PhaseChanged));
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }
}
