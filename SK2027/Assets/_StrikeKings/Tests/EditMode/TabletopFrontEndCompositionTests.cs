#if UNITY_EDITOR
using System;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

public sealed class TabletopFrontEndCompositionTests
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
            return Host.LastResult;
        }

        public void Claim()
            => Assert.That(Driver.TryClaimInput(), Is.True);

        public TabletopFrontEndBinding OpenSetup()
        {
            Claim();
            Assert.That(Composition.RefreshNow(), Is.True);
            Assert.That(Composition.TryOpenSetup(Composition.CurrentBinding), Is.True);
            return Composition.CurrentBinding;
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
    public void PassiveCompositionDoesNotCreateFlowOrClaimInput()
    {
        using var s = new Scope();
        Assert.That(s.Composition.RefreshNow(), Is.False);
        Assert.That(s.Composition.CurrentBinding, Is.Null);
        Assert.That(s.Driver.CurrentFrontEndState, Is.Null);
        Assert.That(s.Driver.OwnsInput, Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void ExplicitOwnershipCreatesIdleHomeAndSetupOnSameTable()
    {
        using var s = new Scope();
        s.Claim();
        Assert.That(s.Composition.RefreshNow(), Is.True);
        var home = s.Composition.CurrentBinding;
        Assert.That(home.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
        Assert.That(s.Layout.IsCameraAtPose(TabletopCameraPose.Home), Is.True);
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Composition.Fighters.Count, Is.EqualTo(8));
        Assert.That(s.Composition.RefreshNow(), Is.True);
        Assert.That(s.Composition.CurrentBinding, Is.SameAs(home));
        Assert.That(s.Composition.TryOpenSetup(home), Is.True);
        var setup = s.Composition.CurrentBinding;
        Assert.That(setup.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
        Assert.That(s.Layout.IsCameraAtPose(TabletopCameraPose.Binder), Is.True);
        Assert.That(s.Composition.TryOpenSetup(home), Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void DefaultIdsAndSingleConfirmationCannotLaunchEvenThroughDriver()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        Assert.That(setup.FirstFighterConfirmed, Is.False);
        Assert.That(setup.SecondFighterConfirmed, Is.False);
        Assert.That(s.Composition.TryLaunch(setup), Is.False);
        Assert.That(s.Driver.TryLaunch(setup.Generation, setup.State), Is.False);
        Assert.That(s.Driver.BindBinder(setup.Generation, setup.State), Is.Null);
        s.Confirm(0); // confirms even if the chosen card matches the default
        var next = s.Composition.CurrentBinding;
        Assert.That(next.FirstFighterConfirmed, Is.True);
        Assert.That(next.SecondFighterConfirmed, Is.False);
        Assert.That(s.Driver.TryLaunch(next.Generation, next.State), Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void SeatAndPageBindingRejectStaleWrongSeatAndInvalidFighter()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        var firstPage = s.Composition.BindFighterSeat(setup, 0);
        var secondPage = s.Composition.BindFighterSeat(setup, 0);
        Assert.That(secondPage, Is.Not.SameAs(firstPage));
        Assert.That(s.Composition.BindFighterSeat(setup, 2), Is.Null);
        string first = setup.State.Setup.PlayerOneFighterId;
        string second = setup.State.Setup.PlayerTwoFighterId;
        Assert.That(s.Composition.TryConfirmFighter(setup, firstPage, 0, first), Is.False);
        Assert.That(s.Composition.TryConfirmFighter(setup, secondPage, 1, second), Is.False);
        Assert.That(s.Composition.TryConfirmFighter(setup, secondPage, 0, "invalid_fighter"), Is.False);
        Assert.That(s.Composition.TryConfirmFighter(setup, secondPage, 0, first), Is.True);
        Assert.That(s.Composition.CurrentBinding.FirstFighterConfirmed, Is.True);
        Assert.That(s.Driver.TryChooseFighter(secondPage, 0, first), Is.False);
    }

    [Test]
    public void TwoConfirmedFightersPermitExplicitLaunchWithoutChangingScene()
    {
        using var s = new Scope();
        s.OpenSetup();
        s.Confirm(0);
        s.Confirm(1);
        var setup = s.Composition.CurrentBinding;
        Assert.That(setup.CanLaunch, Is.True);
        Assert.That(s.Host.HasSession, Is.False);
        var root = s.Layout.gameObject;
        Assert.That(s.Composition.TryLaunch(setup), Is.True, s.Host.LastError);
        Assert.That(s.Host.HasSession, Is.True);
        Assert.That(s.Composition.CurrentBinding.State.MatchId, Is.EqualTo(s.Host.MatchId));
        Assert.That(s.Composition.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Match));
        Assert.That(s.Layout.gameObject, Is.SameAs(root));
        Assert.That(s.Layout.IsCameraAtPose(TabletopCameraPose.SeatOne), Is.True);
        Assert.That(s.Composition.TryLaunch(setup), Is.False);
        Assert.That(s.Driver.RefreshNow().Board.PlayerOne.PublicState.FighterId,
            Is.EqualTo(setup.State.Setup.PlayerOneFighterId));
        Assert.That(s.Driver.CurrentFrame.Board.PlayerTwo.PublicState.FighterId,
            Is.EqualTo(setup.State.Setup.PlayerTwoFighterId));
    }

    [Test]
    public void ConfirmDifferentCatalogFighterAndLaunchUsesExactChoice()
    {
        using var s = new Scope();
        var state = s.OpenSetup();
        string chosen = null;
        foreach (var fighter in s.Composition.Fighters)
            if (fighter.FighterId != state.State.Setup.PlayerOneFighterId &&
                fighter.FighterId != state.State.Setup.PlayerTwoFighterId)
            { chosen = fighter.FighterId; break; }
        Assert.That(chosen, Is.Not.Null);
        var token = s.Composition.BindFighterSeat(state, 0);
        Assert.That(s.Composition.TryConfirmFighter(state, token, 0, chosen), Is.True);
        Assert.That(s.Composition.CurrentBinding.State.Setup.PlayerOneFighterId, Is.EqualTo(chosen));
        s.Confirm(1);
        Assert.That(s.Composition.TryLaunch(s.Composition.CurrentBinding), Is.True);
        Assert.That(s.Driver.RefreshNow().Board.PlayerOne.PublicState.FighterId, Is.EqualTo(chosen));
    }

    [Test]
    public void NonAssignmentSetupChangePreservesConfirmationsButRetiresBinder()
    {
        using var s = new Scope();
        s.OpenSetup();
        s.Confirm(0);
        var state = s.Composition.CurrentBinding;
        var token = s.Composition.BindFighterSeat(state, 1);
        Assert.That(s.Composition.TryConfigureSetup(state, state.State.Setup.With(seed: 456)), Is.True);
        var next = s.Composition.CurrentBinding;
        Assert.That(next.FirstFighterConfirmed, Is.True);
        Assert.That(next.SecondFighterConfirmed, Is.False);
        Assert.That(s.Driver.TryChooseFighter(token, 1, state.State.Setup.PlayerTwoFighterId), Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void ModeChangeRequiresNewDeliberateSelectionForBothSeats()
    {
        using var s = new Scope();
        s.OpenSetup();
        s.Confirm(0);
        s.Confirm(1);
        var state = s.Composition.CurrentBinding;
        Assert.That(s.Composition.TryConfigureSetup(state,
            state.State.Setup.WithMode(MatchMode.LocalPlayerVsPlayer)), Is.True);
        var next = s.Composition.CurrentBinding;
        Assert.That(next.State.Setup.Mode, Is.EqualTo(MatchMode.LocalPlayerVsPlayer));
        Assert.That(next.FirstFighterConfirmed, Is.False);
        Assert.That(next.SecondFighterConfirmed, Is.False);
        Assert.That(next.CanLaunch, Is.False);
        Assert.That(s.Driver.TryLaunch(next.Generation, next.State), Is.False);
    }

    [Test]
    public void GenericSetupCannotSilentlyReplaceFighter()
    {
        using var s = new Scope();
        var state = s.OpenSetup();
        string other = null;
        foreach (var fighter in s.Composition.Fighters)
            if (fighter.FighterId != state.State.Setup.PlayerOneFighterId &&
                fighter.FighterId != state.State.Setup.PlayerTwoFighterId)
            { other = fighter.FighterId; break; }
        Assert.That(other, Is.Not.Null);
        Assert.That(s.Composition.TryConfigureSetup(state,
            state.State.Setup.With(playerOneFighterId: other)), Is.False);
        Assert.That(s.Composition.CurrentBinding, Is.SameAs(state));
        Assert.That(state.FirstFighterConfirmed, Is.False);
    }

    [Test]
    public void FocusLossRevokesPageTokenButPreservesAlreadyConfirmedFighter()
    {
        using var s = new Scope();
        s.OpenSetup();
        s.Confirm(0);
        var old = s.Composition.CurrentBinding;
        var token = s.Composition.BindFighterSeat(old, 1);
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.Composition.CurrentBinding, Is.Null);
        Assert.That(s.Composition.RefreshNow(), Is.False);
        s.Driver.SetPresentationFocus(true);
        Assert.That(s.Composition.RefreshNow(), Is.True);
        var next = s.Composition.CurrentBinding;
        Assert.That(next, Is.Not.SameAs(old));
        Assert.That(next.Generation, Is.Not.SameAs(old.Generation));
        Assert.That(next.FirstFighterConfirmed, Is.True);
        Assert.That(s.Driver.TryChooseFighter(token, 1, next.State.Setup.PlayerTwoFighterId), Is.False);
        Assert.That(s.Composition.TryLaunch(old), Is.False);
    }

    [Test]
    public void ClearViewBindingRetiresDirectDriverSeatToken()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        var token = s.Composition.BindFighterSeat(setup, 0);
        s.Composition.ClearBinding();
        Assert.That(s.Composition.CurrentBinding, Is.Null);
        Assert.That(s.Driver.TryChooseFighter(token, 0, setup.State.Setup.PlayerOneFighterId), Is.False);
        Assert.That(s.Composition.RefreshNow(), Is.True);
        Assert.That(s.Composition.CurrentBinding, Is.Not.SameAs(setup));
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void ReturnHomeAndReopenSetupRequireFreshConfirmations()
    {
        using var s = new Scope();
        s.OpenSetup();
        s.Confirm(0);
        s.Confirm(1);
        Assert.That(s.Composition.TryBackHome(s.Composition.CurrentBinding), Is.True);
        var home = s.Composition.CurrentBinding;
        Assert.That(home.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
        Assert.That(s.Composition.TryOpenSetup(home), Is.True);
        Assert.That(s.Composition.CurrentBinding.CanLaunch, Is.False);
    }

    [Test]
    public void OrdinaryMatchRefreshDoesNotResetAuthorizedSeatCamera()
    {
        using var s = new Scope();
        s.Launch();
        var match = s.Composition.CurrentBinding;
        Assert.That(s.Layout.TryApplyCameraPose(TabletopCameraPose.SeatTwo), Is.True);
        Assert.That(s.Composition.RefreshNow(), Is.True);
        Assert.That(s.Composition.CurrentBinding, Is.SameAs(match));
        Assert.That(s.Layout.IsCameraAtPose(TabletopCameraPose.SeatTwo), Is.True);
    }

    [Test]
    public void TerminalReturnToSetupRequiresReselectionWhileRetainingSettings()
    {
        using var s = new Scope();
        s.Launch();
        var setup = s.Composition.CurrentBinding.State.Setup;
        var terminal = s.Stop();
        Assert.That(s.Composition.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Results));
        Assert.That(s.Composition.CurrentBinding.State.Result, Is.SameAs(terminal));
        var token = s.Driver.CurrentResultNavigation;
        Assert.That(s.Driver.TryNavigateResult(token, PhysicalResultNavigationKind.ReturnToSetup, s.Mouse), Is.True);
        Assert.That(s.Composition.RefreshNow(), Is.True);
        var next = s.Composition.CurrentBinding;
        Assert.That(next.State.Setup, Is.SameAs(setup));
        Assert.That(next.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
        Assert.That(next.CanLaunch, Is.False);
        Assert.That(s.Layout.IsCameraAtPose(TabletopCameraPose.Binder), Is.True);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void RematchReusesConfirmedConfigurationThroughResultRoute()
    {
        using var s = new Scope();
        s.Launch();
        var setup = s.Composition.CurrentBinding.State.Setup;
        var terminal = s.Stop();
        Assert.That(s.Driver.TryNavigateResult(s.Driver.CurrentResultNavigation,
            PhysicalResultNavigationKind.Rematch, s.Mouse), Is.True);
        Assert.That(s.Composition.RefreshNow(), Is.True);
        Assert.That(s.Composition.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Match));
        Assert.That(s.Composition.CurrentBinding.State.Setup, Is.SameAs(setup));
        Assert.That(s.Host.MatchId, Is.Not.EqualTo(terminal.MatchId));
    }

    [Test]
    public void ExistingStandaloneMatchIsNotAdoptedOrStopped()
    {
        using var s = new Scope();
        s.Start();
        var match = s.Host.MatchId;
        s.Claim();
        Assert.That(s.Composition.RefreshNow(), Is.False);
        Assert.That(s.Host.MatchId, Is.EqualTo(match));
        Assert.That(s.Host.HasSession, Is.True);
        Assert.That(s.Driver.CurrentFrontEndState, Is.Null);
    }

    [Test]
    public void ExistingNonStrictFrontendRemainsCompatibleAndIsNotAdopted()
    {
        using var s = new Scope();
        s.Claim();
        Assert.That(s.Driver.TryCreateFrontEnd(s.Content), Is.True);
        var home = s.Driver.CurrentFrontEndState;
        Assert.That(s.Composition.RefreshNow(), Is.False);
        Assert.That(s.Driver.CurrentFrontEndState, Is.SameAs(home));
        var generation = s.Driver.FrontEndGeneration;
        Assert.That(s.Driver.TryOpenSetup(generation, home), Is.True);
        Assert.That(s.Driver.TryLaunch(generation, s.Driver.CurrentFrontEndState), Is.True);
        Assert.That(s.Host.HasSession, Is.True);
    }

    [Test]
    public void UnexpectedExternalSessionCannotAuthorizeStrictSetupNavigation()
    {
        using var s = new Scope();
        var state = s.OpenSetup();
        s.Start();
        Assert.That(s.Composition.RefreshNow(), Is.False);
        Assert.That(s.Driver.CurrentTabletopFrontEndState, Is.Null);
        Assert.That(s.Driver.TryLaunch(state.Generation, state.State), Is.False);
        Assert.That(s.Driver.BindTabletopFighterSeat(state.Generation, state.State, 0), Is.Null);
        s.Driver.RefreshNow();
        Assert.That(s.Driver.CurrentDecision, Is.Null);
        Assert.That(s.Host.HasSession, Is.True);
    }
}
#endif
