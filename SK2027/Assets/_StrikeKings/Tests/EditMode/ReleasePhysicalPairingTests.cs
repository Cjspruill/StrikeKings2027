using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public sealed class ReleasePhysicalPairingTests
{
    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture fixture = new InputTestFixture();
        private GameObject go;
        internal ReleaseMatchSceneHost Host { get; }
        internal Gamepad One { get; }
        internal Gamepad Two { get; }
        internal Keyboard Keyboard { get; }
        internal Mouse Mouse { get; }
        private double now = 100d;

        internal Scope()
        {
            fixture.Setup();
            try
            {
                One = InputSystem.AddDevice<Gamepad>();
                Two = InputSystem.AddDevice<Gamepad>();
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                go = new GameObject("Physical pairing test");
                Host = go.AddComponent<ReleaseMatchSceneHost>();
                Host.SetPointerUiEnabled(true);
            }
            catch { Dispose(); throw; }
        }

        internal void Start(MatchInputScheme scheme = MatchInputScheme.TwoGamepads,
            bool reverse = false, int? human = null, bool quiet = false)
        {
            var content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Assert.That(content, Is.Not.Null);
            for (int seed = 0; seed < 128; seed++)
            {
                var options = new ReleaseSceneLaunchOptions(
                    human.HasValue ? MatchMode.PlayerVsAI : MatchMode.LocalPlayerVsPlayer,
                    scheme, human.HasValue ? AIDifficulty.Easy : AIDifficulty.None, seed,
                    "fighter_abraxas", "fighter_bones", human.GetValueOrDefault(), 12, 34, reverse);
                Assert.That(Host.TryStartMatch(content, options), Is.True, Host.LastError);
                var controller = Host.OwnedSession.Session.Controller;
                if (!quiet || ((!human.HasValue || ReferenceEquals(controller.ActivePlayer,
                    human == 0 ? controller.PlayerOne : controller.PlayerTwo)) &&
                    !controller.ActivePlayer.GetCardsInZone(CardZone.Hand).Any(c => c.CardType == CardType.Special)))
                    return;
                Assert.That(Host.TryStopMatch(), Is.True);
            }
            Assert.Fail("No quiet opening found.");
        }

        internal void Frame()
        {
            Assert.That(Host.AdvanceFrame(now), Is.True, Host.LastError);
            now += 0.03125d;
        }

        internal ReleaseSceneDecisionView Await()
        {
            for (int i = 0; i < 32 && Host.CurrentDecision == null; i++) Frame();
            Assert.That(Host.CurrentDecision, Is.Not.Null);
            return Host.CurrentDecision;
        }

        internal void Button(Gamepad pad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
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
                go = null;
            }
            fixture.TearDown();
        }
    }

    [Test]
    public void TwoGamepads_StageDistinctDevicesThenCommitAndRouteAuthorizedNavigation()
    {
        using var s = new Scope();
        s.Start(quiet: true);
        var host = s.Host;
        Assert.That(host.NextGamepadPairingSeat, Is.EqualTo(1));
        Assert.That(host.TryPairNextGamepad(s.Two), Is.True);
        Assert.That(host.HasPhysicalInput, Is.False);
        Assert.That(host.NextGamepadPairingSeat, Is.EqualTo(2));
        Assert.That(host.TryPairNextGamepad(s.Two), Is.False);
        Assert.That(host.TryPairNextGamepad(s.One), Is.True);
        Assert.That(host.HasPhysicalInput, Is.True);
        Assert.That(host.NextGamepadPairingSeat, Is.Null);
        Assert.That(host.TryPairNextGamepad(InputSystem.AddDevice<Gamepad>()), Is.False);
        var view = s.Await();
        bool first = view.PlayerId == host.PlayerOnePublic.PlayerId;
        var correct = first ? s.Two : s.One;
        var wrong = first ? s.One : s.Two;
        s.Button(wrong, GamepadButton.DpadDown);
        Assert.That(host.ReadNavigation(view), Is.EqualTo(ReleaseSceneNavigation.None));
        s.Release(wrong);
        s.Button(correct, GamepadButton.DpadDown);
        Assert.That(host.ReadNavigation(view), Is.EqualTo(ReleaseSceneNavigation.Next));
        s.Release(correct);
        Assert.That(host.TrySelectAction(view, view.Actions.Single(a => a.Type == GameCommandType.BeginDraw).Index), Is.True);
        s.Button(wrong, GamepadButton.South);
        s.Frame();
        Assert.That(host.FrameInputDispatchCount, Is.Zero);
        s.Release(wrong);
        s.Button(correct, GamepadButton.South);
        s.Frame();
        Assert.That(host.FrameInputDispatchCount, Is.EqualTo(1));
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [Test]
    public void Polling_RequiresStartAndRejectsSimultaneousJoins()
    {
        using var s = new Scope();
        s.Start();
        var host = s.Host;
        s.Button(s.One, GamepadButton.South);
        host.PollPhysicalPairing();
        Assert.That(host.NextGamepadPairingSeat, Is.EqualTo(1));
        s.Release(s.One);
        InputSystem.QueueStateEvent(s.One, new GamepadState().WithButton(GamepadButton.Start));
        InputSystem.QueueStateEvent(s.Two, new GamepadState().WithButton(GamepadButton.Start));
        InputSystem.Update();
        host.PollPhysicalPairing();
        Assert.That(host.NextGamepadPairingSeat, Is.EqualTo(1));
        s.Release(s.One);
        s.Release(s.Two);
        s.Button(s.Two, GamepadButton.Start);
        host.PollPhysicalPairing();
        Assert.That(host.NextGamepadPairingSeat, Is.EqualTo(2));
        s.Release(s.Two);
        s.Button(s.One, GamepadButton.Start);
        host.PollPhysicalPairing();
        Assert.That(host.NextGamepadPairingSeat, Is.Null);
        Assert.That(host.HasPhysicalInput, Is.True);
        Assert.That(host.FrameInputDispatchCount, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MixedInput_BothSeatOrdersRequireKeyboardAndGamepad(bool reverse)
    {
        using var s = new Scope();
        s.Start(MatchInputScheme.MixedKeyboardMouseAndGamepad, reverse);
        var host = s.Host;
        Assert.That(host.NextGamepadPairingSeat, Is.EqualTo(reverse ? 1 : 2));
        Assert.That(host.NeedsKeyboardMousePairing, Is.True);
        Assert.That(host.TryPairNextGamepad(s.One), Is.True);
        Assert.That(host.HasPhysicalInput, Is.False);
        Assert.That(host.NextGamepadPairingSeat, Is.Null);
        Assert.That(host.TryPairKeyboardMouse(s.Keyboard, s.Mouse), Is.True);
        Assert.That(host.HasPhysicalInput, Is.True);
        Assert.That(host.NeedsKeyboardMousePairing, Is.False);
        Assert.That(host.TryPairNextGamepad(s.Two), Is.False);
        Assert.That(host.TryPairKeyboardMouse(s.Keyboard, s.Mouse), Is.False);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void PlayerVsAI_PairsOnlyActualHumanSeat(int human)
    {
        using var s = new Scope();
        s.Start(MatchInputScheme.Gamepad, human: human, quiet: true);
        var host = s.Host;
        Assert.That(host.NextGamepadPairingSeat, Is.EqualTo(human + 1));
        Assert.That(host.TryPairNextGamepad(s.Two), Is.True);
        Assert.That(host.NextGamepadPairingSeat, Is.Null);
        Assert.That(host.NeedsKeyboardMousePairing, Is.False);
        var view = s.Await();
        Assert.That(view.PlayerId, Is.EqualTo(human == 0 ? host.PlayerOnePublic.PlayerId : host.PlayerTwoPublic.PlayerId));
        Assert.That(host.TrySelectAction(view, view.Actions.Single(a => a.Type == GameCommandType.BeginDraw).Index), Is.True);
        s.Button(s.Two, GamepadButton.South);
        s.Frame();
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [Test]
    public void RemovedPad_ExplicitReplacementKeepsOtherSeatAndRevokesOldDecision()
    {
        using var s = new Scope();
        s.Start(quiet: true);
        var host = s.Host;
        Assert.That(host.TryPairNextGamepad(s.One), Is.True);
        Assert.That(host.TryPairNextGamepad(s.Two), Is.True);
        var old = s.Await();
        var draw = old.Actions.Single(a => a.Type == GameCommandType.BeginDraw);
        Assert.That(host.TrySelectAction(old, draw.Index), Is.True);
        bool first = old.PlayerId == host.PlayerOnePublic.PlayerId;
        var removed = first ? s.One : s.Two;
        var retained = first ? s.Two : s.One;
        s.Button(removed, GamepadButton.South);
        InputSystem.RemoveDevice(removed);
        Assert.That(host.CurrentDecision, Is.Null);
        Assert.That(host.NextGamepadPairingSeat, Is.EqualTo(first ? 1 : 2));
        Assert.That(host.TryPairNextGamepad(retained), Is.False);
        var replacement = InputSystem.AddDevice<Gamepad>();
        s.Button(replacement, GamepadButton.South);
        host.PollPhysicalPairing();
        s.Frame();
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(host.FrameInputDispatchCount, Is.Zero);
        s.Release(replacement);
        Assert.That(host.TryPairNextGamepad(replacement), Is.True);
        var fresh = s.Await();
        Assert.That(fresh, Is.Not.SameAs(old));
        Assert.That(host.TrySelectAction(old, draw.Index), Is.False);
        Assert.That(host.NextGamepadPairingSeat, Is.Null);
        Assert.That(host.TrySelectAction(fresh, fresh.Actions.Single(a => a.Type == GameCommandType.BeginDraw).Index), Is.True);
        s.Button(retained, GamepadButton.South);
        s.Frame();
        Assert.That(host.FrameInputDispatchCount, Is.Zero);
        s.Release(retained);
        s.Button(replacement, GamepadButton.South);
        s.Frame();
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [Test]
    public void FocusLoss_DropsUncommittedPairing()
    {
        using var s = new Scope();
        s.Start();
        var host = s.Host;
        Assert.That(host.TryPairNextGamepad(s.One), Is.True);
        host.SetInputFocus(false);
        Assert.That(host.NextGamepadPairingSeat, Is.Null);
        Assert.That(host.TryPairNextGamepad(s.Two), Is.False);
        host.SetInputFocus(true);
        Assert.That(host.NextGamepadPairingSeat, Is.EqualTo(1));
        Assert.That(host.HasPhysicalInput, Is.False);
    }

    [Test]
    public void ExistingExplicitEnrollment_CannotBeDisplacedByPairingPoll()
    {
        using var s = new Scope();
        s.Start(quiet: true);
        var host = s.Host;
        Assert.That(host.TryBindPhysicalInput(null, null, s.One, s.Two), Is.True);
        var view = s.Await();
        var third = InputSystem.AddDevice<Gamepad>();
        s.Button(third, GamepadButton.Start);
        host.PollPhysicalPairing();
        Assert.That(host.NextGamepadPairingSeat, Is.Null);
        Assert.That(host.CurrentDecision, Is.SameAs(view));
        Assert.That(host.TryPairNextGamepad(third), Is.False);
    }

    [Test]
    public void KeyboardMouse_PairingEdgeDoesNotConfirmGameplay()
    {
        using var s = new Scope();
        s.Start(MatchInputScheme.SharedKeyboardMouse, quiet: true);
        var host = s.Host;
        Assert.That(host.NeedsKeyboardMousePairing, Is.True);
        InputSystem.QueueStateEvent(s.Keyboard, new KeyboardState(Key.Enter));
        InputSystem.Update();
        host.PollPhysicalPairing();
        Assert.That(host.HasPhysicalInput, Is.True);
        Assert.That(host.NeedsKeyboardMousePairing, Is.False);
        InputSystem.QueueStateEvent(s.Keyboard, new KeyboardState());
        InputSystem.Update();
        var view = s.Await();
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(host.FrameInputDispatchCount, Is.Zero);
        Assert.That(host.TrySelectAction(view, view.Actions.Single(a => a.Type == GameCommandType.BeginDraw).Index), Is.True);
        InputSystem.QueueStateEvent(s.Keyboard, new KeyboardState(Key.Enter));
        InputSystem.Update();
        s.Frame();
        Assert.That(host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(host.FrameInputDispatchCount, Is.EqualTo(1));
    }

    [Test]
    public void NewMatch_DoesNotInheritStagedDevice()
    {
        using var s = new Scope();
        s.Start();
        Assert.That(s.Host.TryPairNextGamepad(s.One), Is.True);
        Assert.That(s.Host.TryStopMatch(), Is.True);
        s.Start();
        Assert.That(s.Host.NextGamepadPairingSeat, Is.EqualTo(1));
        Assert.That(s.Host.TryPairNextGamepad(s.One), Is.True);
        Assert.That(s.Host.NextGamepadPairingSeat, Is.EqualTo(2));
    }
}
