using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public sealed class PresentationLifecycleIntegrationTests
{
    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture inputFixture = new InputTestFixture();
        private GameObject root;
        internal ReleaseMatchSceneHost Host { get; }
        internal PresentationLifecycleDriver Driver { get; }
        internal ReleaseMatchContent Content { get; }
        internal Keyboard Keyboard { get; }
        internal Mouse Mouse { get; }
        internal double Now { get; private set; } = 100d;

        internal Scope()
        {
            inputFixture.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Assert.That(Content, Is.Not.Null);
                root = new GameObject("Presentation lifecycle test");
                Host = root.AddComponent<ReleaseMatchSceneHost>();
                Driver = root.AddComponent<PresentationLifecycleDriver>();
            }
            catch { Dispose(); throw; }
        }

        internal void Start()
        {
            Assert.That(Host.TryStartMatch(Content, new ReleaseSceneLaunchOptions()), Is.True, Host.LastError);
        }

        internal void StartTwoGamepads()
        {
            var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.TwoGamepads, AIDifficulty.None, 123,
                "fighter_abraxas", "fighter_bones");
            Assert.That(Host.TryStartMatch(Content, options), Is.True, Host.LastError);
        }

        internal void StartQuiet()
        {
            // Existing Phase 12 bridge test strategy. Never bypass command authority.
            for (int seed = 0; seed < 128; seed++)
            {
                var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                    MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, seed,
                    "fighter_abraxas", "fighter_bones");
                Assert.That(Host.TryStartMatch(Content, options), Is.True, Host.LastError);
                var controller = Host.OwnedSession.Session.Controller;
                if (!controller.ActivePlayer.GetCardsInZone(CardZone.Hand)
                    .Any(c => c.CardType == CardType.Special)) break;
                Assert.That(Host.TryStopMatch(), Is.True, Host.LastError);
            }
            Assert.That(Host.HasSession, Is.True, "No naturally quiet opening found.");
            Assert.That(Host.TryBindPhysicalInput(Keyboard, Mouse, null, null), Is.True, Host.LastError);
        }

        internal void Tick()
        {
            Assert.That(Host.AdvanceFrame(Now), Is.True, Host.LastError);
            Now += 0.03125d;
        }

        internal PresentationDecisionBinding AwaitDecision()
        {
            for (int i = 0; i < 32 && Host.CurrentDecision == null; i++) Tick();
            Assert.That(Host.CurrentDecision, Is.Not.Null);
            Assert.That(Driver.RefreshNow(), Is.Not.Null);
            Assert.That(Driver.CurrentDecision, Is.Not.Null);
            return Driver.CurrentDecision;
        }

        public void Dispose()
        {
            try
            {
                if (root != null)
                {
                    Driver?.ReleaseInput();
                    Host?.TryStopMatch();
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
            finally { inputFixture.TearDown(); }
        }
    }

    [Test]
    public void Idle_DoesNotStartMatchOrProduceFrame()
    {
        using var s = new Scope();
        Assert.That(s.Driver.RefreshNow(), Is.Null);
        Assert.That(s.Driver.CurrentDecision, Is.Null);
        Assert.That(s.Driver.Result, Is.Null);
        Assert.That(s.Driver.OwnsInput, Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void FirstFrame_ReconcilesBoardAndGeneratesNewToken()
    {
        using var s = new Scope();
        s.Start();
        var frame = s.Driver.RefreshNow();
        Assert.That(frame.Board.MatchId, Is.EqualTo(s.Host.MatchId.Value));
        Assert.That(frame.Generation.MatchId, Is.EqualTo(s.Host.MatchId));
        Assert.That(frame.RequiresBoardResync, Is.True);
        Assert.That(frame.Events.Signals, Is.Empty);
        Assert.That(frame.Energy.Entered, Is.Empty);
        Assert.That(s.Driver.IsFrameCurrent(frame), Is.True);
        Assert.That(s.Driver.IsGenerationCurrent(frame.Generation), Is.True);
        var next = s.Driver.RefreshNow();
        Assert.That(next.Generation, Is.SameAs(frame.Generation));
        Assert.That(next.RequiresBoardResync, Is.False);
        Assert.That(s.Driver.IsFrameCurrent(frame), Is.False);
        Assert.That(s.Driver.IsFrameCurrent(next), Is.True);
    }

    [Test]
    public void PassiveCapture_DoesNotAdvanceGameplayOrBindPrivateDecision()
    {
        using var s = new Scope();
        s.StartQuiet();
        for (int i = 0; i < 32 && s.Host.CurrentDecision == null; i++) s.Tick();
        Assert.That(s.Host.CurrentDecision, Is.Not.Null);
        var expected = s.Host.CurrentDecision;
        var controller = s.Host.OwnedSession.Session.Controller;
        var events = controller.GameplayEventCount;
        var ticks = s.Host.FrameTickCount;
        var dispatches = s.Host.FrameInputDispatchCount;
        s.Driver.RefreshNow();
        s.Driver.RefreshNow();
        Assert.That(s.Host.CurrentDecision, Is.SameAs(expected));
        Assert.That(s.Driver.CurrentDecision, Is.Null);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(s.Host.FrameTickCount, Is.EqualTo(ticks));
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(dispatches));
    }

    [Test]
    public void EnergyChanges_UseExactCardIdentityAcrossFrames()
    {
        using var s = new Scope();
        s.Start();
        var before = s.Driver.RefreshNow();
        var c = s.Host.OwnedSession.Session.Controller;
        var definition = ScriptableObject.CreateInstance<EnergyCardData>();
        try
        {
            var card = new CardInstance(int.MaxValue, c.PlayerOne.PlayerId, definition);
            c.ZoneManager.RegisterCard(card, CardZone.Energy);
            var placed = s.Driver.RefreshNow();
            Assert.That(placed.Generation, Is.SameAs(before.Generation));
            Assert.That(placed.Energy.Entered.Single().Identity.InstanceId, Is.EqualTo(card.InstanceId));
            Assert.That(placed.Energy.Left, Is.Empty);
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.Energy, CardZone.DiscardPile), Is.True);
            var spent = s.Driver.RefreshNow();
            Assert.That(spent.Energy.Left.Single().Identity, Is.EqualTo(placed.Energy.Entered.Single().Identity));
            Assert.That(spent.Energy.Entered, Is.Empty);
            Assert.That(s.Driver.RefreshNow().Energy.Left, Is.Empty);
        }
        finally { s.Host.TryStopMatch(); UnityEngine.Object.DestroyImmediate(definition); }
    }

    [Test]
    public void Stop_ClearsGenerationButRetainsRealResult()
    {
        using var s = new Scope();
        s.Start();
        var old = s.Driver.RefreshNow();
        Assert.That(s.Host.TryStopMatch(), Is.True, s.Host.LastError);
        Assert.That(s.Driver.CurrentFrame, Is.Null);
        Assert.That(s.Driver.RefreshNow(), Is.Null);
        Assert.That(s.Driver.IsGenerationCurrent(old.Generation), Is.False);
        Assert.That(s.Driver.Result, Is.SameAs(s.Host.LastResult));
        Assert.That(s.Driver.Result.MatchId, Is.EqualTo(old.Board.MatchId));
        Assert.That(s.Driver.Result.Status, Is.EqualTo(MatchStatus.Aborted));
    }

    [Test]
    public void NewMatch_DropsPriorFrameAndDoesNotReplayPriorEvents()
    {
        using var s = new Scope();
        s.Start();
        var old = s.Driver.RefreshNow();
        Assert.That(s.Host.TryStopMatch(), Is.True, s.Host.LastError);
        s.Start();
        var fresh = s.Driver.RefreshNow();
        Assert.That(fresh.Board.MatchId, Is.Not.EqualTo(old.Board.MatchId));
        Assert.That(fresh.Generation, Is.Not.SameAs(old.Generation));
        Assert.That(fresh.RequiresBoardResync, Is.True);
        Assert.That(fresh.Events.Signals, Is.Empty);
        Assert.That(s.Driver.IsGenerationCurrent(old.Generation), Is.False);
        Assert.That(s.Driver.Result, Is.Null);
    }

    [Test]
    public void FocusLoss_DropsFrameAndResumeReconcilesSameMatch()
    {
        using var s = new Scope();
        s.Start();
        var before = s.Driver.RefreshNow();
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.Driver.CurrentFrame, Is.Null);
        Assert.That(s.Driver.RefreshNow(), Is.Null);
        Assert.That(s.Driver.IsGenerationCurrent(before.Generation), Is.False);
        Assert.That(s.Host.HasSession, Is.True);
        s.Driver.SetPresentationFocus(true);
        var after = s.Driver.RefreshNow();
        Assert.That(after.Board.MatchId, Is.EqualTo(before.Board.MatchId));
        Assert.That(after.Generation, Is.Not.SameAs(before.Generation));
        Assert.That(after.RequiresBoardResync, Is.True);
    }

    [Test]
    public void LegacyPresenter_RejectsInputOwnershipButAllowsPassiveBoard()
    {
        using var s = new Scope();
        var legacy = s.Host.gameObject.AddComponent<ReleaseMatchView>();
        Assert.That(legacy.isActiveAndEnabled, Is.True);
        Assert.That(s.Driver.TryClaimInput(), Is.False);
        Assert.That(s.Driver.OwnsInput, Is.False);
        s.Start();
        Assert.That(s.Driver.RefreshNow(), Is.Not.Null);
        Assert.That(s.Driver.CurrentDecision, Is.Null);
    }

    [Test]
    public void LegacyPresenterActivation_RevokesClaim()
    {
        using var s = new Scope();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        s.Host.gameObject.AddComponent<ReleaseMatchView>();
        Assert.That(s.Driver.OwnsInput, Is.False);
        s.Driver.RefreshNow();
        Assert.That(s.Driver.TryClaimInput(), Is.False);
        Assert.That(s.Driver.CurrentDecision, Is.Null);
    }

    [Test]
    public void ActiveDriver_RoutesAuthorizedDrawExactlyOnceAndPreservesBoard()
    {
        using var s = new Scope();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        s.StartQuiet();
        var binding = s.AwaitDecision();
        var baseline = s.Driver.CurrentFrame;
        Assert.That(s.Driver.RequiresReveal(binding), Is.True);
        Assert.That(s.Driver.RevealedDecision(binding), Is.Null);
        Assert.That(s.Driver.TryRevealPointer(binding, s.Mouse), Is.True);
        var action = s.Driver.RevealedDecision(binding).Actions.Single(a => a.Type == GameCommandType.BeginDraw);
        var count = s.Host.FrameInputDispatchCount;
        Assert.That(s.Driver.TrySelectPointerAction(binding, action.Index, s.Mouse), Is.True);
        Assert.That(s.Driver.TryQueuePointerConfirmation(binding, s.Mouse), Is.True);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
        s.Tick();
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count + 1));
        var frame = s.Driver.RefreshNow();
        Assert.That(frame.Board.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(frame.Generation, Is.SameAs(baseline.Generation));
        Assert.That(frame.Events.Signals.Any(e => e.PublicEventType == GameplayEventType.CardDrawn), Is.True);
        Assert.That(s.Driver.RevealedDecision(binding), Is.Null);
        Assert.That(s.Driver.TryQueuePointerConfirmation(binding, s.Mouse), Is.False);
        Assert.That(s.Driver.RefreshNow().Events.Signals, Is.Empty);
    }

    [Test]
    public void ReleaseInput_RevokesBindingWithoutStoppingMatch()
    {
        using var s = new Scope();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        s.StartQuiet();
        var binding = s.AwaitDecision();
        Assert.That(s.Driver.TryRevealPointer(binding, s.Mouse), Is.True);
        s.Driver.ReleaseInput();
        Assert.That(s.Driver.OwnsInput, Is.False);
        Assert.That(s.Driver.RevealedDecision(binding), Is.Null);
        Assert.That(s.Driver.TryQueuePointerConfirmation(binding, s.Mouse), Is.False);
        Assert.That(s.Host.HasSession, Is.True);
        Assert.That(s.Driver.RefreshNow(), Is.Not.Null);
    }

    [Test]
    public void FocusLoss_CancelsStagedInteractionAndRequiresNewPassControl()
    {
        using var s = new Scope();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        s.StartQuiet();
        var binding = s.AwaitDecision();
        Assert.That(s.Driver.TryRevealPointer(binding, s.Mouse), Is.True);
        var action = s.Driver.RevealedDecision(binding).Actions.Single(a => a.Type == GameCommandType.BeginDraw);
        Assert.That(s.Driver.TrySelectPointerAction(binding, action.Index, s.Mouse), Is.True);
        Assert.That(s.Driver.TryQueuePointerConfirmation(binding, s.Mouse), Is.True);
        var dispatches = s.Host.FrameInputDispatchCount;
        // Mirror both Unity focus handlers.
        s.Host.SetInputFocus(false);
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.Driver.TryQueuePointerConfirmation(binding, s.Mouse), Is.False);
        Assert.That(s.Driver.CurrentDecision, Is.Null);
        s.Host.SetInputFocus(true);
        s.Driver.SetPresentationFocus(true);
        var next = s.AwaitDecision();
        Assert.That(next, Is.Not.SameAs(binding));
        Assert.That(s.Driver.RequiresReveal(next), Is.True);
        Assert.That(s.Driver.IsSelectionReady(next), Is.False);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(dispatches));
    }

    [Test]
    public void FrontEndAndBinder_UseSameHostAndRequireExplicitLaunch()
    {
        using var s = new Scope();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        Assert.That(s.Driver.TryCreateFrontEnd(s.Content), Is.True);
        var generation = s.Driver.FrontEndGeneration;
        Assert.That(s.Driver.TryOpenSetup(generation, s.Driver.CurrentFrontEndState), Is.True);
        var setup = s.Driver.CurrentFrontEndState;
        var token = s.Driver.BindBinder(generation, setup);
        Assert.That(token, Is.Not.Null);
        string fighter = s.Driver.Fighters.First(f => f.FighterId != setup.Setup.PlayerOneFighterId &&
            f.FighterId != setup.Setup.PlayerTwoFighterId).FighterId;
        // Generic setup cannot silently change the fighter selection.
        Assert.That(s.Driver.TryConfigureSetup(generation, setup,
            setup.Setup.With(playerOneFighterId: fighter)), Is.False);
        Assert.That(s.Driver.TryChooseFighter(token, 0, fighter), Is.True);
        Assert.That(s.Driver.CurrentFrontEndState.Setup.PlayerOneFighterId, Is.EqualTo(fighter));
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Driver.TryChooseFighter(token, 1, fighter), Is.False);
        Assert.That(s.Driver.TryLaunch(generation, s.Driver.CurrentFrontEndState), Is.True);
        Assert.That(s.Host.HasSession, Is.True);
        Assert.That(s.Driver.CurrentFrontEndState.MatchId, Is.EqualTo(s.Host.MatchId));
        Assert.That(s.Driver.RefreshNow().Board.PlayerOne.PublicState.FighterId, Is.EqualTo(fighter));
        Assert.That(s.Driver.TryChooseFighter(token, 0, fighter), Is.False);
    }

    [Test]
    public void FrontEndFocusLoss_RevokesBinderAndNavigationGenerations()
    {
        using var s = new Scope();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        Assert.That(s.Driver.TryCreateFrontEnd(s.Content), Is.True);
        var oldGeneration = s.Driver.FrontEndGeneration;
        Assert.That(s.Driver.TryOpenSetup(oldGeneration, s.Driver.CurrentFrontEndState), Is.True);
        var setup = s.Driver.CurrentFrontEndState;
        var oldBinder = s.Driver.BindBinder(oldGeneration, setup);
        s.Driver.SetPresentationFocus(false);
        s.Driver.SetPresentationFocus(true);
        Assert.That(s.Driver.FrontEndGeneration, Is.Not.SameAs(oldGeneration));
        Assert.That(s.Driver.TryChooseFighter(oldBinder, 0, s.Driver.Fighters[0].FighterId), Is.False);
        Assert.That(s.Driver.TryLaunch(oldGeneration, setup), Is.False);
        Assert.That(s.Driver.BindBinder(s.Driver.FrontEndGeneration, setup), Is.Not.Null);
        Assert.That(s.Host.HasSession, Is.False);
    }

    private static void PressStart(Gamepad pad)
    {
        InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.Start));
        InputSystem.Update();
    }

    [Test]
    public void OwnedPairing_PollsDistinctGamepadsWithoutDispatchingGameplay()
    {
        using var s = new Scope();
        var one = InputSystem.AddDevice<Gamepad>();
        var two = InputSystem.AddDevice<Gamepad>();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        s.StartTwoGamepads();
        Assert.That(s.Driver.NextGamepadPairingSeat, Is.EqualTo(1));
        Assert.That(s.Driver.NeedsKeyboardMousePairing, Is.False);
        PressStart(one);
        s.Driver.PollPhysicalPairing();
        Assert.That(s.Driver.NextGamepadPairingSeat, Is.EqualTo(2));
        Assert.That(s.Driver.HasPhysicalInput, Is.False);
        InputSystem.QueueStateEvent(one, new GamepadState());
        InputSystem.Update();
        PressStart(two);
        s.Driver.PollPhysicalPairing();
        Assert.That(s.Driver.HasPhysicalInput, Is.True);
        Assert.That(s.Host.HasPhysicalInput, Is.True);
        Assert.That(s.Driver.NextGamepadPairingSeat, Is.Null);
        Assert.That(s.Host.FrameInputDispatchCount, Is.Zero);
        Assert.That(s.Host.FrameTickCount, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void UnownedPairing_DoesNotConsumeHostJoinEdge(bool legacy)
    {
        using var s = new Scope();
        var pad = InputSystem.AddDevice<Gamepad>();
        if (legacy)
        {
            Assert.That(s.Driver.TryClaimInput(), Is.True);
            s.Host.gameObject.AddComponent<ReleaseMatchView>();
        }
        s.StartTwoGamepads();
        PressStart(pad);
        s.Driver.PollPhysicalPairing();
        Assert.That(s.Host.NextGamepadPairingSeat, Is.EqualTo(1));
        Assert.That(s.Driver.NextGamepadPairingSeat, Is.Null);
        Assert.That(s.Driver.HasPhysicalInput, Is.False);
        Assert.That(s.Host.HasPhysicalInput, Is.False);
    }

    [Test]
    public void UnfocusedPairing_DoesNotStageDevice()
    {
        using var s = new Scope();
        var pad = InputSystem.AddDevice<Gamepad>();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        s.StartTwoGamepads();
        s.Driver.SetPresentationFocus(false);
        PressStart(pad);
        s.Driver.PollPhysicalPairing();
        Assert.That(s.Host.NextGamepadPairingSeat, Is.EqualTo(1));
        Assert.That(s.Driver.NextGamepadPairingSeat, Is.Null);
        Assert.That(s.Host.HasPhysicalInput, Is.False);
    }

    [Test]
    public void OwnedKeyboardPairing_ExposesHostPairingRequirement()
    {
        using var s = new Scope();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
            MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, 123,
            "fighter_abraxas", "fighter_bones");
        Assert.That(s.Host.TryStartMatch(s.Content, options), Is.True, s.Host.LastError);
        Assert.That(s.Driver.NeedsKeyboardMousePairing, Is.True);
        InputSystem.QueueStateEvent(s.Keyboard, new KeyboardState(Key.Enter));
        InputSystem.Update();
        s.Driver.PollPhysicalPairing();
        Assert.That(s.Driver.HasPhysicalInput, Is.True);
        Assert.That(s.Driver.NeedsKeyboardMousePairing, Is.False);
        Assert.That(s.Host.FrameInputDispatchCount, Is.Zero);
    }


    [Test]
    public void ReactionTiming_HiddenOpeningUsesHostCaptureWithoutRevealingCards()
    {
        using var s = new Scope();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        PresentationDecisionBinding binding = null;
        for (int seed = 0; seed < 128; seed++)
        {
            var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, seed,
                "fighter_abraxas", "fighter_bones");
            Assert.That(s.Host.TryStartMatch(s.Content, options), Is.True, s.Host.LastError);
            Assert.That(s.Host.TryBindPhysicalInput(s.Keyboard, s.Mouse, null, null), Is.True, s.Host.LastError);
            var candidate = s.AwaitDecision();
            if (!s.Host.CurrentDecision.PrivateCardsVisible && s.Host.CurrentDecision.ReactionState.HasValue)
            {
                binding = candidate;
                break;
            }
            Assert.That(s.Host.TryStopMatch(), Is.True, s.Host.LastError);
        }
        Assert.That(binding, Is.Not.Null, "No naturally scheduled opening reaction found.");
        Assert.That(s.Driver.RevealedDecision(binding), Is.Null);
        var view = s.Host.CurrentDecision;
        var timing = s.Driver.GetReactionTiming(binding);
        Assert.That(timing, Is.Not.Null);
        Assert.That(timing.State, Is.EqualTo(view.ReactionState.Value));
        Assert.That(timing.RemainingClaimSecondsAtCapture, Is.EqualTo(view.RemainingClaimSecondsAtCapture));
        Assert.That(timing.CapturedAtSeconds, Is.EqualTo(view.CapturedAtSeconds));
        Assert.That(s.Host.CurrentDecision, Is.SameAs(view));
        Assert.That(s.Host.FrameInputDispatchCount, Is.Zero);
        s.Driver.ReleaseInput();
        Assert.That(s.Driver.GetReactionTiming(binding), Is.Null);
    }

    [Test]
    public void ReactionTiming_OrdinaryDrawDoesNotInventTimer()
    {
        using var s = new Scope();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        s.StartQuiet();
        var binding = s.AwaitDecision();
        Assert.That(s.Driver.GetReactionTiming(binding), Is.Null);
        Assert.That(s.Driver.TryRevealPointer(binding, s.Mouse), Is.True);
        Assert.That(s.Driver.GetReactionTiming(binding), Is.Null);
        Assert.That(s.Driver.GetReactionTiming(null), Is.Null);
    }

}
