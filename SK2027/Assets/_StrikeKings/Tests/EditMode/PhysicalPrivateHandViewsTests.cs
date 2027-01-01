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

public sealed class PhysicalPrivateHandViewsTests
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
                    "fighter_abraxas", "fighter_bones");
                Assert.That(Host.TryStartMatch(Content, options), Is.True, Host.LastError);
                var controller = Host.OwnedSession.Session.Controller;
                if (!controller.ActivePlayer.GetCardsInZone(CardZone.Hand)
                    .Any(c => c.CardType == CardType.Special)) break;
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
            Assert.That(Driver.TryRevealPointer(binding, Mouse), Is.True);
            Assert.That(View.TryPrepareAuthorizedHandCamera(binding), Is.True);
            Assert.That(View.ReconcileNow(), Is.True);
            Assert.That(View.PrivateHandCurrent, Is.True);
            return binding;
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
    public void PassiveMode_PrivateOptInNeverClaimsInputOrShowsHandFaces()
    {
        using var s = new Scope(claim: false);
        s.StartQuiet();
        Assert.That(s.Await(), Is.Null);
        Assert.That(s.Driver.OwnsInput, Is.False);
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        Assert.That(s.View.PrivateHandVisualCount, Is.Zero);
        s.AssertBacks(TabletopAnchorRole.SeatOneHand);
        s.AssertBacks(TabletopAnchorRole.SeatTwoHand);
    }

    [Test]
    public void PassControlBeforeReveal_BothHandsRemainConcealed()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Await();
        Assert.That(binding, Is.Not.Null);
        Assert.That(s.Driver.RequiresReveal(binding), Is.True);
        Assert.That(s.View.TryPrepareAuthorizedHandCamera(binding), Is.False);
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        s.AssertBacks(TabletopAnchorRole.SeatOneHand);
        s.AssertBacks(TabletopAnchorRole.SeatTwoHand);
    }

    [Test]
    public void AuthorizedHand_UsesExactOwnerIdentityAndLeavesOtherHandAnonymous()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Reveal();
        var revealed = s.Driver.RevealedDecision(binding);
        var role = s.Role(binding);
        Assert.That(s.View.RevealedHandRole, Is.EqualTo(role));
        Assert.That(s.View.RevealedHandDecision, Is.SameAs(binding));
        Assert.That(s.View.PrivateHandVisualCount, Is.EqualTo(revealed.OwnHand.Count));
        Assert.That(s.Layout.TryGetAnchor(role, out var anchor), Is.True);
        for (int i = 0; i < revealed.OwnHand.Count; i++)
        {
            var source = revealed.OwnHand[i];
            var id = new PresentationCardIdentity(revealed.Context.MatchId, source.InstanceId);
            Assert.That(s.View.TryGetPrivateHandCard(id, out var card), Is.True);
            Assert.That(card.Face, Is.EqualTo(PhysicalCardFace.RuntimeFace));
            Assert.That(card.RuntimeIdentity(card.CurrentBinding), Is.EqualTo(id));
            Assert.That(card.DisplayName(card.CurrentBinding), Is.EqualTo(source.DisplayName));
            Assert.That(card.transform.parent, Is.SameAs(anchor));
            Assert.That(s.View.TryGetPublicZoneCard(role, i, out _), Is.False);
            Assert.That(s.View.TryGetView(id, out _), Is.False);
        }
        s.AssertBacks(role == TabletopAnchorRole.SeatOneHand
            ? TabletopAnchorRole.SeatTwoHand : TabletopAnchorRole.SeatOneHand);
    }

    [Test]
    public void CameraMismatch_RevealedDecisionDoesNotExposePrivateFacesUntilCorrectPose()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Await();
        Assert.That(s.Layout.TryApplyCameraPose(s.WrongPose(binding)), Is.True);
        Assert.That(s.Driver.TryRevealPointer(binding, s.Mouse), Is.True);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        s.AssertBacks(s.Role(binding));
        Assert.That(s.View.TryPrepareAuthorizedHandCamera(binding), Is.True);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(s.View.PrivateHandCurrent, Is.True);
    }

    [Test]
    public void CameraCut_ClearsPrivateGeometrySynchronouslyBeforeCameraMoves()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Reveal();
        var old = s.FirstPrivate(binding);
        bool checkedBeforeMove = false;
        s.Layout.CameraPoseChanging += () =>
        {
            checkedBeforeMove = true;
            Assert.That(old == null, Is.True);
            Assert.That(s.View.PrivateHandCurrent, Is.False);
        };
        Assert.That(s.Layout.TryApplyCameraPose(s.WrongPose(binding)), Is.True);
        Assert.That(checkedBeforeMove, Is.True);
        Assert.That(s.View.ReconcileNow(), Is.True);
        s.AssertBacks(s.Role(binding));
    }

    [Test]
    public void SameDecisionRepeatedFrames_KeepPrivateViewIdentityWithoutAdvancingHost()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Reveal();
        var card = s.FirstPrivate(binding);
        var token = card.CurrentBinding;
        var ticks = s.Host.FrameTickCount;
        Assert.That(s.View.ReconcileNow(), Is.True);
        s.Capture();
        Assert.That(s.View.RevealedHandDecision, Is.SameAs(binding));
        Assert.That(s.FirstPrivate(binding), Is.SameAs(card));
        Assert.That(card.CurrentBinding, Is.SameAs(token));
        Assert.That(s.Host.FrameTickCount, Is.EqualTo(ticks));
        Assert.That(s.Host.FrameInputDispatchCount, Is.Zero);
    }

    [Test]
    public void ReleaseInput_RevokesExactPrivateBindingEvenBeforeNewBoardCapture()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Reveal();
        var card = s.FirstPrivate(binding);
        var token = card.CurrentBinding;
        s.Driver.ReleaseInput();
        Assert.That(card.IsCurrent(token), Is.False);
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(card == null, Is.True);
        s.AssertBacks(TabletopAnchorRole.SeatOneHand);
        s.AssertBacks(TabletopAnchorRole.SeatTwoHand);
    }

    [Test]
    public void CommittedDraw_RevokesOldDecisionAndDoesNotReuseOldPrivateFace()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Reveal();
        var card = s.FirstPrivate(binding);
        var token = card.CurrentBinding;
        var action = s.Driver.RevealedDecision(binding).Actions.Single(a => a.Type == GameCommandType.BeginDraw);
        Assert.That(s.Driver.TrySelectPointerAction(binding, action.Index, s.Mouse), Is.True);
        Assert.That(s.Driver.TryQueuePointerConfirmation(binding, s.Mouse), Is.True);
        s.Tick();
        Assert.That(s.Driver.CurrentDecision, Is.Not.SameAs(binding));
        Assert.That(card.IsCurrent(token), Is.False);
        s.Capture();
        Assert.That(card == null, Is.True);
        Assert.That(s.View.TryPrepareAuthorizedHandCamera(binding), Is.False);
    }

    [Test]
    public void FocusLossAndResume_NeverRestoresOldPrivateBinding()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Reveal();
        var card = s.FirstPrivate(binding);
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.View.ReconcileNow(), Is.False);
        Assert.That(card == null, Is.True);
        s.Driver.SetPresentationFocus(true);
        s.Capture();
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        Assert.That(s.View.TryPrepareAuthorizedHandCamera(binding), Is.False);
        s.AssertBacks(TabletopAnchorRole.SeatOneHand);
        s.AssertBacks(TabletopAnchorRole.SeatTwoHand);
    }

    [Test]
    public void FeatureOptOut_RemovesPrivateFacesAndRestoresAnonymousHand()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Reveal();
        var card = s.FirstPrivate(binding);
        s.View.SetRenderAuthorizedPrivateHand(false);
        Assert.That(card == null, Is.True);
        Assert.That(s.View.ReconcileNow(), Is.True);
        s.AssertBacks(s.Role(binding));
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        Assert.That(s.Driver.OwnsInput, Is.True);
    }

    [Test]
    public void DirectCameraChange_InvalidatesPrivateGuardEvenWithoutPoseEvent()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Reveal();
        var card = s.FirstPrivate(binding);
        var token = card.CurrentBinding;
        s.Layout.PresentationCamera.transform.position += Vector3.right;
        Assert.That(card.IsCurrent(token), Is.False);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(card == null, Is.True);
        s.AssertBacks(s.Role(binding));
    }

    [Test]
    public void PrivateOptInDisabled_ExistingPublicHandBehaviorUnaffectedAfterReveal()
    {
        using var s = new Scope(optIn: false);
        s.StartQuiet();
        var binding = s.Await();
        Assert.That(s.Driver.TryRevealPointer(binding, s.Mouse), Is.True);
        Assert.That(s.View.TryPrepareAuthorizedHandCamera(binding), Is.False);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        s.AssertBacks(s.Role(binding));
    }

    [Test]
    public void ScreenCover_PersistsAcrossReconciliationUntilExplicitlyUncovered()
    {
        using var s = new Scope();
        s.StartQuiet();
        var binding = s.Reveal();
        var card = s.FirstPrivate(binding);
        s.View.SetPrivateHandCovered(true);
        Assert.That(card == null, Is.True);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(s.View.TryPrepareAuthorizedHandCamera(binding), Is.False);
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        s.AssertBacks(s.Role(binding));
        s.Capture();
        Assert.That(s.View.PrivateHandCurrent, Is.False);
        s.View.SetPrivateHandCovered(false);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(s.View.PrivateHandCurrent, Is.True);
    }

}
#endif
