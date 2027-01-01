using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void TimedPassControl_RejectsWrongOwnerAndResetsCoveredOnActualTurnAdvance()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var opponent = controller.Match.GetOpponent(owner.PlayerId);
        int turn = controller.TurnNumber;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.TryEnableTurnClock(102d, requiresPassControl: true), Is.True);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        Assert.That(processor.TurnClock.Value.State, Is.EqualTo(TurnClockState.Paused));
        Assert.That(processor.TrySetPassControlAcknowledgement(turn, opponent.PlayerId, 103d), Is.False);
        Assert.That(processor.TrySetPassControlAcknowledgement(turn + 1, owner.PlayerId, 103d), Is.False);
        Assert.That(processor.TrySetPassControlAcknowledgement(turn, owner.PlayerId, 104d), Is.True);
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(60d));
        AssertAutomaticTick(processor, 164d, AutomaticResolutionOperation.TimeoutCompleteAttackPhase);
        AssertAutomaticTick(processor, 164d, AutomaticResolutionOperation.TimeoutSkipCleanupExchange);
        AssertAutomaticTick(processor, 164d, AutomaticResolutionOperation.TimeoutMandatoryCleanup);
        AssertAutomaticTick(processor, 164d, AutomaticResolutionOperation.TimeoutCompleteEndPhase);

        Assert.That(controller.TurnNumber, Is.EqualTo(turn + 1));
        Assert.That(processor.TurnClock.Value.TurnOwnerId, Is.EqualTo(opponent.PlayerId));
        Assert.That(processor.TurnClock.Value.State, Is.EqualTo(TurnClockState.Paused));
        Assert.That(processor.TurnClock.Value.PauseReasons, Is.EqualTo(TurnClockPauseReason.PassControl));
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(60d));
        Assert.That(processor.TrySetPassControlAcknowledgement(turn, owner.PlayerId, 165d), Is.False);
        Assert.That(processor.RefreshDecision(1000d), Is.True);
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(60d));
        Assert.That(processor.TrySetPassControlAcknowledgement(turn + 1, opponent.PlayerId, 1000d), Is.True);
        Assert.That(processor.RefreshDecision(1010d), Is.True);
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(50d));
    }
}
