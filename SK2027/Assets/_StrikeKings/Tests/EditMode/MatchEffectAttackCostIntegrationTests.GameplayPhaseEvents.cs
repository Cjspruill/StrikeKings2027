using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void GameplayLifecycle_ParticipantCommandAndStaleRetryPublishOnlyCommittedPhase()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var processor = controller.ParticipantCommands;
        int owner = controller.ActivePlayer.PlayerId;
        int index = ReferenceEquals(controller.PlayerOne, controller.ActivePlayer) ? 0 : 1;
        Assert.That(controller.GameplayEventCount, Is.EqualTo(4));

        Assert.That(processor.RefreshDecision(100d), Is.True);
        var command = ProcessorAction(processor, owner, GameCommandType.BeginDraw);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(4));
        Assert.That(processor.Submit(owner, command, 100d).Success, Is.True);

        var committed = controller.CreateGameplayHistorySnapshot();
        Assert.That(committed.Events.Count(e => e.EventType == GameplayEventType.PhaseChanged),
            Is.EqualTo(2));
        var phaseEvent = committed.Events.Last();
        Assert.That(phaseEvent.EventType, Is.EqualTo(GameplayEventType.PhaseChanged));
        Assert.That(phaseEvent.TurnNumber, Is.EqualTo(1));
        Assert.That(phaseEvent.RoundNumber, Is.EqualTo(1));
        Assert.That(phaseEvent.SourcePlayerIndex, Is.EqualTo(index));
        var payload = (PhaseChangedGameplayEventPayload)phaseEvent.Payload;
        Assert.That(payload.PreviousPhase, Is.EqualTo(MatchPhase.BeginDraw.ToString()));
        Assert.That(payload.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement.ToString()));

        // Reusing the same command cannot commit another transition regardless
        // of whether the processor rejects it as consumed or stale.
        processor.Submit(owner, command, 101d);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(committed.Count));
    }
}
