using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Input;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public partial class MatchEffectAttackCostIntegrationTests
{
    private MatchController StartPvEInputMatch(EffectCatalogTestFixture catalog,
        MatchInputScheme scheme)
    {
        var baseline = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        var settings = new MatchSettings(baseline.Mode, scheme, AIDifficulty.Easy,
            baseline.Seed, baseline.CardDatabase, baseline.PlayerOneFighter,
            baseline.PlayerTwoFighter, baseline.ReactionClaimDurationSeconds, catalog.Catalog);
        var controller = MatchController.CreateReactionAware(settings);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        return controller;
    }

    private static LocalInputDevice PvEInputSource(MatchInputScheme scheme) =>
        scheme == MatchInputScheme.KeyboardMouse ? LocalInputDevice.KeyboardMouse : LocalInputDevice.Gamepad(11);

    private static UnityInputDeviceAssignment PvEPhysicalAssignment(UnityLocalTestDevices hardware,
        LocalInputDevice source) =>
        source == LocalInputDevice.KeyboardMouse
            ? new UnityInputDeviceAssignment(source, hardware.Keyboard, UnityInputBindings.KeyboardDefaults)
            : new UnityInputDeviceAssignment(source, hardware.One, UnityInputBindings.GamepadDefaults);

    private static void PvEPressConfirm(UnityLocalTestDevices hardware, LocalInputDevice source)
    {
        if (source == LocalInputDevice.KeyboardMouse)
            UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Enter);
        else
            UnityLocalTestDevices.PadPress(hardware.One, GamepadButton.South);
    }

    [TestCase(MatchInputScheme.KeyboardMouse)]
    [TestCase(MatchInputScheme.Gamepad)]
    public void PvEInput_ExplicitHumanCanConfirmWithoutEnrollingAI(MatchInputScheme scheme)
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartPvEInputMatch(catalog, scheme);
        ClearSchedulingFixtureHandSpecials(controller);
        var human = controller.ActivePlayer;
        var ai = controller.Match.GetOpponent(human.PlayerId);
        var source = PvEInputSource(scheme);
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        using var adapter = new UnityLocalInputAdapter(router, PvEPhysicalAssignment(hardware, source));
        Assert.That(router.IsPlayerVsAI, Is.True);
        Assert.That(router.HumanPlayerId, Is.EqualTo(human.PlayerId));
        var aiSlot = ai.PlayerId == controller.PlayerOne.PlayerId
            ? router.PlayerOneDevice : router.PlayerTwoDevice;
        Assert.That(aiSlot.IsValid, Is.False);
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var view = RouterCapture(router, source);
        Assert.That(view.PlayerId, Is.EqualTo(human.PlayerId));
        Assert.That(view.PrivateCardsVisible, Is.True);
        foreach (var card in ai.GetCardsInZone(CardZone.Hand))
            Assert.That(view.FindOwnCard(card.InstanceId), Is.Null);

        Assert.That(adapter.TryPresent(source, view, view.LegalActions.Commands.Single()), Is.True);
        UnityLocalTestDevices.PadPress(hardware.Two, GamepadButton.South);
        Assert.That(adapter.HasPendingInput, Is.False);
        PvEPressConfirm(hardware, source);
        Assert.That(adapter.HasPendingInput, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(adapter.TryDispatchPending(100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(adapter.TryDispatchPending(100d, out _), Is.False);
    }

    [TestCase(MatchInputScheme.KeyboardMouse)]
    [TestCase(MatchInputScheme.Gamepad)]
    public void PvEInput_AIOrdinaryDecisionCannotBeCapturedOrSubmittedByHuman(MatchInputScheme scheme)
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartPvEInputMatch(catalog, scheme);
        ClearSchedulingFixtureHandSpecials(controller);
        var ai = controller.ActivePlayer;
        var human = controller.Match.GetOpponent(ai.PlayerId);
        var source = PvEInputSource(scheme);
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        using var adapter = new UnityLocalInputAdapter(router, PvEPhysicalAssignment(hardware, source));
        var processor = controller.ParticipantCommands;
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(processor.RefreshDecision(100d), Is.True);
        Assert.That(router.IsDeviceConnected(source), Is.True);
        Assert.That(router.TryResolveParticipant(source, out _), Is.False);
        Assert.That(router.TryCaptureDecision(source, out var denied), Is.False);
        Assert.That(denied, Is.Null);
        Assert.That(processor.TryGetDecisionSnapshot(ai.PlayerId, out var aiView), Is.True);
        var action = aiView.LegalActions.Commands.Single(c => c.Type == GameCommandType.BeginDraw);
        Assert.That(adapter.TryPresent(source, aiView, action), Is.False);
        Assert.That(router.TrySubmitAction(source, aiView, action, 100d, out _), Is.False);
        PvEPressConfirm(hardware, source);
        Assert.That(adapter.HasPendingInput, Is.False);
        Assert.That(adapter.TryDispatchPending(100d, out _), Is.False);
        // The AI can still submit its own legal decision through P07.
        Assert.That(processor.Submit(ai.PlayerId, action, 100d).Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [TestCase(MatchInputScheme.KeyboardMouse)]
    [TestCase(MatchInputScheme.Gamepad)]
    public void PvEInput_HumanOffTurnReactionUsesItsOwnDeviceOnly(MatchInputScheme scheme)
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartPvEInputMatch(catalog, scheme);
        var ai = EnterReactionAuthorityAttackPhase(controller);
        var human = GetFinisherDefender(controller);
        var intimidate = PrepareActualSpecialCard(controller, human, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, ai, 12);
        int attackId = sequence.Selections[0].CardInstanceId;
        var source = PvEInputSource(scheme);
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        using var adapter = new UnityLocalInputAdapter(router, PvEPhysicalAssignment(hardware, source));
        var processor = controller.ParticipantCommands;
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        Assert.That(router.TryCaptureDecision(source, out _), Is.False);
        Assert.That(processor.TryGetDecisionSnapshot(ai.PlayerId, out var aiView), Is.True);
        var declaration = aiView.LegalActions.Commands.First(c => c.Type == GameCommandType.DeclareAttackSequence &&
            c.AttackSequence.Count == 1 && c.AttackSequence.Selections[0].CardInstanceId == attackId);
        Assert.That(processor.Submit(ai.PlayerId, declaration, 102d).Outcome, Is.EqualTo(CommandProcessingOutcome.PendingReaction));
        var reaction = RouterCapture(router, source);
        Assert.That(reaction.PlayerId, Is.EqualTo(human.PlayerId));
        Assert.That(reaction.TurnOwnerId, Is.EqualTo(ai.PlayerId));
        Assert.That(reaction.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(reaction.PrivateCardsVisible, Is.False);
        Assert.That(reaction.FindOwnCard(intimidate.InstanceId), Is.Null);
        Assert.That(adapter.TryPresent(source, reaction), Is.True);
        if (source == LocalInputDevice.KeyboardMouse)
            UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.R);
        else
            UnityLocalTestDevices.PadPress(hardware.One, GamepadButton.LeftShoulder);
        Assert.That(adapter.TryDispatchPending(103d, out var claim), Is.True);
        Assert.That(claim.Success, Is.True);
        if (source == LocalInputDevice.KeyboardMouse)
            UnityLocalTestDevices.KeyRelease(hardware.Keyboard);
        else
            UnityLocalTestDevices.PadRelease(hardware.One);
        Assert.That(processor.RefreshDecision(1000d), Is.True);
        var claimed = RouterCapture(router, source);
        Assert.That(claimed.PrivateCardsVisible, Is.True);
        Assert.That(claimed.Reaction.RemainingClaimSeconds, Is.Null);
        Assert.That(claimed.FindOwnCard(intimidate.InstanceId), Is.Not.Null);
        Assert.That(claimed.FindOwnCard(attackId), Is.Null);
        Assert.That(adapter.TryPresent(source, claimed), Is.True);
        if (source == LocalInputDevice.KeyboardMouse)
            UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Escape);
        else
            UnityLocalTestDevices.PadPress(hardware.One, GamepadButton.East);
        Assert.That(adapter.TryDispatchPending(1000d, out var decline), Is.True);
        Assert.That(decline.Success, Is.True);
        Assert.That(processor.RefreshDecision(1001d), Is.True);
        Assert.That(processor.DecisionOwnerId, Is.EqualTo(ai.PlayerId));
        Assert.That(router.TryCaptureDecision(source, out _), Is.False);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void PvEInput_HumanCannotClaimAIReaction()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartPvEInputMatch(catalog, MatchInputScheme.KeyboardMouse);
        var human = EnterReactionAuthorityAttackPhase(controller);
        var ai = GetFinisherDefender(controller);
        PrepareActualSpecialCard(controller, ai, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, human, 12);
        int attackId = sequence.Selections[0].CardInstanceId;
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        var handler = new PlayerInputHandler(router);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var attack = RouterCapture(router, source);
        var declaration = attack.LegalActions.Commands.First(c => c.Type == GameCommandType.DeclareAttackSequence &&
            c.AttackSequence.Count == 1 && c.AttackSequence.Selections[0].CardInstanceId == attackId);
        Assert.That(handler.TryConfirmSelection(source, attack, declaration, 102d, out var pending), Is.True);
        Assert.That(pending.Outcome, Is.EqualTo(CommandProcessingOutcome.PendingReaction));
        Assert.That(router.TryCaptureDecision(source, out _), Is.False);
        Assert.That(processor.TryGetDecisionSnapshot(ai.PlayerId, out var aiView), Is.True);
        Assert.That(handler.TryHandleAction(source, aiView, PlayerInputAction.Reaction, 103d, out _), Is.False);
        var decline = aiView.LegalActions.Commands.Single(c => c.Type == GameCommandType.DeclineReaction);
        Assert.That(processor.Submit(ai.PlayerId, decline, 103d).Success, Is.True);
        Assert.That(processor.RefreshDecision(104d), Is.True);
        Assert.That(RouterCapture(router, source).PlayerId, Is.EqualTo(human.PlayerId));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void PvEInput_ReassignmentNeverChangesHumanIdentityOrReplaysSnapshot()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartPvEInputMatch(catalog, MatchInputScheme.Gamepad);
        ClearSchedulingFixtureHandSpecials(controller);
        var human = controller.ActivePlayer;
        var original = LocalInputDevice.Gamepad(11);
        var replacement = LocalInputDevice.Gamepad(22);
        var router = new LocalInputRouter(controller, human.PlayerId, original);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var view = RouterCapture(router, original);
        Assert.That(router.TryReassignDevices(original, replacement), Is.False);
        Assert.That(router.TryReassignHumanDevice(LocalInputDevice.KeyboardMouse), Is.False);
        Assert.That(router.TryReassignHumanDevice(original), Is.True);
        Assert.That(router.TryReassignHumanDevice(replacement), Is.True);
        Assert.That(router.HumanPlayerId, Is.EqualTo(human.PlayerId));
        Assert.That(router.IsDeviceConnected(original), Is.False);
        Assert.That(router.IsDeviceConnected(replacement), Is.False);
        Assert.That(router.TrySetDeviceConnected(original, true), Is.False);
        Assert.That(router.TrySetDeviceConnected(replacement, true), Is.True);
        Assert.That(router.TrySubmitAction(replacement, view, view.LegalActions.Commands.Single(), 100d, out _), Is.False);
        var fresh = RouterCapture(router, replacement);
        Assert.That(fresh.PlayerId, Is.EqualTo(human.PlayerId));
        Assert.That(RouterSubmit(router, replacement, fresh, GameCommandType.BeginDraw, 100d).Success, Is.True);
    }

    [Test]
    public void PvEInput_RejectsIncompatibleOrInvalidEnrollment()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartPvEInputMatch(catalog, MatchInputScheme.KeyboardMouse);
        var keyboard = LocalInputDevice.KeyboardMouse;
        Assert.Throws<ArgumentException>(() => new LocalInputRouter(controller, -1, keyboard));
        Assert.Throws<ArgumentException>(() => new LocalInputRouter(controller, controller.PlayerOne.PlayerId, default));
        Assert.Throws<ArgumentException>(() => new LocalInputRouter(controller, controller.PlayerOne.PlayerId, LocalInputDevice.Gamepad(11)));
        Assert.Throws<ArgumentException>(() => new LocalInputRouter(controller, keyboard, keyboard));
        using var local = StartLifecycleCustomMatch(catalog, "Abraxas", MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        Assert.Throws<ArgumentException>(() => new LocalInputRouter(local, local.PlayerOne.PlayerId, keyboard));
        var router = new LocalInputRouter(local, keyboard, keyboard);
        Assert.That(router.TryReassignHumanDevice(keyboard), Is.False);
        Assert.That(router.HumanPlayerId, Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PvEInput_SpecificSeatIdentityRemainsFixed(bool firstSeat)
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartPvEInputMatch(catalog, MatchInputScheme.Gamepad);
        ClearSchedulingFixtureHandSpecials(controller);
        var human = firstSeat ? controller.PlayerOne : controller.PlayerTwo;
        var source = LocalInputDevice.Gamepad(11);
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        using var adapter = new UnityLocalInputAdapter(router, PvEPhysicalAssignment(hardware, source));
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(router.PlayerOneDevice.IsValid, Is.EqualTo(firstSeat));
        Assert.That(router.PlayerTwoDevice.IsValid, Is.EqualTo(!firstSeat));
        Assert.That(router.HumanPlayerId, Is.EqualTo(human.PlayerId));
        Assert.That(router.IsDeviceConnected(source), Is.True);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        Assert.That(router.TryResolveParticipant(source, out _),
            Is.EqualTo(controller.ActivePlayer.PlayerId == human.PlayerId));
    }

    [Test]
    public void PvEInput_DisconnectedHumanDoesNotBlockAICommandPipeline()
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartPvEInputMatch(catalog, MatchInputScheme.Gamepad);
        ClearSchedulingFixtureHandSpecials(controller);
        var ai = controller.ActivePlayer;
        var human = controller.Match.GetOpponent(ai.PlayerId);
        var source = LocalInputDevice.Gamepad(11);
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        using var adapter = new UnityLocalInputAdapter(router, PvEPhysicalAssignment(hardware, source));
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        InputSystem.DisableDevice(hardware.One);
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(router.IsDeviceConnected(source), Is.False);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        Assert.That(processor.TryGetDecisionSnapshot(ai.PlayerId, out var view), Is.True);
        Assert.That(processor.Submit(ai.PlayerId, view.LegalActions.Commands.Single(c => c.Type == GameCommandType.BeginDraw), 100d).Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        InputSystem.EnableDevice(hardware.One);
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(router.IsDeviceConnected(source), Is.True);
        Assert.That(processor.RefreshDecision(101d), Is.True);
        Assert.That(router.TryCaptureDecision(source, out _), Is.False);
        Assert.That(processor.DecisionOwnerId, Is.EqualTo(ai.PlayerId));
    }

    [Test]
    public void PvEInput_HumanReactionExpiryContinuesDuringDisconnect()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartPvEInputMatch(catalog, MatchInputScheme.Gamepad);
        var human = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, human, SpecialType.Flow);
        var source = LocalInputDevice.Gamepad(11);
        var router = new LocalInputRouter(controller, human.PlayerId, source);
        var input = new PlayerInputHandler(router);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var available = RouterCapture(router, source);
        Assert.That(available.Reaction.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(router.TrySetDeviceConnected(source, false), Is.True);
        double deadline = 102d + controller.Settings.ReactionClaimDurationSeconds;
        Assert.That(processor.RefreshDecision(deadline), Is.True);
        Assert.That(router.TrySetDeviceConnected(source, true), Is.True);
        Assert.That(input.TryHandleAction(source, available, PlayerInputAction.Reaction, deadline, out _), Is.False);
        Assert.That(RouterCapture(router, source).Reaction, Is.Null);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.IsResolving, Is.False);
    }
}
