using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public sealed class ReleaseSceneDecisionBridgeTests
{
    private const string Path = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";

    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture fixture = new InputTestFixture();
        private GameObject go;
        internal ReleaseMatchSceneHost Host { get; }
        internal Keyboard Keyboard { get; }
        internal Mouse Mouse { get; }
        internal Gamepad One { get; }
        internal Gamepad Two { get; }
        internal double Now { get; private set; } = 100d;

        internal Scope()
        {
            fixture.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                One = InputSystem.AddDevice<Gamepad>();
                Two = InputSystem.AddDevice<Gamepad>();
                go = new GameObject("Scene decision bridge test");
                Host = go.AddComponent<ReleaseMatchSceneHost>();
            }
            catch { fixture.TearDown(); throw; }
        }

        internal void Frame()
        {
            Assert.That(Host.AdvanceFrame(Now), Is.True, Host.LastError);
            Now += 0.03125d;
        }

        internal ReleaseSceneDecisionView AwaitView()
        {
            for (int i = 0; i < 32 && Host.CurrentDecision == null; i++) Frame();
            Assert.That(Host.CurrentDecision, Is.Not.Null, "No authorized scene view.");
            return Host.CurrentDecision;
        }

        internal void Press(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            InputSystem.Update();
        }
        internal void Release(Keyboard keyboard)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
        }
        internal void Press(Gamepad pad)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.South));
            InputSystem.Update();
        }
        internal void Release(Gamepad pad)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState());
            InputSystem.Update();
        }

        public void Dispose()
        {
            if (go != null)
            {
                Host.TryStopMatch();
                UnityEngine.Object.DestroyImmediate(go);
            }
            fixture.TearDown();
        }
    }

    private static ReleaseMatchContent Content()
    {
        var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(Path);
        Assert.That(content, Is.Not.Null);
        return content;
    }

    private static void StartQuiet(Scope scope, MatchMode mode, MatchInputScheme scheme, bool reverse, int seat)
    {
        var content = Content();
        for (int seed = 0; seed < 128; seed++)
        {
            var options = new ReleaseSceneLaunchOptions(mode, scheme,
                mode == MatchMode.PlayerVsAI ? AIDifficulty.Easy : AIDifficulty.None,
                seed, "fighter_abraxas", "fighter_bones", seat, 12, 34, reverse);
            Assert.That(scope.Host.TryStartMatch(content, options), Is.True, scope.Host.LastError);
            var controller = scope.Host.OwnedSession.Session.Controller;
            bool correctSeat = mode != MatchMode.PlayerVsAI ||
                ReferenceEquals(controller.ActivePlayer, seat == 0 ? controller.PlayerOne : controller.PlayerTwo);
            if (correctSeat && !controller.ActivePlayer.GetCardsInZone(CardZone.Hand).Any(c => c.CardType == CardType.Special))
                break;
            Assert.That(scope.Host.TryStopMatch(), Is.True);
        }
        Assert.That(scope.Host.HasSession, Is.True, "No naturally quiet opening found.");
        var router = scope.Host.OwnedSession.Session.Router;
        bool hasKeyboard = router.PlayerOneDevice == LocalInputDevice.KeyboardMouse ||
            router.PlayerTwoDevice == LocalInputDevice.KeyboardMouse;
        Assert.That(scope.Host.TryBindPhysicalInput(hasKeyboard ? scope.Keyboard : null,
            hasKeyboard ? scope.Mouse : null,
            router.PlayerOneDevice.Kind == LocalInputDeviceKind.Gamepad ? scope.One : null,
            router.PlayerTwoDevice.Kind == LocalInputDeviceKind.Gamepad ? scope.Two : null), Is.True, scope.Host.LastError);
    }

    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse, false, 0)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.TwoGamepads, false, 0)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.MixedKeyboardMouseAndGamepad, false, 0)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.MixedKeyboardMouseAndGamepad, true, 0)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse, false, 0)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.KeyboardMouse, false, 1)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.Gamepad, false, 0)]
    [TestCase(MatchMode.PlayerVsAI, MatchInputScheme.Gamepad, false, 1)]
    public void PhysicalConfirm_DispatchesOnlyAuthorizedExplicitSelection(
        MatchMode mode, MatchInputScheme scheme, bool reverse, int seat)
    {
        using var scope = new Scope();
        StartQuiet(scope, mode, scheme, reverse, seat);
        var host = scope.Host;
        var view = scope.AwaitView();
        var controller = host.OwnedSession.Session.Controller;
        var router = host.OwnedSession.Session.Router;
        Assert.That(view.PrivateCardsVisible, Is.True);
        Assert.That(view.OwnHand.Select(c => c.InstanceId), Is.EquivalentTo(
            controller.ActivePlayer.GetCardsInZone(CardZone.Hand).Select(c => c.InstanceId)));
        var draw = view.Actions.Single(a => a.Type == GameCommandType.BeginDraw);
        Assert.That(host.TrySelectAction(view, draw.Index), Is.True);
        bool first = view.PlayerId == controller.PlayerOne.PlayerId;
        var logical = first ? router.PlayerOneDevice : router.PlayerTwoDevice;
        long initialDispatches = host.FrameInputDispatchCount;
        if (logical == LocalInputDevice.KeyboardMouse)
        {
            scope.Press(scope.One);
            scope.Frame();
            scope.Release(scope.One);
        }
        else
        {
            var wrong = first ? scope.Two : scope.One;
            scope.Press(wrong);
            scope.Frame();
            scope.Release(wrong);
        }

        Assert.That(host.FrameInputDispatchCount, Is.EqualTo(initialDispatches));
        Assert.That(host.CurrentDecision, Is.SameAs(view), "Unrelated input must not replace a live view.");
        var correct = first ? scope.One : scope.Two;
        if (logical == LocalInputDevice.KeyboardMouse) scope.Press(scope.Keyboard, Key.Enter);
        else scope.Press(correct);
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.BeginDraw), "Input callback must not mutate gameplay.");
        long ticks = host.FrameTickCount;
        scope.Frame();
        Assert.That(host.FrameTickCount, Is.EqualTo(ticks), "Input dispatch replaces the normal host tick.");
        Assert.That(host.FrameInputDispatchCount, Is.EqualTo(initialDispatches + 1));
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(host.CurrentDecision, Is.Null);
        Assert.That(host.TrySelectAction(view, draw.Index), Is.False);
        if (logical == LocalInputDevice.KeyboardMouse) scope.Release(scope.Keyboard);
        else scope.Release(correct);
    }

    [Test]
    public void ConfirmWithoutSelection_DoesNotInventCommand()
    {
        using var scope = new Scope();
        StartQuiet(scope, MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse, false, 0);
        var old = scope.AwaitView();
        Assert.That(scope.Host.TrySelectAction(old, -1), Is.False);
        Assert.That(scope.Host.TrySelectMandatoryCleanup(old, Array.Empty<int>()), Is.False);
        scope.Press(scope.Keyboard, Key.Enter);
        scope.Frame();
        Assert.That(scope.Host.LastInputOutcome, Is.EqualTo("NotForwarded"));
        Assert.That(scope.Host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
        scope.Release(scope.Keyboard);
        var fresh = scope.AwaitView();
        Assert.That(fresh, Is.Not.SameAs(old));
    }

    [Test]
    public void FocusLoss_RevokesViewAndQueuedConfirm()
    {
        using var scope = new Scope();
        StartQuiet(scope, MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse, false, 0);
        var old = scope.AwaitView();
        var draw = old.Actions.Single(a => a.Type == GameCommandType.BeginDraw);
        Assert.That(scope.Host.TrySelectAction(old, draw.Index), Is.True);
        scope.Press(scope.Keyboard, Key.Enter);
        scope.Host.SetInputFocus(false);
        Assert.That(scope.Host.CurrentDecision, Is.Null);
        scope.Frame();
        Assert.That(scope.Host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(scope.Host.FrameInputDispatchCount, Is.Zero);
        scope.Release(scope.Keyboard);
        scope.Host.SetInputFocus(true);
        var fresh = scope.AwaitView();
        Assert.That(fresh, Is.Not.SameAs(old));
        Assert.That(scope.Host.TrySelectAction(old, draw.Index), Is.False);
    }

    [Test]
    public void DeviceRemoval_RevokesViewAndRequiresExplicitReEnrollment()
    {
        using var scope = new Scope();
        StartQuiet(scope, MatchMode.PlayerVsAI, MatchInputScheme.Gamepad, false, 0);
        var old = scope.AwaitView();
        var draw = old.Actions.Single(a => a.Type == GameCommandType.BeginDraw);
        Assert.That(scope.Host.TrySelectAction(old, draw.Index), Is.True);
        scope.Press(scope.One);
        InputSystem.RemoveDevice(scope.One);
        Assert.That(scope.Host.CurrentDecision, Is.Null);
        scope.Frame();
        Assert.That(scope.Host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(scope.Host.FrameInputDispatchCount, Is.Zero);
        var replacement = InputSystem.AddDevice<Gamepad>();
        scope.Press(replacement);
        scope.Frame();
        Assert.That(scope.Host.CurrentDecision, Is.Null);
        scope.Release(replacement);
        Assert.That(scope.Host.TryBindPhysicalInput(null, null, replacement, null), Is.True, scope.Host.LastError);
        var fresh = scope.AwaitView();
        Assert.That(fresh, Is.Not.SameAs(old));
        Assert.That(scope.Host.TrySelectAction(old, draw.Index), Is.False);
        Assert.That(scope.Host.TrySelectAction(fresh, fresh.Actions.Single(a => a.Type == GameCommandType.BeginDraw).Index), Is.True);
        scope.Press(replacement);
        scope.Frame();
        Assert.That(scope.Host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [Test]
    public void InvalidEnrollment_DoesNotReplaceWorkingBridge()
    {
        using var scope = new Scope();
        StartQuiet(scope, MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse, false, 0);
        var view = scope.AwaitView();
        Assert.That(scope.Host.TryBindPhysicalInput(null, null, scope.One, null), Is.False);
        Assert.That(scope.Host.HasPhysicalInput, Is.True);
        Assert.That(scope.Host.CurrentDecision, Is.SameAs(view));
    }

    [Test]
    public void NaturalReactionReadiness_ConcealsPrivateCardsAndUsesDedicatedControls()
    {
        using var scope = new Scope();
        var content = Content();
        ReleaseSceneDecisionView hidden = null;
        for (int seed = 0; seed < 128; seed++)
        {
            var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, seed, "fighter_abraxas", "fighter_bones");
            Assert.That(scope.Host.TryStartMatch(content, options), Is.True);
            Assert.That(scope.Host.TryBindPhysicalInput(scope.Keyboard, scope.Mouse, null, null), Is.True);
            var view = scope.AwaitView();
            if (!view.PrivateCardsVisible) { hidden = view; break; }
            Assert.That(scope.Host.TryStopMatch(), Is.True);
        }
        Assert.That(hidden, Is.Not.Null, "No naturally scheduled opening reaction found.");
        Assert.That(hidden.OwnHand, Is.Empty);
        Assert.That(hidden.OwnDiscard, Is.Empty);
        Assert.That(hidden.EligibleCleanupCardIds, Is.Empty);
        Assert.That(hidden.Actions.All(a => !a.CardInstanceId.HasValue && a.AttackSelections.Count == 0 &&
            !a.ReactionChoice.HasValue), Is.True);
        Assert.That(scope.Host.TrySelectAction(hidden, hidden.Actions[0].Index), Is.False);
        var key = hidden.ReactionState == ReactionWindowState.AwaitingReadiness ? Key.Space : Key.R;
        scope.Press(scope.Keyboard, key);
        scope.Frame();
        Assert.That(scope.Host.FrameInputDispatchCount, Is.EqualTo(1));
        Assert.That(scope.Host.LastInputOutcome, Is.Not.EqualTo("NotForwarded"));
        Assert.That(scope.Host.CurrentDecision, Is.Null);
        scope.Release(scope.Keyboard);
    }
}
