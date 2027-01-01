using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void TurnTimeout_ExplicitActivationCannotResetAndInvalidTimeCannotAdvance()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.TurnClock, Is.Null);
        Assert.That(processor.TryEnableTurnClock(double.NaN), Is.False);
        Assert.That(processor.TryEnableTurnClock(100d), Is.True);
        Assert.That(processor.RefreshDecision(120d), Is.True);
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(40d));
        Assert.That(processor.TryEnableTurnClock(130d), Is.False);
        Assert.That(processor.RefreshDecision(119d), Is.False);
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(40d));
        Assert.That(processor.AdvanceAutomaticResolution(119d).Outcome,
            Is.EqualTo(AutomaticResolutionOutcome.ClockRejected));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(40d));
    }

    [TestCase(161.75d, false)]
    [TestCase(162d, true)]
    [TestCase(1000d, true)]
    public void TurnTimeout_AttackConfirmationDeadlineIsAuthoritative(double now, bool expired)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var opponent = controller.Match.GetOpponent(owner.PlayerId);
        var selection = PrepareDamageSequence(controller, owner, 12);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.TryEnableTurnClock(102d), Is.True);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var command = GameCommand.DeclareAttackSequence(Guid.NewGuid(), owner.PlayerId,
            processor.GetLegalActions(owner.PlayerId).Context, opponent.PlayerId, selection);
        var energy = owner.Energy.AvailableEnergy;
        var durability = opponent.Durability.CurrentDurability;

        var result = processor.Submit(owner.PlayerId, command, now);
        if (!expired)
        {
            Assert.That(result.WasCommitted, Is.True);
            Assert.That(processor.TurnClock.Value.State, Is.EqualTo(TurnClockState.Paused));
            Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(0.25d));

            // A successful declaration owns an active resolution session.
            // Complete it using normal authoritative operations before the
            // using declaration disposes the match. No timeout can cancel
            // this committed attack, even when wall time passes its deadline.
            AssertAutomaticTick(processor, now + 1d, AutomaticResolutionOperation.BeginAttackAttempt);
            AssertAutomaticTick(processor, now + 2d, AutomaticResolutionOperation.ResolveAttackContact);
            AssertAutomaticTick(processor, now + 3d, AutomaticResolutionOperation.FinalizeAttackAttempt);
            Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
            Assert.That(controller.IsResolving, Is.False);
            Assert.That(processor.TurnClock.Value.State, Is.EqualTo(TurnClockState.Running));
            Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(0.25d));
            return;
        }

        Assert.That(result.WasDispatched, Is.False);
        Assert.That(result.Outcome, Is.EqualTo(CommandProcessingOutcome.StaleContext));
        Assert.That(processor.TurnClock.Value.HasExpired, Is.True);
        Assert.That(processor.IsIssuedDecisionCurrent(owner.PlayerId, command.Context), Is.False);
        Assert.That(processor.GetLegalActions(owner.PlayerId).HasActions, Is.False);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(opponent.Durability.CurrentDurability, Is.EqualTo(durability));
        foreach (var card in selection.Selections)
            Assert.That(controller.ZoneManager.GetZone(card.CardInstanceId), Is.EqualTo(CardZone.Hand));

        AssertAutomaticTick(processor, now, AutomaticResolutionOperation.TimeoutCompleteAttackPhase);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(opponent.Durability.CurrentDurability, Is.EqualTo(durability));
        foreach (var card in selection.Selections)
            Assert.That(controller.ZoneManager.GetZone(card.CardInstanceId), Is.EqualTo(CardZone.Hand));
    }

    [Test]
    public void TurnTimeout_HostRunsMandatoryPhasesAndResetsExactlyOnce()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        var router = new LocalInputRouter(controller, owner.PlayerId, LocalInputDevice.KeyboardMouse);
        var host = new MatchDecisionHost(controller, router);
        var processor = controller.ParticipantCommands;
        int turn = controller.TurnNumber;
        Assert.That(processor.TryEnableTurnClock(100d), Is.True);
        Assert.That(host.Tick(100d).Outcome, Is.EqualTo(MatchDecisionHostOutcome.AwaitingHuman));

        void Tick(AutomaticResolutionOperation operation, MatchPhase phase)
        {
            var result = host.Tick(160d);
            Assert.That(result.Outcome, Is.EqualTo(MatchDecisionHostOutcome.AutomaticStep));
            Assert.That(result.Automatic.Operation, Is.EqualTo(operation));
            Assert.That(result.Automatic.Outcome, Is.EqualTo(AutomaticResolutionOutcome.Progressed));
            Assert.That(result.CommandResult, Is.Null);
            Assert.That(controller.CurrentPhase, Is.EqualTo(phase));
        }

        int deck = owner.DeckCount;
        int draw = owner.Fighter.FighterType == FighterType.Bones ? 3 : 2;
        Tick(AutomaticResolutionOperation.TimeoutBeginDraw, MatchPhase.EnergyPlacement);
        Assert.That(owner.DeckCount, Is.EqualTo(deck - draw));
        ClearSchedulingFixtureHandSpecials(controller);
        var energy = owner.Energy.AvailableEnergy;

        // Force an overfull, special-free hand to exercise exact mandatory
        // selection. This is fixture setup, not part of timeout behavior.
        var extra = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType != CardType.Special)
            .Take(Math.Max(0, 10 - owner.HandCount)).ToArray();
        foreach (var card in extra)
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.Hand), Is.True);

        Tick(AutomaticResolutionOperation.TimeoutCompleteEnergyPhase, MatchPhase.Attack);
        Tick(AutomaticResolutionOperation.TimeoutCompleteAttackPhase, MatchPhase.Cleanup);
        Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(processor.GetLegalActions(owner.PlayerId).HasActions, Is.False);

        Tick(AutomaticResolutionOperation.TimeoutSkipCleanupExchange, MatchPhase.Cleanup);
        int required = controller.GetRequiredCleanupDiscardCount(owner.PlayerId).Value;
        Assert.That(required, Is.GreaterThan(0));
        int[] eligible = controller.GetEligibleMandatoryCleanupCards(owner.PlayerId)
            .Select(card => card.InstanceId).OrderBy(id => id).ToArray();
        Tick(AutomaticResolutionOperation.TimeoutMandatoryCleanup, MatchPhase.End);
        foreach (int id in eligible.Take(required))
            Assert.That(controller.ZoneManager.GetZone(id), Is.EqualTo(CardZone.DiscardPile));
        foreach (int id in eligible.Skip(required))
            Assert.That(controller.ZoneManager.GetZone(id), Is.EqualTo(CardZone.Hand));

        Tick(AutomaticResolutionOperation.TimeoutCompleteEndPhase, MatchPhase.BeginDraw);
        Assert.That(controller.TurnNumber, Is.EqualTo(turn + 1));
        Assert.That(processor.TurnClock.Value.TurnNumber, Is.EqualTo(turn + 1));
        Assert.That(processor.TurnClock.Value.TurnOwnerId, Is.EqualTo(controller.ActivePlayer.PlayerId));
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(60d));
        Assert.That(processor.TurnClock.Value.HasExpired, Is.False);
        Assert.That(processor.RefreshDecision(161d), Is.True);
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(59d));
    }

    [Test]
    public void TurnTimeout_CommittedResolutionPausesAcrossLongHostDelay()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.TryEnableTurnClock(102d), Is.True);
        var session = CommitAutomaticTestAttack(controller,
            PrepareDamageSequence(controller, owner, 12), 161d);
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(1d));
        Assert.That((processor.TurnClock.Value.PauseReasons & TurnClockPauseReason.AutomaticResolution) != 0, Is.True);
        AssertAutomaticTick(processor, 1000d, AutomaticResolutionOperation.BeginAttackAttempt);
        AssertAutomaticTick(processor, 2000d, AutomaticResolutionOperation.ResolveAttackContact);
        AssertAutomaticTick(processor, 3000d, AutomaticResolutionOperation.FinalizeAttackAttempt);
        Assert.That(session.SequenceResult.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(1d));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(processor.TurnClock.Value.State, Is.EqualTo(TurnClockState.Running));
        AssertAutomaticTick(processor, 3001d, AutomaticResolutionOperation.TimeoutSkipCleanupExchange);
    }

    [Test]
    public void TurnTimeout_ClaimedReactionRemainsUntimedAndResumesBudget()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.TryEnableTurnClock(102d), Is.True);
        Assert.That(processor.RefreshDecision(112d), Is.True);
        Assert.That(processor.TurnClock.Value.State, Is.EqualTo(TurnClockState.Paused));
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(50d));
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.ClaimReaction, 113d);
        var choice = ProcessorAction(processor, owner.PlayerId, GameCommandType.SelectReactionChoice);
        AssertAutomaticTick(processor, 1000d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.AwaitingReaction);
        Assert.That(processor.Submit(owner.PlayerId, choice, 1000d).Success, Is.True);
        AssertAutomaticTick(processor, 1000d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.AwaitingParticipantDecision);
        Assert.That(processor.TurnClock.Value.RemainingSeconds, Is.EqualTo(50d));
        Assert.That(processor.TurnClock.Value.State, Is.EqualTo(TurnClockState.Running));
    }

    [Test]
    public void TurnTimeout_ExpirationDoesNotBlockReactionOpenedByMandatoryProgression()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        PrepareActualSpecialCard(controller, owner, SpecialType.DeepBreath);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.TryEnableTurnClock(100d), Is.True);
        // No previous refresh: required draw legitimately opens its own reaction.
        AssertAutomaticTick(processor, 160d, AutomaticResolutionOperation.TimeoutBeginDraw,
            AutomaticResolutionOutcome.AwaitingReaction);
        Assert.That(processor.TurnClock.Value.HasExpired, Is.True);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.ClaimReaction, 161d);
        var choice = ProcessorAction(processor, owner.PlayerId, GameCommandType.SelectReactionChoice);
        Assert.That(processor.Submit(owner.PlayerId, choice, 500d).Success, Is.True);
        Assert.That(processor.TurnClock.Value.HasExpired, Is.True);
        AssertAutomaticTick(processor, 500d, AutomaticResolutionOperation.TimeoutBeginDraw);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [Test]
    public void TurnTimeout_TerminalPumpStopsClockWithoutProgression()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.TryEnableTurnClock(100d), Is.True);
        Assert.That(controller.AbortMatch().Success, Is.True);
        AssertAutomaticTick(processor, 110d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.MatchUnavailable);
        Assert.That(processor.TurnClock.Value.State, Is.EqualTo(TurnClockState.Stopped));
        var stopped = processor.TurnClock.Value;
        AssertAutomaticTick(processor, 1000d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.MatchUnavailable);
        Assert.That(processor.TurnClock.Value, Is.EqualTo(stopped));
    }
}
