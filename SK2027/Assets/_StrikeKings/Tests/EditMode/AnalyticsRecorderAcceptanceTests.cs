using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsRecorderAcceptanceTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsRecorder Enabled() => new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));

    private static void Start(MatchController c, AnalyticsRecorder r)
    {
        Assert.That(r.EventTally, Is.Null);
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(r.EventTally.TotalEvents, Is.Zero);
        Assert.That(c.InitializeMatch().Success, Is.True);
    }

    internal static void AssertTally(AnalyticsRecorder r, MatchController c)
    {
        var tally = r.EventTally;
        Assert.That(tally, Is.Not.Null);
        var prefix = c.CreateGameplayHistorySnapshot().Events.Take((int)r.AcceptedEventCount).ToArray();
        Assert.That(tally.TotalEvents, Is.EqualTo(r.AcceptedEventCount));
        Assert.That(tally.Records.Sum(x => x.Total), Is.EqualTo(prefix.LongLength));
        foreach (GameplayEventType type in Enum.GetValues(typeof(GameplayEventType)))
        {
            Assert.That(tally.GetCount(type), Is.EqualTo(prefix.LongCount(e => e.EventType == type)), type.ToString());
            foreach (int? seat in new int?[] { 0, 1, null })
                Assert.That(tally.GetSourceCount(type, seat), Is.EqualTo(prefix.LongCount(e => e.EventType == type && e.SourcePlayerIndex == seat)), type.ToString());
        }
        Assert.That(tally.Records.Select(x => x.EventType), Is.EqualTo(tally.Records.Select(x => x.EventType).OrderBy(x => x)));
    }

    internal static void AssertAggregateConsistency(AnalyticsRecorder r)
    {
        var participants = new[] { r.PlayerOneStatistics, r.PlayerTwoStatistics };
        Assert.That(participants[0].DamageDealt, Is.EqualTo(participants[1].DamageReceived));
        Assert.That(participants[1].DamageDealt, Is.EqualTo(participants[0].DamageReceived));
        for (int seat = 0; seat < 2; seat++)
        {
            var p = participants[seat];
            var cards = r.CardStatistics.Records.Where(x => x.PlayerIndex == seat).ToArray();
            Assert.That(p.AttacksAttempted, Is.EqualTo(p.AttacksLanded + p.AttacksMissed));
            Assert.That(cards.Sum(x => x.AttacksAttempted), Is.EqualTo(p.AttacksAttempted));
            Assert.That(cards.Sum(x => x.AttacksLanded), Is.EqualTo(p.AttacksLanded));
            Assert.That(cards.Sum(x => x.AttacksMissed), Is.EqualTo(p.AttacksMissed));
            Assert.That(cards.Sum(x => x.DamageDealt), Is.EqualTo(p.DamageDealt));
            Assert.That(cards.Sum(x => x.TimesDrawn), Is.EqualTo(p.CardsDrawn));
            Assert.That(cards.Sum(x => x.TimesDiscarded), Is.EqualTo(p.CardsDiscarded));
            Assert.That(p.CardsDrawn, Is.EqualTo(r.EventTally.GetSourceCount(GameplayEventType.CardDrawn, seat)));
            Assert.That(p.CardsDiscarded, Is.EqualTo(r.EventTally.GetSourceCount(GameplayEventType.CardDiscarded, seat)));
            Assert.That(p.DeckRefreshes, Is.EqualTo(r.EventTally.GetSourceCount(GameplayEventType.DeckRefreshed, seat)));
            var reaction = r.ReactionStatistics.Records.Single(x => x.PlayerIndex == seat);
            var observation = r.ReactionObservations.Single(x => x.PlayerIndex == seat);
            Assert.That(observation.ObservedWindowsOffered, Is.EqualTo(reaction.WindowsOffered + observation.PendingUnclassifiedWindows));
            Assert.That(reaction.WindowsOffered, Is.EqualTo(reaction.WindowsClaimed + reaction.WindowsDeclined + reaction.WindowsTimedOut + reaction.WindowsCanceled));
            Assert.That(observation.ObservedWindowsOffered, Is.EqualTo(r.EventTally.GetSourceCount(GameplayEventType.ReactionWindowOffered, seat)));
            Assert.That(reaction.ReactionsSubmitted, Is.EqualTo(r.EventTally.GetSourceCount(GameplayEventType.ReactionSubmitted, seat)));
            Assert.That(reaction.ReactionsResolved, Is.EqualTo(r.EventTally.GetSourceCount(GameplayEventType.ReactionResolved, seat)));
        }
        foreach (var effect in r.EffectStatistics.Records)
        {
            var sources = r.EffectAttributions.Where(x => x.TargetPlayerIndex == effect.PlayerIndex && x.EffectId == effect.EffectId).Select(x => x.Statistics).ToArray();
            Assert.That(sources.Sum(x => x.TimesApplied), Is.EqualTo(effect.TimesApplied));
            Assert.That(sources.Sum(x => x.TimesRefreshed), Is.EqualTo(effect.TimesRefreshed));
            Assert.That(sources.Sum(x => x.TimesTriggered), Is.EqualTo(effect.TimesTriggered));
            Assert.That(sources.Sum(x => x.TimesConsumed), Is.EqualTo(effect.TimesConsumed));
            Assert.That(sources.Sum(x => x.TimesExpired), Is.EqualTo(effect.TimesExpired));
            Assert.That(sources.Sum(x => x.TimesRemoved), Is.EqualTo(effect.TimesRemoved));
        }
    }

    [TestCase(MatchMode.LocalPlayerVsPlayer)]
    [TestCase(MatchMode.PlayerVsAI)]
    public void Acceptance_TallyCoversEveryAcceptedEventAndStableTerminalSnapshot(MatchMode mode)
    {
        var c = CreateMatch(mode: mode);
        using var r = Enabled();
        Start(c, r);
        var initial = r.EventTally;
        Assert.That(initial.TotalEvents, Is.EqualTo(4));
        AssertTally(r, c);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertTally(r, c);
        AssertAggregateConsistency(r);
        var terminal = r.FinalizedMatch;
        Assert.That(terminal, Is.Not.Null);
        Assert.That(r.EventTally, Is.SameAs(terminal.EventTally));
        Assert.That(r.EventTally, Is.SameAs(r.CaptureClosure.EventTally));
        Assert.That(r.EventTally.GetCount(GameplayEventType.MatchAborted), Is.EqualTo(1));
        Assert.That(initial.TotalEvents, Is.EqualTo(4));
        Assert.That(r.TryCleanupCapture(), Is.True);
        Assert.That(typeof(AnalyticsRecorder).GetField("eventTallyAccumulator", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(r), Is.Null);
        Assert.That(r.EventTally, Is.SameAs(terminal.EventTally));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Acceptance_CompletedRecordAndTallyAgreeWithActualWinner(int winnerIndex)
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        Start(c, r);
        var loser = winnerIndex == 0 ? c.PlayerTwo : c.PlayerOne;
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        AssertTally(r, c);
        AssertAggregateConsistency(r);
        Assert.That(r.CompletedRecord, Is.Not.Null);
        Assert.That(r.CompletedRecord.Outcome.WinnerPlayerIndex, Is.EqualTo(winnerIndex));
        Assert.That(r.EventTally.GetSourceCount(GameplayEventType.MatchCompleted, winnerIndex), Is.EqualTo(1));
        Assert.That(r.EventTally.GetCount(GameplayEventType.MatchAborted), Is.Zero);
        Assert.That(r.FinalizedMatch.EventTally, Is.SameAs(r.EventTally));
    }

    [Test]
    public void Acceptance_PrestartAbortCountsTerminalWithoutInventingStart()
    {
        var c = CreateMatch();
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.Match.TryBeginInitialization(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertTally(r, c);
        Assert.That(r.EventTally.TotalEvents, Is.EqualTo(1));
        Assert.That(r.EventTally.GetCount(GameplayEventType.MatchStarted), Is.Zero);
        Assert.That(r.EventTally.GetSourceCount(GameplayEventType.MatchAborted, null), Is.EqualTo(1));
        Assert.That(r.PlayerOneStatistics, Is.Null);
        Assert.That(r.CompletedRecord, Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Acceptance_StoppedCaptureTallyIsOnlyObservedPrefix(bool missedEvents)
    {
        var c = CreateMatch();
        using var r = Enabled();
        Start(c, r);
        if (missedEvents)
        {
            Assert.That(c.UnregisterGameplayObserver(r), Is.True);
            Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
            Assert.That(r.TryCleanupCapture(), Is.True);
        }
        else Assert.That(r.TryDetach(), Is.True);
        var frozen = r.EventTally;
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertTally(r, c);
        Assert.That(frozen, Is.SameAs(r.CaptureClosure.EventTally));
        Assert.That(r.EventTally.GetCount(GameplayEventType.MatchAborted), Is.Zero);
        Assert.That(r.FinalizedMatch, Is.Null);
    }

    [Test]
    public void Acceptance_DisabledCollectionNeverCreatesTally()
    {
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: false,
            localPersistenceEnabled: true, localExportEnabled: true));
        Assert.That(r.TryAttach(c), Is.False);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.EventTally, Is.Null);
    }

    private sealed class Callback : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> action;
        public Callback(Action<GameplayEvent> action) { this.action = action; }
        public void OnGameplayEvent(GameplayEvent e) => action(e);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Acceptance_FabricatedCallbackDuringDeliveryCannotRedirectOrInterruptCapture(bool futureSequence)
    {
        var c = CreateMatch();
        using var r = Enabled();
        bool sent = false;
        var probe = new Callback(e =>
        {
            if (sent || e.EventType != GameplayEventType.CardDrawn) return;
            var future = new GameplayEvent(e.MatchId, e.SequenceNumber + (futureSequence ? 1 : 0), e.EventType,
                e.TurnNumber, e.RoundNumber, e.SourcePlayerIndex, e.TargetPlayerIndex,
                new CardGameplayEventPayload("audit-fabricated", int.MaxValue));
            sent = true;
            ((IGameplayEventObserver)r).OnGameplayEvent(future);
        });
        Assert.That(c.RegisterGameplayObserver(probe), Is.True);
        Start(c, r);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(sent, Is.True);
        Assert.That(r.CardStatistics.Records.Any(x => x.CardId == "audit-fabricated"), Is.False);
        Assert.That(r.IsCaptureClosed, Is.False);
        AssertTally(r, c);
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertTally(r, c);
        Assert.That(r.CaptureClosure.Reason, Is.EqualTo(AnalyticsCaptureCloseReason.Aborted));
    }

    [Test]
    public void Acceptance_TallyCannotBeMutatedOrChangedByReplay()
    {
        var c = CreateMatch();
        using var r = Enabled();
        Start(c, r);
        var snapshot = r.EventTally;
        Assert.Throws<NotSupportedException>(() => ((IList<AnalyticsEventCount>)snapshot.Records).Clear());
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetSourceCount(GameplayEventType.MatchStarted, 2));
        foreach (var e in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)r).OnGameplayEvent(e);
        Assert.That(r.EventTally.TotalEvents, Is.EqualTo(snapshot.TotalEvents));
        Assert.That(c.AbortMatch().Success, Is.True);
        var frozen = r.EventTally;
        foreach (var e in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)r).OnGameplayEvent(e);
        Assert.That(r.EventTally, Is.SameAs(frozen));
    }

    [Test]
    public void Acceptance_ParticipantAccumulatorRejectsDuplicateResourceAndCardEvents()
    {
        Guid id = Guid.NewGuid();
        var a = new AnalyticsParticipantAccumulator(50, 0, 50, 0);
        var events = new[] {
            new GameplayEvent(id, 1, GameplayEventType.EnergyGained, 1, 1, 0, null, new ResourceGameplayEventPayload(0, 2)),
            new GameplayEvent(id, 2, GameplayEventType.CardDrawn, 1, 1, 0, null, new CardGameplayEventPayload("a", 1)),
            new GameplayEvent(id, 3, GameplayEventType.CardDiscarded, 1, 1, 0, null, new CardGameplayEventPayload("a", 1)),
            new GameplayEvent(id, 4, GameplayEventType.DeckRefreshed, 1, 1, 0, null, new DeckRefreshGameplayEventPayload(3, 1, 0))
        };
        foreach (var e in events) { a.Accumulate(e); a.Accumulate(e); }
        foreach (var e in events) a.Accumulate(e);
        var p = a.CreateSnapshot(0);
        Assert.That(p.EnergyGained, Is.EqualTo(2));
        Assert.That(p.CardsDrawn, Is.EqualTo(1));
        Assert.That(p.CardsDiscarded, Is.EqualTo(1));
        Assert.That(p.DeckRefreshes, Is.EqualTo(1));
    }

    [Test]
    public void Acceptance_ContradictoryAttackCardEvidenceCannotRedirectParticipantTotals()
    {
        Guid id = Guid.NewGuid();
        var a = new AnalyticsParticipantAccumulator(50, 0, 50, 0);
        var cards = new AnalyticsCardAccumulator();
        var events = new[] {
            new GameplayEvent(id, 1, GameplayEventType.AttackAttempted, 1, 1, 0, 1, new AttackGameplayEventPayload(1, 0, "actual", 1, 3, 4, 1)),
            new GameplayEvent(id, 2, GameplayEventType.AttackLanded, 1, 1, 0, 1, new AttackGameplayEventPayload(1, 0, "conflict", 2, 3, 4, 1)),
            new GameplayEvent(id, 3, GameplayEventType.DamageApplied, 1, 1, 0, 1, new DamageGameplayEventPayload(1, 0, "conflict", 2, 7, 7)),
            new GameplayEvent(id, 4, GameplayEventType.AttackLanded, 1, 1, 0, 1, new AttackGameplayEventPayload(1, 0, "actual", 1, 3, 4, 1)),
            new GameplayEvent(id, 5, GameplayEventType.DamageApplied, 1, 1, 0, 1, new DamageGameplayEventPayload(1, 0, "actual", 1, 5, 3)),
            new GameplayEvent(id, 6, GameplayEventType.AttackCanceled, 1, 1, 0, 1, new AttackGameplayEventPayload(1, 0, "conflict", 2, 3, null, 0))
        };
        foreach (var e in events) { a.Accumulate(e); cards.Accumulate(e); }
        var p = a.CreateSnapshot(0);
        Assert.That(p.AttacksLanded, Is.EqualTo(1));
        Assert.That(p.DamageDealt, Is.EqualTo(3));
        Assert.That(a.CreateSnapshot(1).DamageReceived, Is.EqualTo(3));
        var card = cards.CreateSnapshot().Records.Single();
        Assert.That(card.CardId, Is.EqualTo("actual"));
        Assert.That(card.AttacksLanded, Is.EqualTo(p.AttacksLanded));
        Assert.That(card.DamageDealt, Is.EqualTo(p.DamageDealt));
    }

    [Test]
    public void Acceptance_ConflictingInstanceDefinitionAcrossOperationsRejectedConsistently()
    {
        Guid id = Guid.NewGuid();
        var p = new AnalyticsParticipantAccumulator(50, 0, 50, 0);
        var cards = new AnalyticsCardAccumulator();
        var events = new[] {
            new GameplayEvent(id, 1, GameplayEventType.CardDrawn, 1, 1, 0, null, new CardGameplayEventPayload("actual", 1)),
            new GameplayEvent(id, 2, GameplayEventType.CardDiscarded, 1, 1, 0, null, new CardGameplayEventPayload("conflict", 1)),
            new GameplayEvent(id, 3, GameplayEventType.CardDiscarded, 1, 1, 0, null, new CardGameplayEventPayload("actual", 1)),
            new GameplayEvent(id, 4, GameplayEventType.AttackLanded, 1, 1, 0, 1, new AttackGameplayEventPayload(1, 0, "conflict", 1, 3, 4, 1)),
            new GameplayEvent(id, 5, GameplayEventType.AttackLanded, 1, 1, 0, 1, new AttackGameplayEventPayload(1, 0, "actual", 1, 3, 4, 1))
        };
        foreach (var e in events) { p.Accumulate(e); cards.Accumulate(e); }
        var summary = p.CreateSnapshot(0);
        var card = cards.CreateSnapshot().Records.Single();
        Assert.That(summary.CardsDrawn, Is.EqualTo(1));
        Assert.That(summary.CardsDiscarded, Is.EqualTo(1));
        Assert.That(summary.AttacksLanded, Is.EqualTo(1));
        Assert.That(card.TimesDiscarded, Is.EqualTo(summary.CardsDiscarded));
        Assert.That(card.AttacksLanded, Is.EqualTo(summary.AttacksLanded));
    }

    [Test]
    public void Acceptance_NowOrNeverOutcomeIsTalliedWithoutOrdinaryAttackInflation()
    {
        var c = CreateMatch("Bones", "Bones", MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        Start(c, r);
        var owner = c.ActivePlayer;
        int seat = ReferenceEquals(owner, c.PlayerOne) ? 0 : 1;
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        foreach (var item in owner.GetCardsInZone(CardZone.DrawPile).Where(x => x.CardType == CardType.Energy).Take(2).ToArray())
        {
            Assert.That(c.ZoneManager.TryTransferCard(item.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
            Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, item.InstanceId).Success, Is.True);
        }
        var card = owner.GetCardsInZone(CardZone.DrawPile).First(x => x.CardType == CardType.NowOrNever);
        Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(c.CompleteEnergyPhase(owner.PlayerId).Success, Is.True);
        Assert.That(c.PlayNowOrNever(owner.PlayerId, card.InstanceId).Success, Is.True);
        if (c.IsActive) Assert.That(c.AbortMatch().Success, Is.True);
        AssertTally(r, c);
        AssertAggregateConsistency(r);
        Assert.That(r.EventTally.GetSourceCount(GameplayEventType.NowOrNeverAttempted, seat), Is.EqualTo(1));
        Assert.That(r.EventTally.GetCount(GameplayEventType.NowOrNeverSucceeded) +
            r.EventTally.GetCount(GameplayEventType.NowOrNeverFailed), Is.EqualTo(1));
        var stats = r.CardStatistics.Records.Single(x => x.PlayerIndex == seat && x.CardId == card.CardId);
        Assert.That(stats.AttacksAttempted, Is.Zero);
        Assert.That(stats.EnergySpent, Is.EqualTo(2));
    }


    [Test]
    public void Acceptance_RecorderProcessingFaultStopsCaptureWithoutStoppingGameplay()
    {
        var c = CreateMatch();
        using var r = Enabled();
        Start(c, r);
        long fullyProcessed = r.AcceptedEventCount;
        // Deliberate test-only failure injection: remove a required internal
        // accumulator so the next accepted event throws in the recorder.
        var field = typeof(AnalyticsRecorder).GetField("eventTallyAccumulator", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        field.SetValue(r, null);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(r.HasCaptureProcessingFault, Is.True);
        Assert.That(r.AcceptedEventCount, Is.EqualTo(fullyProcessed + 1));
        Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(r.TryCleanupCapture(), Is.True);
        Assert.That(r.CaptureClosure.Reason, Is.EqualTo(AnalyticsCaptureCloseReason.ProcessingFault));
        Assert.That(r.CaptureClosure.HasProcessingFault, Is.True);
        Assert.That(r.CaptureClosure.LastFullyProcessedSequence, Is.EqualTo(fullyProcessed));
        Assert.That(r.CaptureClosure.IsPartial, Is.True);
        Assert.That(r.FinalizedMatch, Is.Null);
        Assert.That(r.CompletedRecord, Is.Null);
        Assert.That(c.AbortMatch().Success, Is.True);
    }

    [Test]
    public void Acceptance_TallyAndObserverIdentityDoNotAlterSeededGameplay()
    {
        var c = CreateMatch(seed: 412);
        var control = CreateMatch(seed: 412);
        using var r = Enabled();
        Start(c, r);
        Assert.That(control.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(control.ResolveBeginDraw(control.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(GetHandIds(c.ActivePlayer), Is.EqualTo(GetHandIds(control.ActivePlayer)));
        Assert.That(GetOrderedDeckIds(c.ActivePlayer), Is.EqualTo(GetOrderedDeckIds(control.ActivePlayer)));
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(control.AbortMatch().Success, Is.True);
        Assert.That(c.CreateGameplayHistorySnapshot().Events.Select(e => e.EventType),
            Is.EqualTo(control.CreateGameplayHistorySnapshot().Events.Select(e => e.EventType)));
        for (int i = 0; i < 8; i++)
        {
            Assert.That(c.Randomness.NextGameplay(1, 7), Is.EqualTo(control.Randomness.NextGameplay(1, 7)));
            Assert.That(c.Randomness.NextPlanning(1, 7), Is.EqualTo(control.Randomness.NextPlanning(1, 7)));
            Assert.That(c.Randomness.NextNonGameplay(1, 7), Is.EqualTo(control.Randomness.NextNonGameplay(1, 7)));
        }
    }

}
