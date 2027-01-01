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

public sealed class PresentationInteractionTests
{
    private const string ContentPath = "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset";

    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture fixture = new InputTestFixture();
        private GameObject root;
        internal ReleaseMatchSceneHost Host { get; }
        internal ReleaseMatchContent Content { get; }
        internal Keyboard Keyboard { get; }
        internal Mouse Mouse { get; }
        internal Gamepad PadOne { get; }
        internal Gamepad PadTwo { get; }
        internal double Now { get; private set; } = 100d;

        internal Scope()
        {
            fixture.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                PadOne = InputSystem.AddDevice<Gamepad>();
                PadTwo = InputSystem.AddDevice<Gamepad>();
                Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(ContentPath);
                Assert.That(Content, Is.Not.Null);
                root = new GameObject("Presentation interaction test");
                Host = root.AddComponent<ReleaseMatchSceneHost>();
                Host.SetPointerUiEnabled(true);
            }
            catch { Dispose(); throw; }
        }

        internal void StartQuiet(bool gamepad = false, bool pve = false)
        {
            // Same naturally quiet opening strategy used by the Phase 12 bridge tests.
            for (int seed = 0; seed < 128; seed++)
            {
                var mode = pve ? MatchMode.PlayerVsAI : MatchMode.LocalPlayerVsPlayer;
                var scheme = pve ? MatchInputScheme.KeyboardMouse :
                    gamepad ? MatchInputScheme.TwoGamepads : MatchInputScheme.SharedKeyboardMouse;
                var options = new ReleaseSceneLaunchOptions(mode, scheme,
                    pve ? AIDifficulty.Easy : AIDifficulty.None, seed,
                    "fighter_abraxas", "fighter_bones", 0, 12, 34);
                Assert.That(Host.TryStartMatch(Content, options), Is.True, Host.LastError);
                var c = Host.OwnedSession.Session.Controller;
                var hand = c.ActivePlayer.GetCardsInZone(CardZone.Hand);
                if ((!pve || ReferenceEquals(c.ActivePlayer, c.PlayerOne)) &&
                    !hand.Any(card => card.CardType == CardType.Special) &&
                    hand.Any(card => card.CardType == CardType.Energy)) break;
                Assert.That(Host.TryStopMatch(), Is.True, Host.LastError);
            }
            Assert.That(Host.HasSession, Is.True);
            Assert.That(Host.TryBindPhysicalInput(gamepad ? null : Keyboard,
                gamepad ? null : Mouse, gamepad ? PadOne : null, gamepad ? PadTwo : null),
                Is.True, Host.LastError);
        }

        internal void Frame()
        {
            Assert.That(Host.AdvanceFrame(Now), Is.True, Host.LastError);
            Now += 0.03125d;
        }

        internal PresentationDecisionBinding Await(PresentationMatchInteraction interaction)
        {
            for (int i = 0; i < 32 && Host.CurrentDecision == null; i++) Frame();
            Assert.That(Host.CurrentDecision, Is.Not.Null);
            var result = interaction.Synchronize();
            Assert.That(result, Is.Not.Null);
            return result;
        }

        internal void KeyEdge(Key key)
        {
            InputSystem.QueueStateEvent(Keyboard, new KeyboardState(key));
            InputSystem.Update();
        }

        internal void PadEdge(Gamepad pad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
            InputSystem.Update();
        }

        internal void ReleasePad(Gamepad pad)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState());
            InputSystem.Update();
        }

        public void Dispose()
        {
            if (root != null)
            {
                Host?.TryStopMatch();
                UnityEngine.Object.DestroyImmediate(root);
            }
            fixture.TearDown();
        }
    }

    private static int DrawIndex(ReleaseSceneDecisionView view)
        => view.Actions.Single(a => a.Type == GameCommandType.BeginDraw).Index;

    [Test]
    public void NoSession_HasNoInteractionBinding()
    {
        using var s = new Scope();
        var interaction = new PresentationMatchInteraction(s.Host);
        Assert.That(interaction.Synchronize(), Is.Null);
        Assert.That(interaction.IsHandRevealed(null), Is.False);
        Assert.That(interaction.TryQueuePointerConfirmation(null, s.Mouse), Is.False);
    }

    [Test]
    public void LocalConcealment_RequiresAuthorizedRevealBeforeSelection()
    {
        using var s = new Scope();
        s.StartQuiet();
        var interaction = new PresentationMatchInteraction(s.Host);
        var binding = s.Await(interaction);
        Assert.That(interaction.RequiresReveal(binding), Is.True);
        Assert.That(interaction.GetRevealedDecision(binding), Is.Null);
        Assert.That(interaction.TrySelectPointerAction(binding, DrawIndex(s.Host.CurrentDecision), s.Mouse), Is.False);
        Assert.That(interaction.TryRevealPointer(binding, s.Mouse), Is.True);
        Assert.That(interaction.GetRevealedDecision(binding), Is.SameAs(s.Host.CurrentDecision));
        Assert.That(interaction.TryRevealPointer(binding, s.Mouse), Is.False);
    }

    [Test]
    public void PvE_DoesNotRequireLocalPassControl()
    {
        using var s = new Scope();
        s.StartQuiet(pve: true);
        var interaction = new PresentationMatchInteraction(s.Host);
        var binding = s.Await(interaction);
        Assert.That(interaction.RequiresReveal(binding), Is.False);
        Assert.That(interaction.IsHandRevealed(binding), Is.True);
    }

    [Test]
    public void PointerSelection_DoesNotExecuteUntilHostDispatch()
    {
        using var s = new Scope();
        s.StartQuiet();
        var interaction = new PresentationMatchInteraction(s.Host);
        var binding = s.Await(interaction);
        Assert.That(interaction.TryRevealPointer(binding, s.Mouse), Is.True);
        var count = s.Host.FrameInputDispatchCount;
        int index = DrawIndex(s.Host.CurrentDecision);
        Assert.That(interaction.TrySelectPointerAction(binding, index, s.Mouse), Is.True);
        Assert.That(interaction.SelectedActionIndex(binding), Is.EqualTo(index));
        Assert.That(interaction.IsSelectionReady(binding), Is.True);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
        Assert.That(interaction.TryQueuePointerConfirmation(binding, s.Mouse), Is.True);
        Assert.That(interaction.TryQueuePointerConfirmation(binding, s.Mouse), Is.False);
        Assert.That(interaction.TrySelectPointerAction(binding, index, s.Mouse), Is.False);
        Assert.That(interaction.TryClearPointerSelection(binding, s.Mouse), Is.False);
        Assert.That(s.Host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
        s.Frame();
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count + 1));
        Assert.That(s.Host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(interaction.IsCurrent(binding), Is.False);
        Assert.That(interaction.GetRevealedDecision(binding), Is.Null);
    }

    [Test]
    public void InvalidAction_ClearsPreviousStaging()
    {
        using var s = new Scope();
        s.StartQuiet();
        var interaction = new PresentationMatchInteraction(s.Host);
        var binding = s.Await(interaction);
        Assert.That(interaction.TryRevealPointer(binding, s.Mouse), Is.True);
        Assert.That(interaction.TrySelectPointerAction(binding, DrawIndex(s.Host.CurrentDecision), s.Mouse), Is.True);
        Assert.That(interaction.TrySelectPointerAction(binding, -1, s.Mouse), Is.False);
        Assert.That(interaction.IsSelectionReady(binding), Is.False);
        Assert.That(interaction.SelectedActionIndex(binding), Is.Null);
        Assert.That(interaction.TryQueuePointerConfirmation(binding, s.Mouse), Is.False);
    }

    [Test]
    public void UnofferedReactionAndCleanup_DoNotStageOrDispatch()
    {
        using var s = new Scope();
        s.StartQuiet();
        var interaction = new PresentationMatchInteraction(s.Host);
        var binding = s.Await(interaction);
        Assert.That(interaction.TryRevealPointer(binding, s.Mouse), Is.True);
        Assert.That(interaction.ReactionControls(binding), Is.Empty);
        Assert.That(interaction.TryQueuePointerReaction(binding, GameCommandType.ClaimReaction, s.Mouse), Is.False);
        Assert.That(interaction.TrySetPointerCleanup(binding, Array.Empty<PresentationCardIdentity>(), s.Mouse), Is.False);
        Assert.That(interaction.IsSelectionReady(binding), Is.False);
        Assert.That(s.Host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
    }

    [Test]
    public void ForeignMouse_CannotRevealOrSelect()
    {
        using var s = new Scope();
        s.StartQuiet();
        var other = InputSystem.AddDevice<Mouse>();
        var interaction = new PresentationMatchInteraction(s.Host);
        var binding = s.Await(interaction);
        Assert.That(interaction.TryRevealPointer(binding, other), Is.False);
        Assert.That(interaction.TryRevealPointer(binding, s.Mouse), Is.True);
        Assert.That(interaction.TrySelectPointerAction(binding, DrawIndex(s.Host.CurrentDecision), other), Is.False);
    }

    [Test]
    public void MatchScopedCardSelection_RejectsForeignIdentityAndStagesLegalEnergy()
    {
        using var s = new Scope();
        s.StartQuiet();
        var interaction = new PresentationMatchInteraction(s.Host);
        var first = s.Await(interaction);
        Assert.That(interaction.TryRevealPointer(first, s.Mouse), Is.True);
        Assert.That(interaction.TrySelectPointerAction(first, DrawIndex(s.Host.CurrentDecision), s.Mouse), Is.True);
        Assert.That(interaction.TryQueuePointerConfirmation(first, s.Mouse), Is.True);
        s.Frame();
        interaction.Synchronize(); // normal no-decision gap must not revoke same-owner acknowledgement
        var second = s.Await(interaction);
        Assert.That(interaction.IsHandRevealed(second), Is.True);
        var action = s.Host.CurrentDecision.Actions.First(a => a.Type == GameCommandType.PlaceEnergy);
        int id = action.CardInstanceId.Value;
        Assert.That(interaction.TrySelectPointerCard(second, new PresentationCardIdentity(Guid.NewGuid(), id),
            GameCommandType.PlaceEnergy, s.Mouse), Is.False);
        var identity = new PresentationCardIdentity(second.Lifetime.MatchId.Value, id);
        Assert.That(interaction.TrySelectPointerCard(second, identity, GameCommandType.PlaceEnergy, s.Mouse), Is.True);
        Assert.That(interaction.SelectedActionIndex(second), Is.EqualTo(action.Index));
        Assert.That(interaction.TrySelectPointerAction(first, action.Index, s.Mouse), Is.False);
        Assert.That(interaction.IsSelectionReady(second), Is.True);
        Assert.That(s.Host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
    }

    [Test]
    public void Invalidate_RevokesStaleBindingAndRequiresNewReveal()
    {
        using var s = new Scope();
        s.StartQuiet();
        var interaction = new PresentationMatchInteraction(s.Host);
        var first = s.Await(interaction);
        Assert.That(interaction.TryRevealPointer(first, s.Mouse), Is.True);
        interaction.Invalidate();
        var second = s.Await(interaction);
        Assert.That(second, Is.Not.SameAs(first));
        Assert.That(interaction.IsCurrent(first), Is.False);
        Assert.That(interaction.RequiresReveal(second), Is.True);
        Assert.That(interaction.TryRevealPointer(first, s.Mouse), Is.False);
    }

    [Test]
    public void FocusLoss_RevokesOldBinding()
    {
        using var s = new Scope();
        s.StartQuiet();
        var interaction = new PresentationMatchInteraction(s.Host);
        var first = s.Await(interaction);
        Assert.That(interaction.TryRevealPointer(first, s.Mouse), Is.True);
        s.Host.SetInputFocus(false);
        Assert.That(interaction.IsCurrent(first), Is.False);
        interaction.Invalidate();
        s.Host.SetInputFocus(true);
        var second = s.Await(interaction);
        Assert.That(second, Is.Not.SameAs(first));
        Assert.That(interaction.RequiresReveal(second), Is.True);
    }

    [Test]
    public void GamepadNavigation_UsesEnrolledOwnerAndPhysicalConfirm()
    {
        using var s = new Scope();
        s.StartQuiet(gamepad: true);
        var interaction = new PresentationMatchInteraction(s.Host);
        var binding = s.Await(interaction);
        bool first = binding.PlayerId == s.Host.PlayerOnePublic.PlayerId;
        var correct = first ? s.PadOne : s.PadTwo;
        var wrong = first ? s.PadTwo : s.PadOne;
        s.PadEdge(wrong, GamepadButton.DpadRight);
        Assert.That(interaction.PollNavigation(binding), Is.EqualTo(ReleaseSceneNavigation.None));
        Assert.That(interaction.RequiresReveal(binding), Is.True);
        s.ReleasePad(wrong);
        s.PadEdge(correct, GamepadButton.DpadRight);
        Assert.That(interaction.PollNavigation(binding), Is.EqualTo(ReleaseSceneNavigation.Toggle));
        Assert.That(interaction.IsHandRevealed(binding), Is.True);
        s.ReleasePad(correct);
        s.PadEdge(correct, GamepadButton.DpadDown);
        Assert.That(interaction.PollNavigation(binding), Is.EqualTo(ReleaseSceneNavigation.Next));
        Assert.That(interaction.IsSelectionReady(binding), Is.True);
        s.ReleasePad(correct);
        var count = s.Host.FrameInputDispatchCount;
        s.PadEdge(correct, GamepadButton.South);
        s.Frame();
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count + 1));
    }

    [Test]
    public void KeyboardNavigation_RevealsAndStagesWithoutDispatch()
    {
        using var s = new Scope();
        s.StartQuiet();
        var interaction = new PresentationMatchInteraction(s.Host);
        var binding = s.Await(interaction);
        s.KeyEdge(Key.RightArrow);
        Assert.That(interaction.PollNavigation(binding), Is.EqualTo(ReleaseSceneNavigation.Toggle));
        Assert.That(interaction.IsHandRevealed(binding), Is.True);
        s.KeyEdge(Key.DownArrow);
        Assert.That(interaction.PollNavigation(binding), Is.EqualTo(ReleaseSceneNavigation.Next));
        Assert.That(interaction.IsSelectionReady(binding), Is.True);
        Assert.That(s.Host.Phase, Is.EqualTo(MatchPhase.BeginDraw));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void BinderChoice_UpdatesOnlyRequestedSeatAndDoesNotLaunch(int seat)
    {
        using var s = new Scope();
        var flow = new ReleaseFrontEndFlow(s.Content, s.Host);
        Assert.That(flow.TryOpenSetup(flow.Current), Is.True);
        var previous = flow.Current.Setup;
        var binder = new PresentationFighterBinderInteraction(flow);
        var token = binder.Bind(flow.Current);
        string fighter = flow.Fighters.First(f => f.FighterId != previous.PlayerOneFighterId &&
            f.FighterId != previous.PlayerTwoFighterId).FighterId;
        Assert.That(binder.TryChoose(token, seat, fighter), Is.True);
        Assert.That(flow.Current.Setup.PlayerOneFighterId,
            Is.EqualTo(seat == 0 ? fighter : previous.PlayerOneFighterId));
        Assert.That(flow.Current.Setup.PlayerTwoFighterId,
            Is.EqualTo(seat == 1 ? fighter : previous.PlayerTwoFighterId));
        Assert.That(flow.Current.Setup.InputScheme, Is.EqualTo(previous.InputScheme));
        Assert.That(flow.Current.Setup.Seed, Is.EqualTo(previous.Seed));
        Assert.That(flow.Current.Setup.Difficulty, Is.EqualTo(previous.Difficulty));
        Assert.That(flow.Current.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(binder.IsCurrent(token), Is.False);
    }

    [Test]
    public void BinderRebind_RejectsPriorPageToken()
    {
        using var s = new Scope();
        var flow = new ReleaseFrontEndFlow(s.Content, s.Host);
        Assert.That(flow.TryOpenSetup(flow.Current), Is.True);
        var binder = new PresentationFighterBinderInteraction(flow);
        var a = binder.Bind(flow.Current);
        var b = binder.Bind(flow.Current);
        Assert.That(binder.TryChoose(a, 0, flow.Fighters[0].FighterId), Is.False);
        Assert.That(binder.IsCurrent(b), Is.True);
        Assert.That(binder.TryChoose(b, -1, flow.Fighters[0].FighterId), Is.False);
        Assert.That(binder.TryChoose(b, 0, "missing_fighter"), Is.False);
        Assert.That(binder.IsCurrent(b), Is.True);
    }

    [Test]
    public void BinderRejectsStaleFrontEndStateAndHome()
    {
        using var s = new Scope();
        var flow = new ReleaseFrontEndFlow(s.Content, s.Host);
        var binder = new PresentationFighterBinderInteraction(flow);
        Assert.That(binder.Bind(flow.Current), Is.Null);
        Assert.That(flow.TryOpenSetup(flow.Current), Is.True);
        var old = flow.Current;
        var token = binder.Bind(old);
        Assert.That(flow.TryConfigure(old, old.Setup.With(seed: 91)), Is.True);
        Assert.That(binder.TryChoose(token, 0, flow.Fighters[0].FighterId), Is.False);
        Assert.That(binder.Bind(old), Is.Null);
        Assert.That(s.Host.HasSession, Is.False);
    }
}
