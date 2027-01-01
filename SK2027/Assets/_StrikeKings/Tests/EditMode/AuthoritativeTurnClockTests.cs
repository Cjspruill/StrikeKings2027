using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class AuthoritativeTurnClockTests
{
    private Guid match;
    private AuthoritativeTurnClock clock;

    [SetUp]
    public void SetUp()
    {
        match = Guid.NewGuid();
        clock = new AuthoritativeTurnClock(match);
    }

    private void Observe(double now, TurnClockPauseReason reason = TurnClockPauseReason.None,
        int turn = 1, int owner = 0)
    {
        Assert.That(clock.TryObserve(match, turn, owner, now, reason), Is.True);
    }

    [Test]
    public void EmptyMatchIdentityRejected()
    {
        Assert.Throws<ArgumentException>(() => new AuthoritativeTurnClock(Guid.Empty));
    }

    [Test]
    public void InitialSnapshotHasNoTurnAndFullBudget()
    {
        var s = clock.Snapshot;
        Assert.That(s.MatchId, Is.EqualTo(match));
        Assert.That(s.TurnNumber, Is.Zero);
        Assert.That(s.TurnOwnerId, Is.Null);
        Assert.That(s.CapturedAtSeconds, Is.Null);
        Assert.That(s.State, Is.EqualTo(TurnClockState.NotStarted));
        Assert.That(s.RemainingSeconds, Is.EqualTo(60d));
        Assert.That(s.HasExpired, Is.False);
    }

    [Test]
    public void FirstObservationStartsAtFullBudgetEvenAtNonzeroTime()
    {
        Observe(987d, turn: 7, owner: 1);
        Assert.That(clock.Snapshot.TurnNumber, Is.EqualTo(7));
        Assert.That(clock.Snapshot.TurnOwnerId, Is.EqualTo(1));
        Assert.That(clock.Snapshot.State, Is.EqualTo(TurnClockState.Running));
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(60d));
        Observe(1000d, turn: 7, owner: 1);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(47d));
    }

    [TestCase(59.75d, 0.25d, TurnClockState.Running)]
    [TestCase(60d, 0d, TurnClockState.Expired)]
    [TestCase(999d, 0d, TurnClockState.Expired)]
    public void DeadlineIsInclusiveAndRemainingClamped(double elapsed, double remaining,
        TurnClockState state)
    {
        Observe(10d);
        Observe(10d + elapsed);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(remaining));
        Assert.That(clock.Snapshot.State, Is.EqualTo(state));
        Assert.That(clock.Snapshot.HasExpired, Is.EqualTo(remaining == 0d));
    }

    [Test]
    public void RepeatedPollingAndDuplicateBoundaryDoNotChangeDeadline()
    {
        Observe(0d);
        for (int i = 1; i < 600; i++)
            Observe(i / 10d);
        Observe(60d);
        Observe(60d);
        Assert.That(clock.Snapshot.State, Is.EqualTo(TurnClockState.Expired));
        Assert.That(clock.Snapshot.RemainingSeconds, Is.Zero);
    }

    [TestCase(TurnClockPauseReason.Reaction)]
    [TestCase(TurnClockPauseReason.PassControl)]
    [TestCase(TurnClockPauseReason.AutomaticResolution)]
    public void PauseFreezesAndResumeConsumesOnlyRunningTime(TurnClockPauseReason reason)
    {
        Observe(0d);
        Observe(12d, reason);
        Observe(100d, reason);
        Assert.That(clock.Snapshot.State, Is.EqualTo(TurnClockState.Paused));
        Assert.That(clock.Snapshot.PauseReasons, Is.EqualTo(reason));
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(48d));
        Observe(100d);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(48d));
        Observe(148d);
        Assert.That(clock.Snapshot.State, Is.EqualTo(TurnClockState.Expired));
    }

    [Test]
    public void InitiallyCoveredTurnDoesNotSpendTimeUntilRevealed()
    {
        Observe(10d, TurnClockPauseReason.PassControl);
        Observe(100d, TurnClockPauseReason.PassControl);
        Observe(200d);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(60d));
        Observe(201d);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(59d));
    }

    [Test]
    public void OverlappingPauseReasonsRequireAllReasonsCleared()
    {
        Observe(0d);
        Observe(20d, TurnClockPauseReason.Reaction | TurnClockPauseReason.PassControl);
        Observe(50d, TurnClockPauseReason.PassControl);
        Observe(90d, TurnClockPauseReason.AutomaticResolution);
        Assert.That(clock.Snapshot.State, Is.EqualTo(TurnClockState.Paused));
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(40d));
        Observe(100d);
        Observe(115d);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(25d));
        Observe(120d, TurnClockPauseReason.Reaction);
        Observe(200d);
        Observe(220d);
        Assert.That(clock.Snapshot.HasExpired, Is.True);
    }

    [Test]
    public void PauseAtExactDeadlineCannotRescueExpiredTurn()
    {
        Observe(0d);
        Observe(60d, TurnClockPauseReason.Reaction);
        Observe(100d, TurnClockPauseReason.PassControl);
        Observe(200d);
        Assert.That(clock.Snapshot.HasExpired, Is.True);
        Assert.That(clock.Snapshot.State, Is.EqualTo(TurnClockState.Expired));
        Assert.That(clock.Snapshot.PauseReasons, Is.EqualTo(TurnClockPauseReason.None));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NewTurnGetsFullBudgetExactlyOnceRegardlessOfPriorExpiration(bool expired)
    {
        Observe(0d);
        Observe(expired ? 60d : 20d);
        Observe(100d, turn: 2, owner: 1);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(60d));
        Assert.That(clock.Snapshot.HasExpired, Is.False);
        Observe(110d, turn: 2, owner: 1);
        Observe(110d, turn: 2, owner: 1);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(50d));
    }

    [Test]
    public void NewTurnCanBeginPaused()
    {
        Observe(0d);
        Observe(20d, TurnClockPauseReason.PassControl, turn: 2, owner: 1);
        Observe(100d, TurnClockPauseReason.PassControl, turn: 2, owner: 1);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(60d));
        Assert.That(clock.Snapshot.State, Is.EqualTo(TurnClockState.Paused));
    }

    [Test]
    public void InvalidIdentityAndTurnSequenceLeaveSnapshotUnchanged()
    {
        Observe(10d, turn: 3, owner: 1);
        var prior = clock.Snapshot;
        Assert.That(clock.TryObserve(Guid.NewGuid(), 3, 1, 20d), Is.False);
        Assert.That(clock.TryObserve(match, 3, 0, 20d), Is.False);
        Assert.That(clock.TryObserve(match, 2, 1, 20d), Is.False);
        Assert.That(clock.TryObserve(match, 5, 0, 20d), Is.False);
        Assert.That(clock.TryObserve(match, 0, 1, 20d), Is.False);
        Assert.That(clock.TryObserve(match, 4, -1, 20d), Is.False);
        Assert.That(clock.TryObserve(match, 3, 1, 20d, (TurnClockPauseReason)8), Is.False);
        Assert.That(clock.Snapshot, Is.EqualTo(prior));
        Observe(15d, turn: 3, owner: 1);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(55d));
    }

    [TestCase(-1d)]
    [TestCase(9d)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NegativeInfinity)]
    public void InvalidTimeDoesNotMutateOrStopClock(double time)
    {
        Observe(10d);
        var prior = clock.Snapshot;
        Assert.That(clock.TryObserve(match, 1, 0, time), Is.False);
        Assert.That(clock.TryStop(match, time), Is.False);
        Assert.That(clock.Snapshot, Is.EqualTo(prior));
    }

    [Test]
    public void RetainedSnapshotDoesNotChange()
    {
        Observe(0d);
        var saved = clock.Snapshot;
        Observe(60d);
        Assert.That(saved.State, Is.EqualTo(TurnClockState.Running));
        Assert.That(saved.RemainingSeconds, Is.EqualTo(60d));
        Assert.That(saved.CapturedAtSeconds, Is.EqualTo(0d));
    }

    [TestCase(false, 45d)]
    [TestCase(true, 50d)]
    public void StopAccountsForOnlyRunningTimeAndIsTerminal(bool paused, double remaining)
    {
        Observe(0d);
        Observe(10d, paused ? TurnClockPauseReason.Reaction : TurnClockPauseReason.None);
        Assert.That(clock.TryStop(Guid.NewGuid(), 15d), Is.False);
        Assert.That(clock.TryStop(match, 15d), Is.True);
        var stopped = clock.Snapshot;
        Assert.That(stopped.State, Is.EqualTo(TurnClockState.Stopped));
        Assert.That(stopped.RemainingSeconds, Is.EqualTo(remaining));
        Assert.That(stopped.PauseReasons, Is.EqualTo(TurnClockPauseReason.None));
        Assert.That(clock.TryObserve(match, 2, 1, 20d), Is.False);
        Assert.That(clock.TryStop(match, 30d), Is.True);
        Assert.That(clock.Snapshot, Is.EqualTo(stopped));
    }

    [Test]
    public void StopAtDeadlineRetainsExpirationInformation()
    {
        Observe(0d);
        Assert.That(clock.TryStop(match, 60d), Is.True);
        Assert.That(clock.Snapshot.State, Is.EqualTo(TurnClockState.Stopped));
        Assert.That(clock.Snapshot.HasExpired, Is.True);
    }

    [Test]
    public void StopBeforeStartNeverCreatesTurn()
    {
        Assert.That(clock.TryStop(match, 4d), Is.True);
        Assert.That(clock.Snapshot.TurnNumber, Is.Zero);
        Assert.That(clock.Snapshot.TurnOwnerId, Is.Null);
        Assert.That(clock.Snapshot.RemainingSeconds, Is.EqualTo(60d));
        Assert.That(clock.TryObserve(match, 1, 0, 5d), Is.False);
    }
}
