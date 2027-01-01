using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;

public sealed class PhysicalResolutionTimelineTests
{
    private sealed class Scope
    {
        public readonly Guid Match = Guid.NewGuid();
        public readonly ReleaseSceneEventCursor Cursor = new ReleaseSceneEventCursor();
        public readonly PhysicalResolutionTimeline Timeline = new PhysicalResolutionTimeline();
        public readonly PresentationLifetime Lifetime = new PresentationLifetime();
        private readonly System.Collections.Generic.List<GameplayEvent> history =
            new System.Collections.Generic.List<GameplayEvent>();

        public Scope()
        {
            Lifetime.Begin(Match);
            Apply();
        }
        public void Add(GameplayEventType type, GameplayEventPayload payload = null, int? target = null)
            => history.Add(new GameplayEvent(Match, history.Count + 1L, type, 1, 1, 0, target, payload));
        public ReleaseSceneEventBatch Batch() => Cursor.Read(new MatchHistorySnapshot(Match, history.ToArray()));
        public ResolutionCapture Apply(bool resync = false) => Timeline.Apply(Lifetime.Current, Batch(), resync);
        public void Attack(GameplayEventType type, int? die = 4)
            => Add(type, new AttackGameplayEventPayload(1, 0, "private_attack", 99, 3, die, 1), 1);
    }

    [Test]
    public void CursorReportsHighWaterMarkForBaselineAndEmptyBatch()
    {
        var s = new Scope();
        s.Add(GameplayEventType.TurnStarted);
        s.Cursor.Reset();
        var baseline = s.Batch();
        Assert.That(baseline.RequiresBoardResync, Is.True);
        Assert.That(baseline.LastSequenceNumber, Is.EqualTo(1));
        var empty = s.Batch();
        Assert.That(empty.Signals, Is.Empty);
        Assert.That(empty.LastSequenceNumber, Is.EqualTo(1));
    }

    [Test]
    public void InitialHistoryDoesNotReplay()
    {
        var s = new Scope();
        s.Attack(GameplayEventType.AttackLanded);
        s.Timeline.Clear();
        Assert.That(s.Apply(), Is.EqualTo(ResolutionCapture.Baseline));
        Assert.That(s.Timeline.Recent, Is.Empty);
        Assert.That(s.Timeline.LastRoll, Is.Null);
    }

    [Test]
    public void RepeatedBatchDoesNotDuplicateCues()
    {
        var s = new Scope();
        s.Attack(GameplayEventType.AttackLanded);
        var batch = s.Batch();
        Assert.That(s.Timeline.Apply(s.Lifetime.Current, batch), Is.EqualTo(ResolutionCapture.Advanced));
        Assert.That(s.Timeline.Apply(s.Lifetime.Current, batch), Is.EqualTo(ResolutionCapture.Unchanged));
        Assert.That(s.Timeline.Recent.Count, Is.EqualTo(1));
        Assert.That(s.Timeline.LastRoll.FirstDie, Is.EqualTo(4));
        Assert.That(s.Apply(), Is.EqualTo(ResolutionCapture.Unchanged));
    }

    [Test]
    public void SkippedCaptureDoesNotPlayPartialHistory()
    {
        var s = new Scope();
        s.Attack(GameplayEventType.AttackLanded);
        s.Apply();
        s.Attack(GameplayEventType.AttackAttempted);
        s.Batch(); // board consumer missed this capture
        s.Attack(GameplayEventType.AttackMissed, 5);
        Assert.That(s.Apply(), Is.EqualTo(ResolutionCapture.Baseline));
        Assert.That(s.Timeline.Recent, Is.Empty);
        Assert.That(s.Timeline.LastRoll, Is.Null);
        Assert.That(s.Timeline.LastSequenceNumber, Is.EqualTo(3));
    }

