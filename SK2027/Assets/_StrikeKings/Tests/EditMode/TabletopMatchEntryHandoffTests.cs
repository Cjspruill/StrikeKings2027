#if UNITY_EDITOR
using System;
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
using Object = UnityEngine.Object;

public sealed class TabletopMatchEntryHandoffTests
{
    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture input = new InputTestFixture();
        public readonly GameObject Root;
        public readonly ReleaseMatchSceneHost Host;
        public readonly PresentationLifecycleDriver Driver;
        public readonly TabletopLayout Layout;
        public readonly PhysicalCardView Template;
        public readonly PhysicalEnergyBoardView Board;
        public readonly TabletopFrontEndComposition Composition;
        public readonly TabletopFighterBinderView Binder;
        public readonly TabletopFrontEndMenuView Menu;
        public readonly PhysicalMatchResultView ResultView;
        public readonly PhysicalResultNavigationView ResultNavigation;
        public readonly PhysicalMatchProgressView Progress;
        public readonly Mouse Mouse;
        public readonly Keyboard Keyboard;
        public readonly Gamepad Gamepad;
        public readonly ReleaseMatchContent Content;

        public Scope()
        {
            input.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                Gamepad = InputSystem.AddDevice<Gamepad>();
                Root = new GameObject("Strict tabletop front-end host");
                Host = Root.AddComponent<ReleaseMatchSceneHost>();
                Driver = Root.AddComponent<PresentationLifecycleDriver>();
                Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Assert.That(Content, Is.Not.Null);
                Layout = TabletopPreviewMenu.CreateHierarchy();
                Template = PhysicalCardPreviewMenu.CreateHierarchy();
                Board = Layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
                Composition = Layout.gameObject.AddComponent<TabletopFrontEndComposition>();
                Assert.That(Board.TryConfigure(Driver, Layout, Template), Is.True);
                Board.SetRenderPublicZones(true);
                Assert.That(Composition.TryConfigureContent(Content), Is.True);
                Binder = Layout.gameObject.AddComponent<TabletopFighterBinderView>();
                Assert.That(Binder.TryConfigureCardPrefab(Template), Is.True);
                Menu = Layout.gameObject.AddComponent<TabletopFrontEndMenuView>();
                ResultView = Layout.gameObject.AddComponent<PhysicalMatchResultView>();
                ResultNavigation = Layout.gameObject.AddComponent<PhysicalResultNavigationView>();
                Progress = Layout.gameObject.AddComponent<PhysicalMatchProgressView>();
            }
            catch { Dispose(); throw; }
        }

        public void Start()
            => Assert.That(Host.TryStartMatch(Content, new ReleaseSceneLaunchOptions()), Is.True, Host.LastError);

        public ReleaseSceneMatchResult Stop()
        {
            Assert.That(Host.TryStopMatch(), Is.True, Host.LastError);
            Assert.That(Host.HasSession, Is.False);
            Driver.RefreshNow();
            Board.ReconcileNow();
            Assert.That(Board.AppliedFrame, Is.Null);
            Assert.That(Host.LastResult, Is.Not.Null);
            Assert.That(Composition.RefreshNow(), Is.True);
            Assert.That(ResultView.RefreshNow(), Is.True);
            Assert.That(ResultNavigation.RefreshNow(), Is.True);
            return Host.LastResult;
        }

        public void Claim()
            => Assert.That(Driver.TryClaimInput(), Is.True);

        public TabletopFrontEndBinding OpenSetup()
        {
            Claim();
            Assert.That(Composition.RefreshNow(), Is.True);
            Assert.That(Composition.TryOpenSetup(Composition.CurrentBinding), Is.True);
            Assert.That(Menu.RefreshNow(), Is.True);
            Assert.That(Binder.RefreshNow(), Is.True);
            return Composition.CurrentBinding;
        }

        public TabletopMenuControl Find(TabletopMenuKind kind)
        {
            Assert.That(Menu.RefreshNow(), Is.True);
            foreach (var control in Menu.Controls) if (control.Kind == kind) return control;
            Assert.Fail("Missing control: " + kind);
            return null;
        }

        public FighterBinderSelection Choose(int seat)
        {
            Assert.That(Menu.TryInvoke(Find(seat == 0 ? TabletopMenuKind.ChooseFirstFighter :
                TabletopMenuKind.ChooseSecondFighter), 1, Mouse), Is.True);
            Assert.That(Binder.CurrentSelection, Is.Not.Null);
            return Binder.CurrentSelection;
        }

        public FighterBinderCandidate Stage(FighterBinderSelection selected, int slot)
        {
            Assert.That(Binder.TrySelectSlot(selected, slot, Mouse), Is.True);
            Assert.That(Binder.CurrentCandidate, Is.Not.Null);
            return Binder.CurrentCandidate;
        }

        public string Complete(int seat, int slot)
        {
            var selected = Choose(seat);
            var chosen = Stage(selected, slot);
            Assert.That(Binder.TryConfirmSelection(selected, chosen, Mouse), Is.True);
            Assert.That(Binder.CurrentSelection, Is.Null);
            return chosen.FighterId;
        }

        public TabletopFrontEndBinding ConfirmBoth()
        {
            Complete(0, 2);
            Complete(1, 3);
            Assert.That(Menu.RefreshNow(), Is.True);
            Assert.That(Binder.RefreshNow(), Is.True);
            return Composition.CurrentBinding;
        }

        public PhysicalResultNavigationControl FindResult(PhysicalResultNavigationKind kind)
        {
            Assert.That(ResultNavigation.RefreshNow(), Is.True);
            foreach (var control in ResultNavigation.Controls) if (control.Kind == kind) return control;
            Assert.Fail("Missing result control: " + kind);
            return null;
        }

        public PresentationFrame CaptureBoard()
        {
            var frame = Driver.RefreshNow();
            Assert.That(frame, Is.Not.Null);
            Assert.That(Board.ReconcileNow(), Is.True);
            return frame;
        }

        public void Confirm(int seat)
        {
            var setup = Composition.CurrentBinding;
            string fighter = seat == 0 ? setup.State.Setup.PlayerOneFighterId :
                setup.State.Setup.PlayerTwoFighterId;
            var token = Composition.BindFighterSeat(setup, seat);
            Assert.That(token, Is.Not.Null);
            Assert.That(Composition.TryConfirmFighter(setup, token, seat, fighter), Is.True);
        }

        public void Launch()
        {
            OpenSetup();
            Confirm(0);
            Confirm(1);
            Assert.That(Composition.TryLaunch(Composition.CurrentBinding), Is.True);
        }

        public void Dispose()
        {
            if (ResultNavigation != null) ResultNavigation.ClearOwnedVisuals();
            if (ResultView != null) ResultView.ClearOwnedVisuals();
            if (Progress != null) Progress.ClearOwnedVisuals();
            if (Menu != null) Menu.ClearOwnedVisuals();
            if (Binder != null) Binder.ClearOwnedVisuals();
            if (Composition != null) Composition.ClearBinding();
            if (Board != null) Board.ClearOwnedViews();
            if (Host != null) Host.TryStopMatch();
            if (Root != null) Object.DestroyImmediate(Root);
            if (Layout != null) Object.DestroyImmediate(Layout.gameObject);
            if (Template != null) Object.DestroyImmediate(Template.gameObject);
            input.TearDown();
        }
    }

    [Test]
    public void UnconfirmedLaunchDoesNotRetireTheVisibleSetup()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        var book = s.Binder.BookRoot;
        var canvas = s.Menu.ScreenCanvas;
        Assert.That(s.Composition.TryLaunch(setup), Is.False);
        Assert.That(s.Binder.BookRoot, Is.SameAs(book));
        Assert.That(s.Menu.ScreenCanvas, Is.SameAs(canvas));
        Assert.That(s.Layout.IsCameraAtPose(TabletopCameraPose.Binder), Is.True);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void SetupMenuAndBinderRetireBeforeMatchCameraNotification()
    {
        using var s = new Scope();
        s.OpenSetup();
        var setup = s.ConfirmBoth();
        var book = s.Binder.BookRoot;
        var canvas = s.Menu.ScreenCanvas;
        var table = s.Layout.gameObject;
        var launch = s.Find(TabletopMenuKind.Launch);
        int cuts = 0;
        s.Layout.CameraPoseChanging += () =>
        {
            cuts++;
            Assert.That(s.Menu.ScreenCanvas, Is.Null);
            Assert.That(book == null || !book.gameObject.activeSelf, Is.True);
            Assert.That(canvas == null || !canvas.gameObject.activeSelf, Is.True);
            Assert.That(s.Board.PrivateHandCurrent, Is.False);
        };
        Assert.That(s.Menu.TryInvoke(launch, 1, s.Mouse), Is.True);
        Assert.That(cuts, Is.EqualTo(1));
        Assert.That(s.Layout.gameObject, Is.SameAs(table));
        Assert.That(s.Layout.IsCameraAtPose(TabletopCameraPose.SeatOne), Is.True);
        Assert.That(s.Binder.PageCanvas, Is.Null);
        Assert.That(s.Binder.SelectionCanvas, Is.Null);
        Assert.That(s.Composition.TryGetMatchEntryFrame(setup, out _), Is.False);
        Assert.That(s.Driver.CurrentFrame, Is.Null); // no additional capture
        Assert.That(s.Driver.CurrentDecision, Is.Null);
    }

    [Test]
    public void EntryRequiresExactCurrentRenderedPublicFrameAndConfirmedFighters()
    {
        using var s = new Scope();
        s.OpenSetup();
        var setup = s.ConfirmBoth();
        Assert.That(s.Composition.TryLaunch(setup), Is.True);
        var match = s.Composition.CurrentBinding;
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out _), Is.False);
        var first = s.Driver.RefreshNow();
        Assert.That(first, Is.Not.Null);
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out _), Is.False);
        Assert.That(s.Board.ReconcileNow(), Is.True);
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out var applied), Is.True);
        Assert.That(applied, Is.SameAs(first));
        Assert.That(applied.Board.MatchId, Is.EqualTo(s.Host.MatchId));
        Assert.That(s.Board.TryGetPublicZoneCard(TabletopAnchorRole.SeatOneFighter, 0, out var one), Is.True);
        Assert.That(s.Board.TryGetPublicZoneCard(TabletopAnchorRole.SeatTwoFighter, 0, out var two), Is.True);
        Assert.That(one.CatalogId(one.CurrentBinding), Is.EqualTo(setup.State.Setup.PlayerOneFighterId));
        Assert.That(two.CatalogId(two.CurrentBinding), Is.EqualTo(setup.State.Setup.PlayerTwoFighterId));
        Assert.That(s.Composition.TryGetMatchEntryFrame(setup, out _), Is.False);
        var dispatches = s.Host.FrameInputDispatchCount;
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out var same), Is.True);
        Assert.That(same, Is.SameAs(first));
        Assert.That(s.Host.FrameInputDispatchCount, Is.EqualTo(dispatches));
    }

    [Test]
    public void CaptureAdvanceMakesOldAppliedFrameUnavailableUntilReconciled()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Composition.TryLaunch(s.ConfirmBoth()), Is.True);
        var match = s.Composition.CurrentBinding;
        var first = s.CaptureBoard();
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out _), Is.True);
        var second = s.Driver.RefreshNow();
        Assert.That(second, Is.Not.SameAs(first));
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out _), Is.False);
        Assert.That(s.Board.ReconcileNow(), Is.True);
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out var frame), Is.True);
        Assert.That(frame, Is.SameAs(second));
    }

    [Test]
    public void PublicZonesOptOutCannotClaimCompletedPhysicalEntry()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Composition.TryLaunch(s.ConfirmBoth()), Is.True);
        var match = s.Composition.CurrentBinding;
        s.Board.SetRenderPublicZones(false);
        s.CaptureBoard();
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out _), Is.False);
        s.Board.SetRenderPublicZones(true);
        Assert.That(s.Board.ReconcileNow(), Is.True);
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out _), Is.True);
    }

    [Test]
    public void PlayerTwoHumanGetsSeatTwoCameraAndOrdinaryRefreshDoesNotResetIt()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        Assert.That(s.Composition.TryConfigureSetup(setup, setup.State.Setup.With(humanSeat: 1)), Is.True);
        Assert.That(s.Composition.TryLaunch(s.ConfirmBoth()), Is.True);
        Assert.That(s.Layout.IsCameraAtPose(TabletopCameraPose.SeatTwo), Is.True);
        Assert.That(s.Layout.TryApplyCameraPose(TabletopCameraPose.SeatOne), Is.True);
        Assert.That(s.Composition.RefreshNow(), Is.True);
        Assert.That(s.Layout.IsCameraAtPose(TabletopCameraPose.SeatOne), Is.True);
        s.CaptureBoard();
        Assert.That(s.Composition.TryGetMatchEntryFrame(s.Composition.CurrentBinding, out _), Is.True);
    }

    [Test]
    public void FirstStrictGenerationSuppressesInheritedNavigationBaseline()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Composition.TryLaunch(s.ConfirmBoth()), Is.True);
        Assert.That(s.Driver.HasGameplayNavigationBaseline(null), Is.False);
        var first = s.CaptureBoard();
        Assert.That(s.Driver.HasGameplayNavigationBaseline(null), Is.False);
        Assert.That(s.Driver.HasGameplayNavigationBaseline(first), Is.False);
        var second = s.CaptureBoard();
        Assert.That(s.Driver.HasGameplayNavigationBaseline(first), Is.True);
        Assert.That(second.Generation, Is.SameAs(first.Generation));
    }

    [Test]
    public void StandaloneNavigationKeepsExistingFirstCaptureBehavior()
    {
        using var s = new Scope();
        s.Claim();
        s.Start();
        Assert.That(s.Driver.HasGameplayNavigationBaseline(null), Is.True);
        s.Driver.RefreshNow();
        Assert.That(s.Driver.HasGameplayNavigationBaseline(null), Is.True);
        Assert.That(s.Composition.CurrentBinding, Is.Null);
    }

    [Test]
    public void RematchRetiresResultBeforeCutAndRejectsHistoricalEntry()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Composition.TryLaunch(s.ConfirmBoth()), Is.True);
        var oldMatch = s.Composition.CurrentBinding;
        var first = s.CaptureBoard();
        Assert.That(s.Progress.RefreshNow(), Is.True);
        var terminal = s.Stop();
        var results = s.ResultView.ScreenCanvas;
        var nav = s.ResultNavigation.ScreenCanvas;
        Assert.That(results, Is.Not.Null);
        Assert.That(nav, Is.Not.Null);
        int cuts = 0;
        s.Layout.CameraPoseChanging += () =>
        {
            cuts++;
            Assert.That(s.ResultView.ScreenCanvas, Is.Null);
            Assert.That(s.ResultNavigation.ScreenCanvas, Is.Null);
            Assert.That(results == null || !results.gameObject.activeSelf, Is.True);
            Assert.That(nav == null || !nav.gameObject.activeSelf, Is.True);
        };
        Assert.That(s.ResultNavigation.TryInvoke(s.FindResult(PhysicalResultNavigationKind.Rematch), s.Mouse), Is.True);
        Assert.That(cuts, Is.EqualTo(1));
        var match = s.Composition.CurrentBinding;
        Assert.That(match.State.MatchId, Is.Not.EqualTo(terminal.MatchId));
        Assert.That(s.Driver.CurrentFrame, Is.Null);
        Assert.That(s.Progress.ScreenCanvas, Is.Null);
        Assert.That(s.Composition.TryGetMatchEntryFrame(oldMatch, out _), Is.False);
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out _), Is.False);
        var next = s.CaptureBoard();
        Assert.That(s.Driver.HasGameplayNavigationBaseline(first), Is.False);
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out var entry), Is.True);
        Assert.That(entry, Is.SameAs(next));
    }

    [TestCase(PhysicalResultNavigationKind.ReturnToSetup, ReleaseFrontEndScreen.Setup, TabletopCameraPose.Binder)]
    [TestCase(PhysicalResultNavigationKind.ReturnHome, ReleaseFrontEndScreen.Home, TabletopCameraPose.Home)]
    public void TerminalMenuRoutesClearResultsAndApplyDestinationImmediately(
        PhysicalResultNavigationKind kind, ReleaseFrontEndScreen destination, TabletopCameraPose pose)
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Composition.TryLaunch(s.ConfirmBoth()), Is.True);
        var match = s.Composition.CurrentBinding;
        s.CaptureBoard();
        var result = s.Stop();
        Assert.That(s.ResultNavigation.TryInvoke(s.FindResult(kind), s.Mouse), Is.True);
        Assert.That(s.Composition.CurrentBinding.State.Screen, Is.EqualTo(destination));
        Assert.That(s.Layout.IsCameraAtPose(pose), Is.True);
        Assert.That(s.ResultView.ScreenCanvas, Is.Null);
        Assert.That(s.Board.AppliedFrame, Is.Null);
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Host.LastResult, Is.SameAs(result));
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out _), Is.False);
        Assert.That(s.Menu.RefreshNow(), Is.True);
        Assert.That(s.Binder.RefreshNow(), Is.EqualTo(destination == ReleaseFrontEndScreen.Setup));
    }

    [Test]
    public void FocusLossRevokesEntryAndNewCaptureCannotUseOldBaseline()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Composition.TryLaunch(s.ConfirmBoth()), Is.True);
        var match = s.Composition.CurrentBinding;
        var previous = s.CaptureBoard();
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out _), Is.True);
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.Composition.RefreshNow(), Is.False);
        Assert.That(s.Composition.TryGetMatchEntryFrame(match, out _), Is.False);
        s.Driver.SetPresentationFocus(true);
        Assert.That(s.Composition.RefreshNow(), Is.True);
        var refreshed = s.Composition.CurrentBinding;
        Assert.That(refreshed, Is.Not.SameAs(match));
        s.CaptureBoard();
        Assert.That(s.Driver.HasGameplayNavigationBaseline(previous), Is.False);
        Assert.That(s.Composition.TryGetMatchEntryFrame(refreshed, out _), Is.True);
    }
}
#endif
