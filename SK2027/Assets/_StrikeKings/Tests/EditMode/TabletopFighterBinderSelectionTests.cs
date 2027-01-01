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

public sealed class TabletopFighterBinderSelectionTests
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
    public void ChoosingSeatAndCardDoesNotConfirmUntilExplicitAction()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        var selected = s.Choose(0);
        Assert.That(selected.Seat, Is.Zero);
        Assert.That(s.Binder.CurrentCandidate, Is.Null);
        Assert.That(s.Binder.TryConfirmSelection(selected, null, s.Mouse), Is.False);
        Assert.That(s.Binder.TrySelectSlot(selected, 8, s.Mouse), Is.False);
        var chosen = s.Stage(selected, 2);
        Assert.That(chosen.FighterId, Is.EqualTo(s.Composition.Fighters[2].FighterId));
        Assert.That(s.Composition.CurrentBinding, Is.SameAs(setup));
        Assert.That(s.Find(TabletopMenuKind.Launch).Available, Is.False);
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Binder.TryConfirmSelection(selected, chosen, s.Mouse), Is.True);
        Assert.That(s.Composition.CurrentBinding.FirstFighterConfirmed, Is.True);
        Assert.That(s.Composition.CurrentBinding.SecondFighterConfirmed, Is.False);
        Assert.That(s.Composition.CurrentBinding.State.Setup.PlayerOneFighterId, Is.EqualTo(chosen.FighterId));
        Assert.That(s.Binder.SelectionCanvas, Is.Null);
        Assert.That(s.Find(TabletopMenuKind.Launch).Available, Is.False);
    }

    [Test]
    public void TwoExplicitConfirmationsEnableMenuLaunchWithExactFighters()
    {
        using var s = new Scope();
        s.OpenSetup();
        string first = s.Complete(0, 2);
        string second = s.Complete(1, 3);
        Assert.That(s.Composition.CurrentBinding.CanLaunch, Is.True);
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Menu.TryInvoke(s.Find(TabletopMenuKind.Launch), 1, s.Mouse), Is.True);
        Assert.That(s.Host.HasSession, Is.True);
        var frame = s.Driver.RefreshNow();
        Assert.That(frame.Board.PlayerOne.PublicState.FighterId, Is.EqualTo(first));
        Assert.That(frame.Board.PlayerTwo.PublicState.FighterId, Is.EqualTo(second));
        Assert.That(s.Binder.RefreshNow(), Is.False);
    }

    [Test]
    public void CandidateReplacementInvalidatesOldConfirmCallback()
    {
        using var s = new Scope();
        s.OpenSetup();
        var selected = s.Choose(1);
        var old = s.Stage(selected, 0);
        var next = s.Stage(selected, 1);
        Assert.That(s.Binder.TryConfirmSelection(selected, old, s.Mouse), Is.False);
        Assert.That(s.Binder.CurrentCandidate, Is.SameAs(next));
        Assert.That(s.Binder.TryConfirmSelection(selected, next, s.Mouse), Is.True);
        Assert.That(s.Composition.CurrentBinding.SecondFighterConfirmed, Is.True);
        Assert.That(s.Binder.TryConfirmSelection(selected, next, s.Mouse), Is.False);
    }

    [Test]
    public void CancelPreservesPreviouslyConfirmedFighterAndRejectsStaleSelection()
    {
        using var s = new Scope();
        s.OpenSetup();
        string id = s.Complete(0, 0);
        var selected = s.Choose(0);
        var chosen = s.Stage(selected, 3);
        Assert.That(s.Binder.TryCancelSelection(selected, s.Mouse), Is.True);
        Assert.That(s.Binder.TryConfirmSelection(selected, chosen, s.Mouse), Is.False);
        Assert.That(s.Composition.CurrentBinding.FirstFighterConfirmed, Is.True);
        Assert.That(s.Composition.CurrentBinding.State.Setup.PlayerOneFighterId, Is.EqualTo(id));
        var next = s.Choose(1);
        Assert.That(s.Binder.TryCancelSelection(selected, s.Mouse), Is.False);
        Assert.That(s.Binder.CurrentSelection, Is.SameAs(next));
    }

    [Test]
    public void ConfirmedSeatCanBeChangedWithoutChangingOtherSeat()
    {
        using var s = new Scope();
        s.OpenSetup();
        s.Complete(0, 0);
        string second = s.Complete(1, 1);
        string next = s.Complete(0, 4);
        Assert.That(s.Composition.CurrentBinding.State.Setup.PlayerOneFighterId, Is.EqualTo(next));
        Assert.That(s.Composition.CurrentBinding.State.Setup.PlayerTwoFighterId, Is.EqualTo(second));
        Assert.That(s.Composition.CurrentBinding.CanLaunch, Is.True);
    }

    [Test]
    public void ModalNavigationDelegatesKeyboardAndControllerWithoutChangingSettings()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        var selected = s.Choose(0);
        Assert.That(s.Menu.TryInvoke(s.Find(TabletopMenuKind.Mode), 1, s.Mouse), Is.False);
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Right, s.Keyboard), Is.True);
        Assert.That(s.Binder.FocusedSlot, Is.EqualTo(1));
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Next, s.Gamepad), Is.True);
        Assert.That(s.Binder.FocusedSlot, Is.EqualTo(4));
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Activate, s.Gamepad), Is.True);
        Assert.That(s.Binder.CurrentCandidate.Slot, Is.EqualTo(4));
        Assert.That(s.Composition.CurrentBinding, Is.SameAs(setup));
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Left, s.Keyboard), Is.True);
        Assert.That(s.Binder.CurrentCandidate, Is.Null);
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Activate, s.Keyboard), Is.True);
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Activate, s.Keyboard), Is.True);
        Assert.That(s.Composition.CurrentBinding.FirstFighterConfirmed, Is.True);
        Assert.That(s.Binder.CurrentSelection, Is.Null);
    }

    [Test]
    public void EscapeCancelsSelectionBeforeBackCanLeaveSetup()
    {
        using var s = new Scope();
        s.OpenSetup();
        s.Choose(1);
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Back, s.Keyboard), Is.True);
        Assert.That(s.Binder.CurrentSelection, Is.Null);
        Assert.That(s.Composition.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Back, s.Keyboard), Is.True);
        Assert.That(s.Composition.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
    }

    [Test]
    public void PhysicalSlotAndConfirmPointerRequireSeparatePresses()
    {
        using var s = new Scope();
        s.OpenSetup();
        var selected = s.Choose(0);
        Assert.That(s.Binder.TryGetPocket(selected.Page, 2, out var pocket), Is.True);
        Assert.That(pocket.GetComponent<BoxCollider>().enabled, Is.True);
        Assert.That(s.Binder.TryGetPocket(selected.Page, 8, out var empty), Is.True);
        Assert.That(empty.GetComponent<ReleasePointerControl>(), Is.Null);
        var confirm = s.Binder.SelectionCanvas.transform.Find("Confirm fighter panel/Confirm fighter");
        Assert.That(confirm.GetComponent<ReleasePointerControl>(), Is.Null);
        GameObject fixtureEvents = null;
        var events = EventSystem.current;
        if (events == null)
        {
            fixtureEvents = new GameObject("Binder pointer fixture", typeof(EventSystem));
            events = fixtureEvents.GetComponent<EventSystem>();
        }
        try
        {
            var data = new ExtendedPointerEventData(events)
            {
                device = s.Mouse, pointerId = s.Mouse.deviceId,
                button = PointerEventData.InputButton.Left
            };
            var pointer = pocket.GetComponent<ReleasePointerControl>();
            Assert.That(pointer, Is.Not.Null);
            pointer.OnPointerDown(data);
            pointer.OnPointerClick(data);
            Assert.That(s.Binder.CurrentCandidate.Slot, Is.EqualTo(2));
            Assert.That(s.Composition.CurrentBinding.FirstFighterConfirmed, Is.False);
            confirm = s.Binder.SelectionCanvas.transform.Find("Confirm fighter panel/Confirm fighter");
            var confirmPointer = confirm.GetComponent<ReleasePointerControl>();
            Assert.That(confirmPointer, Is.Not.Null);
            confirmPointer.OnPointerDown(data);
            confirmPointer.OnPointerClick(data);
            Assert.That(s.Composition.CurrentBinding.FirstFighterConfirmed, Is.True);
            Assert.That(s.Binder.SelectionCanvas, Is.Null);
        }
        finally { if (fixtureEvents != null) Object.DestroyImmediate(fixtureEvents); }
    }

    [Test]
    public void SetupChangeRetiresSelectionAndItsCandidate()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        var selected = s.Choose(0);
        var chosen = s.Stage(selected, 1);
        Assert.That(s.Composition.TryConfigureSetup(setup, setup.State.Setup.With(seed: 456)), Is.True);
        Assert.That(s.Binder.CurrentSelection, Is.Null);
        Assert.That(s.Binder.RefreshNow(), Is.True);
        Assert.That(s.Binder.TryConfirmSelection(selected, chosen, s.Mouse), Is.False);
        Assert.That(s.Binder.SelectionCanvas, Is.Null);
        Assert.That(s.Composition.CurrentBinding.FirstFighterConfirmed, Is.False);
    }

    [Test]
    public void CompositionTokenReplacementDoesNotLetOldViewRevokeNewToken()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        var selected = s.Choose(0);
        var chosen = s.Stage(selected, 1);
        var newToken = s.Composition.BindFighterSeat(setup, 1);
        Assert.That(newToken, Is.Not.Null);
        Assert.That(s.Binder.CurrentSelection, Is.Null);
        Assert.That(s.Binder.RefreshNow(), Is.True);
        Assert.That(s.Binder.TryConfirmSelection(selected, chosen, s.Mouse), Is.False);
        Assert.That(s.Composition.TryConfirmFighter(setup, newToken, 1, setup.State.Setup.PlayerTwoFighterId), Is.True);
    }

    [Test]
    public void DisableMenuCancelsSelectionAndDisarmsPocketPointers()
    {
        using var s = new Scope();
        s.OpenSetup();
        var selected = s.Choose(0);
        var chosen = s.Stage(selected, 1);
        Assert.That(s.Binder.TryGetPocket(selected.Page, 1, out var pocket), Is.True);
        s.Menu.SetPresentationEnabled(false);
        Assert.That(s.Binder.CurrentSelection, Is.Null);
        Assert.That(pocket.GetComponent<BoxCollider>().enabled, Is.False);
        Assert.That(s.Binder.TryConfirmSelection(selected, chosen, s.Mouse), Is.False);
        Assert.That(s.Binder.SelectionCanvas, Is.Null);
    }

    [Test]
    public void LossOfInputOwnershipRetiresStagedCandidate()
    {
        using var s = new Scope();
        s.OpenSetup();
        var selected = s.Choose(0);
        var chosen = s.Stage(selected, 1);
        s.Driver.ReleaseInput();
        Assert.That(s.Binder.CurrentSelection, Is.Null);
        Assert.That(s.Binder.TryConfirmSelection(selected, chosen, s.Mouse), Is.False);
        Assert.That(s.Binder.RefreshNow(), Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void SinglePageCannotWrapOrLoseActiveSelection()
    {
        using var s = new Scope();
        s.OpenSetup();
        var selected = s.Choose(1);
        var chosen = s.Stage(selected, 1);
        Assert.That(s.Binder.TryTurnPage(selected.Page, 1, s.Mouse), Is.False);
        Assert.That(s.Binder.TryTurnPage(selected.Page, -1, s.Mouse), Is.False);
        Assert.That(s.Binder.CurrentSelection, Is.SameAs(selected));
        Assert.That(s.Binder.CurrentCandidate, Is.SameAs(chosen));
    }

    [Test]
    public void DisconnectedDeviceCannotStageOrConfirm()
    {
        using var s = new Scope();
        s.OpenSetup();
        var selected = s.Choose(0);
        var chosen = s.Stage(selected, 1);
        InputSystem.RemoveDevice(s.Mouse);
        Assert.That(s.Binder.TrySelectSlot(selected, 2, s.Mouse), Is.False);
        Assert.That(s.Binder.TryConfirmSelection(selected, chosen, s.Mouse), Is.False);
        Assert.That(s.Binder.TryCancelSelection(selected, s.Mouse), Is.False);
        Assert.That(s.Composition.CurrentBinding.FirstFighterConfirmed, Is.False);
    }
}
#endif
