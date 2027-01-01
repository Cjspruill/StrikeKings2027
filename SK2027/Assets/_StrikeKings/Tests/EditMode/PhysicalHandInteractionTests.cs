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

public sealed class PhysicalHandInteractionTests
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
                    hand.Any(c => c.CardType == CardType.Energy)) break;
                Assert.That(Host.TryStopMatch(), Is.True, Host.LastError);
            }
            Assert.That(Host.HasSession, Is.True);
            Assert.That(Host.TryBindPhysicalInput(Keyboard, Mouse, null, null), Is.True, Host.LastError);
        }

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
                if (View != null) View.ClearOwnedViews();
                if (Host != null) Host.TryStopMatch();
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                if (Layout != null) UnityEngine.Object.DestroyImmediate(Layout.gameObject);
                if (Template != null) UnityEngine.Object.DestroyImmediate(Template.gameObject);
            }
            finally { input.TearDown(); }
        }
    }


    [Test]
    public void BeforeReveal_NoPhysicalInteraction()
    {
        using var s = new Scope();
        s.StartQuiet();
        s.Await();
        Assert.That(s.Interaction.RefreshNow(), Is.False);
        Assert.That(s.Interaction.CurrentDecision, Is.Null);
    }

    [Test]
    public void DrawDecision_HandFacesAreNotClickable()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Reveal();
        foreach (var c in s.Driver.RevealedDecision(binding).OwnHand)
        {
            var id = new PresentationCardIdentity(binding.Lifetime.MatchId.Value, c.InstanceId);
            Assert.That(s.Interaction.TryGetCardInteraction(id, out var token), Is.True);
            Assert.That(token.OfferedActionIndices, Is.Empty);
            Assert.That(token.CanClick, Is.False);
            Assert.That(s.Card(token).HandHitTargetEnabled, Is.False);
        }
    }

    [Test]
    public void EnergyClick_StagesExactActionAndSecondClickClears()
    {
        using var s = new Scope();
        s.StartQuiet();
        var token = s.Energy();
        var card = s.Card(token);
        var count = s.Host.FrameInputDispatchCount;
        Assert.That(token.State, Is.EqualTo(PresentationInteractionState.Selectable));
        Assert.That(card.HandHitTargetEnabled, Is.True);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.True);
        Assert.That(s.Driver.SelectedActionIndex(token.Decision), Is.EqualTo(token.OfferedActionIndices.Single()));
        Assert.That(card.InteractionState, Is.EqualTo(PresentationInteractionState.Selected));
        Assert.That(s.Interaction.FocusedCard, Is.EqualTo(token.Identity));
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
        Assert.That(s.Interaction.TryClick(s.RefreshToken(token), s.Mouse), Is.True);
        Assert.That(card.InteractionState, Is.EqualTo(PresentationInteractionState.Selectable));
        Assert.That(s.Driver.IsSelectionReady(token.Decision), Is.False);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
    }

    [Test]
    public void Confirm_QueuesOnceThenNormalHostFrameCommits()
    {
        using var s = new Scope();
        s.StartQuiet();
        var token = s.Energy();
        var card = s.Card(token);
        var count = s.Host.FrameInputDispatchCount;
        Assert.That(s.Interaction.TryConfirmSelection(token.Decision, s.Mouse), Is.False);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.True);
        Assert.That(s.Interaction.TryConfirmSelection(token.Decision, s.Mouse), Is.True);
        Assert.That(card.InteractionState, Is.EqualTo(PresentationInteractionState.Resolving));
        Assert.That(card.HandHitTargetEnabled, Is.False);
        Assert.That(s.Interaction.TryConfirmSelection(token.Decision, s.Mouse), Is.False);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.False);
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
        s.Tick();
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count + 1));
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.False);
    }

    [Test]
    public void ForeignMouseAndUnrelatedIndex_CannotAlterStaging()
    {
        using var s = new Scope();
        s.StartQuiet();
        var token = s.Energy();
        var other = InputSystem.AddDevice<Mouse>();
        Assert.That(s.Interaction.TryClick(token, other), Is.False);
        Assert.That(s.Interaction.TryStageAction(token, -1, s.Mouse), Is.False);
        Assert.That(s.Driver.IsSelectionReady(token.Decision), Is.False);
        Assert.That(s.Interaction.TryStageAction(token, token.OfferedActionIndices.Single(), s.Mouse), Is.True);
        Assert.That(s.Interaction.TryStageAction(token, -1, s.Mouse), Is.False);
        Assert.That(s.Driver.IsSelectionReady(token.Decision), Is.True);
        Assert.That(s.Interaction.TryConfirmSelection(token.Decision, other), Is.False);
    }

    [Test]
    public void CameraCover_RetiresOldCardAndRejectsSelection()
    {
        using var s = new Scope();
        s.StartQuiet();
        var token = s.Energy();
        s.View.SetPrivateHandCovered(true);
        Assert.That(s.Interaction.CurrentDecision, Is.Null);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.False);
        Assert.That(s.Interaction.TryConfirmSelection(token.Decision, s.Mouse), Is.False);
        Assert.That(s.Interaction.RefreshNow(), Is.False);
        s.View.SetPrivateHandCovered(false);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(s.Interaction.RefreshNow(), Is.True);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.False);
        Assert.That(s.Interaction.TryClick(s.RefreshToken(token), s.Mouse), Is.True);
    }

    [Test]
    public void DisableAndReenable_InvalidatesInteractionGeneration()
    {
        using var s = new Scope();
        s.StartQuiet();
        var token = s.Energy();
        var card = s.Card(token);
        // Explicit owner API: this runtime-only behaviour does not receive
        // the normal Play Mode lifecycle callback in a manual Edit Mode test.
        s.Interaction.SetPresentationEnabled(false);
        Assert.That(s.Interaction.enabled, Is.False);
        Assert.That(s.Interaction.CurrentDecision, Is.Null);
        Assert.That(card.HandHitTargetEnabled, Is.False);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.False);
        s.Interaction.SetPresentationEnabled(true);
        Assert.That(s.Interaction.enabled, Is.True);
        Assert.That(s.Interaction.RefreshNow(), Is.True);
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.False);
        Assert.That(s.Interaction.TryClick(s.RefreshToken(token), s.Mouse), Is.True);
    }

    [Test]
    public void OpposingHand_NeverReceivesPhysicalHitTargets()
    {
        using var s = new Scope();
        s.StartQuiet();
        var token = s.Energy();
        var other = s.Role(token.Decision) == TabletopAnchorRole.SeatOneHand
            ? TabletopAnchorRole.SeatTwoHand : TabletopAnchorRole.SeatOneHand;
        Assert.That(s.View.TryGetPublicZoneCount(other, out var count), Is.True);
        for (int i = 0; i < count; i++)
        {
            Assert.That(s.View.TryGetPublicZoneCard(other, i, out var card), Is.True);
            Assert.That(card.Face, Is.EqualTo(PhysicalCardFace.Concealed));
            Assert.That(card.HandHitTargetEnabled, Is.False);
            Assert.That(card.GetComponent<ReleasePointerControl>(), Is.Null);
        }
    }

    [Test]
    public void SameDecisionRefresh_PreservesSelectionWithoutExtraDispatch()
    {
        using var s = new Scope();
        s.StartQuiet();
        var token = s.Energy();
        Assert.That(s.Interaction.TryClick(token, s.Mouse), Is.True);
        var count = s.Host.FrameInputDispatchCount;
        var card = s.Card(token);
        s.Capture();
        Assert.That(s.Interaction.RefreshNow(), Is.True);
        Assert.That(s.Card(token), Is.SameAs(card));
        Assert.That(s.RefreshToken(token).State, Is.EqualTo(PresentationInteractionState.Selected));
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(count));
    }
}
#endif
