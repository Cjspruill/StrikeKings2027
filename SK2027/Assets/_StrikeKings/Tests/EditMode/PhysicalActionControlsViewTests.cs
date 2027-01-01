#if UNITY_EDITOR
using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class PhysicalActionControlsViewTests
{
    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture input = new InputTestFixture();
        private GameObject root;
        public ReleaseMatchSceneHost Host { get; private set; }
        public PresentationLifecycleDriver Driver { get; private set; }
        public TabletopLayout Layout { get; private set; }
        public PhysicalCardView Template { get; private set; }
        public PhysicalEnergyBoardView View { get; private set; }
        public PhysicalHandInteractionView Interaction { get; private set; }
        public PhysicalCombatActionView Combat { get; private set; }
        public PhysicalActionControlsView Controls { get; private set; }
        private EnergyCardData energy;
        public ReleaseMatchContent Content { get; private set; }
        public Keyboard Keyboard { get; private set; }
        public Mouse Mouse { get; private set; }
        private double now = 100d;

        public Scope(bool claim = true, bool optIn = true)
        {
            input.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Assert.That(Content, Is.Not.Null);
                root = new GameObject("Private hand host");
                Host = root.AddComponent<ReleaseMatchSceneHost>();
                Driver = root.AddComponent<PresentationLifecycleDriver>();
                Layout = TabletopPreviewMenu.CreateHierarchy();
                Template = PhysicalCardPreviewMenu.CreateHierarchy();
                View = Layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
                Assert.That(View.TryConfigure(Driver, Layout, Template), Is.True);
                View.SetRenderPublicZones(true);
                View.SetRenderAuthorizedPrivateHand(optIn);
                Interaction = Layout.gameObject.AddComponent<PhysicalHandInteractionView>();
                Combat = Layout.gameObject.AddComponent<PhysicalCombatActionView>();
                Controls = Layout.gameObject.AddComponent<PhysicalActionControlsView>();
                Controls.SetRenderScreenControls(false);
                energy = ScriptableObject.CreateInstance<EnergyCardData>();
                if (claim) Assert.That(Driver.TryClaimInput(), Is.True);
            }
            catch { Dispose(); throw; }
        }

        public void StartQuiet()
        {
            // Same naturally quiet opening strategy as the verified Phase 12/13.2 fixtures.
            for (int seed = 0; seed < 128; seed++)
            {
                var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                    MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, seed,
                    "fighter_abraxas", "fighter_bones", 0, 12, 34);
                Assert.That(Host.TryStartMatch(Content, options), Is.True, Host.LastError);
                var controller = Host.OwnedSession.Session.Controller;
                var hand = controller.ActivePlayer.GetCardsInZone(CardZone.Hand);
                if (!hand.Any(c => c.CardType == CardType.Special) &&
                    hand.Any(c => c.CardType == CardType.Energy) &&
                    hand.Any(c => c.CardType == CardType.Attack)) break;
                Assert.That(Host.TryStopMatch(), Is.True, Host.LastError);
            }
            Assert.That(Host.HasSession, Is.True);
            Assert.That(Host.TryBindPhysicalInput(Keyboard, Mouse, null, null), Is.True, Host.LastError);
        }

        public PresentationDecisionBinding StartConcealedReaction()
        {
            for (int seed = 0; seed < 128; seed++)
            {
                var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                    MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, seed,
                    "fighter_abraxas", "fighter_bones", 0, 12, 34);
                Assert.That(Host.TryStartMatch(Content, options), Is.True, Host.LastError);
                Assert.That(Host.TryBindPhysicalInput(Keyboard, Mouse, null, null), Is.True, Host.LastError);
                var binding = Await();
                if (Driver.RevealedDecision(binding) == null && Driver.ReactionControls(binding).Count > 0)
                    return binding;
                Assert.That(Host.TryStopMatch(), Is.True, Host.LastError);
                CaptureAfterStop();
            }
            Assert.Fail("No concealed opening reaction was offered.");
            return null;
        }

        private void CaptureAfterStop()
        {
            Driver.RefreshNow();
            View.ReconcileNow();
        }

        public PhysicalActionControl Button(PhysicalActionControlKind kind, int? index = null)
        {
            Assert.That(Controls.RefreshNow(), Is.True);
            return Controls.Controls.Single(c => c.Kind == kind && (!index.HasValue || c.ActionIndex == index));
        }

        public bool Click(PhysicalActionControlKind kind, int? index = null)
            => Controls.TryInvoke(Button(kind, index), Mouse);

        public void Tick()
        {
            Assert.That(Host.AdvanceFrame(now), Is.True, Host.LastError);
            now += 0.03125d;
        }

        public void Capture()
        {
            Assert.That(Driver.RefreshNow(), Is.Not.Null);
            Assert.That(View.ReconcileNow(), Is.True);
        }

        public PresentationDecisionBinding Await()
        {
            for (int i = 0; i < 32 && Host.CurrentDecision == null; i++) Tick();
            Assert.That(Host.CurrentDecision, Is.Not.Null);
            Capture();
            return Driver.CurrentDecision;
        }

        public TabletopAnchorRole Role(PresentationDecisionBinding binding) =>
            Driver.CurrentFrame.Board.PlayerOne.PlayerId == binding.PlayerId
                ? TabletopAnchorRole.SeatOneHand : TabletopAnchorRole.SeatTwoHand;

        public TabletopCameraPose WrongPose(PresentationDecisionBinding binding) =>
            Role(binding) == TabletopAnchorRole.SeatOneHand ? TabletopCameraPose.SeatTwo : TabletopCameraPose.SeatOne;

        public PresentationDecisionBinding Reveal()
        {
            var binding = Await();
            Assert.That(binding, Is.Not.Null);
            if (Driver.RequiresReveal(binding))
                Assert.That(Driver.TryRevealPointer(binding, Mouse), Is.True);
            Assert.That(View.TryPrepareAuthorizedHandCamera(binding), Is.True);
            Assert.That(View.ReconcileNow(), Is.True);
            Assert.That(View.PrivateHandCurrent, Is.True);
            Assert.That(Interaction.RefreshNow(), Is.True);
            return binding;
        }

        public PhysicalHandCardInteraction Energy()
        {
            var first = Reveal();
            var draw = Driver.RevealedDecision(first).Actions.Single(a => a.Type == GameCommandType.BeginDraw);
            Assert.That(Driver.TrySelectPointerAction(first, draw.Index, Mouse), Is.True);
            Assert.That(Driver.TryQueuePointerConfirmation(first, Mouse), Is.True);
            Tick();
            Capture(); // normal no-decision gap
            var second = Reveal();
            Assert.That(Host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
            var action = Driver.RevealedDecision(second).Actions.First(a => a.Type == GameCommandType.PlaceEnergy);
            var id = new PresentationCardIdentity(second.Lifetime.MatchId.Value, action.CardInstanceId.Value);
            Assert.That(Interaction.TryGetCardInteraction(id, out var token), Is.True);
            return token;
        }

        public PresentationDecisionBinding Attack()
        {
            // Fixture-only resources. No production card composer can do this.
            // Use an actual owned energy-zone card, just as the board projection fixtures.
            var controller = Host.OwnedSession.Session.Controller;
            for (int i = 0; i < 5; i++)
                controller.ZoneManager.RegisterCard(new CardInstance(int.MaxValue - 100 + i,
                    controller.ActivePlayer.PlayerId, energy), CardZone.Energy);
            var first = Reveal();
            var draw = Driver.RevealedDecision(first).Actions.Single(a => a.Type == GameCommandType.BeginDraw);
            Assert.That(Driver.TrySelectPointerAction(first, draw.Index, Mouse), Is.True);
            Assert.That(Driver.TryQueuePointerConfirmation(first, Mouse), Is.True);
            Tick();
            Capture();
            var second = Reveal();
            Assert.That(Host.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
            var complete = Driver.RevealedDecision(second).Actions.Single(a =>
                a.Type.ToString().StartsWith("CompleteEnergy", StringComparison.Ordinal));
            Assert.That(Driver.TrySelectPointerAction(second, complete.Index, Mouse), Is.True);
            Assert.That(Driver.TryQueuePointerConfirmation(second, Mouse), Is.True);
            Tick();
            Capture();
            // If a readiness/claim decision intervenes, use only its offered
            // dedicated control; no reaction choices are invented.
            for (int i = 0; i < 12; i++)
            {
                var binding = Await();
                if (Driver.RequiresReveal(binding))
                    Assert.That(Driver.TryRevealPointer(binding, Mouse), Is.True);
                var controls = Driver.ReactionControls(binding);
                var readiness = controls.Contains(GameCommandType.ConfirmReactionReadiness);
                var decline = controls.Contains(GameCommandType.DeclineReaction);
                if (!readiness && !decline)
                {
                    binding = Reveal();
                    Assert.That(Combat.RefreshNow(), Is.True, "Expected actual host attack candidates");
                    return binding;
                }
                Assert.That(Driver.TryQueuePointerReaction(binding, readiness ?
                    GameCommandType.ConfirmReactionReadiness : GameCommandType.DeclineReaction, Mouse), Is.True);
                Tick();
                Capture();
            }
            Assert.Fail("Attack decision not reached.");
            return null;
        }

        public PhysicalHandCardInteraction Token(PresentationDecisionBinding binding, int instanceId)
        {
            Assert.That(Interaction.TryGetCardInteraction(new PresentationCardIdentity(
                binding.Lifetime.MatchId.Value, instanceId), out var token), Is.True);
            return token;
        }

        public ReleaseSceneActionView Compose(PresentationDecisionBinding decision)
        {
            var offer = Driver.RevealedDecision(decision).Actions
                .Where(a => a.Type == GameCommandType.DeclareAttackSequence)
                .OrderByDescending(a => a.AttackSelections.Count).First();
            foreach (var selection in offer.AttackSelections.Reverse())
                Assert.That(Interaction.TryClick(Token(decision, selection.CardInstanceId), Mouse), Is.True);
            Assert.That(Combat.SelectionChronology, Is.EqualTo(offer.AttackSelections.Reverse()
                .Select(s => s.CardInstanceId)));
            return Driver.RevealedDecision(decision).Actions.Single(a => a.Index == Combat.CanonicalActionIndex);
        }

        public PhysicalCardView Card(PhysicalHandCardInteraction token)
        {
            Assert.That(View.TryGetPrivateHandCard(token.Identity, out var card), Is.True);
            return card;
        }

        public PhysicalHandCardInteraction RefreshToken(PhysicalHandCardInteraction token)
        {
            Assert.That(Interaction.TryGetCardInteraction(token.Identity, out var updated), Is.True);
            return updated;
        }

        public PhysicalCardView FirstPrivate(PresentationDecisionBinding binding)
        {
            var decision = Driver.RevealedDecision(binding);
            Assert.That(decision, Is.Not.Null);
            var source = decision.OwnHand.First();
            var identity = new PresentationCardIdentity(Driver.CurrentFrame.Board.MatchId, source.InstanceId);
            Assert.That(View.TryGetPrivateHandCard(identity, out var card), Is.True);
            return card;
        }

        public void AssertBacks(TabletopAnchorRole role)
        {
            Assert.That(View.TryGetPublicZoneCount(role, out var count), Is.True);
            for (int i = 0; i < count; i++)
            {
                Assert.That(View.TryGetPublicZoneCard(role, i, out var card), Is.True);
                Assert.That(card.Face, Is.EqualTo(PhysicalCardFace.Concealed));
                Assert.That(card.RuntimeIdentity(card.CurrentBinding), Is.Null);
                Assert.That(card.DisplayName(card.CurrentBinding), Is.Null);
            }
        }

        public void Dispose()
        {
            try
            {
                if (Controls != null) Controls.SetPresentationEnabled(false);
                if (View != null) View.ClearOwnedViews();
                if (Host != null) Host.TryStopMatch();
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                if (Layout != null) UnityEngine.Object.DestroyImmediate(Layout.gameObject);
                if (Template != null) UnityEngine.Object.DestroyImmediate(Template.gameObject);
                if (energy != null) UnityEngine.Object.DestroyImmediate(energy);
            }
            finally { input.TearDown(); }
        }
    }




    [Test]
    public void PassivePreview_NoActionPanelOrControls()
    {
        using var s = new Scope(claim: false);
        s.StartQuiet();
        s.Await();
        s.Controls.SetRenderScreenControls(true);
        Assert.That(s.Controls.RefreshNow(), Is.False);
        Assert.That(s.Controls.Controls, Is.Empty);
        Assert.That(s.Controls.CurrentDecision, Is.Null);
        Assert.That(s.Controls.ScreenCanvas, Is.Null);
    }

    [Test]
    public void PassControl_OnlyRevealAndForeignMouseCannotReveal()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Await();
        var reveal = s.Button(PhysicalActionControlKind.Reveal);
        Assert.That(s.Controls.Controls.Count, Is.EqualTo(1));
        Assert.That(s.Controls.Heading, Is.EqualTo("Pass control"));
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        var other = InputSystem.AddDevice<Mouse>();
        Assert.That(s.Controls.TryInvoke(reveal, other), Is.False);
        Assert.That(s.Driver.RequiresReveal(decision), Is.True);
        var dispatches = s.Host.FrameInputDispatchCount;
        Assert.That(s.Controls.TryInvoke(reveal, s.Mouse), Is.True);
        Assert.That(s.View.PrivateHandCurrent, Is.True);
        Assert.That(s.Controls.TryInvoke(reveal, s.Mouse), Is.False);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(dispatches));
    }

    [Test]
    public void UnchangedCapturePreservesExactControlToken()
    {
        using var s = new Scope();
        s.StartQuiet();
        s.Reveal();
        var draw = s.Button(PhysicalActionControlKind.StageAction);
        s.Capture();
        Assert.That(s.Interaction.RefreshNow(), Is.True);
        s.Combat.RefreshNow();
        Assert.That(s.Controls.RefreshNow(), Is.True);
        Assert.That(s.Controls.Controls.Single(), Is.SameAs(draw));
    }

    [Test]
    public void DrawStageAndConfirmationAreSeparateAndQueuedOnlyOnce()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Reveal();
        var draw = s.Button(PhysicalActionControlKind.StageAction);
        var count = s.Host.FrameInputDispatchCount;
        Assert.That(s.Controls.TryInvoke(draw, s.Mouse), Is.True);
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.EqualTo(draw.ActionIndex));
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
        Assert.That(s.Controls.TryInvoke(draw, s.Mouse), Is.False);
        var confirm = s.Button(PhysicalActionControlKind.Confirm);
        Assert.That(s.Controls.TryInvoke(confirm, s.Mouse), Is.True);
        Assert.That(s.Controls.SubmissionQueued, Is.True);
        Assert.That(s.Controls.Controls, Is.Empty);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
        Assert.That(s.Controls.TryInvoke(confirm, s.Mouse), Is.False);
        s.Tick();
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count + 1));
    }

    [Test]
    public void EnergyStagingThroughPhysicalCardGetsConfirmAndCancel()
    {
        using var s = new Scope();
        s.StartQuiet();
        var token = s.Energy();
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.True);
        var confirm = s.Button(PhysicalActionControlKind.Confirm);
        Assert.That(s.Controls.TryInvoke(s.Button(PhysicalActionControlKind.Cancel), s.Mouse), Is.True);
        Assert.That(s.Driver.IsSelectionReady(token.Decision), Is.False);
        Assert.That(s.Controls.TryInvoke(confirm, s.Mouse), Is.False);
        Assert.That(s.Controls.Controls.Any(c => c.Kind == PhysicalActionControlKind.Confirm), Is.False);
    }

    [Test]
    public void CanonicalAttackHasOneConfirmAndNoVariants()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        Assert.That(s.Controls.RefreshNow(), Is.True);
        Assert.That(s.Controls.Controls.Any(c => c.Kind == PhysicalActionControlKind.StageAttackVariant), Is.False);
        var offer = s.Compose(decision);
        Assert.That(s.Controls.RefreshNow(), Is.True);
        Assert.That(s.Controls.Controls.Any(c => c.Kind == PhysicalActionControlKind.StageAttackVariant), Is.False);
        Assert.That(s.Controls.Controls.Count(c => c.Kind == PhysicalActionControlKind.Confirm), Is.EqualTo(1));
        Assert.That(s.Controls.Detail, Does.Contain("Tier"));
        Assert.That(s.Controls.Detail, Does.Contain("Running available: " + s.Combat.RunningEnergy));
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.Null);
        var confirm = s.Button(PhysicalActionControlKind.Confirm, offer.Index);
        Assert.That(confirm.Label, Is.EqualTo("Confirm Attack"));
        var count = s.Host.FrameInputDispatchCount;
        Assert.That(s.Controls.TryInvoke(confirm, s.Mouse), Is.True);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
        s.Tick();
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count + 1));
    }

    [Test]
    public void UndoRetiresPreviousConfirmAndCancelRestoresDraft()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        var offer = s.Compose(decision);
        var oldConfirm = s.Button(PhysicalActionControlKind.Confirm, offer.Index);
        int count = s.Combat.OrderedCardIds.Count;
        Assert.That(s.Click(PhysicalActionControlKind.Undo), Is.True);
        Assert.That(s.Combat.OrderedCardIds.Count, Is.EqualTo(count - 1));
        Assert.That(s.Controls.TryInvoke(oldConfirm, s.Mouse), Is.False);
        if (s.Combat.OrderedCardIds.Count > 0)
            Assert.That(s.Click(PhysicalActionControlKind.Cancel), Is.True);
        Assert.That(s.Combat.OrderedCardIds, Is.Empty);
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.Null);
    }

    [Test]
    public void RestoringIdenticalDraftDoesNotReviveOldConfirm()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        var offer = s.Compose(decision);
        var old = s.Button(PhysicalActionControlKind.Confirm, offer.Index);
        int last = s.Combat.SelectionChronology.Last();
        // Deliberately skip overlay refresh between edits.
        Assert.That(s.Combat.TryUndo(s.Combat.CurrentBinding, s.Mouse), Is.True);
        Assert.That(s.Interaction.TryClick(s.Token(decision, last), s.Mouse), Is.True);
        Assert.That(s.Combat.CanonicalActionIndex, Is.EqualTo(offer.Index));
        Assert.That(s.Controls.TryInvoke(old, s.Mouse), Is.False);
        Assert.That(s.Button(PhysicalActionControlKind.Confirm, offer.Index), Is.Not.SameAs(old));
        Assert.That(s.Driver.IsSubmissionQueued(decision), Is.False);
    }

    [Test]
    public void CompleteAttackPhaseRemainsSeparateFromConfirmAttack()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        var complete = s.Driver.RevealedDecision(decision).Actions.Single(a =>
            a.Type == GameCommandType.CompleteAttackPhase);
        s.Compose(decision);
        Assert.That(s.Controls.RefreshNow(), Is.True);
        Assert.That(s.Controls.Controls.Any(c => c.Kind == PhysicalActionControlKind.StageAction &&
            c.ActionIndex == complete.Index), Is.False);
        Assert.That(s.Click(PhysicalActionControlKind.Cancel), Is.True);
        Assert.That(s.Click(PhysicalActionControlKind.StageAction, complete.Index), Is.True);
        Assert.That(s.Combat.OrderedCardIds, Is.Empty);
        Assert.That(s.Combat.ReservedEnergy, Is.Zero);
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.EqualTo(complete.Index));
        Assert.That(s.Button(PhysicalActionControlKind.Confirm).Label, Is.EqualTo("Confirm"));
    }

    [Test]
    public void ExternalAttackSelectionDoesNotExposeGenericConfirm()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Attack();
        int index = s.Driver.RevealedDecision(decision).Actions.First(a =>
            a.Type == GameCommandType.DeclareAttackSequence).Index;
        Assert.That(s.Driver.TrySelectPointerAction(decision, index, s.Mouse), Is.True);
        Assert.That(s.Combat.RefreshNow(), Is.True);
        Assert.That(s.Controls.RefreshNow(), Is.True);
        Assert.That(s.Controls.Controls.Any(c => c.Kind == PhysicalActionControlKind.Confirm ||
            c.Kind == PhysicalActionControlKind.StageAttackVariant), Is.False);
        Assert.That(s.Click(PhysicalActionControlKind.Cancel), Is.True);
        Assert.That(s.Driver.SelectedActionIndex(decision), Is.Null);
    }

    [Test]
    public void CoverScrubsPrivateOverlayAndRetiresControlEvenIfRevealedAgain()
    {
        using var s = new Scope();
        s.StartQuiet();
        var token = s.Energy();
        s.Controls.SetRenderScreenControls(true);
        Assert.That(s.Controls.RefreshNow(), Is.True);
        var action = s.Controls.Controls.First(c => c.Kind == PhysicalActionControlKind.StageAction);
        var canvas = s.Controls.ScreenCanvas;
        Assert.That(canvas, Is.Not.Null);
        Assert.That(canvas.gameObject.activeSelf, Is.True);
        Assert.That(canvas.GetComponentsInChildren<Text>(true).Any(t => t.text == action.Label), Is.True);
        s.View.SetPrivateHandCovered(true);
        Assert.That(canvas.gameObject.activeSelf, Is.False);
        Assert.That(canvas.GetComponentsInChildren<Text>(true).All(t => string.IsNullOrEmpty(t.text)), Is.True);
        Assert.That(s.Controls.TryInvoke(action, s.Mouse), Is.False);
        s.View.SetPrivateHandCovered(false);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(s.Interaction.RefreshNow(), Is.True);
        s.Combat.RefreshNow();
        Assert.That(s.Controls.RefreshNow(), Is.True);
        Assert.That(s.Controls.TryInvoke(action, s.Mouse), Is.False);
    }

    [Test]
    public void RenderedRevealControlUsesPhysicalPointerPressAndClick()
    {
        using var s = new Scope();
        s.StartQuiet();
        s.Await();
        s.Controls.SetRenderScreenControls(true);
        s.Button(PhysicalActionControlKind.Reveal);
        var canvas = s.Controls.ScreenCanvas;
        Assert.That(canvas, Is.Not.Null);
        var pointer = canvas.GetComponentInChildren<ReleasePointerControl>();
        Assert.That(pointer, Is.Not.Null);
        GameObject fixtureEvents = null;
        var events = EventSystem.current;
        if (events == null)
        {
            fixtureEvents = new GameObject("Pointer fixture", typeof(EventSystem));
            events = fixtureEvents.GetComponent<EventSystem>();
        }
        try
        {
            var data = new ExtendedPointerEventData(events)
            {
                device = s.Mouse, pointerId = s.Mouse.deviceId,
                button = PointerEventData.InputButton.Left
            };
            pointer.OnPointerDown(data);
            pointer.OnPointerClick(data);
            Assert.That(s.View.PrivateHandCurrent, Is.True);
        }
        finally { if (fixtureEvents != null) UnityEngine.Object.DestroyImmediate(fixtureEvents); }
    }

    [Test]
    public void ExplicitDisableRetiresOverlayWithoutChangingStage()
    {
        using var s = new Scope();
        s.StartQuiet();
        var decision = s.Reveal();
        Assert.That(s.Click(PhysicalActionControlKind.StageAction), Is.True);
        var old = s.Button(PhysicalActionControlKind.Confirm);
        s.Controls.SetPresentationEnabled(false);
        Assert.That(s.Controls.CurrentDecision, Is.Null);
        Assert.That(s.Driver.IsSelectionReady(decision), Is.True);
        s.Controls.SetPresentationEnabled(true);
        Assert.That(s.Controls.RefreshNow(), Is.True);
        Assert.That(s.Controls.TryInvoke(old, s.Mouse), Is.False);
        Assert.That(s.Button(PhysicalActionControlKind.Confirm), Is.Not.SameAs(old));
    }

    [Test]
    public void ConcealedReactionExposesOnlyDedicatedControlsAndQueuesExactlyOnce()
    {
        using var s = new Scope();
        var decision = s.StartConcealedReaction();
        Assert.That(s.Controls.RefreshNow(), Is.True);
        Assert.That(s.Controls.Controls.Select(c => c.ReactionType.Value),
            Is.EqualTo(s.Driver.ReactionControls(decision)));
        Assert.That(s.Controls.Controls.All(c => c.Kind == PhysicalActionControlKind.Reaction), Is.True);
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        var timing = s.Driver.GetReactionTiming(decision);
        Assert.That(timing, Is.Not.Null);
        var seconds = PhysicalActionControlsView.RemainingClaimDisplay(timing, timing.CapturedAtSeconds);
        if (timing.State != ReactionWindowState.Available) Assert.That(seconds, Is.Null);
        else if (timing.RemainingClaimSecondsAtCapture.HasValue)
        {
            Assert.That(seconds, Is.EqualTo(timing.RemainingClaimSecondsAtCapture.Value));
            Assert.That(PhysicalActionControlsView.RemainingClaimDisplay(timing,
                timing.CapturedAtSeconds + 100), Is.EqualTo(0d));
        }
        var reaction = s.Controls.Controls.First();
        var before = s.Host.FrameInputDispatchCount;
        Assert.That(s.Controls.TryInvoke(reaction, s.Mouse), Is.True);
        Assert.That(s.Controls.Controls, Is.Empty);
        Assert.That(s.Controls.TryInvoke(reaction, s.Mouse), Is.False);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(before));
        s.Tick();
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(before + 1));
    }
}
#endif