    [Test]
    public void AttemptedCanceledAndForcedMissNeverInventDice()
    {
        var s = new Scope();
        s.Attack(GameplayEventType.AttackLanded);
        s.Apply();
        s.Attack(GameplayEventType.AttackAttempted);
        s.Apply();
        Assert.That(s.Timeline.LastRoll, Is.Null);
        s.Attack(GameplayEventType.AttackCanceled);
        s.Apply();
        Assert.That(s.Timeline.LastRoll, Is.Null);
        s.Attack(GameplayEventType.AttackMissed, null);
        s.Apply();
        Assert.That(s.Timeline.LastRoll, Is.Null);
    }

    [TestCase(GameplayEventType.NowOrNeverSucceeded, 4)]
    [TestCase(GameplayEventType.NowOrNeverFailed, 5)]
    public void CommittedNowOrNeverPreservesBothDice(GameplayEventType type, int second)
    {
        var s = new Scope();
        s.Add(GameplayEventType.NowOrNeverAttempted, new NowOrNeverGameplayEventPayload(1, 0));
        s.Apply();
        Assert.That(s.Timeline.LastRoll, Is.Null);
        s.Add(type, new NowOrNeverGameplayEventPayload(1, 3, 4, second), 1);
        s.Apply();
        Assert.That(s.Timeline.LastRoll.FirstDie, Is.EqualTo(4));
        Assert.That(s.Timeline.LastRoll.SecondDie, Is.EqualTo(second));
    }

    [Test]
    public void DamageUsesActualLossAndResourceUsesBeforeAfter()
    {
        var s = new Scope();
        s.Add(GameplayEventType.DamageApplied, new DamageGameplayEventPayload(1, 0, "private_attack", 99, 12, 3), 1);
        s.Add(GameplayEventType.EnergySpent, new ResourceGameplayEventPayload(3, 1));
        s.Add(GameplayEventType.CardDiscarded, new CardGameplayEventPayload("private_card", 42));
        s.Apply();
        var cues = s.Timeline.Recent.Select(PhysicalResolutionTimeline.Describe).ToArray();
        Assert.That(cues, Is.EqualTo(new[] { "P2 damage: 3", "P1 energy: 3 > 1" }));
    }

    [Test]
    public void RedactedReactionDoesNotBecomeOutcomeCue()
    {
        var s = new Scope();
        s.Add(GameplayEventType.ReactionWindowOffered,
            new ReactionWindowGameplayEventPayload(1, "private eligibility"), 1);
        Assert.That(s.Apply(), Is.EqualTo(ResolutionCapture.Advanced));
        Assert.That(s.Timeline.Recent, Is.Empty);
        Assert.That(s.Timeline.LastRoll, Is.Null);
        Assert.That(s.Timeline.LastSequenceNumber, Is.EqualTo(1));
    }

    [Test]
    public void FastTurnAdvanceRetainsCommittedLastRoll()
    {
        var s = new Scope();
        s.Attack(GameplayEventType.AttackLanded);
        s.Add(GameplayEventType.TurnCompleted);
        s.Add(GameplayEventType.TurnStarted);
        s.Apply();
        Assert.That(s.Timeline.LastRoll.FirstDie, Is.EqualTo(4));
    }

    [Test]
    public void HistoryIsBoundedAndOrdered()
    {
        var s = new Scope();
        for (int i = 0; i < 9; i++) s.Attack(GameplayEventType.AttackMissed, 5);
        s.Apply();
        Assert.That(s.Timeline.Recent.Select(x => x.SequenceNumber), Is.EqualTo(new long[] { 4, 5, 6, 7, 8, 9 }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NewGenerationOrBoardResyncClearsLastOutcome(bool resync)
    {
        var s = new Scope();
        s.Attack(GameplayEventType.AttackLanded);
        s.Apply();
        if (!resync) s.Lifetime.Begin(s.Match);
        s.Attack(GameplayEventType.AttackMissed);
        Assert.That(s.Apply(resync), Is.EqualTo(ResolutionCapture.Baseline));
        Assert.That(s.Timeline.Recent, Is.Empty);
        Assert.That(s.Timeline.LastRoll, Is.Null);
    }
}
