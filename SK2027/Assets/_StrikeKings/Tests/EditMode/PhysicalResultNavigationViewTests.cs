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

public sealed class PhysicalResultNavigationViewTests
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
        public readonly PhysicalMatchResultView Summary;
        public readonly PhysicalResultNavigationView View;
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
                Root = new GameObject("Terminal result host");
                Host = Root.AddComponent<ReleaseMatchSceneHost>();
                Driver = Root.AddComponent<PresentationLifecycleDriver>();
                Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Assert.That(Content, Is.Not.Null);
                Layout = TabletopPreviewMenu.CreateHierarchy();
                Template = PhysicalCardPreviewMenu.CreateHierarchy();
                Board = Layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
                Summary = Layout.gameObject.AddComponent<PhysicalMatchResultView>();
                View = Layout.gameObject.AddComponent<PhysicalResultNavigationView>();
                Assert.That(Board.TryConfigure(Driver, Layout, Template), Is.True);
                Board.SetRenderPublicZones(true);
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
            Assert.That(Summary.RefreshNow(), Is.True);
            return Host.LastResult;
        }

        public void Claim()
            => Assert.That(Driver.TryClaimInput(), Is.True);

        public void StartFrontEnd()
        {
            Claim();
            Assert.That(Driver.TryCreateFrontEnd(Content), Is.True);
            var generation = Driver.FrontEndGeneration;
            Assert.That(Driver.TryOpenSetup(generation, Driver.CurrentFrontEndState), Is.True);
            Assert.That(Driver.TryLaunch(generation, Driver.CurrentFrontEndState), Is.True);
        }

        public PhysicalResultNavigationControl Find(PhysicalResultNavigationKind kind)
        {
            foreach (var action in View.Controls)
                if (action.Kind == kind) return action;
            Assert.Fail("Missing result action: " + kind);
            return null;
        }

        public void Dispose()
        {
            if (View != null) View.ClearOwnedVisuals();
            if (Summary != null) Summary.ClearOwnedVisuals();
            if (Board != null) Board.ClearOwnedViews();
            if (Host != null) Host.TryStopMatch();
            if (Root != null) Object.DestroyImmediate(Root);
            if (Layout != null) Object.DestroyImmediate(Layout.gameObject);
            if (Template != null) Object.DestroyImmediate(Template.gameObject);
            input.TearDown();
        }
    }

    [Test]
    public void IdleActiveAndPassiveResultNeverOfferNavigation()
    {
        using var s = new Scope();
        Assert.That(s.View.RefreshNow(), Is.False);
        s.Start();
        Assert.That(s.View.RefreshNow(), Is.False);
        s.Stop();
        Assert.That(s.Summary.CurrentResult, Is.Not.Null);
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.Controls, Is.Empty);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        Assert.That(s.Driver.CurrentResultNavigation, Is.Null);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void StandaloneRematchCreatesNewMatchAndRetiresResultAndControls()
    {
        using var s = new Scope();
        s.Claim();
        s.Start();
        var terminal = s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.Controls.Count, Is.EqualTo(1));
        var old = s.Find(PhysicalResultNavigationKind.Rematch);
        var binding = s.View.CurrentBinding;
        Assert.That(binding.Result, Is.SameAs(terminal));
        Assert.That(binding.CanReturnToMenus, Is.False);
        Assert.That(s.View.TryInvoke(old, s.Mouse), Is.True);
        Assert.That(s.Host.HasSession, Is.True);
        Assert.That(s.Host.MatchId, Is.Not.EqualTo(terminal.MatchId));
        Assert.That(s.Host.LastResult, Is.Null);
        Assert.That(s.Summary.CurrentResult, Is.Null);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        Assert.That(s.Driver.CurrentResultNavigation, Is.Null);
        Assert.That(s.View.TryInvoke(old, s.Mouse), Is.False);
        Assert.That(s.Driver.TryNavigateResult(binding, PhysicalResultNavigationKind.Rematch, s.Mouse), Is.False);
    }

    [Test]
    public void FrontEndRematchRetainsSetupAndUsesSameHost()
    {
        using var s = new Scope();
        s.StartFrontEnd();
        var setup = s.Driver.CurrentFrontEndState.Setup;
        var terminal = s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.Controls.Count, Is.EqualTo(3));
        Assert.That(s.View.TryInvoke(s.Find(PhysicalResultNavigationKind.Rematch), s.Gamepad), Is.True);
        Assert.That(s.Driver.CurrentFrontEndState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Match));
        Assert.That(s.Driver.CurrentFrontEndState.Setup, Is.SameAs(setup));
        Assert.That(s.Host.MatchId, Is.Not.EqualTo(terminal.MatchId));
        Assert.That(s.Driver.CurrentFrontEndState.MatchId, Is.EqualTo(s.Host.MatchId));
        Assert.That(s.View.Controls, Is.Empty);
    }

    [TestCase(PhysicalResultNavigationKind.ReturnToSetup, ReleaseFrontEndScreen.Setup)]
    [TestCase(PhysicalResultNavigationKind.ReturnHome, ReleaseFrontEndScreen.Home)]
    public void FrontEndDepartureRetainsSetupAndHidesHistoricalResult(
        PhysicalResultNavigationKind action, ReleaseFrontEndScreen destination)
    {
        using var s = new Scope();
        s.StartFrontEnd();
        var setup = s.Driver.CurrentFrontEndState.Setup;
        var terminal = s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        var old = s.Find(action);
        Assert.That(s.View.TryInvoke(old, s.Keyboard), Is.True);
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.Host.LastResult, Is.SameAs(terminal));
        Assert.That(s.Driver.CurrentFrontEndState.Screen, Is.EqualTo(destination));
        Assert.That(s.Driver.CurrentFrontEndState.Setup, Is.SameAs(setup));
        Assert.That(s.View.ScreenCanvas, Is.Null);
        Assert.That(s.Summary.CurrentResult, Is.Null);
        Assert.That(s.View.TryInvoke(old, s.Mouse), Is.False);
    }

    [Test]
    public void StandaloneCannotNavigateToUncreatedMenus()
    {
        using var s = new Scope();
        s.Claim();
        s.Start();
        var terminal = s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        var binding = s.View.CurrentBinding;
        Assert.That(s.Driver.TryNavigateResult(binding, PhysicalResultNavigationKind.ReturnToSetup, s.Mouse), Is.False);
        Assert.That(s.Driver.TryNavigateResult(binding, PhysicalResultNavigationKind.ReturnHome, s.Mouse), Is.False);
        Assert.That(s.Driver.CurrentFrontEndState, Is.Null);
        Assert.That(s.Host.LastResult, Is.SameAs(terminal));
        Assert.That(s.View.CurrentBinding, Is.SameAs(binding));
    }

    [Test]
    public void RepeatedRefreshPreservesCanvasAndExactControls()
    {
        using var s = new Scope();
        s.Claim();
        s.Start();
        s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        var canvas = s.View.ScreenCanvas;
        var binding = s.View.CurrentBinding;
        var control = s.Find(PhysicalResultNavigationKind.Rematch);
        Assert.That(canvas.GetComponent<GraphicRaycaster>(), Is.Not.Null);
        Assert.That(canvas.GetComponentsInChildren<ReleasePointerControl>().Length, Is.EqualTo(1));
        foreach (var label in canvas.GetComponentsInChildren<Text>())
            Assert.That(label.raycastTarget, Is.False);
        Assert.That(s.Summary.ScreenCanvas.GetComponent<GraphicRaycaster>(), Is.Null);
        for (int i = 0; i < 5; i++)
        {
            s.Driver.RefreshNow(); // no live board; binding must remain stable
            Assert.That(s.View.RefreshNow(), Is.True);
        }
        Assert.That(s.View.ScreenCanvas, Is.SameAs(canvas));
        Assert.That(s.View.CurrentBinding, Is.SameAs(binding));
        Assert.That(s.Find(PhysicalResultNavigationKind.Rematch), Is.SameAs(control));
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void FocusLossAndReclaimInvalidateBothViewAndDriverTokens()
    {
        using var s = new Scope();
        s.Claim();
        s.Start();
        s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        var old = s.Find(PhysicalResultNavigationKind.Rematch);
        var binding = s.View.CurrentBinding;
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.View.CurrentBinding, Is.Null);
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        s.Driver.SetPresentationFocus(true);
        Assert.That(s.Summary.RefreshNow(), Is.True);
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.CurrentBinding, Is.Not.SameAs(binding));
        Assert.That(s.View.TryInvoke(old, s.Mouse), Is.False);
        Assert.That(s.Driver.TryNavigateResult(binding, PhysicalResultNavigationKind.Rematch, s.Mouse), Is.False);
        var afterFocus = s.View.CurrentBinding;
        s.Driver.ReleaseInput();
        s.Claim();
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.CurrentBinding, Is.Not.SameAs(afterFocus));
        Assert.That(s.Driver.TryNavigateResult(afterFocus, PhysicalResultNavigationKind.Rematch, s.Mouse), Is.False);
    }

    [Test]
    public void DisconnectedDeviceAndNullDeviceCannotReplay()
    {
        using var s = new Scope();
        s.Claim();
        s.Start();
        var terminal = s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        var action = s.Find(PhysicalResultNavigationKind.Rematch);
        InputSystem.RemoveDevice(s.Mouse);
        Assert.That(s.View.TryInvoke(action, s.Mouse), Is.False);
        Assert.That(s.View.TryInvoke(action, null), Is.False);
        Assert.That(s.Host.LastResult, Is.SameAs(terminal));
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void DisabledSummaryOrNavigationRetiresButtonEvenIfResultReturns()
    {
        using var s = new Scope();
        s.Claim();
        s.Start();
        s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        var old = s.Find(PhysicalResultNavigationKind.Rematch);
        s.Summary.SetRenderResult(false);
        Assert.That(s.View.RefreshNow(), Is.False);
        s.Summary.SetRenderResult(true);
        Assert.That(s.Summary.RefreshNow(), Is.True);
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.TryInvoke(old, s.Mouse), Is.False);
        var second = s.Find(PhysicalResultNavigationKind.Rematch);
        s.View.SetRenderNavigation(false);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        Assert.That(s.Summary.CurrentResult, Is.Not.Null);
        s.View.SetRenderNavigation(true);
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.TryInvoke(second, s.Mouse), Is.False);
    }

    [Test]
    public void OldResultControlCannotReplayDifferentTerminalMatch()
    {
        using var s = new Scope();
        s.Claim();
        s.Start();
        var first = s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        var old = s.Find(PhysicalResultNavigationKind.Rematch);
        Assert.That(s.Host.TryReplayLastMatch(first), Is.True, s.Host.LastError);
        var next = s.Stop();
        Assert.That(next.MatchId, Is.Not.EqualTo(first.MatchId));
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.TryInvoke(old, s.Mouse), Is.False);
        Assert.That(s.View.CurrentBinding.Result, Is.SameAs(next));
    }
}
#endif
