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
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class PhysicalMatchProgressViewTests
{
    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture input = new InputTestFixture();
        public readonly GameObject HostObject;
        public readonly ReleaseMatchSceneHost Host;
        public readonly PresentationLifecycleDriver Driver;
        public readonly TabletopLayout Layout;
        public readonly PhysicalCardView Template;
        public readonly PhysicalEnergyBoardView Board;
        public readonly PhysicalMatchProgressView View;
        public readonly Keyboard Keyboard;
        public readonly Mouse Mouse;
        private readonly ReleaseMatchContent content;
        private double now = 100d;

        public Scope(bool claim = false)
        {
            input.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                HostObject = new GameObject("Progress test host");
                Host = HostObject.AddComponent<ReleaseMatchSceneHost>();
                Driver = HostObject.AddComponent<PresentationLifecycleDriver>();
                content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Layout = TabletopPreviewMenu.CreateHierarchy();
                Template = PhysicalCardPreviewMenu.CreateHierarchy();
                Board = Layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
                View = Layout.gameObject.AddComponent<PhysicalMatchProgressView>();
                Assert.That(content, Is.Not.Null);
                Assert.That(Board.TryConfigure(Driver, Layout, Template), Is.True);
                Board.SetRenderPublicZones(true);
                if (claim) Assert.That(Driver.TryClaimInput(), Is.True);
            }
            catch { Dispose(); throw; }
        }

        public void Start()
            => Assert.That(Host.TryStartMatch(content, new ReleaseSceneLaunchOptions()), Is.True, Host.LastError);

        public void StartQuiet()
        {
            // Reuse the existing naturally quiet opening strategy; the real
            // host owns all actions and authorizes actual enrolled devices.
            for (int seed = 0; seed < 128; seed++)
            {
                var options = new ReleaseSceneLaunchOptions(MatchMode.LocalPlayerVsPlayer,
                    MatchInputScheme.SharedKeyboardMouse, AIDifficulty.None, seed,
                    "fighter_abraxas", "fighter_bones", 0, 12, 34);
                Assert.That(Host.TryStartMatch(content, options), Is.True, Host.LastError);
                var hand = Host.OwnedSession.Session.Controller.ActivePlayer.GetCardsInZone(CardZone.Hand);
                if (!hand.Any(c => c.CardType == CardType.Special) &&
                    hand.Any(c => c.CardType == CardType.Energy) &&
                    hand.Any(c => c.CardType == CardType.Attack)) break;
                Assert.That(Host.TryStopMatch(), Is.True, Host.LastError);
            }
            Assert.That(Host.HasSession, Is.True);
            Assert.That(Host.TryBindPhysicalInput(Keyboard, Mouse, null, null), Is.True, Host.LastError);
        }

        public PresentationFrame Capture()
        {
            var frame = Driver.RefreshNow();
            Assert.That(frame, Is.Not.Null);
            Assert.That(Board.ReconcileNow(), Is.True);
            Assert.That(View.RefreshNow(), Is.True);
            Assert.That(View.AppliedFrame, Is.SameAs(frame));
            return frame;
        }

        public void Tick() => TickAt(now);

        public void TickAt(double time)
        {
            Assert.That(Host.AdvanceFrame(time), Is.True, Host.LastError);
            now = time + 0.03125d;
        }

        public PresentationDecisionBinding AwaitRevealed()
        {
            for (int i = 0; i < 32 && Host.CurrentDecision == null; i++) Tick();
            Assert.That(Host.CurrentDecision, Is.Not.Null);
            Capture();
            var binding = Driver.CurrentDecision;
            Assert.That(binding, Is.Not.Null);
            if (Driver.RequiresReveal(binding))
                Assert.That(Driver.TryRevealPointer(binding, Mouse), Is.True);
            Assert.That(Driver.RevealedDecision(binding), Is.Not.Null);
            return binding;
        }

        public void Dispose()
        {
            if (View != null) View.ClearOwnedVisuals();
            if (Board != null) Board.ClearOwnedViews();
            if (Host != null) Host.TryStopMatch();
            if (HostObject != null) Object.DestroyImmediate(HostObject);
            if (Layout != null) Object.DestroyImmediate(Layout.gameObject);
            if (Template != null) Object.DestroyImmediate(Template.gameObject);
            input.TearDown();
        }
    }

    [TestCase(MatchPhase.BeginDraw, "Draw")]
    [TestCase(MatchPhase.EnergyPlacement, "Energy placement")]
    [TestCase(MatchPhase.Attack, "Attack")]
    [TestCase(MatchPhase.Cleanup, "Cleanup")]
    [TestCase(MatchPhase.End, "End turn")]
    [TestCase(MatchPhase.None, "Waiting for match")]
    public void PhaseLabelsRepresentActualGamePhases(MatchPhase phase, string expected)
        => Assert.That(PhysicalMatchProgress.PhaseLabel(phase), Is.EqualTo(expected));

    [Test]
    public void IdleDoesNotCreateCanvasOrStartMatch()
    {
        using var s = new Scope();
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.CurrentProgress, Is.Null);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void InitialProgressUsesPublicRoundTurnAndPhysicalSeat()
    {
        using var s = new Scope();
        s.Start();
        var frame = s.Capture();
        var progress = s.View.CurrentProgress;
        Assert.That(progress.RoundNumber, Is.EqualTo(frame.Board.RoundNumber));
        Assert.That(progress.TurnNumber, Is.EqualTo(frame.Board.TurnNumber));
        Assert.That(progress.Phase, Is.EqualTo(frame.Board.Phase));
        int expected = frame.Board.ActivePlayerId == frame.Board.PlayerOne.PlayerId ? 0 : 1;
        Assert.That(progress.ActiveSeatIndex, Is.EqualTo(expected));
        Assert.That(progress.ActiveFighterName, Is.EqualTo(expected == 0
            ? frame.Board.PlayerOne.PublicState.FighterName : frame.Board.PlayerTwo.PublicState.FighterName));
        Assert.That(progress.WinnerSeatIndex, Is.Null);
        Assert.That(progress.RoundTurnText, Is.EqualTo("Round " + frame.Board.RoundNumber + "  |  Turn " + frame.Board.TurnNumber));
        Assert.That(progress.DetailText, Does.Contain(PhysicalMatchProgress.PhaseLabel(frame.Board.Phase)));
    }

    [Test]
    public void ActualDrawUpdatesPhaseWithoutRebuildingCanvas()
    {
        using var s = new Scope(claim: true);
        s.StartQuiet();
        var binding = s.AwaitRevealed();
        Assert.That(s.View.CurrentProgress.Phase, Is.EqualTo(MatchPhase.BeginDraw));
        var canvas = s.View.ScreenCanvas;
        var draw = s.Driver.RevealedDecision(binding).Actions.Single(a => a.Type == GameCommandType.BeginDraw);
        Assert.That(s.Driver.TrySelectPointerAction(binding, draw.Index, s.Mouse), Is.True);
        Assert.That(s.Driver.TryQueuePointerConfirmation(binding, s.Mouse), Is.True);
        s.Tick();
        s.Capture();
        Assert.That(s.View.CurrentProgress.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(s.View.CurrentProgress.DetailText, Does.Contain("Energy placement"));
        Assert.That(s.View.ScreenCanvas, Is.SameAs(canvas));
    }

    [Test]
    public void NoninteractiveCanvasCannotBlockPhysicalCards()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        var canvas = s.View.ScreenCanvas;
        Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
        Assert.That(canvas.GetComponentsInChildren<GraphicRaycaster>(true), Is.Empty);
        Assert.That(canvas.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
        Assert.That(canvas.GetComponent<CanvasGroup>().interactable, Is.False);
        Assert.That(canvas.GetComponentsInChildren<Graphic>(true).Any(g => g.raycastTarget), Is.False);
    }

    [Test]
    public void RepeatedCaptureDoesNotTickOrClaimInput()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        var canvas = s.View.ScreenCanvas;
        var ticks = s.Host.FrameTickCount;
        var events = s.Host.OwnedSession.Session.Controller.GameplayEventCount;
        Assert.That(s.View.RefreshNow(), Is.True);
        s.Capture();
        Assert.That(s.View.ScreenCanvas, Is.SameAs(canvas));
        Assert.That(s.Host.FrameTickCount, Is.EqualTo(ticks));
        Assert.That(s.Host.OwnedSession.Session.Controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(s.Driver.OwnsInput, Is.False);
    }

    [Test]
    public void CameraChangesDoNotChangePublicTurnOwner()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        var before = s.View.CurrentProgress;
        Assert.That(s.Layout.TryApplyCameraPose(TabletopCameraPose.SeatTwo), Is.True);
        s.Capture();
        Assert.That(s.View.CurrentProgress.ActiveSeatIndex, Is.EqualTo(before.ActiveSeatIndex));
        Assert.That(s.View.CurrentProgress.TurnNumber, Is.EqualTo(before.TurnNumber));
        Assert.That(s.View.CurrentProgress.DetailText, Is.EqualTo(before.DetailText));
    }

    [Test]
    public void OptOutClearsCanvasAndPublicZoneOptOutCannotExposeStaleProgress()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        s.View.SetRenderProgress(false);
        Assert.That(s.View.CurrentProgress, Is.Null);
        Assert.That(s.View.ScreenCanvas, Is.Null);
        Assert.That(s.Host.HasSession, Is.True);
        s.View.SetRenderProgress(true);
        Assert.That(s.View.RefreshNow(), Is.True);
        s.Board.SetRenderPublicZones(false);
        Assert.That(s.View.CurrentProgress, Is.Null);
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.ScreenCanvas, Is.Null);
    }

    [Test]
    public void StopAndRematchRetireOldCanvas()
    {
        using var s = new Scope();
        s.Start();
        var old = s.Capture();
        var canvas = s.View.ScreenCanvas;
        Assert.That(s.Host.TryStopMatch(), Is.True, s.Host.LastError);
        Assert.That(s.View.RefreshNow(), Is.False);
        Assert.That(s.View.CurrentProgress, Is.Null);
        Assert.That(canvas == null, Is.True);
        s.Start();
        var fresh = s.Capture();
        Assert.That(fresh.Generation, Is.Not.SameAs(old.Generation));
        Assert.That(s.View.ScreenCanvas, Is.Not.Null);
        Assert.That(s.View.CurrentProgress.RoundNumber, Is.EqualTo(fresh.Board.RoundNumber));
        Assert.That(s.View.CurrentProgress.TurnNumber, Is.EqualTo(fresh.Board.TurnNumber));
    }
    [Test]
    public void ClockProjectionUsesOnlyCapturedAuthoritativeTimeAndUpdatesExistingCanvas()
    {
        using var s = new Scope(claim: true);
        s.StartQuiet();
        var beforeEnrollment = s.Capture();
        var canvas = s.View.ScreenCanvas;
        Assert.That(beforeEnrollment.TurnClock, Is.Null);
        Assert.That(s.View.CurrentProgress.Clock, Is.Null);

        Text TimeLabel() => canvas.GetComponentsInChildren<Text>(true)
            .Single(t => t.gameObject.name == "Turn clock time");
        Text StatusLabel() => canvas.GetComponentsInChildren<Text>(true)
            .Single(t => t.gameObject.name == "Turn clock status");

        Assert.That(TimeLabel().gameObject.activeInHierarchy, Is.False);
        s.TickAt(100d);
        var covered = s.Capture();
        Assert.That(covered.TurnClock.Value.State, Is.EqualTo(TurnClockState.Paused));
        Assert.That(s.View.CurrentProgress.Clock.TimeText, Is.EqualTo("01:00"));
        Assert.That(StatusLabel().text, Is.EqualTo("Paused · Pass control"));
        Assert.That(TimeLabel().gameObject.activeInHierarchy, Is.True);
        Assert.That(s.View.ScreenCanvas, Is.SameAs(canvas));
        Assert.That(s.Driver.TryRevealPointer(s.Driver.CurrentDecision, s.Mouse), Is.True);
        s.Capture();
        Assert.That(s.View.CurrentProgress.Clock.Tone, Is.EqualTo(TurnClockDisplayTone.Normal));
        Assert.That(TimeLabel().text, Is.EqualTo("01:00"));
        Assert.That(StatusLabel().text, Is.EqualTo("Turn time"));
        Assert.That(covered.TurnClock.Value.State, Is.EqualTo(TurnClockState.Paused));

        s.TickAt(145d);
        var low = s.Capture();
        Assert.That(low.TurnClock.Value.RemainingSeconds, Is.EqualTo(15d));
        Assert.That(TimeLabel().text, Is.EqualTo("00:15"));
        Assert.That(StatusLabel().text, Is.EqualTo("Low time"));
        Assert.That(s.View.CurrentProgress.Clock.Tone, Is.EqualTo(TurnClockDisplayTone.Warning));
        var warningColor = TimeLabel().color;

        s.TickAt(155d);
        s.Capture();
        Assert.That(TimeLabel().text, Is.EqualTo("00:05"));
        Assert.That(StatusLabel().text, Is.EqualTo("Time running out"));
        Assert.That(s.View.CurrentProgress.Clock.Tone, Is.EqualTo(TurnClockDisplayTone.Critical));
        Assert.That(TimeLabel().color, Is.Not.EqualTo(warningColor));

        s.TickAt(159.75d);
        s.Capture();
        Assert.That(TimeLabel().text, Is.EqualTo("00:01"));
        var hostTicks = s.Host.FrameTickCount;
        var events = s.Host.OwnedSession.Session.Controller.GameplayEventCount;
        var clockAtCapture = s.Host.CurrentTurnClock.Value;
        s.Capture();
        Assert.That(s.View.RefreshNow(), Is.True);
        Assert.That(s.Host.FrameTickCount, Is.EqualTo(hostTicks));
        Assert.That(s.Host.OwnedSession.Session.Controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(s.Host.CurrentTurnClock.Value, Is.EqualTo(clockAtCapture));
        Assert.That(TimeLabel().text, Is.EqualTo("00:01"));

        s.TickAt(160d);
        var expired = s.Capture();
        Assert.That(expired.TurnClock.Value.HasExpired, Is.True);
        Assert.That(TimeLabel().text, Is.EqualTo("00:00"));
        Assert.That(StatusLabel().text, Is.EqualTo("Turn expired"));
        Assert.That(s.View.CurrentProgress.Clock.Tone, Is.EqualTo(TurnClockDisplayTone.Expired));
        Assert.That(s.View.CurrentProgress.Phase, Is.EqualTo(MatchPhase.EnergyPlacement));
        Assert.That(s.View.ScreenCanvas, Is.SameAs(canvas));
        Assert.That(canvas.GetComponentsInChildren<Graphic>(true).Any(g => g.raycastTarget), Is.False);
        Assert.That(low.TurnClock.Value.RemainingSeconds, Is.EqualTo(15d));

        // The mandatory draw may have introduced a Special; remove only
        // those fixture cards to isolate normal timeout progression.
        var controller = s.Host.OwnedSession.Session.Controller;
        var owner = controller.ActivePlayer;
        foreach (var special in owner.GetCardsInZone(CardZone.Hand)
            .Where(c => c.CardType == CardType.Special).ToArray())
            Assert.That(controller.ZoneManager.TryTransferCard(
                special.InstanceId, CardZone.Hand, CardZone.DiscardPile), Is.True);

        int oldTurn = controller.TurnNumber;
        for (int i = 0; i < 6 && controller.TurnNumber == oldTurn; i++)
        {
            s.TickAt(160d);
            s.Capture();
        }
        Assert.That(controller.TurnNumber, Is.EqualTo(oldTurn + 1));
        Assert.That(s.View.CurrentProgress.Clock.TimeText, Is.EqualTo("01:00"));
        Assert.That(s.View.CurrentProgress.Clock.StatusText, Is.EqualTo("Paused · Pass control"));
        Assert.That(s.View.CurrentProgress.Clock.Tone, Is.EqualTo(TurnClockDisplayTone.Paused));
    }

    [Test]
    public void TerminalCaptureHidesClockAndRematchCannotInheritOldCountdown()
    {
        using var s = new Scope(claim: true);
        s.StartQuiet();
        s.AwaitRevealed();
        s.TickAt(110d);
        var previous = s.Capture();
        Assert.That(s.View.CurrentProgress.Clock.TimeText, Is.EqualTo("00:50"));

        Assert.That(s.Host.OwnedSession.Session.Controller.AbortMatch().Success, Is.True);
        var terminal = s.Capture();
        Assert.That(terminal.Board.Status, Is.EqualTo(MatchStatus.Aborted));
        Assert.That(terminal.TurnClock, Is.Null);
        Assert.That(s.View.CurrentProgress.Clock, Is.Null);
        Assert.That(s.View.CurrentProgress.DetailText, Is.EqualTo("Match aborted"));
        var terminalTime = s.View.ScreenCanvas.GetComponentsInChildren<Text>(true)
            .Single(t => t.gameObject.name == "Turn clock time");
        Assert.That(terminalTime.text, Is.Empty);
        Assert.That(terminalTime.gameObject.activeInHierarchy, Is.False);

        Assert.That(s.Host.TryStopMatch(), Is.True, s.Host.LastError);
        s.StartQuiet();
        var rematch = s.Capture();
        Assert.That(rematch.Board.MatchId, Is.Not.EqualTo(previous.Board.MatchId));
        Assert.That(rematch.TurnClock, Is.Null);
        s.TickAt(120d);
        s.Capture();
        Assert.That(s.View.CurrentProgress.Clock.TimeText, Is.EqualTo("01:00"));
        Assert.That(s.View.CurrentProgress.Clock.Tone, Is.EqualTo(TurnClockDisplayTone.Paused));
    }

    [Test]
    public void FrameAndProgressRejectClockFromWrongTurnOwnerOrMatch()
    {
        using var s = new Scope();
        s.Start();
        var frame = s.Capture();
        var board = frame.Board;
        int owner = board.ActivePlayerId.Value;
        int wrong = owner == board.PlayerOne.PlayerId ? board.PlayerTwo.PlayerId : board.PlayerOne.PlayerId;
        var foreign = new TurnClockSnapshot(Guid.NewGuid(), board.TurnNumber, owner,
            10d, TurnClockState.Running, TurnClockPauseReason.None, 100d);
        var priorTurn = new TurnClockSnapshot(board.MatchId, board.TurnNumber + 1, owner,
            10d, TurnClockState.Running, TurnClockPauseReason.None, 100d);
        var foreignOwner = new TurnClockSnapshot(board.MatchId, board.TurnNumber, wrong,
            10d, TurnClockState.Running, TurnClockPauseReason.None, 100d);
        var matching = new TurnClockSnapshot(board.MatchId, board.TurnNumber, owner,
            10d, TurnClockState.Running, TurnClockPauseReason.None, 100d);
        Assert.That(TurnClockDisplay.FilterForBoard(board, matching), Is.EqualTo(matching));
        Assert.That(TurnClockDisplay.FilterForBoard(board, null), Is.Null);
        foreach (var clock in new[] { foreign, priorTurn, foreignOwner })
        {
            // Exercise the shared production filter, not internal constructors
            // outside the presentation assembly.
            var filtered = TurnClockDisplay.FilterForBoard(board, clock);
            Assert.That(filtered, Is.Null);
            Assert.That(TurnClockDisplay.Create(board.MatchId, board.TurnNumber,
                board.Status, filtered), Is.Null);
        }
    }

}
#endif
