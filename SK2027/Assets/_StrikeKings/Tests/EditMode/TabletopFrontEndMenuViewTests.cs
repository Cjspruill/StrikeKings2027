#if UNITY_EDITOR
using System;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class TabletopFrontEndMenuViewTests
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
                Menu = Layout.gameObject.AddComponent<TabletopFrontEndMenuView>();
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
            Assert.That(Menu.RefreshNow(), Is.True);
            Assert.That(Menu.TryInvoke(Find(TabletopMenuKind.Play), 1, Mouse), Is.True);
            return Composition.CurrentBinding;
        }

        public TabletopMenuControl Find(TabletopMenuKind kind)
        {
            foreach (var c in Menu.Controls) if (c.Kind == kind) return c;
            Assert.Fail("Missing control: " + kind);
            return null;
        }

        public bool Has(TabletopMenuKind kind)
        {
            foreach (var c in Menu.Controls) if (c.Kind == kind) return true;
            return false;
        }

        public bool Change(TabletopMenuKind kind, int direction = 1)
            => Menu.TryInvoke(Find(kind), direction, Mouse);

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
    public void PassiveMenuHasNoCanvasAndNeverClaimsDriver()
    {
        using var s = new Scope();
        Assert.That(s.Composition.RefreshNow(), Is.False);
        Assert.That(s.Menu.RefreshNow(), Is.False);
        Assert.That(s.Menu.Controls, Is.Empty);
        Assert.That(s.Menu.ScreenCanvas, Is.Null);
        Assert.That(s.Driver.OwnsInput, Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void HomePlayOpensSetupButDoesNotLaunch()
    {
        using var s = new Scope();
        s.Claim();
        Assert.That(s.Composition.RefreshNow(), Is.True);
        Assert.That(s.Menu.RefreshNow(), Is.True);
        Assert.That(s.Menu.Controls.Count, Is.EqualTo(1));
        var play = s.Find(TabletopMenuKind.Play);
        Assert.That(s.Menu.TryInvoke(play, 1, s.Mouse), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
        Assert.That(s.Menu.TryInvoke(play, 1, s.Mouse), Is.False);
        Assert.That(s.Layout.IsCameraAtPose(TabletopCameraPose.Binder), Is.True);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void PlayerVsAiControlsReflectOnlySupportedSettings()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Has(TabletopMenuKind.Difficulty), Is.True);
        Assert.That(s.Has(TabletopMenuKind.HumanSeat), Is.True);
        Assert.That(s.Has(TabletopMenuKind.KeyboardSeat), Is.False);
        var setup = s.Menu.CurrentBinding.State.Setup;
        Assert.That(s.Change(TabletopMenuKind.Difficulty), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.Difficulty, Is.Not.EqualTo(setup.Difficulty));
        Assert.That(s.Change(TabletopMenuKind.HumanSeat), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.HumanSeat, Is.EqualTo(1 - setup.HumanSeat));
        Assert.That(s.Change(TabletopMenuKind.InputScheme), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.InputScheme, Is.EqualTo(MatchInputScheme.Gamepad));
        Assert.That(s.Change(TabletopMenuKind.InputScheme, -1), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.InputScheme, Is.EqualTo(MatchInputScheme.KeyboardMouse));
    }

    [Test]
    public void LocalModeShowsOnlyLocalSchemesAndMixedSeatWhenApplicable()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Change(TabletopMenuKind.Mode), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.Mode, Is.EqualTo(MatchMode.LocalPlayerVsPlayer));
        Assert.That(s.Has(TabletopMenuKind.Difficulty), Is.False);
        Assert.That(s.Has(TabletopMenuKind.HumanSeat), Is.False);
        Assert.That(s.Has(TabletopMenuKind.KeyboardSeat), Is.False);
        Assert.That(s.Menu.CurrentBinding.State.Setup.InputScheme, Is.EqualTo(MatchInputScheme.SharedKeyboardMouse));
        Assert.That(s.Change(TabletopMenuKind.InputScheme), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.InputScheme, Is.EqualTo(MatchInputScheme.TwoGamepads));
        Assert.That(s.Change(TabletopMenuKind.InputScheme), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.InputScheme, Is.EqualTo(MatchInputScheme.MixedKeyboardMouseAndGamepad));
        Assert.That(s.Has(TabletopMenuKind.KeyboardSeat), Is.True);
        Assert.That(s.Change(TabletopMenuKind.KeyboardSeat), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.KeyboardOnSecondSeat, Is.True);
        Assert.That(s.Change(TabletopMenuKind.InputScheme), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.InputScheme, Is.EqualTo(MatchInputScheme.SharedKeyboardMouse));
        Assert.That(s.Has(TabletopMenuKind.KeyboardSeat), Is.False);
    }

    [Test]
    public void SeedAndAnalyticsChangesUseExistingConfigurationWithoutConfirmingFighters()
    {
        using var s = new Scope();
        s.OpenSetup();
        var original = s.Menu.CurrentBinding.State.Setup;
        Assert.That(s.Change(TabletopMenuKind.Seed), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.Seed, Is.EqualTo(original.Seed + 1));
        Assert.That(s.Change(TabletopMenuKind.Seed, -1), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.Seed, Is.EqualTo(original.Seed));
        Assert.That(s.Change(TabletopMenuKind.Analytics), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.CaptureAnalytics, Is.EqualTo(!original.CaptureAnalytics));
        Assert.That(s.Menu.CurrentBinding.FirstFighterConfirmed, Is.False);
        Assert.That(s.Menu.CurrentBinding.SecondFighterConfirmed, Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void DefaultsAndOneFighterDoNotEnableLaunchOrExposeDefaultNames()
    {
        using var s = new Scope();
        s.OpenSetup();
        var launch = s.Find(TabletopMenuKind.Launch);
        Assert.That(launch.Available, Is.False);
        Assert.That(s.Menu.TryInvoke(launch, 1, s.Mouse), Is.False);
        var status = s.Menu.ScreenCanvas.transform.Find("Menu panel/Fighter confirmations").GetComponent<Text>();
        Assert.That(status.text, Is.EqualTo("Player 1: Not selected\nPlayer 2: Not selected"));
        s.Confirm(0);
        Assert.That(s.Menu.RefreshNow(), Is.True);
        Assert.That(s.Find(TabletopMenuKind.Launch).Available, Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void BothExplicitConfirmationsEnableLaunchAndMenuRetiresOnMatch()
    {
        using var s = new Scope();
        s.OpenSetup();
        var old = s.Find(TabletopMenuKind.Launch);
        s.Confirm(0);
        s.Confirm(1);
        Assert.That(s.Menu.RefreshNow(), Is.True);
        var launch = s.Find(TabletopMenuKind.Launch);
        Assert.That(launch.Available, Is.True);
        Assert.That(s.Menu.TryInvoke(old, 1, s.Mouse), Is.False);
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Menu.TryInvoke(launch, 1, s.Mouse), Is.True);
        Assert.That(s.Host.HasSession, Is.True);
        Assert.That(s.Menu.CurrentBinding, Is.Null);
        Assert.That(s.Menu.ScreenCanvas, Is.Null);
        Assert.That(s.Composition.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Match));
        Assert.That(s.Menu.TryInvoke(launch, 1, s.Mouse), Is.False);
    }

    [Test]
    public void ChangingAssignmentInvalidatesConfirmedSelectionsAndDisablesLaunch()
    {
        using var s = new Scope();
        s.OpenSetup();
        s.Confirm(0);
        s.Confirm(1);
        Assert.That(s.Menu.RefreshNow(), Is.True);
        Assert.That(s.Find(TabletopMenuKind.Launch).Available, Is.True);
        Assert.That(s.Change(TabletopMenuKind.Mode), Is.True);
        Assert.That(s.Find(TabletopMenuKind.Launch).Available, Is.False);
        Assert.That(s.Menu.CurrentBinding.FirstFighterConfirmed, Is.False);
        Assert.That(s.Menu.CurrentBinding.SecondFighterConfirmed, Is.False);
    }

    [Test]
    public void KeyboardAndControllerNavigateSkipDisabledLaunchAndBack()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Menu.SelectedIndex, Is.EqualTo(0));
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Previous, s.Keyboard), Is.True);
        Assert.That(s.Menu.Controls[s.Menu.SelectedIndex].Kind, Is.EqualTo(TabletopMenuKind.BackHome));
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Previous, s.Gamepad), Is.True);
        Assert.That(s.Menu.Controls[s.Menu.SelectedIndex].Kind, Is.EqualTo(TabletopMenuKind.Analytics));
        bool old = s.Menu.CurrentBinding.State.Setup.CaptureAnalytics;
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Right, s.Keyboard), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Setup.CaptureAnalytics, Is.EqualTo(!old));
        Assert.That(s.Menu.Controls[s.Menu.SelectedIndex].Kind, Is.EqualTo(TabletopMenuKind.Analytics));
        Assert.That(s.Menu.TryNavigate(ReleaseShellCommand.Back, s.Gamepad), Is.True);
        Assert.That(s.Menu.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Home));
    }

    [Test]
    public void RefreshKeepsExactControlAndCanvasUntilSetupChanges()
    {
        using var s = new Scope();
        s.OpenSetup();
        var canvas = s.Menu.ScreenCanvas;
        var control = s.Find(TabletopMenuKind.Mode);
        for (int i = 0; i < 5; i++)
        {
            Assert.That(s.Composition.RefreshNow(), Is.True);
            Assert.That(s.Menu.RefreshNow(), Is.True);
        }
        Assert.That(s.Menu.ScreenCanvas, Is.SameAs(canvas));
        Assert.That(s.Find(TabletopMenuKind.Mode), Is.SameAs(control));
        Assert.That(s.Change(TabletopMenuKind.Seed), Is.True);
        Assert.That(s.Menu.TryInvoke(control, 1, s.Mouse), Is.False);
        Assert.That(s.Menu.CurrentBinding.State.Setup.Mode, Is.EqualTo(MatchMode.PlayerVsAI));
    }

    [Test]
    public void FocusAndRenderOptOutInvalidateHistoricalControls()
    {
        using var s = new Scope();
        s.OpenSetup();
        var old = s.Find(TabletopMenuKind.Mode);
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.Menu.CurrentBinding, Is.Null);
        Assert.That(s.Menu.RefreshNow(), Is.False);
        Assert.That(s.Menu.ScreenCanvas, Is.Null);
        s.Driver.SetPresentationFocus(true);
        Assert.That(s.Composition.RefreshNow(), Is.True);
        Assert.That(s.Menu.RefreshNow(), Is.True);
        Assert.That(s.Menu.TryInvoke(old, 1, s.Mouse), Is.False);
        var next = s.Find(TabletopMenuKind.Mode);
        s.Menu.SetRenderMenu(false);
        Assert.That(s.Menu.ScreenCanvas, Is.Null);
        Assert.That(s.Composition.CurrentBinding, Is.Not.Null);
        s.Menu.SetRenderMenu(true);
        Assert.That(s.Menu.RefreshNow(), Is.True);
        Assert.That(s.Menu.TryInvoke(next, 1, s.Mouse), Is.False);
    }

    [Test]
    public void DisconnectedAndNullDeviceCannotChangeSettings()
    {
        using var s = new Scope();
        s.OpenSetup();
        var state = s.Menu.CurrentBinding;
        var choice = s.Find(TabletopMenuKind.Mode);
        InputSystem.RemoveDevice(s.Mouse);
        Assert.That(s.Menu.TryInvoke(choice, 1, s.Mouse), Is.False);
        Assert.That(s.Menu.TryInvoke(choice, 1, null), Is.False);
        Assert.That(s.Menu.CurrentBinding, Is.SameAs(state));
    }

    [Test]
    public void SetupCanvasHasOnlyEnabledPointerTargetsAndNonblockingLabels()
    {
        using var s = new Scope();
        s.OpenSetup();
        var canvas = s.Menu.ScreenCanvas;
        Assert.That(canvas.GetComponent<GraphicRaycaster>(), Is.Not.Null);
        var panel = canvas.transform.Find("Menu panel");
        Assert.That(panel.GetComponent<Image>().raycastTarget, Is.False);
        var launch = panel.Find(TabletopMenuKind.Launch.ToString());
        Assert.That(launch.GetComponent<Image>().raycastTarget, Is.False);
        Assert.That(launch.GetComponent<ReleasePointerControl>(), Is.Null);
        foreach (var label in canvas.GetComponentsInChildren<Text>())
            Assert.That(label.raycastTarget, Is.False);
        Assert.That(panel.Find("Mode/Previous").GetComponent<ReleasePointerControl>(), Is.Not.Null);
    }

    [Test]
    public void ResultsOwnNavigationAndReturningToSetupRestoresLockedMenu()
    {
        using var s = new Scope();
        s.OpenSetup();
        s.Confirm(0); s.Confirm(1);
        Assert.That(s.Menu.RefreshNow(), Is.True);
        Assert.That(s.Change(TabletopMenuKind.Launch), Is.True);
        s.Stop();
        Assert.That(s.Menu.RefreshNow(), Is.False);
        Assert.That(s.Composition.CurrentBinding.State.Screen, Is.EqualTo(ReleaseFrontEndScreen.Results));
        Assert.That(s.Driver.TryNavigateResult(s.Driver.CurrentResultNavigation,
            PhysicalResultNavigationKind.ReturnToSetup, s.Mouse), Is.True);
        Assert.That(s.Composition.RefreshNow(), Is.True);
        Assert.That(s.Menu.RefreshNow(), Is.True);
        Assert.That(s.Find(TabletopMenuKind.Launch).Available, Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }
}
#endif
