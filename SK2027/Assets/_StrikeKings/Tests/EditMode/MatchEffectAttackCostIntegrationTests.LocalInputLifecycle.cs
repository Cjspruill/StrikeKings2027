using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(MatchInputScheme.SharedKeyboardMouse, false)]
    [TestCase(MatchInputScheme.TwoGamepads, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, true)]
    public void LocalInputLifecycle_DisconnectReconnectRequiresFreshView(
        MatchInputScheme scheme, bool reverseMixed)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, scheme);
        ClearSchedulingFixtureHandSpecials(controller);
        var devices = RouterDevices(scheme, reverseMixed);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        int owner = controller.ActivePlayer.PlayerId;
        var source = RouterDeviceFor(controller, owner, devices);
        var view = RouterCapture(router, source);
        var action = view.LegalActions.Commands.Single(c => c.Type == GameCommandType.BeginDraw);

        Assert.That(router.IsDeviceConnected(source), Is.True);
        Assert.That(router.TrySetDeviceConnected(source, false), Is.True);
        Assert.That(router.IsDeviceConnected(source), Is.False);
        Assert.That(router.TryResolveParticipant(source, out _), Is.False);
        Assert.That(router.TryCaptureDecision(source, out var denied), Is.False);
        Assert.That(denied, Is.Null);
        Assert.That(router.TrySubmitAction(source, view, action, 100d, out var rejected), Is.False);
        Assert.That(rejected, Is.Null);
        Assert.That(processor.DecisionOwnerId, Is.EqualTo(owner));

        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        Assert.That(router.TrySubmitAction(source, view, action, 100d, out _), Is.False);
        var fresh = RouterCapture(router, source);
        Assert.That(fresh.PlayerId, Is.EqualTo(owner));
        Assert.That(fresh.Context, Is.EqualTo(view.Context));
        Assert.That(fresh, Is.Not.SameAs(view));
        Assert.That(RouterSubmit(router, source, fresh, GameCommandType.BeginDraw, 100d).Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [TestCase(MatchInputScheme.TwoGamepads)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad)]
    public void LocalInputLifecycle_AtomicSwapPreservesAuthorityAndDeviceConnectivity(MatchInputScheme scheme)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, scheme);
        ClearSchedulingFixtureHandSpecials(controller);
        var devices = RouterDevices(scheme);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        int owner = controller.ActivePlayer.PlayerId;
        var oldSource = RouterDeviceFor(controller, owner, devices);
        var newSource = oldSource == devices.One ? devices.Two : devices.One;
        var view = RouterCapture(router, oldSource);
        // The off-turn source is disconnected. That status follows the
        // physical identity if it is later assigned to another slot.
        Assert.That(router.TrySetDeviceConnected(newSource, false), Is.True);
        Assert.That(router.TryReassignDevices(devices.Two, devices.One), Is.True);
        Assert.That(router.PlayerOneDevice, Is.EqualTo(devices.Two));
        Assert.That(router.PlayerTwoDevice, Is.EqualTo(devices.One));
        Assert.That(router.IsDeviceConnected(oldSource), Is.True);
        Assert.That(router.IsDeviceConnected(newSource), Is.False);
        Assert.That(router.TryCaptureDecision(oldSource, out _), Is.False);
        Assert.That(router.TryCaptureDecision(newSource, out _), Is.False);
        Assert.That(processor.DecisionOwnerId, Is.EqualTo(owner));
        Assert.That(router.TrySetDeviceConnected(newSource, true), Is.True);
        Assert.That(router.TrySubmitAction(newSource, view, view.LegalActions.Commands.Single(), 100d, out _), Is.False);
        var fresh = RouterCapture(router, newSource);
        Assert.That(fresh.PlayerId, Is.EqualTo(owner));
        Assert.That(fresh.Context, Is.EqualTo(view.Context));
        Assert.That(RouterSubmit(router, newSource, fresh, GameCommandType.BeginDraw, 100d).Success, Is.True);
    }

    [Test]
    public void LocalInputLifecycle_InvalidOrIdempotentChangesLeaveCurrentViewValid()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads);
        ClearSchedulingFixtureHandSpecials(controller);
        var devices = RouterDevices(MatchInputScheme.TwoGamepads);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var source = RouterDeviceFor(controller, controller.ActivePlayer.PlayerId, devices);
        var view = RouterCapture(router, source);

        Assert.That(router.TryReassignDevices(devices.One, devices.One), Is.False);
        Assert.That(router.TryReassignDevices(LocalInputDevice.KeyboardMouse, devices.Two), Is.False);
        Assert.That(router.TryReassignDevices(default, devices.Two), Is.False);
        Assert.That(router.TrySetDeviceConnected(default, true), Is.False);
        Assert.That(router.TrySetDeviceConnected(LocalInputDevice.Gamepad(99), false), Is.False);
        Assert.That(router.TryReassignDevices(devices.One, devices.Two), Is.True);
        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        Assert.That(router.PlayerOneDevice, Is.EqualTo(devices.One));
        Assert.That(router.PlayerTwoDevice, Is.EqualTo(devices.Two));
        Assert.That(router.IsDeviceConnected(devices.One), Is.True);
        Assert.That(router.IsDeviceConnected(devices.Two), Is.True);
        Assert.That(RouterSubmit(router, source, view, GameCommandType.BeginDraw, 100d).Success, Is.True);
    }

    [Test]
    public void LocalInputLifecycle_NewAndReintroducedGamepadsRequireExplicitConnection()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads);
        ClearSchedulingFixtureHandSpecials(controller);
        var devices = RouterDevices(MatchInputScheme.TwoGamepads);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        int owner = controller.ActivePlayer.PlayerId;
        var source = RouterDeviceFor(controller, owner, devices);
        bool isOne = owner == controller.PlayerOne.PlayerId;
        var replacement = LocalInputDevice.Gamepad(123);
        var view = RouterCapture(router, source);
        Assert.That(router.TryReassignDevices(isOne ? replacement : devices.One,
            isOne ? devices.Two : replacement), Is.True);
        Assert.That(router.IsDeviceConnected(source), Is.False);
        Assert.That(router.TrySetDeviceConnected(source, true), Is.False);
        Assert.That(router.IsDeviceConnected(replacement), Is.False);
        Assert.That(router.TryCaptureDecision(replacement, out _), Is.False);
        Assert.That(router.TrySetDeviceConnected(replacement, true), Is.True);
        Assert.That(router.TrySubmitAction(replacement, view, view.LegalActions.Commands.Single(), 100d, out _), Is.False);
        var replacedView = RouterCapture(router, replacement);
        Assert.That(replacedView.PlayerId, Is.EqualTo(owner));
        Assert.That(router.TryReassignDevices(devices.One, devices.Two), Is.True);
        Assert.That(router.IsDeviceConnected(source), Is.False);
        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        Assert.That(router.TrySubmitAction(source, replacedView, replacedView.LegalActions.Commands.Single(), 100d, out _), Is.False);
        Assert.That(RouterSubmit(router, source, RouterCapture(router, source),
            GameCommandType.BeginDraw, 100d).Success, Is.True);
    }

    [Test]
    public void LocalInputLifecycle_OffTurnDisconnectDoesNotTransferTurnAuthority()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads);
        ClearSchedulingFixtureHandSpecials(controller);
        var devices = RouterDevices(MatchInputScheme.TwoGamepads);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        int player = controller.ActivePlayer.PlayerId;
        var source = RouterDeviceFor(controller, player, devices);
        var other = source == devices.One ? devices.Two : devices.One;
        var old = RouterCapture(router, source);
        Assert.That(router.TrySetDeviceConnected(other, false), Is.True);
        Assert.That(router.IsDeviceConnected(source), Is.True);
        Assert.That(router.TryResolveParticipant(source, out int owner), Is.True);
        Assert.That(owner, Is.EqualTo(player));
        Assert.That(router.TryCaptureDecision(other, out _), Is.False);
        // Real topology changes conservatively invalidate any displayed view.
        Assert.That(router.TrySubmitAction(source, old, old.LegalActions.Commands.Single(), 100d, out _), Is.False);
        Assert.That(RouterSubmit(router, source, RouterCapture(router, source),
            GameCommandType.BeginDraw, 100d).Success, Is.True);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    public void LocalInputLifecycle_AvailableReactionExpiresWhileDisconnected(MatchInputScheme scheme)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, scheme);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var devices = RouterDevices(scheme);
        var source = RouterDeviceFor(controller, owner.PlayerId, devices);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var available = RouterCapture(router, source);
        double started = 102d;
        if (scheme == MatchInputScheme.SharedKeyboardMouse)
        {
            started = 103d;
            Assert.That(RouterSubmit(router, source, available, GameCommandType.ConfirmReactionReadiness,
                started).Success, Is.True);
            available = RouterCapture(router, source);
        }
        Assert.That(available.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        var claim = available.LegalActions.Commands.Single(c => c.Type == GameCommandType.ClaimReaction);
        Assert.That(router.TrySetDeviceConnected(source, false), Is.True);
        double deadline = started + controller.Settings.ReactionClaimDurationSeconds;
        Assert.That(processor.RefreshDecision(deadline), Is.True);
        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        Assert.That(router.TrySubmitAction(source, available, claim, deadline, out _), Is.False);
        var resumed = RouterCapture(router, source);
        Assert.That(resumed.Reaction, Is.Null);
        Assert.That(resumed.PlayerId, Is.EqualTo(owner.PlayerId));
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void LocalInputLifecycle_SharedReadinessDoesNotStartClockOnReconnect()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer,
            MatchInputScheme.SharedKeyboardMouse);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var readiness = RouterCapture(router, source);
        Assert.That(readiness.Reaction.State, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
        Assert.That(router.TrySetDeviceConnected(source, false), Is.True);
        Assert.That(processor.RefreshDecision(500d), Is.True);
        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        var fresh = RouterCapture(router, source);
        Assert.That(fresh.Reaction.State, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
        Assert.That(fresh.Reaction.RemainingClaimSeconds, Is.Null);
        Assert.That(fresh.PrivateCardsVisible, Is.False);
        Assert.That(router.TrySubmitAction(source, readiness, readiness.LegalActions.Commands.Single(), 500d, out _), Is.False);
        Assert.That(RouterSubmit(router, source, fresh, GameCommandType.ConfirmReactionReadiness, 500d).Success, Is.True);
        var available = RouterCapture(router, source);
        Assert.That(available.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(RouterSubmit(router, source, available, GameCommandType.DeclineReaction, 501d).Success, Is.True);
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse)]
    [TestCase(MatchInputScheme.TwoGamepads)]
    public void LocalInputLifecycle_ClaimedDecisionRemainsUntimedWithoutReplayingOldInput(MatchInputScheme scheme)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, scheme);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var devices = RouterDevices(scheme);
        var source = RouterDeviceFor(controller, owner.PlayerId, devices);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var view = RouterCapture(router, source);
        if (scheme == MatchInputScheme.SharedKeyboardMouse)
        {
            Assert.That(RouterSubmit(router, source, view, GameCommandType.ConfirmReactionReadiness, 103d).Success, Is.True);
            view = RouterCapture(router, source);
        }
        Assert.That(RouterSubmit(router, source, view, GameCommandType.ClaimReaction, 104d).Success, Is.True);
        var claimed = RouterCapture(router, source);
        Assert.That(claimed.PrivateCardsVisible, Is.True);
        var decline = claimed.LegalActions.Commands.Single(c => c.Type == GameCommandType.DeclineReaction);
        Assert.That(router.TrySetDeviceConnected(source, false), Is.True);
        Assert.That(processor.RefreshDecision(1000d), Is.True);
        Assert.That(router.TryCaptureDecision(source, out _), Is.False);
        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        Assert.That(router.TrySubmitAction(source, claimed, decline, 1000d, out _), Is.False);
        var refreshed = RouterCapture(router, source);
        Assert.That(refreshed.Reaction.State, Is.EqualTo(ReactionWindowState.Claimed));
        Assert.That(refreshed.Reaction.RemainingClaimSeconds, Is.Null);
        Assert.That(refreshed.FindOwnCard(flow.InstanceId), Is.Not.Null);
        Assert.That(RouterSubmit(router, source, refreshed, GameCommandType.DeclineReaction, 1000d).Success, Is.True);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.IsResolving, Is.False);
    }
}
