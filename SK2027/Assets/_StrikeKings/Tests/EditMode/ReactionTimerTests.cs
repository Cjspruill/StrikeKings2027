using System;
using NUnit.Framework;
using StrikeKings.Core;

public class ReactionTimerTests
{
    [Test]
    public void Constructor_UsesDefaultDuration()
    {
        var timer = new ReactionTimer();

        Assert.AreEqual(3d, timer.DurationSeconds);
        Assert.AreEqual(3d, timer.RemainingSeconds);

        Assert.AreEqual(
            ReactionTimerState.AwaitingReadiness,
            timer.State);

        Assert.IsFalse(timer.IsRunning);
        Assert.IsFalse(timer.IsTerminal);
    }

    [TestCase(0d)]
    [TestCase(-1d)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NegativeInfinity)]
    public void InvalidDuration_IsRejected(double duration)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ReactionTimer(duration));
    }

    [Test]
    public void Constructor_AcceptsConfiguredDuration()
    {
        var timer = new ReactionTimer(5d);

        Assert.AreEqual(5d, timer.DurationSeconds);
        Assert.AreEqual(5d, timer.RemainingSeconds);
    }

    [Test]
    public void AwaitingReadiness_DoesNotConsumeTime()
    {
        var timer = new ReactionTimer();

        Assert.IsFalse(timer.TryAdvanceTo(100d));
        Assert.IsFalse(timer.TryClaim(100d));

        Assert.AreEqual(3d, timer.RemainingSeconds);

        Assert.AreEqual(
            ReactionTimerState.AwaitingReadiness,
            timer.State);
    }

    [Test]
    public void Start_BeginsCountdown()
    {
        var timer = new ReactionTimer();

        Assert.IsTrue(timer.TryStart(100d));

        Assert.IsTrue(timer.IsRunning);
        Assert.AreEqual(3d, timer.RemainingSeconds);
    }

    [Test]
    public void RunningTimer_CannotRestart()
    {
        var timer = new ReactionTimer();

        Assert.IsTrue(timer.TryStart(100d));
        Assert.IsFalse(timer.TryStart(101d));

        Assert.IsTrue(timer.TryAdvanceTo(102d));

        Assert.AreEqual(1d, timer.RemainingSeconds);
    }

    [Test]
    public void Advance_ReducesRemainingDuration()
    {
        var timer = new ReactionTimer();

        timer.TryStart(100d);

        Assert.IsTrue(timer.TryAdvanceTo(101d));
        Assert.AreEqual(2d, timer.RemainingSeconds);

        Assert.IsTrue(timer.TryAdvanceTo(102.5d));
        Assert.AreEqual(0.5d, timer.RemainingSeconds);
    }

    [TestCase(103d)]
    [TestCase(104d)]
    [TestCase(200d)]
    public void Advance_ExpiresAtOrBeyondDeadline(
        double timestamp)
    {
        var timer = new ReactionTimer();

        timer.TryStart(100d);

        Assert.IsTrue(timer.TryAdvanceTo(timestamp));

        Assert.AreEqual(
            ReactionTimerState.Expired,
            timer.State);

        Assert.AreEqual(0d, timer.RemainingSeconds);
        Assert.IsTrue(timer.IsTerminal);
        Assert.IsFalse(timer.IsRunning);
    }

    [Test]
    public void ValidClaim_StopsCountdown()
    {
        var timer = new ReactionTimer();

        timer.TryStart(100d);

        Assert.IsTrue(timer.TryClaim(101d));

        Assert.AreEqual(
            ReactionTimerState.Claimed,
            timer.State);

        Assert.AreEqual(2d, timer.RemainingSeconds);

        Assert.IsFalse(timer.TryAdvanceTo(500d));

        Assert.AreEqual(2d, timer.RemainingSeconds);
        Assert.IsTrue(timer.IsTerminal);
    }

    [TestCase(103d)]
    [TestCase(104d)]
    public void LateClaim_IsRejected(double timestamp)
    {
        var timer = new ReactionTimer();

        timer.TryStart(100d);

        Assert.IsFalse(timer.TryClaim(timestamp));

        Assert.AreEqual(
            ReactionTimerState.Expired,
            timer.State);
    }

    [Test]
    public void DuplicateClaim_IsRejected()
    {
        var timer = new ReactionTimer();

        timer.TryStart(100d);

        Assert.IsTrue(timer.TryClaim(101d));
        Assert.IsFalse(timer.TryClaim(101.5d));
        Assert.IsFalse(timer.TryStart(102d));

        Assert.AreEqual(
            ReactionTimerState.Claimed,
            timer.State);
    }

    [Test]
    public void BackwardTimestamp_IsRejected()
    {
        var timer = new ReactionTimer();

        timer.TryStart(100d);
        timer.TryAdvanceTo(101d);

        Assert.IsFalse(timer.TryAdvanceTo(100.5d));
        Assert.IsFalse(timer.TryClaim(100.5d));

        Assert.AreEqual(2d, timer.RemainingSeconds);
        Assert.IsTrue(timer.IsRunning);
    }

    [TestCase(-1d)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NegativeInfinity)]
    public void InvalidTimestamp_IsRejected(double timestamp)
    {
        var timer = new ReactionTimer();

        Assert.IsFalse(timer.TryStart(timestamp));

        timer.TryStart(100d);

        Assert.IsFalse(timer.TryAdvanceTo(timestamp));
        Assert.IsFalse(timer.TryClaim(timestamp));

        Assert.AreEqual(3d, timer.RemainingSeconds);
        Assert.IsTrue(timer.IsRunning);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Cancel_PreventsFurtherTimerOperations(
        bool started)
    {
        var timer = new ReactionTimer();

        if (started)
        {
            timer.TryStart(100d);
        }

        Assert.IsTrue(timer.TryCancel());

        Assert.AreEqual(
            ReactionTimerState.Cancelled,
            timer.State);

        Assert.IsFalse(timer.TryStart(101d));
        Assert.IsFalse(timer.TryClaim(101d));
        Assert.IsFalse(timer.TryAdvanceTo(101d));
        Assert.IsFalse(timer.TryCancel());

        Assert.IsTrue(timer.IsTerminal);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TerminalTimer_CannotBeCancelled(bool claimed)
    {
        var timer = new ReactionTimer();

        timer.TryStart(100d);

        if (claimed)
        {
            timer.TryClaim(101d);
        }
        else
        {
            timer.TryAdvanceTo(103d);
        }

        ReactionTimerState previousState =
            timer.State;

        Assert.IsFalse(timer.TryCancel());

        Assert.AreEqual(previousState, timer.State);
    }

    [Test]
    public void IndependentTimers_DoNotShareState()
    {
        var first = new ReactionTimer();
        var second = new ReactionTimer();

        first.TryStart(100d);
        second.TryStart(100d);

        first.TryClaim(101d);
        second.TryAdvanceTo(103d);

        Assert.AreEqual(
            ReactionTimerState.Claimed,
            first.State);

        Assert.AreEqual(
            ReactionTimerState.Expired,
            second.State);
    }
}