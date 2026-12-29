using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(MatchInputScheme.SharedKeyboardMouse, false)]
    [TestCase(MatchInputScheme.TwoGamepads, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, true)]
    public void PlayerInputHandler_OnlyExplicitOwnerConfirmationSubmits(
        MatchInputScheme scheme, bool reverseMixed)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, scheme);
        ClearSchedulingFixtureHandSpecials(controller);
        var devices = RouterDevices(scheme, reverseMixed);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var handler = new PlayerInputHandler(router);
        Assert.That(handler.MatchId, Is.EqualTo(controller.ParticipantCommands.MatchId));
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var source = RouterDeviceFor(controller, controller.ActivePlayer.PlayerId, devices);
        var other = scheme == MatchInputScheme.SharedKeyboardMouse
            ? LocalInputDevice.Gamepad(99)
            : source == devices.One ? devices.Two : devices.One;
        var view = RouterCapture(router, source);
        var command = view.LegalActions.Commands.Single(c => c.Type == GameCommandType.BeginDraw);
        foreach (var action in new[] { PlayerInputAction.Reaction, PlayerInputAction.Decline,
            PlayerInputAction.Readiness, PlayerInputAction.None, (PlayerInputAction)999 })
            Assert.That(handler.TryHandleAction(source, view, action, 100d, out _), Is.False);

        Assert.That(handler.TryConfirmSelection(source, view, null, 100d, out var absent), Is.False);
        Assert.That(absent, Is.Null);
        Assert.That(handler.TryConfirmSelection(other, view, command, 100d, out _), Is.False);
        var forged = GameCommand.CreateTurnAction(command.CommandId, command.PlayerId,
            command.Context, command.Type);
        Assert.That(handler.TryConfirmSelection(source, view, forged, 100d, out _), Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(handler.TryConfirmSelection(source, view, command, 100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(handler.TryConfirmSelection(source, view, command, 100d, out _), Is.False);
    }

    [Test]
    public void PlayerInputHandler_RejectsMissingRouter()
    {
        Assert.Throws<ArgumentNullException>(() => new PlayerInputHandler(null));
    }

    [Test]
    public void PlayerInputHandler_InvalidTimeAndStaleSnapshotDoNotSubmit()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var handler = new PlayerInputHandler(router);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var old = RouterCapture(router, source);
        var view = RouterCapture(router, source);
        var command = view.LegalActions.Commands.Single();
        Assert.That(handler.TryConfirmSelection(source, old, old.LegalActions.Commands.Single(), 100d, out _), Is.False);
        Assert.That(handler.TryConfirmSelection(source, null, command, 100d, out _), Is.False);
        foreach (double time in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1d })
            Assert.That(handler.TryConfirmSelection(source, view, command, time, out _), Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(handler.TryConfirmSelection(source, view, command, 100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void PlayerInputHandler_OffTurnReactionControlsNeverSkipPrivacyOrClaim(
        MatchInputScheme scheme)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, scheme);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var intimidate = PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        int attackId = sequence.Selections[0].CardInstanceId;
        var devices = RouterDevices(scheme);
        var attackDevice = RouterDeviceFor(controller, attacker.PlayerId, devices);
        var defendDevice = RouterDeviceFor(controller, defender.PlayerId, devices);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var handler = new PlayerInputHandler(router);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var attack = RouterCapture(router, attackDevice);
        var declaration = attack.LegalActions.Commands.First(c => c.Type == GameCommandType.DeclareAttackSequence &&
            c.AttackSequence.Count == 1 && c.AttackSequence.Selections[0].CardInstanceId == attackId);
        Assert.That(handler.TryConfirmSelection(attackDevice, attack, declaration, 102d, out var submitted), Is.True);
        Assert.That(submitted.Outcome, Is.EqualTo(CommandProcessingOutcome.PendingReaction));
        var reaction = RouterCapture(router, defendDevice);
        Assert.That(reaction.PlayerId, Is.EqualTo(defender.PlayerId));
        Assert.That(reaction.TurnOwnerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(reaction.PrivateCardsVisible, Is.False);
        Assert.That(reaction.OwnHand, Is.Empty);
        double now = 103d;
        if (scheme == MatchInputScheme.SharedKeyboardMouse)
        {
            Assert.That(reaction.Reaction.State, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
            Assert.That(handler.TryHandleAction(defendDevice, reaction, PlayerInputAction.Reaction, now, out _), Is.False);
            Assert.That(handler.TryHandleAction(defendDevice, reaction, PlayerInputAction.Decline, now, out _), Is.False);
            Assert.That(handler.TryConfirmSelection(defendDevice, reaction, reaction.LegalActions.Commands.Single(), now, out _), Is.False);
            Assert.That(handler.TryHandleAction(defendDevice, reaction, PlayerInputAction.Readiness, now++, out var ready), Is.True);
            Assert.That(ready.Success, Is.True);
            reaction = RouterCapture(router, defendDevice);
        }
        Assert.That(reaction.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(reaction.FindOwnCard(intimidate.InstanceId), Is.Null);
        Assert.That(handler.TryHandleAction(defendDevice, reaction, PlayerInputAction.Readiness, now, out _), Is.False);
        var claimCommand = reaction.LegalActions.Commands.Single(c => c.Type == GameCommandType.ClaimReaction);
        Assert.That(handler.TryConfirmSelection(defendDevice, reaction, claimCommand, now, out _), Is.False);
        if (attackDevice != defendDevice)
            Assert.That(handler.TryHandleAction(attackDevice, reaction, PlayerInputAction.Reaction, now, out _), Is.False);
        Assert.That(handler.TryHandleAction(defendDevice, reaction, PlayerInputAction.Reaction, now++, out var claimed), Is.True);
        Assert.That(claimed.Success, Is.True);
        Assert.That(handler.TryHandleAction(defendDevice, reaction, PlayerInputAction.Reaction, now, out _), Is.False);
        var selection = RouterCapture(router, defendDevice);
        Assert.That(selection.PrivateCardsVisible, Is.True);
        Assert.That(selection.FindOwnCard(intimidate.InstanceId), Is.Not.Null);
        Assert.That(selection.FindOwnCard(attackId), Is.Null);
        Assert.That(handler.TryHandleAction(defendDevice, selection, PlayerInputAction.Reaction, now, out _), Is.False);
        var decline = selection.LegalActions.Commands.Single(c => c.Type == GameCommandType.DeclineReaction);
        Assert.That(handler.TryConfirmSelection(defendDevice, selection, decline, now, out _), Is.False);
        Assert.That(handler.TryHandleAction(defendDevice, selection, PlayerInputAction.Decline, now++, out var declined), Is.True);
        Assert.That(declined.Success, Is.True);
        Assert.That(processor.RefreshDecision(now), Is.True);
        Assert.That(RouterCapture(router, attackDevice).PlayerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void PlayerInputHandler_ReconnectedDeviceCannotReplayOldAction()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var handler = new PlayerInputHandler(router);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var view = RouterCapture(router, source);
        var command = view.LegalActions.Commands.Single();
        Assert.That(router.TrySetDeviceConnected(source, false), Is.True);
        Assert.That(handler.TryConfirmSelection(source, view, command, 100d, out _), Is.False);
        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        Assert.That(handler.TryConfirmSelection(source, view, command, 100d, out _), Is.False);
        var fresh = RouterCapture(router, source);
        Assert.That(handler.TryConfirmSelection(source, fresh, fresh.LegalActions.Commands.Single(), 100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
    }

    [TestCase(0)]
    [TestCase(2)]
    public void PlayerInputHandler_CleanupConfirmRequiresExplicitExactSelection(int excess)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var handler = new PlayerInputHandler(router);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var attack = RouterCapture(router, source);
        var complete = attack.LegalActions.Commands.Single(c => c.Type == GameCommandType.CompleteAttackPhase);
        Assert.That(handler.TryConfirmSelection(source, attack, complete, 102d, out var completed), Is.True);
        Assert.That(completed.Success, Is.True);
        ClearEnumerationHand(controller, owner);
        int count = owner.HandLimit + excess;
        var cards = owner.GetCardsInZone(CardZone.DrawPile).Where(c => c.CardType != CardType.Special).Take(count).ToArray();
        Assert.That(cards.Length, Is.EqualTo(count));
        foreach (var card in cards)
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(processor.RefreshDecision(103d), Is.True);
        var exchange = RouterCapture(router, source);
        var skip = exchange.LegalActions.Commands.Single(c => c.Type == GameCommandType.ResolveCleanupExchange &&
            c.CardInstanceId == null);
        Assert.That(handler.TryConfirmSelection(source, exchange, skip, 103d, out var skipped), Is.True);
        Assert.That(skipped.Success, Is.True);
        Assert.That(processor.RefreshDecision(104d), Is.True);
        var cleanup = RouterCapture(router, source);
        Assert.That(cleanup.LegalActions.RequiredCleanupDiscardCount, Is.EqualTo(excess));
        Assert.That(handler.TryConfirmMandatoryCleanup(source, cleanup, null, 104d, out _), Is.False);
        var invalid = owner.GetCardsInZone(CardZone.Hand).Take(excess + 1).Select(c => c.InstanceId).ToArray();
        Assert.That(handler.TryConfirmMandatoryCleanup(source, cleanup, invalid, 104d, out _), Is.False);
        Assert.That(owner.HandCount, Is.EqualTo(count));
        var exact = cleanup.LegalActions.EligibleMandatoryCleanupCardIds.Take(excess).Reverse().ToArray();
        Assert.That(handler.TryConfirmMandatoryCleanup(source, cleanup, exact, 104d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(owner.HandCount, Is.EqualTo(owner.HandLimit));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.End));
    }

    [Test]
    public void PlayerInputHandler_DeclineAvailableReactionDoesNotRevealHand()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var devices = RouterDevices(MatchInputScheme.TwoGamepads);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var handler = new PlayerInputHandler(router);
        var source = RouterDeviceFor(controller, owner.PlayerId, devices);
        Assert.That(controller.ParticipantCommands.RefreshDecision(102d), Is.True);
        var view = RouterCapture(router, source);
        Assert.That(view.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(view.PrivateCardsVisible, Is.False);
        Assert.That(handler.TryHandleAction(source, view, PlayerInputAction.Decline, 103d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
        // Consume the closed reaction and publish the next decision.
        Assert.That(controller.ParticipantCommands.RefreshDecision(104d), Is.True);
        Assert.That(RouterCapture(router, source).Reaction, Is.Null);
    }
    [TestCase(false)]
    [TestCase(true)]
    public void PlayerInputHandler_ClaimExpiryOrUntimedExplicitSelection(bool expire)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var devices = RouterDevices(MatchInputScheme.TwoGamepads);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var handler = new PlayerInputHandler(router);
        var source = RouterDeviceFor(controller, owner.PlayerId, devices);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var available = RouterCapture(router, source);
        if (expire)
        {
            double deadline = 102d + controller.Settings.ReactionClaimDurationSeconds;
            Assert.That(processor.RefreshDecision(deadline), Is.True);
            Assert.That(handler.TryHandleAction(source, available, PlayerInputAction.Reaction, deadline, out _), Is.False);
            Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
        }
        else
        {
            Assert.That(handler.TryHandleAction(source, available, PlayerInputAction.Reaction, 103d, out var claim), Is.True);
            Assert.That(claim.Success, Is.True);
            Assert.That(processor.RefreshDecision(1000d), Is.True);
            var selection = RouterCapture(router, source);
            Assert.That(selection.Reaction.State, Is.EqualTo(ReactionWindowState.Claimed));
            Assert.That(selection.Reaction.RemainingClaimSeconds, Is.Null);
            var selected = selection.LegalActions.Commands.Single(c => c.Type == GameCommandType.SelectReactionChoice &&
                c.SelectedReactionChoice.HasValue && c.SelectedReactionChoice.Value.CardInstanceId == flow.InstanceId);
            Assert.That(handler.TryConfirmSelection(source, selection, selected, 1000d, out var result), Is.True);
            Assert.That(result.Success, Is.True);
            Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        }
        Assert.That(processor.RefreshDecision(1001d), Is.True);
        Assert.That(RouterCapture(router, source).Reaction, Is.Null);
        Assert.That(controller.IsResolving, Is.False);
    }
}
