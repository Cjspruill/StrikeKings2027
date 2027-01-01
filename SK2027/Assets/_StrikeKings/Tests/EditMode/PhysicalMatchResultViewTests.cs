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

public sealed class PhysicalMatchResultViewTests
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
        public readonly PhysicalMatchResultView View;
        public readonly ReleaseMatchContent Content;

        public Scope()
        {
            input.Setup();
            try
            {
                InputSystem.AddDevice<Keyboard>();
                InputSystem.AddDevice<Mouse>();
                Root = new GameObject("Terminal result host");
                Host = Root.AddComponent<ReleaseMatchSceneHost>();
                Driver = Root.AddComponent<PresentationLifecycleDriver>();
                Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Assert.That(Content, Is.Not.Null);
                Layout = TabletopPreviewMenu.CreateHierarchy();
                Template = PhysicalCardPreviewMenu.CreateHierarchy();
                Board = Layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
                View = Layout.gameObject.AddComponent<PhysicalMatchResultView>();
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
            return Host.LastResult;
        }

        public void Dispose()
        {
            if (View != null) View.ClearOwnedVisuals();
            if (Board != null) Board.ClearOwnedViews();
            if (Host != null) Host.TryStopMatch();
            if (Root != null) Object.DestroyImmediate(Root);
            if (Layout != null) Object.DestroyImmediate(Layout.gameObject);
            if (Template != null) Object.DestroyImmediate(Template.gameObject);
            input.TearDown();
        }
    }

    [Test]
    public void IdleAndActiveMatchHaveNoResult()
    {
        using var s = new Scope();
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        s.Start();
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.CurrentResult, Is.Null);
        Assert.That(s.Host.HasSession, Is.True);
    }

    [Test]
    public void AbortRetainsExactPublicResultAfterBoardTeardown()
    {
        using var s = new Scope();
        s.Start();
        var terminal = s.Stop();
        Assert.That(terminal.Status, Is.EqualTo(MatchStatus.Aborted));
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.AppliedResult, Is.SameAs(terminal));
        var result = s.View.CurrentResult;
        Assert.That(result.MatchId, Is.EqualTo(terminal.MatchId));
        Assert.That(result.Status, Is.EqualTo(MatchStatus.Aborted));
        Assert.That(result.WinnerSeatIndex, Is.Null);
        Assert.That(result.Headline, Is.EqualTo("Match aborted"));
        Assert.That(result.ReasonText, Is.Empty);
        Assert.That(result.ProgressText, Is.EqualTo("Round " + terminal.RoundNumber + "  |  Turn " + terminal.TurnNumber));
        Assert.That(result.PlayerOneText, Does.Contain(terminal.PlayerOne.FighterName));
        Assert.That(result.PlayerTwoText, Does.Contain(terminal.PlayerTwo.FighterName));
        Assert.That(result.PlayerOneText, Does.Contain(terminal.PlayerOne.Durability + " / " + terminal.PlayerOne.MaxDurability));
        Assert.That(result.PlayerTwoText, Does.Contain(terminal.PlayerTwo.Durability + " / " + terminal.PlayerTwo.MaxDurability));
        Assert.That(s.Driver.OwnsInput, Is.False);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ActualResourceVictoryMapsWinnerToPhysicalSeat(int winnerSeat)
    {
        using var s = new Scope();
        s.Start();
        // Fixture-only authoritative resource resolution, not a fabricated result.
        var controller = s.Host.OwnedSession.Session.Controller;
        var defeated = winnerSeat == 0 ? controller.PlayerTwo : controller.PlayerOne;
        var transaction = defeated.ResourceResolver.TryApplyDamage(defeated.Durability.CurrentDurability);
        Assert.That(transaction.Success, Is.True);
        Assert.That(controller.VictoryResolver.ResolveResourceVictory(defeated, transaction).Success, Is.True);
        var terminal = s.Stop();
        Assert.That(terminal.Status, Is.EqualTo(MatchStatus.Completed));
        Assert.That(s.View.RefreshNow(), Is.True);
        var result = s.View.CurrentResult;
        Assert.That(result.WinnerSeatIndex, Is.EqualTo(winnerSeat));
        var winner = winnerSeat == 0 ? terminal.PlayerOne : terminal.PlayerTwo;
        Assert.That(result.Headline, Is.EqualTo("P" + (winnerSeat + 1) + " " + winner.FighterName + " wins"));
        Assert.That(result.ReasonText, Is.EqualTo("Durability Depleted"));
    }

    [Test]
    public void RepeatedRefreshKeepsOneCanvasAndDoesNotClaimInput()
    {
        using var s = new Scope();
        s.Start();
        s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        var canvas = s.View.ScreenCanvas;
        var summary = s.View.CurrentResult;
        Assert.That(canvas, Is.Not.Null);
        Assert.That(canvas.GetComponent<GraphicRaycaster>(), Is.Null);
        Assert.That(canvas.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
        Assert.That(canvas.GetComponent<CanvasGroup>().interactable, Is.False);
        foreach (var graphic in canvas.GetComponentsInChildren<Graphic>())
            Assert.That(graphic.raycastTarget, Is.False);
        for (int i = 0; i < 5; i++) Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.ScreenCanvas, Is.SameAs(canvas));
        Assert.That(s.View.CurrentResult, Is.SameAs(summary));
        Assert.That(s.Driver.OwnsInput, Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void ExplicitReplayInvalidatesOldResultBeforeRefresh()
    {
        using var s = new Scope();
        s.Start();
        var terminal = s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.Host.TryReplayLastMatch(terminal), Is.True, s.Host.LastError);
        Assert.That(s.Host.MatchId, Is.Not.EqualTo(terminal.MatchId));
        Assert.That(s.View.AppliedResult, Is.Null);
        Assert.That(s.View.CurrentResult, Is.Null);
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        var next = s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.AppliedResult, Is.SameAs(next));
    }

    [Test]
    public void DisableAndOptOutClearAndRestoreOnlyCurrentResult()
    {
        using var s = new Scope();
        s.Start();
        var terminal = s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        s.View.enabled = false;
        Assert.That(s.View.CurrentResult, Is.Null);
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        s.View.enabled = true;
        Assert.That(s.View.RefreshNow(), Is.True);
        s.View.SetRenderResult(false);
        Assert.That(s.View.CurrentResult, Is.Null);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        s.View.SetRenderResult(true);
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.View.AppliedResult, Is.SameAs(terminal));
    }

    [Test]
    public void BoardOptOutAndDriverFocusLossInvalidateResult()
    {
        using var s = new Scope();
        s.Start();
        s.Stop();
        Assert.That(s.View.RefreshNow(), Is.True);
        s.Board.SetRenderPublicZones(false);
        Assert.That(s.View.CurrentResult, Is.Null);
        Assert.That(s.View.RefreshNow(), Is.False);
        s.Board.SetRenderPublicZones(true);
        Assert.That(s.View.RefreshNow(), Is.True);
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.View.CurrentResult, Is.Null);
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        s.Driver.SetPresentationFocus(true);
        Assert.That(s.View.RefreshNow(), Is.True);
    }

    [Test]
    public void FrontEndReturnToSetupHidesRetainedResult()
    {
        using var s = new Scope();
        Assert.That(s.Driver.TryClaimInput(), Is.True);
        Assert.That(s.Driver.TryCreateFrontEnd(s.Content), Is.True);
        var generation = s.Driver.FrontEndGeneration;
        Assert.That(s.Driver.TryOpenSetup(generation, s.Driver.CurrentFrontEndState), Is.True);
        Assert.That(s.Driver.TryLaunch(generation, s.Driver.CurrentFrontEndState), Is.True);
        var terminal = s.Stop();
        var screen = s.Driver.CurrentFrontEndState;
        Assert.That(screen.Screen, Is.EqualTo(ReleaseFrontEndScreen.Results));
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.Driver.TryLeaveConfirmed(generation, screen), Is.True);
        Assert.That(s.Host.LastResult, Is.SameAs(terminal));
        Assert.That(s.Driver.CurrentFrontEndState.Screen, Is.EqualTo(ReleaseFrontEndScreen.Setup));
        Assert.That(s.View.CurrentResult, Is.Null);
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.ScreenCanvas, Is.Null);
    }
}
#endif
