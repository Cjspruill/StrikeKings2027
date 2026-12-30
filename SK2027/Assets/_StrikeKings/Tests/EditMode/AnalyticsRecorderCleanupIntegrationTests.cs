using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsRecorderCleanupIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsRecorder Enabled() => new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));

    private static void Start(MatchController c, AnalyticsRecorder r)
    {
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(r.CaptureClosure, Is.Null);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(r.IsCaptureClosed, Is.False);
    }

    private static void AssertReleasedAccumulators(AnalyticsRecorder r)
    {
        foreach (string name in new[] { "participantAccumulator", "cardAccumulator", "effectAccumulator", "reactionAccumulator", "elapsedOrigin" })
        {
            var field = typeof(AnalyticsRecorder).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, name);
            Assert.That(field.GetValue(r), Is.Null, name);
        }
    }

    private static void AssertFrozen(AnalyticsRecorder r, AnalyticsCaptureCloseReason reason, bool partial)
    {
        var f = r.CaptureClosure;
        Assert.That(r.IsCaptureClosed, Is.True);
        Assert.That(f, Is.Not.Null);
        Assert.That(f.Reason, Is.EqualTo(reason));
        Assert.That(f.IsPartial, Is.EqualTo(partial));
        Assert.That(f.MatchId, Is.EqualTo(r.MatchId));
        Assert.That(f.LastSequenceNumber, Is.EqualTo(r.LastSequenceNumber));
        Assert.That(f.LastFullyProcessedSequence, Is.EqualTo(r.AcceptedEventCount));
        Assert.That(f.HasProcessingFault, Is.False);
        Assert.That(f.HasStarted, Is.EqualTo(r.HasStarted));
        Assert.That(f.HasTerminalEvent, Is.EqualTo(r.HasTerminalEvent));
        Assert.That(f.CaptureClosedAtUtc.Offset, Is.EqualTo(TimeSpan.Zero));
        Assert.That(r.PlayerOneStatistics, Is.SameAs(f.PlayerOneStatistics));
        Assert.That(r.PlayerTwoStatistics, Is.SameAs(f.PlayerTwoStatistics));
        Assert.That(r.CardStatistics, Is.SameAs(f.CardStatistics));
        Assert.That(r.EffectStatistics, Is.SameAs(f.EffectStatistics));
        Assert.That(r.EffectAttributions, Is.SameAs(f.EffectAttributions));
        Assert.That(r.ReactionStatistics, Is.SameAs(f.ReactionStatistics));
        Assert.That(r.ReactionObservations, Is.SameAs(f.ReactionObservations));
        Assert.That(r.HasInitializedParticipantStatistics, Is.EqualTo(f.PlayerOneStatistics != null));
        Assert.That(r.HasInitializedCardStatistics, Is.EqualTo(f.CardStatistics != null));
        Assert.That(r.HasInitializedEffectStatistics, Is.EqualTo(f.EffectStatistics != null));
        Assert.That(r.HasInitializedReactionStatistics, Is.EqualTo(f.ReactionStatistics != null));
        AssertReleasedAccumulators(r);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Cleanup_ExplicitDetachOrDisposeFreezesOnlyObservedPrefix(bool dispose)
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        Start(c, r);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        var owner = c.ActivePlayer;
        int seat = ReferenceEquals(owner, c.PlayerOne) ? 0 : 1;
        int durability = owner.Durability.CurrentDurability;
        var reason = dispose ? AnalyticsCaptureCloseReason.RecorderDisposed : AnalyticsCaptureCloseReason.Detached;
        if (dispose) r.Dispose(); else Assert.That(r.TryDetach(), Is.True);
        AssertFrozen(r, reason, true);
        var f = r.CaptureClosure;
        Assert.That(f.LastObservedTurn, Is.EqualTo(c.TurnNumber));
        Assert.That(f.LastObservedRound, Is.EqualTo(c.RoundNumber));
        Assert.That(f.Seed, Is.EqualTo(c.Settings.Seed));
        Assert.That(f.CapturedElapsedDuration.Value, Is.GreaterThanOrEqualTo(TimeSpan.Zero));
        Assert.That(f.FinalizedMatch, Is.Null);
        Assert.That(r.CompletedRecord, Is.Null);
        Assert.That(c.IsActive, Is.True);
        Assert.That(owner.ResourceResolver.TryApplyDamage(1).Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.CaptureClosure, Is.SameAs(f));
        Assert.That((seat == 0 ? r.PlayerOneStatistics : r.PlayerTwoStatistics).FinalDurability, Is.EqualTo(durability));
        Assert.That(r.HasTerminalEvent, Is.False);
        Assert.That(r.TryDetach(), Is.False);
        Assert.That(r.TryCleanupCapture(), Is.False);
        Assert.That(r.TryAttach(CreateMatch()), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Cleanup_TerminalSnapshotReusedAndRegistrationReleasedAfterDelivery(bool victory)
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        Start(c, r);
        if (victory)
        {
            var loser = c.Match.GetOpponent(c.ActivePlayer.PlayerId);
            var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
            Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        }
        else Assert.That(c.AbortMatch().Success, Is.True);
        AssertFrozen(r, victory ? AnalyticsCaptureCloseReason.Completed : AnalyticsCaptureCloseReason.Aborted, false);
        var f = r.CaptureClosure;
        var t = r.FinalizedMatch;
        Assert.That(t, Is.Not.Null);
        Assert.That(f.FinalizedMatch, Is.SameAs(t));
        Assert.That(f.PlayerOneStatistics, Is.SameAs(t.PlayerOneStatistics));
        Assert.That(f.CardStatistics, Is.SameAs(t.CardStatistics));
        Assert.That(f.EffectStatistics, Is.SameAs(t.EffectStatistics));
        Assert.That(f.ReactionObservations, Is.SameAs(t.ReactionObservations));
        Assert.That(f.CaptureClosedAtUtc, Is.EqualTo(t.ObservedEndedAtUtc));
        Assert.That(f.CapturedElapsedDuration, Is.EqualTo(t.ElapsedDuration));
        Assert.That(r.IsAttached, Is.True);
        Assert.That(r.TryCleanupCapture(), Is.True);
        Assert.That(r.IsAttached, Is.False);
        Assert.That(r.TryCleanupCapture(), Is.False);
        Assert.That(c.UnregisterGameplayObserver(r), Is.False);
        r.Dispose();
        c.Dispose();
        Assert.That(r.CaptureClosure, Is.SameAs(f));
        Assert.That(r.FinalizedMatch, Is.SameAs(t));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Cleanup_DetachBeforeStartupIsNotAnInitializationAbort(bool dispose)
    {
        var c = CreateMatch();
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        if (dispose) r.Dispose(); else Assert.That(r.TryDetach(), Is.True);
        AssertFrozen(r, dispose ? AnalyticsCaptureCloseReason.RecorderDisposed : AnalyticsCaptureCloseReason.Detached, true);
        var f = r.CaptureClosure;
        Assert.That(f.AcceptedEventCount, Is.Zero);
        Assert.That(f.HasStarted, Is.False);
        Assert.That(f.HasTerminalEvent, Is.False);
        Assert.That(f.StartInfo, Is.Null);
        Assert.That(f.CapturedElapsedDuration, Is.Null);
        Assert.That(f.FinalizedMatch, Is.Null);
        Assert.That(f.PlayerOneStatistics, Is.Null);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.CaptureClosure, Is.SameAs(f));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Cleanup_InitializationAbortRetainsOnlyTerminalEvidence(bool disposeController)
    {
        var c = CreateMatch();
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.Match.TryBeginInitialization(), Is.True);
        if (disposeController) c.Dispose(); else Assert.That(c.AbortMatch().Success, Is.True);
        AssertFrozen(r, AnalyticsCaptureCloseReason.Aborted, false);
        var f = r.CaptureClosure;
        Assert.That(f.HasTerminalEvent, Is.True);
        Assert.That(f.HasStarted, Is.False);
        Assert.That(f.StartInfo, Is.Null);
        Assert.That(f.CapturedElapsedDuration, Is.Null);
        Assert.That(f.PlayerOneStatistics, Is.Null);
        Assert.That(f.FinalizedMatch.AbortReason, Is.EqualTo("InitializationAborted"));
        Assert.That(r.CompletedRecord, Is.Null);
        Assert.That(r.TryCleanupCapture(), Is.True);
        Assert.That(r.CaptureClosure, Is.SameAs(f));
    }

    [Test]
    public void Cleanup_UnstartedControllerDisposalHasNoSyntheticTerminalRecord()
    {
        var c = CreateMatch();
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        c.Dispose();
        Assert.That(r.IsAttached, Is.False);
        Assert.That(r.TryCleanupCapture(), Is.True);
        AssertFrozen(r, AnalyticsCaptureCloseReason.ControllerUnavailable, true);
        Assert.That(r.CaptureClosure.HasTerminalEvent, Is.False);
        Assert.That(r.CaptureClosure.AcceptedEventCount, Is.Zero);
        Assert.That(r.FinalizedMatch, Is.Null);
    }

    [Test]
    public void Cleanup_UnattachedAndDisabledRecorderDoNotFabricateCapture()
    {
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: false));
        Assert.That(r.TryAttach(c), Is.False);
        Assert.That(r.TryCleanupCapture(), Is.False);
        r.Dispose();
        Assert.That(r.CaptureClosure, Is.Null);
        Assert.That(r.FinalizedMatch, Is.Null);
        Assert.That(r.IsCaptureClosed, Is.False);
    }

    [Test]
    public void Cleanup_HealthyCaptureCannotBeClosedByCleanupRequest()
    {
        var c = CreateMatch();
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(r.TryCleanupCapture(), Is.False);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(r.TryCleanupCapture(), Is.False);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(r.AcceptedEventCount, Is.EqualTo(c.GameplayEventCount));
        Assert.That(r.CaptureClosure, Is.Null);
        Assert.That(r.IsAttached, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Cleanup_ExternalRemovalWithMissingEventsPreservesPrefix(bool reregister)
    {
        var c = CreateMatch();
        using var r = Enabled();
        Start(c, r);
        long before = r.AcceptedEventCount;
        Assert.That(c.UnregisterGameplayObserver(r), Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        if (reregister)
        {
            Assert.That(c.RegisterGameplayObserver(r), Is.True);
            Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
            Assert.That(r.CaptureClosure, Is.Not.Null); // synchronous gap detection
        }
        Assert.That(r.TryCleanupCapture(), Is.True);
        AssertFrozen(r, AnalyticsCaptureCloseReason.InterruptedEventStream, true);
        Assert.That(r.AcceptedEventCount, Is.EqualTo(before));
        Assert.That(r.FinalizedMatch, Is.Null);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.CaptureClosure.HasTerminalEvent, Is.False);
        Assert.That(r.TryCleanupCapture(), Is.False);
    }

    [Test]
    public void Cleanup_AlreadyRemovedObserverWithoutGapCanExplicitlyDetach()
    {
        var c = CreateMatch();
        using var r = Enabled();
        Start(c, r);
        Assert.That(c.UnregisterGameplayObserver(r), Is.True);
        Assert.That(r.TryDetach(), Is.True);
        AssertFrozen(r, AnalyticsCaptureCloseReason.Detached, true);
        Assert.That(r.TryDetach(), Is.False);
    }

    private sealed class Probe : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> callback;
        public Probe(Action<GameplayEvent> callback) { this.callback = callback; }
        public void OnGameplayEvent(GameplayEvent e) => callback(e);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Cleanup_TerminalCallbackCannotReleaseRegistrationButHostCanRetry(bool probeFirst)
    {
        var c = CreateMatch();
        using var r = Enabled();
        bool invoked = false, cleanupRejected = false, detachRejected = false, disposeRejected = false;
        var probe = new Probe(e =>
        {
            if (e.EventType != GameplayEventType.MatchAborted) return;
            invoked = true;
            cleanupRejected = !r.TryCleanupCapture();
            detachRejected = !r.TryDetach();
            try { r.Dispose(); }
            catch (InvalidOperationException) { disposeRejected = true; }
        });
        if (probeFirst) Assert.That(c.RegisterGameplayObserver(probe), Is.True);
        Assert.That(r.TryAttach(c), Is.True);
        if (!probeFirst) Assert.That(c.RegisterGameplayObserver(probe), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(invoked && cleanupRejected && detachRejected && disposeRejected, Is.True);
        Assert.That(r.IsDisposed, Is.False);
        AssertFrozen(r, AnalyticsCaptureCloseReason.Aborted, false);
        Assert.That(r.TryCleanupCapture(), Is.True);
    }

    [Test]
    public void Cleanup_CrossMatchCallbackCannotReleaseAnotherRecorder()
    {
        var a = CreateMatch();
        var b = CreateMatch();
        using var r = Enabled();
        Start(b, r);
        bool rejected = false;
        var probe = new Probe(e =>
        {
            if (e.EventType == GameplayEventType.MatchStarted)
                rejected = !r.TryCleanupCapture() && !r.TryDetach();
        });
        Assert.That(a.RegisterGameplayObserver(probe), Is.True);
        Assert.That(a.InitializeMatch().Success, Is.True);
        Assert.That(rejected, Is.True);
        Assert.That(r.CaptureClosure, Is.Null);
        Assert.That(b.AbortMatch().Success, Is.True);
        Assert.That(r.TryCleanupCapture(), Is.True);
    }

    [Test]
    public void Cleanup_TerminalReplayCannotChangeFrozenClosure()
    {
        var c = CreateMatch();
        using var r = Enabled();
        Start(c, r);
        Assert.That(c.AbortMatch().Success, Is.True);
        var f = r.CaptureClosure;
        foreach (var e in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)r).OnGameplayEvent(e);
        Assert.That(c.AbortMatch().Success, Is.False);
        Assert.That(r.TryDetach(), Is.True);
        r.Dispose();
        Assert.That(r.CaptureClosure, Is.SameAs(f));
        Assert.That(r.AcceptedEventCount, Is.EqualTo(f.AcceptedEventCount));
    }

    [Test]
    public void Cleanup_RejectedAbortWhileResolvingDoesNotCloseUntilValidRetry()
    {
        var c = CreateMatch();
        using var r = Enabled();
        Start(c, r);
        Assert.That(c.Match.TryBeginResolution(), Is.True);
        try
        {
            Assert.That(c.AbortMatch().Success, Is.False);
            Assert.That(r.CaptureClosure, Is.Null);
            Assert.That(r.TryCleanupCapture(), Is.False);
            Assert.Throws<InvalidOperationException>(() => c.Dispose());
        }
        finally { Assert.That(c.Match.TryEndResolution(), Is.True); }
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertFrozen(r, AnalyticsCaptureCloseReason.Aborted, false);
    }

    [Test]
    public void Cleanup_DetachmentLeavesGameplayAndRandomStreamsUnchanged()
    {
        var c = CreateMatch(seed: 701);
        var control = CreateMatch(seed: 701);
        using var r = Enabled();
        Start(c, r);
        Assert.That(control.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(control.ResolveBeginDraw(control.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(r.TryDetach(), Is.True);
        Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(control.CompleteEnergyPhase(control.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(GetHandIds(c.ActivePlayer), Is.EqualTo(GetHandIds(control.ActivePlayer)));
        Assert.That(GetOrderedDeckIds(c.ActivePlayer), Is.EqualTo(GetOrderedDeckIds(control.ActivePlayer)));
        Assert.That(c.GameplayEventCount, Is.EqualTo(control.GameplayEventCount));
        for (int i = 0; i < 8; i++)
        {
            Assert.That(c.Randomness.NextGameplay(1, 7), Is.EqualTo(control.Randomness.NextGameplay(1, 7)));
            Assert.That(c.Randomness.NextPlanning(1, 7), Is.EqualTo(control.Randomness.NextPlanning(1, 7)));
            Assert.That(c.Randomness.NextNonGameplay(1, 7), Is.EqualTo(control.Randomness.NextNonGameplay(1, 7)));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Cleanup_ActiveControllerDisposalPreservesOnlyDeliveredEvidence(bool externallyRemoved)
    {
        var c = CreateMatch();
        using var r = Enabled();
        Start(c, r);
        if (externallyRemoved) Assert.That(c.UnregisterGameplayObserver(r), Is.True);
        c.Dispose();
        Assert.That(r.TryCleanupCapture(), Is.True);
        AssertFrozen(r, externallyRemoved ? AnalyticsCaptureCloseReason.ControllerUnavailable :
            AnalyticsCaptureCloseReason.Aborted, externallyRemoved);
        Assert.That(r.HasTerminalEvent, Is.EqualTo(!externallyRemoved));
        Assert.That(r.FinalizedMatch != null, Is.EqualTo(!externallyRemoved));
    }

}
