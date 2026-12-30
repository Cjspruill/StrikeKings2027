using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsRecorderFoundationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsRecorder CreateEnabledRecorder() =>
        new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));

    private static void AssertCursor(AnalyticsRecorder recorder, MatchController controller)
    {
        var history = controller.CreateGameplayHistorySnapshot();
        Assert.That(recorder.MatchId, Is.EqualTo(controller.MatchId));
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo((long)history.Count));
        Assert.That(recorder.LastSequenceNumber, Is.EqualTo((long)history.Count));
        Assert.That(history.Events.Select(x => x.SequenceNumber),
            Is.EqualTo(Enumerable.Range(1, history.Count).Select(x => (long)x)));
    }

    [Test]
    public void Recorder_RequiresSettings()
    {
        Assert.Throws<ArgumentNullException>(() => new AnalyticsRecorder(null));
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void Recorder_DisabledCollectionDoesNotSubscribe(bool persistence, bool export)
    {
        var c = CreateMatch();
        var settings = new AnalyticsSettings(collectionEnabled: false,
            localPersistenceEnabled: persistence, localExportEnabled: export,
            developmentHiddenHandDetailsRequested: true);
        using var recorder = new AnalyticsRecorder(settings);
        Assert.That(recorder.Settings, Is.SameAs(settings));
        Assert.That(recorder.TryAttach(c), Is.False);
        Assert.That(recorder.IsAttached, Is.False);
        Assert.That(recorder.MatchId, Is.Null);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.GameplayEventCount, Is.EqualTo(4));
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(recorder.AcceptedEventCount, Is.Zero);
        Assert.That(recorder.HasStarted, Is.False);
        Assert.That(recorder.HasTerminalEvent, Is.False);
    }

    [Test]
    public void Recorder_AttachmentBeforeStartupIsUniqueAndTracksEntireStream()
    {
        var c = CreateMatch();
        using var recorder = CreateEnabledRecorder();
        Assert.That(recorder.TryAttach(null), Is.False);
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(recorder.TryAttach(c), Is.False);
        Assert.That(recorder.IsAttached, Is.True);
        Assert.That(recorder.MatchId, Is.EqualTo(c.MatchId));
        Assert.That(recorder.AcceptedEventCount, Is.Zero);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(recorder.HasStarted, Is.True);
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(4L));
        AssertCursor(recorder, c);
        int id = c.ActivePlayer.PlayerId;
        Assert.That(c.ResolveBeginDraw(id).Success, Is.True);
        AssertCursor(recorder, c);
        long count = recorder.AcceptedEventCount;
        Assert.That(c.ResolveBeginDraw(id).Success, Is.False);
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(count));
        Assert.That(c.CompleteEnergyPhase(id).Success, Is.True);
        AssertCursor(recorder, c);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void Recorder_RejectsUnavailableOrAlreadyStartedMatch(int context)
    {
        var c = CreateMatch();
        if (context == 0)
            Assert.That(c.InitializeMatch().Success, Is.True);
        else if (context == 1)
        {
            Assert.That(c.InitializeMatch().Success, Is.True);
            Assert.That(c.AbortMatch().Success, Is.True);
        }
        else if (context == 2)
            c.Dispose();
        else
            Assert.That(c.Match.TryBeginInitialization(), Is.True);

        using var recorder = CreateEnabledRecorder();
        Assert.That(recorder.TryAttach(c), Is.False);
        Assert.That(recorder.MatchId, Is.Null);
        Assert.That(recorder.AcceptedEventCount, Is.Zero);
        Assert.That(recorder.IsAttached, Is.False);
        if (context == 3)
            Assert.That(c.AbortMatch().Success, Is.True);

        // A failed attach is not a successful binding: use a new match.
        var fresh = CreateMatch();
        Assert.That(recorder.TryAttach(fresh), Is.True);
        Assert.That(fresh.InitializeMatch().Success, Is.True);
        AssertCursor(recorder, fresh);
    }

    [Test]
    public void Recorder_DetachFreezesCursorAndDoesNotPermitReuse()
    {
        var c = CreateMatch();
        var second = CreateMatch();
        using var recorder = CreateEnabledRecorder();
        Assert.That(recorder.TryDetach(), Is.False);
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(recorder.TryAttach(second), Is.False);
        Assert.That(c.InitializeMatch().Success, Is.True);
        long count = recorder.AcceptedEventCount;
        Assert.That(recorder.TryDetach(), Is.True);
        Assert.That(recorder.TryDetach(), Is.False);
        Assert.That(recorder.IsAttached, Is.False);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(c.GameplayEventCount, Is.GreaterThan(count));
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(count));
        Assert.That(recorder.MatchId, Is.EqualTo(c.MatchId));
        Assert.That(recorder.TryAttach(second), Is.False);
        Assert.That(recorder.TryAttach(c), Is.False);
    }

    [Test]
    public void Recorder_DisposalDetachesAndIsIdempotent()
    {
        var c = CreateMatch();
        var recorder = CreateEnabledRecorder();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        long count = recorder.AcceptedEventCount;
        recorder.Dispose();
        recorder.Dispose();
        Assert.That(recorder.IsDisposed, Is.True);
        Assert.That(recorder.IsAttached, Is.False);
        Assert.That(recorder.TryDetach(), Is.False);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(count));
        Assert.That(recorder.TryAttach(CreateMatch()), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Recorder_ControllerDisposalReleasesRegistration(bool initialized)
    {
        var c = CreateMatch();
        var recorder = CreateEnabledRecorder();
        Assert.That(recorder.TryAttach(c), Is.True);
        if (initialized)
            Assert.That(c.InitializeMatch().Success, Is.True);
        c.Dispose();
        Assert.That(recorder.IsAttached, Is.False);
        Assert.That(recorder.HasTerminalEvent, Is.EqualTo(initialized));
        AssertCursor(recorder, c);
        Assert.That(recorder.TryDetach(), Is.True);
        Assert.That(recorder.TryDetach(), Is.False);
        Assert.DoesNotThrow(recorder.Dispose);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void Recorder_SealsExactlyOnceOnTerminalEvent(int ending)
    {
        var c = CreateMatch();
        using var recorder = CreateEnabledRecorder();
        Assert.That(recorder.TryAttach(c), Is.True);
        if (ending == 2)
        {
            Assert.That(c.Match.TryBeginInitialization(), Is.True);
            Assert.That(c.AbortMatch().Success, Is.True);
            Assert.That(recorder.HasStarted, Is.False);
            Assert.That(recorder.AcceptedEventCount, Is.EqualTo(1L));
        }
        else
        {
            Assert.That(c.InitializeMatch().Success, Is.True);
            Assert.That(recorder.HasStarted, Is.True);
            if (ending == 0)
                Assert.That(c.AbortMatch().Success, Is.True);
            else
            {
                var loser = c.Match.GetOpponent(c.ActivePlayer.PlayerId);
                var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
                Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
            }
        }

        Assert.That(recorder.HasTerminalEvent, Is.True);
        AssertCursor(recorder, c);
        var history = c.CreateGameplayHistorySnapshot();
        long count = recorder.AcceptedEventCount;
        Assert.That(c.AbortMatch().Success, Is.False);
        // Deliberate direct callback outside the registered dispatcher.
        ((IGameplayEventObserver)recorder).OnGameplayEvent(history.Events.Last());
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(count));
        Assert.That(recorder.TryDetach(), Is.True);
        c.Dispose();
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(count));
    }

    [Test]
    public void Recorder_IndependentMatchesRemainIndependent()
    {
        var first = CreateMatch(seed: 906);
        var second = CreateMatch(seed: 906);
        using var a = CreateEnabledRecorder();
        using var b = CreateEnabledRecorder();
        Assert.That(a.TryAttach(first), Is.True);
        Assert.That(b.TryAttach(second), Is.True);
        Assert.That(first.InitializeMatch().Success, Is.True);
        Assert.That(second.InitializeMatch().Success, Is.True);
        Assert.That(a.MatchId, Is.Not.EqualTo(b.MatchId));
        Assert.That(first.ResolveBeginDraw(first.ActivePlayer.PlayerId).Success, Is.True);
        AssertCursor(a, first);
        AssertCursor(b, second);
        Assert.That(b.AcceptedEventCount, Is.EqualTo(4L));
        Assert.That(first.AbortMatch().Success, Is.True);
        Assert.That(a.HasTerminalEvent, Is.True);
        Assert.That(b.HasTerminalEvent, Is.False);
        AssertCursor(a, first);
        AssertCursor(b, second);
    }

    [Test]
    public void Recorder_ObservedMatchPreservesSeededGameplayAndEventStream()
    {
        var c = CreateMatch(seed: 312);
        var control = CreateMatch(seed: 312);
        using var recorder = CreateEnabledRecorder();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(control.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(control.ResolveBeginDraw(control.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(GetHandIds(c.PlayerOne), Is.EqualTo(GetHandIds(control.PlayerOne)));
        Assert.That(GetHandIds(c.PlayerTwo), Is.EqualTo(GetHandIds(control.PlayerTwo)));
        Assert.That(GetOrderedDeckIds(c.PlayerOne), Is.EqualTo(GetOrderedDeckIds(control.PlayerOne)));
        Assert.That(GetOrderedDeckIds(c.PlayerTwo), Is.EqualTo(GetOrderedDeckIds(control.PlayerTwo)));
        for (int i = 0; i < 8; i++)
        {
            Assert.That(c.Randomness.NextGameplay(1, 7), Is.EqualTo(control.Randomness.NextGameplay(1, 7)));
            Assert.That(c.Randomness.NextPlanning(1, 7), Is.EqualTo(control.Randomness.NextPlanning(1, 7)));
            Assert.That(c.Randomness.NextNonGameplay(1, 7), Is.EqualTo(control.Randomness.NextNonGameplay(1, 7)));
        }
        var observed = c.CreateGameplayHistorySnapshot().Events;
        var expected = control.CreateGameplayHistorySnapshot().Events;
        Assert.That(observed.Select(e => e.EventType), Is.EqualTo(expected.Select(e => e.EventType)));
        AssertCursor(recorder, c);
    }

    private sealed class CallbackObserver : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> callback;
        public CallbackObserver(Action<GameplayEvent> callback) { this.callback = callback; }
        public void OnGameplayEvent(GameplayEvent e) => callback(e);
    }

    [Test]
    public void Recorder_FaultingNeighborCannotInterruptRecording()
    {
        var c = CreateMatch();
        using var recorder = CreateEnabledRecorder();
        var faulty = new CallbackObserver(e => throw new InvalidOperationException("Observer fixture failure"));
        Assert.That(c.RegisterGameplayObserver(faulty), Is.True);
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertCursor(recorder, c);
        Assert.That(recorder.HasTerminalEvent, Is.True);
        Assert.That(c.IsNotifyingGameplayObservers, Is.False);
    }

    [Test]
    public void Recorder_ObserverCannotChangeRecorderLifecycleDuringDelivery()
    {
        var c = CreateMatch();
        var other = CreateMatch();
        using var recorder = CreateEnabledRecorder();
        using var unattached = CreateEnabledRecorder();
        bool invoked = false, detachRejected = false, attachRejected = false, disposeRejected = false;
        var observer = new CallbackObserver(e =>
        {
            if (e.EventType != GameplayEventType.MatchStarted) return;
            invoked = true;
            detachRejected = !recorder.TryDetach();
            attachRejected = !unattached.TryAttach(other);
            try { recorder.Dispose(); }
            catch (InvalidOperationException) { disposeRejected = true; }
        });
        // Probe before recorder to test registry mutation isolation.
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(invoked && detachRejected && attachRejected && disposeRejected, Is.True);
        Assert.That(recorder.IsAttached, Is.True);
        Assert.That(recorder.IsDisposed, Is.False);
        Assert.That(unattached.MatchId, Is.Null);
        AssertCursor(recorder, c);
        Assert.That(unattached.TryAttach(other), Is.True);
        Assert.That(other.InitializeMatch().Success, Is.True);
        AssertCursor(unattached, other);
    }

    [Test]
    public void Sequence_RejectsWrongMatchGapReplayAndNullWithoutAdvancing()
    {
        var c = StartMatch();
        var second = StartMatch();
        var events = c.CreateGameplayHistorySnapshot().Events;
        var foreign = second.CreateGameplayHistorySnapshot().Events[0];
        var cursor = new AnalyticsEventSequence(c.MatchId);
        Assert.That(cursor.TryAccept(default(GameplayEvent)), Is.False);
        Assert.That(cursor.TryAccept(events[1]), Is.False);
        Assert.That(cursor.TryAccept(foreign), Is.False);
        Assert.That(cursor.AcceptedEventCount, Is.Zero);
        Assert.That(cursor.TryAccept(events[0]), Is.True);
        Assert.That(cursor.TryAccept(events[0]), Is.False);
        Assert.That(cursor.TryAccept(events[2]), Is.False);
        Assert.That(cursor.AcceptedEventCount, Is.EqualTo(1L));
        Assert.That(cursor.TryAccept(events[1]), Is.True);
        Assert.That(cursor.TryAccept(events[2]), Is.True);
        Assert.That(cursor.TryAccept(events[3]), Is.True);
        Assert.That(cursor.AcceptedEventCount, Is.EqualTo(4L));
        Assert.That(cursor.HasStarted, Is.True);
    }

    [Test]
    public void Sequence_TerminalReplayCannotAdvanceCursor()
    {
        var c = StartMatch();
        Assert.That(c.AbortMatch().Success, Is.True);
        var history = c.CreateGameplayHistorySnapshot();
        var cursor = new AnalyticsEventSequence(c.MatchId);
        foreach (var entry in history.Events)
            Assert.That(cursor.TryAccept(entry), Is.True);
        Assert.That(cursor.HasTerminalEvent, Is.True);
        Assert.That(cursor.TryAccept(history.Events.Last()), Is.False);
        Assert.That(cursor.TryAccept(history.Events[0]), Is.False);
        Assert.That(cursor.AcceptedEventCount, Is.EqualTo((long)history.Count));
    }

    [Test]
    public void Sequence_EmptyMatchIdentityRejected()
    {
        Assert.Throws<ArgumentException>(() => new AnalyticsEventSequence(Guid.Empty));
    }
}
