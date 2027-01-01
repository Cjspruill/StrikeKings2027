using System;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Presentation;

public sealed class TurnClockDisplayTests
{
    private Guid match;

    [SetUp]
    public void SetUp() => match = Guid.NewGuid();

    private TurnClockSnapshot Snapshot(double remaining, TurnClockState state = TurnClockState.Running,
        TurnClockPauseReason reasons = TurnClockPauseReason.None)
        => new TurnClockSnapshot(match, 2, 0, remaining, state, reasons, 100d);

    [TestCase(60d, "01:00", TurnClockDisplayTone.Normal)]
    [TestCase(59.25d, "01:00", TurnClockDisplayTone.Normal)]
    [TestCase(15.01d, "00:16", TurnClockDisplayTone.Normal)]
    [TestCase(15d, "00:15", TurnClockDisplayTone.Warning)]
    [TestCase(5.01d, "00:06", TurnClockDisplayTone.Warning)]
    [TestCase(5d, "00:05", TurnClockDisplayTone.Critical)]
    [TestCase(0.0001d, "00:01", TurnClockDisplayTone.Critical)]
    public void RunningUsesCeilingAndPresentationOnlyThresholds(double remaining,
        string expected, TurnClockDisplayTone tone)
    {
        var display = TurnClockDisplay.Create(match, 2, MatchStatus.Active, Snapshot(remaining));
        Assert.That(display, Is.Not.Null);
        Assert.That(display.TimeText, Is.EqualTo(expected));
        Assert.That(display.Tone, Is.EqualTo(tone));
        Assert.That(display.DisplaySeconds, Is.EqualTo((int)Math.Ceiling(remaining)));
    }

    [TestCase(TurnClockPauseReason.PassControl, "Paused · Pass control")]
    [TestCase(TurnClockPauseReason.AutomaticResolution, "Paused · Resolving")]
    [TestCase(TurnClockPauseReason.Reaction, "Paused · Reaction")]
    [TestCase(TurnClockPauseReason.Reaction | TurnClockPauseReason.AutomaticResolution |
        TurnClockPauseReason.PassControl, "Paused · Reaction")]
    public void PausedOverridesCriticalToneAndLabelsCause(TurnClockPauseReason reasons, string label)
    {
        var display = TurnClockDisplay.Create(match, 2, MatchStatus.Active,
            Snapshot(0.25d, TurnClockState.Paused, reasons));
        Assert.That(display.TimeText, Is.EqualTo("00:01"));
        Assert.That(display.StatusText, Is.EqualTo(label));
        Assert.That(display.Tone, Is.EqualTo(TurnClockDisplayTone.Paused));
    }

    [Test]
    public void ExpirationIsOnlyShownForAuthoritativeExpiredState()
    {
        var display = TurnClockDisplay.Create(match, 2, MatchStatus.Active,
            Snapshot(0d, TurnClockState.Expired));
        Assert.That(display.DisplaySeconds, Is.Zero);
        Assert.That(display.TimeText, Is.EqualTo("00:00"));
        Assert.That(display.StatusText, Is.EqualTo("Turn expired"));
        Assert.That(display.Tone, Is.EqualTo(TurnClockDisplayTone.Expired));
        Assert.That(TurnClockDisplay.Create(match, 2, MatchStatus.Active, Snapshot(0d)), Is.Null);
        Assert.That(TurnClockDisplay.Create(match, 2, MatchStatus.Active,
            Snapshot(1d, TurnClockState.Expired)), Is.Null);
    }

    [TestCase(-1d)]
    [TestCase(61d)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    public void InvalidRemainingTimeIsNotPresented(double remaining)
        => Assert.That(TurnClockDisplay.Create(match, 2, MatchStatus.Active, Snapshot(remaining)), Is.Null);

    [Test]
    public void AbsentForeignOrTerminalClockIsHidden()
    {
        var sample = Snapshot(30d);
        Assert.That(TurnClockDisplay.Create(match, 2, MatchStatus.Active, null), Is.Null);
        Assert.That(TurnClockDisplay.Create(Guid.NewGuid(), 2, MatchStatus.Active, sample), Is.Null);
        Assert.That(TurnClockDisplay.Create(match, 3, MatchStatus.Active, sample), Is.Null);
        Assert.That(TurnClockDisplay.Create(match, 2, MatchStatus.Completed, sample), Is.Null);
        Assert.That(TurnClockDisplay.Create(match, 2, MatchStatus.Aborted, sample), Is.Null);
        Assert.That(TurnClockDisplay.Create(match, 2, MatchStatus.Active,
            Snapshot(30d, TurnClockState.Stopped)), Is.Null);
        Assert.That(TurnClockDisplay.Create(match, 2, MatchStatus.Active,
            Snapshot(60d, TurnClockState.NotStarted)), Is.Null);
    }
}
