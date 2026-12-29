using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Input;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public partial class MatchEffectAttackCostIntegrationTests
{
    // Isolate the Input System for these tests only. The Editor's normal
    // device state and update loop are restored when this scope ends.
    // Keep the existing partial integration fixture and all gameplay tests.
    private sealed class UnityLocalTestDevices : IDisposable
    {
        private readonly InputTestFixture inputFixture = new InputTestFixture();
        private bool disposed;
        internal readonly Keyboard Keyboard;
        internal readonly Mouse Mouse;
        internal readonly Gamepad One;
        internal readonly Gamepad Two;

        internal UnityLocalTestDevices()
        {
            // A directly instantiated InputTestFixture needs explicit
            // setup and teardown; NUnit does not invoke them for this scope.
            inputFixture.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                One = InputSystem.AddDevice<Gamepad>();
                Two = InputSystem.AddDevice<Gamepad>();
            }
            catch
            {
                inputFixture.TearDown();
                throw;
            }
        }

        internal UnityInputDeviceAssignment[] Assign(
            (LocalInputDevice One, LocalInputDevice Two) logical)
        {
            var result = new System.Collections.Generic.List<UnityInputDeviceAssignment>();
            if (logical.One == LocalInputDevice.KeyboardMouse ||
                logical.Two == LocalInputDevice.KeyboardMouse)
            {
                result.Add(new UnityInputDeviceAssignment(LocalInputDevice.KeyboardMouse,
                    Keyboard, UnityInputBindings.KeyboardDefaults));
                result.Add(new UnityInputDeviceAssignment(LocalInputDevice.KeyboardMouse,
                    Mouse, UnityInputBindings.MouseDefaults));
            }
            if (logical.One.Kind == LocalInputDeviceKind.Gamepad)
                result.Add(new UnityInputDeviceAssignment(logical.One, One, UnityInputBindings.GamepadDefaults));
            if (logical.Two.Kind == LocalInputDeviceKind.Gamepad)
                result.Add(new UnityInputDeviceAssignment(logical.Two, Two, UnityInputBindings.GamepadDefaults));
            return result.ToArray();
        }

        internal static void KeyPress(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            InputSystem.Update();
            Assert.That(keyboard[key].isPressed, Is.True,
                "Synthetic keyboard state did not reach the Input System test runtime.");
        }

        internal static void KeyRelease(Keyboard keyboard)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
        }

        internal static void PadPress(Gamepad pad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
            InputSystem.Update();
            Assert.That(pad[button].isPressed, Is.True,
                "Synthetic gamepad state did not reach the Input System test runtime.");
        }

        internal static void PadRelease(Gamepad pad)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState());
            InputSystem.Update();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            // This restores the original runtime and devices, even when
            // a gameplay assertion fails. The adapter is disposed first
            // by the test's reverse-order using declarations.
            inputFixture.TearDown();
        }
    }

    [TestCase(MatchInputScheme.SharedKeyboardMouse, false)]
    [TestCase(MatchInputScheme.TwoGamepads, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, false)]
    [TestCase(MatchInputScheme.MixedKeyboardMouseAndGamepad, true)]
    public void UnityLocalInput_PhysicalConfirmUsesOnlyCurrentOwner(
        MatchInputScheme scheme, bool reverseMixed)
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, scheme);
        ClearSchedulingFixtureHandSpecials(controller);
        var devices = RouterDevices(scheme, reverseMixed);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        using var adapter = new UnityLocalInputAdapter(router, hardware.Assign(devices));
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var source = RouterDeviceFor(controller, controller.ActivePlayer.PlayerId, devices);
        var view = RouterCapture(router, source);
        Assert.That(adapter.TryPresent(source, view, view.LegalActions.Commands.Single()), Is.True);

        if (source == LocalInputDevice.KeyboardMouse)
        {
            UnityLocalTestDevices.PadPress(hardware.One, GamepadButton.South);
            Assert.That(adapter.HasPendingInput, Is.False);
            UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Enter);
        }
        else
        {
            var correct = source == devices.One ? hardware.One : hardware.Two;
            var wrong = source == devices.One ? hardware.Two : hardware.One;
            UnityLocalTestDevices.PadPress(wrong, GamepadButton.South);
            Assert.That(adapter.HasPendingInput, Is.False);
            UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Enter);
            Assert.That(adapter.HasPendingInput, Is.False);
            UnityLocalTestDevices.PadPress(correct, GamepadButton.South);
        }

        Assert.That(adapter.HasPendingInput, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw),
            "Physical callback must not execute gameplay.");
        Assert.That(adapter.TryDispatchPending(100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(adapter.TryDispatchPending(100d, out _), Is.False);
    }

    [Test]
    public void UnityLocalInput_ConfigurableBindingDoesNotAutoConfirmOrReplay()
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        using var adapter = new UnityLocalInputAdapter(router,
            new UnityInputDeviceAssignment(source, hardware.Keyboard,
                new UnityInputBindings("f", "escape", "space", "q")));
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var view = RouterCapture(router, source);
        Assert.That(adapter.TryPresent(source, view, view.LegalActions.Commands.Single()), Is.True);
        UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Enter);
        Assert.That(adapter.HasPendingInput, Is.False);
        UnityLocalTestDevices.KeyRelease(hardware.Keyboard);
        UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Q);
        Assert.That(adapter.HasPendingInput, Is.True);

        // Replacing the presentation drops an old queued edge.
        var newer = RouterCapture(router, source);
        Assert.That(adapter.TryPresent(source, newer, newer.LegalActions.Commands.Single()), Is.True);
        Assert.That(adapter.TryDispatchPending(100d, out _), Is.False);
        InputSystem.Update();
        Assert.That(adapter.HasPendingInput, Is.False, "Held button must not replay.");
        UnityLocalTestDevices.KeyRelease(hardware.Keyboard);
        UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Q);
        Assert.That(adapter.TryDispatchPending(100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
    }

    [Test]
    public void UnityLocalInput_MouseConfirmRequiresExplicitSelection()
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        using var adapter = new UnityLocalInputAdapter(router,
            new UnityInputDeviceAssignment(source, hardware.Mouse, UnityInputBindings.MouseDefaults));
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        Assert.That(adapter.TryPresent(source, RouterCapture(router, source)), Is.True);
        InputSystem.QueueStateEvent(hardware.Mouse, new MouseState { buttons = 1 });
        InputSystem.Update();
        Assert.That(hardware.Mouse.leftButton.isPressed, Is.True,
            "Synthetic mouse state did not reach the Input System test runtime.");
        Assert.That(adapter.HasPendingInput, Is.True);
        Assert.That(adapter.TryDispatchPending(100d, out _), Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        InputSystem.QueueStateEvent(hardware.Mouse, new MouseState());
        InputSystem.Update();
        var view = RouterCapture(router, source);
        Assert.That(adapter.TryPresent(source, view, view.LegalActions.Commands.Single()), Is.True);
        InputSystem.QueueStateEvent(hardware.Mouse, new MouseState { buttons = 1 });
        InputSystem.Update();
        Assert.That(hardware.Mouse.leftButton.isPressed, Is.True,
            "Synthetic mouse state did not reach the Input System test runtime.");
        Assert.That(adapter.TryDispatchPending(100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
    }

    [Test]
    public void UnityLocalInput_HotplugDropsQueuedEdgeAndRequiresFreshPresentation()
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads);
        ClearSchedulingFixtureHandSpecials(controller);
        var devices = RouterDevices(MatchInputScheme.TwoGamepads);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        using var adapter = new UnityLocalInputAdapter(router, hardware.Assign(devices));
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var source = RouterDeviceFor(controller, controller.ActivePlayer.PlayerId, devices);
        var pad = source == devices.One ? hardware.One : hardware.Two;
        var view = RouterCapture(router, source);
        Assert.That(adapter.TryPresent(source, view, view.LegalActions.Commands.Single()), Is.True);
        UnityLocalTestDevices.PadPress(pad, GamepadButton.South);
        Assert.That(adapter.HasPendingInput, Is.True);
        // Disable/enable uses the same enrolled device instance.
        InputSystem.DisableDevice(pad);
        Assert.That(adapter.HasPendingInput, Is.False);
        Assert.That(adapter.TryDispatchPending(100d, out _), Is.False);
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(router.IsDeviceConnected(source), Is.False);
        InputSystem.EnableDevice(pad);
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(router.IsDeviceConnected(source), Is.True);
        Assert.That(adapter.TryDispatchPending(100d, out _), Is.False);
        UnityLocalTestDevices.PadRelease(pad);
        var fresh = RouterCapture(router, source);
        Assert.That(adapter.TryPresent(source, fresh, fresh.LegalActions.Commands.Single()), Is.True);
        UnityLocalTestDevices.PadPress(pad, GamepadButton.South);
        Assert.That(adapter.TryDispatchPending(100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
    }

    [Test]
    public void UnityLocalInput_MissingDeviceCannotBeReplacedByUnknownGamepad()
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads);
        var devices = RouterDevices(MatchInputScheme.TwoGamepads);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        using var adapter = new UnityLocalInputAdapter(router,
            new UnityInputDeviceAssignment(devices.One, hardware.One, UnityInputBindings.GamepadDefaults));
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(router.IsDeviceConnected(devices.One), Is.True);
        Assert.That(router.IsDeviceConnected(devices.Two), Is.False);
        InputSystem.RemoveDevice(hardware.One);
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(router.IsDeviceConnected(devices.One), Is.False);
        UnityLocalTestDevices.PadPress(hardware.Two, GamepadButton.South);
        Assert.That(adapter.HasPendingInput, Is.False);
        Assert.That(router.IsDeviceConnected(devices.One), Is.False);
    }

    [Test]
    public void UnityLocalInput_InvalidBindingsAndPairingsAreRejected()
    {
        using var hardware = new UnityLocalTestDevices();
        var source = LocalInputDevice.KeyboardMouse;
        Assert.Throws<ArgumentException>(() => new UnityInputDeviceAssignment(source,
            hardware.One, UnityInputBindings.GamepadDefaults));
        Assert.Throws<ArgumentException>(() => new UnityInputDeviceAssignment(source,
            hardware.Keyboard, new UnityInputBindings("r", "r", null, null)));
        Assert.Throws<ArgumentException>(() => new UnityInputDeviceAssignment(source,
            hardware.Keyboard, new UnityInputBindings("nonexistent", null, null, null)));
        Assert.Throws<ArgumentException>(() => new UnityInputBindings("*/button", null, null, null));
        Assert.Throws<ArgumentException>(() => new UnityInputBindings(null, null, null, null));
    }

    [Test]
    public void UnityLocalInput_DisposeClearsPendingWithoutDisablingPhysicalDevice()
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        using var adapter = new UnityLocalInputAdapter(router, new UnityInputDeviceAssignment(
            source, hardware.Keyboard, UnityInputBindings.KeyboardDefaults));
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var view = RouterCapture(router, source);
        Assert.That(adapter.TryPresent(source, view, view.LegalActions.Commands.Single()), Is.True);
        UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Enter);
        Assert.That(adapter.HasPendingInput, Is.True);
        adapter.Dispose();
        adapter.Dispose();
        Assert.That(adapter.HasPendingInput, Is.False);
        Assert.That(adapter.TryDispatchPending(100d, out _), Is.False);
        Assert.That(hardware.Keyboard.added && hardware.Keyboard.enabled, Is.True);
        UnityLocalTestDevices.KeyRelease(hardware.Keyboard);
        UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Enter);
        Assert.That(adapter.HasPendingInput, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void UnityLocalInput_SharedReactionReadinessAndDeadlineRemainHostOwned(bool expire)
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var flow = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        using var adapter = new UnityLocalInputAdapter(router,
            new UnityInputDeviceAssignment(source, hardware.Keyboard, UnityInputBindings.KeyboardDefaults));
        var processor = controller.ParticipantCommands;
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var readiness = RouterCapture(router, source);
        Assert.That(readiness.Reaction.State, Is.EqualTo(ReactionWindowState.AwaitingReadiness));
        Assert.That(readiness.PrivateCardsVisible, Is.False);
        Assert.That(adapter.TryPresent(source, readiness), Is.True);
        UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.R);
        Assert.That(adapter.TryDispatchPending(103d, out _), Is.False);
        UnityLocalTestDevices.KeyRelease(hardware.Keyboard);
        readiness = RouterCapture(router, source);
        Assert.That(readiness.Reaction.RemainingClaimSeconds, Is.Null);
        Assert.That(adapter.TryPresent(source, readiness), Is.True);
        UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Space);
        Assert.That(adapter.TryDispatchPending(103d, out var ready), Is.True);
        Assert.That(ready.Success, Is.True);
        UnityLocalTestDevices.KeyRelease(hardware.Keyboard);
        var available = RouterCapture(router, source);
        Assert.That(available.PrivateCardsVisible, Is.False);
        Assert.That(adapter.TryPresent(source, available), Is.True);
        UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.R);
        Assert.That(adapter.HasPendingInput, Is.True);
        if (expire)
        {
            double deadline = 103d + controller.Settings.ReactionClaimDurationSeconds;
            Assert.That(processor.RefreshDecision(deadline), Is.True);
            Assert.That(adapter.TryDispatchPending(deadline, out _), Is.False);
        }
        else
        {
            Assert.That(adapter.TryDispatchPending(104d, out var claim), Is.True);
            Assert.That(claim.Success, Is.True);
            UnityLocalTestDevices.KeyRelease(hardware.Keyboard);
            Assert.That(processor.RefreshDecision(1000d), Is.True);
            var claimed = RouterCapture(router, source);
            Assert.That(claimed.PrivateCardsVisible, Is.True);
            Assert.That(claimed.Reaction.RemainingClaimSeconds, Is.Null);
            Assert.That(adapter.TryPresent(source, claimed), Is.True);
            UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Escape);
            Assert.That(adapter.TryDispatchPending(1000d, out var decline), Is.True);
            Assert.That(decline.Success, Is.True);
        }
        Assert.That(processor.RefreshDecision(1001d), Is.True);
        Assert.That(RouterCapture(router, source).Reaction, Is.Null);
        Assert.That(controller.ZoneManager.GetZone(flow.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void UnityLocalInput_OffTurnDeviceOwnsReactionUntilDecline()
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var intimidate = PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var sequence = PrepareDamageSequence(controller, attacker, 12);
        int attackId = sequence.Selections[0].CardInstanceId;
        var devices = RouterDevices(MatchInputScheme.TwoGamepads);
        var attackDevice = RouterDeviceFor(controller, attacker.PlayerId, devices);
        var defendDevice = RouterDeviceFor(controller, defender.PlayerId, devices);
        var attackerPad = attackDevice == devices.One ? hardware.One : hardware.Two;
        var defenderPad = defendDevice == devices.One ? hardware.One : hardware.Two;
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        using var adapter = new UnityLocalInputAdapter(router, hardware.Assign(devices));
        var processor = controller.ParticipantCommands;
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var attack = RouterCapture(router, attackDevice);
        var declaration = attack.LegalActions.Commands.First(c => c.Type == GameCommandType.DeclareAttackSequence &&
            c.AttackSequence.Count == 1 && c.AttackSequence.Selections[0].CardInstanceId == attackId);
        Assert.That(adapter.TryPresent(attackDevice, attack, declaration), Is.True);
        UnityLocalTestDevices.PadPress(attackerPad, GamepadButton.South);
        Assert.That(adapter.HasPendingInput, Is.True,
            "Synthetic button was pressed but the adapter did not record the action.");
        Assert.That(adapter.TryDispatchPending(102d, out var submitted), Is.True);
        Assert.That(submitted.Outcome, Is.EqualTo(CommandProcessingOutcome.PendingReaction));
        UnityLocalTestDevices.PadRelease(attackerPad);
        var reaction = RouterCapture(router, defendDevice);
        Assert.That(reaction.PrivateCardsVisible, Is.False);
        Assert.That(reaction.PlayerId, Is.EqualTo(defender.PlayerId));
        Assert.That(reaction.FindOwnCard(intimidate.InstanceId), Is.Null);
        Assert.That(adapter.TryPresent(defendDevice, reaction), Is.True);
        UnityLocalTestDevices.PadPress(attackerPad, GamepadButton.LeftShoulder);
        Assert.That(adapter.HasPendingInput, Is.False);
        UnityLocalTestDevices.PadPress(defenderPad, GamepadButton.LeftShoulder);
        Assert.That(adapter.TryDispatchPending(103d, out var claim), Is.True);
        Assert.That(claim.Success, Is.True);
        UnityLocalTestDevices.PadRelease(defenderPad);
        var claimed = RouterCapture(router, defendDevice);
        Assert.That(claimed.PrivateCardsVisible, Is.True);
        Assert.That(claimed.FindOwnCard(intimidate.InstanceId), Is.Not.Null);
        Assert.That(claimed.FindOwnCard(attackId), Is.Null);
        Assert.That(adapter.TryPresent(defendDevice, claimed), Is.True);
        UnityLocalTestDevices.PadPress(defenderPad, GamepadButton.East);
        Assert.That(adapter.TryDispatchPending(104d, out var decline), Is.True);
        Assert.That(decline.Success, Is.True);
        Assert.That(processor.RefreshDecision(105d), Is.True);
        Assert.That(RouterCapture(router, attackDevice).PlayerId, Is.EqualTo(attacker.PlayerId));
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void UnityLocalInput_LogicalSwapInvalidatesQueuedOldOwnerPress()
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads);
        ClearSchedulingFixtureHandSpecials(controller);
        var devices = RouterDevices(MatchInputScheme.TwoGamepads);
        var router = new LocalInputRouter(controller, devices.One, devices.Two);
        using var adapter = new UnityLocalInputAdapter(router, hardware.Assign(devices));
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(controller.ParticipantCommands.RefreshDecision(100d), Is.True);
        var source = RouterDeviceFor(controller, controller.ActivePlayer.PlayerId, devices);
        var oldPad = source == devices.One ? hardware.One : hardware.Two;
        var newPad = source == devices.One ? hardware.Two : hardware.One;
        var newSource = source == devices.One ? devices.Two : devices.One;
        var view = RouterCapture(router, source);
        Assert.That(adapter.TryPresent(source, view, view.LegalActions.Commands.Single()), Is.True);
        UnityLocalTestDevices.PadPress(oldPad, GamepadButton.South);
        Assert.That(adapter.HasPendingInput, Is.True);
        Assert.That(router.TryReassignDevices(devices.Two, devices.One), Is.True);
        Assert.That(adapter.HasPendingInput, Is.False);
        Assert.That(adapter.TryDispatchPending(100d, out _), Is.False);
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        var newView = RouterCapture(router, newSource);
        Assert.That(newView.PlayerId, Is.EqualTo(view.PlayerId));
        Assert.That(adapter.TryPresent(newSource, newView, newView.LegalActions.Commands.Single()), Is.True);
        UnityLocalTestDevices.PadRelease(oldPad);
        UnityLocalTestDevices.PadPress(oldPad, GamepadButton.South);
        Assert.That(adapter.HasPendingInput, Is.False);
        UnityLocalTestDevices.PadPress(newPad, GamepadButton.South);
        Assert.That(adapter.TryDispatchPending(100d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
    }

    [TestCase(0)]
    [TestCase(2)]
    public void UnityLocalInput_ConfirmUsesCopiedExplicitCleanupSelection(int excess)
    {
        using var hardware = new UnityLocalTestDevices();
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        ClearSchedulingFixtureHandSpecials(controller);
        var source = LocalInputDevice.KeyboardMouse;
        var router = new LocalInputRouter(controller, source, source);
        using var adapter = new UnityLocalInputAdapter(router,
            new UnityInputDeviceAssignment(source, hardware.Keyboard, UnityInputBindings.KeyboardDefaults));
        var processor = controller.ParticipantCommands;
        Assert.That(adapter.TrySynchronizeConnections(), Is.True);
        Assert.That(processor.RefreshDecision(102d), Is.True);
        Assert.That(RouterSubmit(router, source, RouterCapture(router, source),
            GameCommandType.CompleteAttackPhase, 102d).Success, Is.True);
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
        Assert.That(router.TrySubmitAction(source, exchange, skip, 103d, out var skipped), Is.True);
        Assert.That(skipped.Success, Is.True);
        Assert.That(processor.RefreshDecision(104d), Is.True);
        var cleanup = RouterCapture(router, source);
        Assert.That(cleanup.LegalActions.RequiredCleanupDiscardCount, Is.EqualTo(excess));
        Assert.That(adapter.TryPresent(source, cleanup), Is.True);
        UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Enter);
        Assert.That(adapter.TryDispatchPending(104d, out _), Is.False);
        Assert.That(owner.HandCount, Is.EqualTo(count));
        UnityLocalTestDevices.KeyRelease(hardware.Keyboard);
        cleanup = RouterCapture(router, source);
        var exact = cleanup.LegalActions.EligibleMandatoryCleanupCardIds.Take(excess).Reverse().ToArray();
        var preserved = exact.ToArray();
        Assert.That(adapter.TryPresent(source, cleanup, cleanupIds: exact), Is.True);
        if (exact.Length > 0) exact[0] = int.MinValue;
        UnityLocalTestDevices.KeyPress(hardware.Keyboard, Key.Enter);
        Assert.That(adapter.TryDispatchPending(104d, out var result), Is.True);
        Assert.That(result.Success, Is.True);
        Assert.That(owner.HandCount, Is.EqualTo(owner.HandLimit));
        foreach (int id in preserved)
            Assert.That(controller.ZoneManager.GetZone(id), Is.EqualTo(CardZone.DiscardPile));
    }
}
