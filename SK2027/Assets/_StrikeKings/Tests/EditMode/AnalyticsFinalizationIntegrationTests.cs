using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsFinalizationIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsRecorder Enabled() => new AnalyticsRecorder(
        new AnalyticsSettings(collectionEnabled: true), "2027-test", "1.1-test");

    private static void AttachAndStart(MatchController c, AnalyticsRecorder r)
    {
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(r.FinalizedMatch, Is.Null);
        Assert.That(r.CompletedRecord, Is.Null);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(r.HasFinalizedMatch, Is.False);
    }

    private static void ToAttack(MatchController c)
    {
        int id = c.ActivePlayer.PlayerId;
        Assert.That(c.ResolveBeginDraw(id).Success, Is.True);
        Assert.That(c.CompleteEnergyPhase(id).Success, Is.True);
    }

    private static void CompleteTurn(MatchController c)
    {
        ToAttack(c);
        int id = c.ActivePlayer.PlayerId;
        Assert.That(c.CompleteAttackPhase(id).Success, Is.True);
        Assert.That(c.ResolveCleanupExchange(id, null).Success, Is.True);
        int count = c.GetRequiredCleanupDiscardCount(id).Value;
        var selected = c.ActivePlayer.GetCardsInZone(CardZone.Hand)
            .Take(count).Select(x => x.InstanceId).ToArray();
        Assert.That(c.ResolveMandatoryCleanup(id, selected).Success, Is.True);
        Assert.That(c.CompleteEndPhase(id).Success, Is.True);
    }

    private static void WinByDamage(MatchController c, PlayerState winner)
    {
        PlayerState loser = c.Match.GetOpponent(winner.PlayerId);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(damage.IsDefeated, Is.True);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
    }

    private static AnalyticsFinalizedMatch AssertTerminal(AnalyticsRecorder r, MatchController c)
    {
        Assert.That(r.HasTerminalEvent, Is.True);
        Assert.That(r.HasFinalizedMatch, Is.True);
        var result = r.FinalizedMatch;
        Assert.That(result, Is.Not.Null);
        Assert.That(result.MatchId, Is.EqualTo(c.MatchId));
        Assert.That(result.Seed, Is.EqualTo(c.Settings.Seed));
        Assert.That(result.Status, Is.EqualTo(c.Status));
        Assert.That(result.TotalTurns, Is.EqualTo(c.TurnNumber));
        Assert.That(result.TotalRounds, Is.EqualTo(c.RoundNumber));
        Assert.That(result.TerminalSequenceNumber, Is.EqualTo(r.LastSequenceNumber));
        Assert.That(result.TerminalSequenceNumber, Is.EqualTo(c.GameplayEventCount));
        Assert.That(result.EndedAtUtc.Offset, Is.EqualTo(TimeSpan.Zero));
        return result;
    }

    private static void AssertCompleteRecord(AnalyticsFinalizedMatch f, int winner, VictoryReason reason)
    {
        Assert.That(f.IsCompleted, Is.True);
        Assert.That(f.IsAborted, Is.False);
        Assert.That(f.AbortReason, Is.Null);
        Assert.That(f.WinnerPlayerIndex, Is.EqualTo(winner));
        Assert.That(f.VictoryReason, Is.EqualTo(reason.ToString()));
        Assert.That(f.Outcome, Is.Not.Null);
        Assert.That(f.Outcome.WinnerPlayerIndex, Is.EqualTo(winner));
        Assert.That(f.Outcome.VictoryReason, Is.EqualTo(reason.ToString()));
        Assert.That(f.Outcome.TotalTurns, Is.EqualTo(f.TotalTurns));
        Assert.That(f.Outcome.TotalRounds, Is.EqualTo(f.TotalRounds));
        Assert.That(f.Outcome.CompletedAtUtc, Is.EqualTo(f.EndedAtUtc));
        Assert.That(f.RecordAvailability, Is.EqualTo(AnalyticsCompletedRecordAvailability.Available));
        var record = f.CompletedRecord;
        Assert.That(record, Is.Not.Null);
        Assert.That(record.MatchId, Is.EqualTo(f.MatchId));
        Assert.That(record.Seed, Is.EqualTo(f.Seed));
        Assert.That(record.SchemaVersion, Is.GreaterThan(0));
        Assert.That(record.Metadata, Is.SameAs(f.Metadata));
        Assert.That(record.Outcome, Is.SameAs(f.Outcome));
        Assert.That(record.PlayerOneStatistics, Is.SameAs(f.PlayerOneStatistics));
        Assert.That(record.PlayerTwoStatistics, Is.SameAs(f.PlayerTwoStatistics));
        Assert.That(record.CardStatistics, Is.SameAs(f.CardStatistics));
        Assert.That(record.EffectStatistics, Is.SameAs(f.EffectStatistics));
        Assert.That(record.ReactionStatistics, Is.SameAs(f.ReactionStatistics));
        Assert.That(f.ReactionObservations.Count, Is.EqualTo(2));
        Assert.That(f.EffectAttributions, Is.Not.Null);
        Assert.That(f.WallClockDuration.Value, Is.GreaterThanOrEqualTo(TimeSpan.Zero));
        Assert.That(f.ElapsedDuration.Value, Is.GreaterThanOrEqualTo(TimeSpan.Zero));
        Assert.That(record.Duration, Is.EqualTo(f.WallClockDuration.Value));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Finalization_ResourceVictoryBuildsFullRecordForActualWinner(int winnerIndex)
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        AttachAndStart(c, r);
        ToAttack(c);
        var winner = winnerIndex == 0 ? c.PlayerOne : c.PlayerTwo;
        var before = winnerIndex == 0 ? r.PlayerTwoStatistics : r.PlayerOneStatistics;
        WinByDamage(c, winner);
        var f = AssertTerminal(r, c);
        AssertCompleteRecord(f, winnerIndex, VictoryReason.DurabilityDepleted);
        Assert.That(r.CompletedRecord, Is.SameAs(f.CompletedRecord));
        var loser = winnerIndex == 0 ? f.PlayerTwoStatistics : f.PlayerOneStatistics;
        Assert.That(loser.FinalDurability, Is.Zero);
        Assert.That(before.FinalDurability, Is.GreaterThan(0));
        Assert.That(f.CardStatistics.Records.Count(), Is.GreaterThan(0));
        Assert.That(f.StartInfo, Is.SameAs(r.StartInfo));
    }

    [Test]
    public void Finalization_DeckExhaustionPreservesAuthoritativeReason()
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        AttachAndStart(c, r);
        var loser = c.ActivePlayer;
        var winner = c.Match.GetOpponent(loser.PlayerId);
        foreach (var card in loser.GetCardsInZone(CardZone.DrawPile).ToArray())
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);
        loser.Durability.ApplyDamage(loser.Durability.CurrentDurability - 5);
        Assert.That(c.ResolveBeginDraw(loser.PlayerId).IsMatchCompleted, Is.True);
        var f = AssertTerminal(r, c);
        AssertCompleteRecord(f, ReferenceEquals(winner, c.PlayerOne) ? 0 : 1, VictoryReason.DeckExhaustion);
    }

    [Test]
    public void Finalization_TurnAndRoundTotalsFromTerminalNotCompletedTurnCount()
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        AttachAndStart(c, r);
        CompleteTurn(c);
        CompleteTurn(c);
        ToAttack(c);
        WinByDamage(c, c.ActivePlayer);
        var f = AssertTerminal(r, c);
        Assert.That(f.TotalTurns, Is.EqualTo(3));
        Assert.That(f.TotalRounds, Is.EqualTo(2));
        AssertCompleteRecord(f, f.WinnerPlayerIndex.Value, VictoryReason.DurabilityDepleted);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Finalization_AbortOrActiveDisposalDoesNotCreateVictoryRecord(bool dispose)
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        AttachAndStart(c, r);
        ToAttack(c);
        if (dispose) c.Dispose();
        else Assert.That(c.AbortMatch().Success, Is.True);
        var f = AssertTerminal(r, c);
        Assert.That(f.IsAborted, Is.True);
        Assert.That(f.IsCompleted, Is.False);
        Assert.That(f.AbortReason, Is.EqualTo("Aborted"));
        Assert.That(f.WinnerPlayerIndex, Is.Null);
        Assert.That(f.VictoryReason, Is.Null);
        Assert.That(f.Outcome, Is.Null);
        Assert.That(r.CompletedRecord, Is.Null);
        Assert.That(f.RecordAvailability, Is.EqualTo(AnalyticsCompletedRecordAvailability.Aborted));
        Assert.That(f.Metadata, Is.Not.Null);
        Assert.That(f.PlayerOneStatistics, Is.Not.Null);
        Assert.That(f.PlayerTwoStatistics, Is.Not.Null);
        Assert.That(f.CardStatistics, Is.Not.Null);
        Assert.That(f.EffectStatistics, Is.Not.Null);
        Assert.That(f.ReactionStatistics, Is.Not.Null);
        Assert.That(f.ElapsedDuration, Is.Not.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Finalization_InitializationAbortHasNoInventedStartOrStatistics(bool dispose)
    {
        var c = CreateMatch();
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.Match.TryBeginInitialization(), Is.True);
        if (dispose) c.Dispose();
        else Assert.That(c.AbortMatch().Success, Is.True);
        var f = AssertTerminal(r, c);
        Assert.That(f.AbortReason, Is.EqualTo("InitializationAborted"));
        Assert.That(f.TotalTurns, Is.Zero);
        Assert.That(f.TotalRounds, Is.Zero);
        Assert.That(f.StartInfo, Is.Null);
        Assert.That(f.Metadata, Is.Null);
        Assert.That(f.WallClockDuration, Is.Null);
        Assert.That(f.ElapsedDuration, Is.Null);
        Assert.That(f.PlayerOneStatistics, Is.Null);
        Assert.That(f.PlayerTwoStatistics, Is.Null);
        Assert.That(f.CardStatistics, Is.Null);
        Assert.That(f.EffectStatistics, Is.Null);
        Assert.That(f.ReactionStatistics, Is.Null);
        Assert.That(f.Outcome, Is.Null);
        Assert.That(f.CompletedRecord, Is.Null);
    }

    [Test]
    public void Finalization_UnstartedDisposalDoesNotFabricateTerminalSnapshot()
    {
        var c = CreateMatch();
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        c.Dispose();
        Assert.That(r.HasTerminalEvent, Is.False);
        Assert.That(r.FinalizedMatch, Is.Null);
    }

    [Test]
    public void Finalization_MissingPveMetadataPreservesOutcomeWithoutInventingRoles()
    {
        var c = CreateMatch();
        using var r = Enabled();
        AttachAndStart(c, r);
        ToAttack(c);
        WinByDamage(c, c.PlayerOne);
        var f = AssertTerminal(r, c);
        Assert.That(f.IsCompleted, Is.True);
        Assert.That(f.Outcome.WinnerPlayerIndex, Is.Zero);
        Assert.That(f.Metadata, Is.Null);
        Assert.That(f.CompletedRecord, Is.Null);
        Assert.That(f.RecordAvailability, Is.EqualTo(AnalyticsCompletedRecordAvailability.MissingParticipantMetadata));
        Assert.That(f.PlayerTwoStatistics.FinalDurability, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Finalization_DetachOrRecorderDisposeBeforeTerminalDoesNotInventRecord(bool dispose)
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        AttachAndStart(c, r);
        long count = r.AcceptedEventCount;
        if (dispose) r.Dispose();
        else Assert.That(r.TryDetach(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.FinalizedMatch, Is.Null);
        Assert.That(r.AcceptedEventCount, Is.EqualTo(count));
    }

    [Test]
    public void Finalization_DuplicateReplayAndDisposalNeverReplacePublishedRecord()
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        AttachAndStart(c, r);
        ToAttack(c);
        WinByDamage(c, c.PlayerTwo);
        var f = AssertTerminal(r, c);
        long count = r.AcceptedEventCount;
        foreach (var e in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)r).OnGameplayEvent(e);
        Assert.That(c.AbortMatch().Success, Is.False);
        Assert.That(r.TryDetach(), Is.True);
        r.Dispose();
        c.Dispose();
        Assert.That(r.FinalizedMatch, Is.SameAs(f));
        Assert.That(r.CompletedRecord, Is.SameAs(f.CompletedRecord));
        Assert.That(r.AcceptedEventCount, Is.EqualTo(count));
    }

    [Test]
    public void Finalization_DisabledCollectorDoesNotCaptureAnyTerminalRecord()
    {
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: false,
            localPersistenceEnabled: true, localExportEnabled: true));
        Assert.That(r.TryAttach(c), Is.False);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(r.FinalizedMatch, Is.Null);
        Assert.That(r.CompletedRecord, Is.Null);
        Assert.That(r.AcceptedEventCount, Is.Zero);
    }

    [Test]
    public void Finalization_SeparateRecordersOnSameMatchReceiveIndependentSnapshots()
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var first = Enabled();
        using var second = Enabled();
        Assert.That(first.TryAttach(c), Is.True);
        AttachAndStart(c, second);
        ToAttack(c);
        WinByDamage(c, c.PlayerTwo);
        var a = AssertTerminal(first, c);
        var b = AssertTerminal(second, c);
        Assert.That(a, Is.Not.SameAs(b));
        Assert.That(a.MatchId, Is.EqualTo(b.MatchId));
        Assert.That(a.WinnerPlayerIndex, Is.EqualTo(b.WinnerPlayerIndex));
        Assert.That(a.PlayerOneStatistics.FinalDurability, Is.EqualTo(b.PlayerOneStatistics.FinalDurability));
    }

    [Test]
    public void Finalization_DeterministicGameplayAndRandomStreamsUnaffected()
    {
        var c = CreateMatch(seed: 404, mode: MatchMode.LocalPlayerVsPlayer);
        var control = CreateMatch(seed: 404, mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        AttachAndStart(c, r);
        Assert.That(control.InitializeMatch().Success, Is.True);
        ToAttack(c);
        ToAttack(control);
        Assert.That(GetHandIds(c.ActivePlayer), Is.EqualTo(GetHandIds(control.ActivePlayer)));
        Assert.That(GetOrderedDeckIds(c.ActivePlayer), Is.EqualTo(GetOrderedDeckIds(control.ActivePlayer)));
        WinByDamage(c, c.PlayerOne);
        WinByDamage(control, control.PlayerOne);
        Assert.That(c.GameplayEventCount, Is.EqualTo(control.GameplayEventCount));
        Assert.That(c.VictoryReason, Is.EqualTo(control.VictoryReason));
        for (int i = 0; i < 8; i++)
        {
            Assert.That(c.Randomness.NextGameplay(1, 7), Is.EqualTo(control.Randomness.NextGameplay(1, 7)));
            Assert.That(c.Randomness.NextPlanning(1, 7), Is.EqualTo(control.Randomness.NextPlanning(1, 7)));
            Assert.That(c.Randomness.NextNonGameplay(1, 7), Is.EqualTo(control.Randomness.NextNonGameplay(1, 7)));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Finalization_PendingResourceVictoryOnlyFinalizesOnTerminalCommit(bool abort)
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        AttachAndStart(c, r);
        ToAttack(c);
        var winner = c.ActivePlayer;
        var loser = c.Match.GetOpponent(winner.PlayerId);
        var blocker = winner.GetCardsInZone(CardZone.DrawPile).First();
        Assert.That(c.ZoneManager.TryTransferCard(blocker.InstanceId, CardZone.DrawPile, CardZone.Resolving), Is.True);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.False);
        Assert.That(c.HasPendingResourceVictory, Is.True);
        Assert.That(r.FinalizedMatch, Is.Null);
        if (abort)
        {
            Assert.That(c.AbortMatch().Success, Is.True);
            Assert.That(AssertTerminal(r, c).IsAborted, Is.True);
        }
        else
        {
            Assert.That(c.ZoneManager.TryTransferCard(blocker.InstanceId, CardZone.Resolving, CardZone.DiscardPile), Is.True);
            Assert.That(c.RetryPendingResourceVictory(loser.PlayerId).IsMatchCompleted, Is.True);
            var f = AssertTerminal(r, c);
            AssertCompleteRecord(f, ReferenceEquals(winner, c.PlayerOne) ? 0 : 1, VictoryReason.DurabilityDepleted);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Finalization_NowOrNeverOnlyMatchingOutcomeFinalizes(bool matching)
    {
        var c = CreateMatch("Bones", "Bones", MatchMode.LocalPlayerVsPlayer);
        using var r = Enabled();
        AttachAndStart(c, r);
        var owner = c.ActivePlayer;
        int seat = ReferenceEquals(owner, c.PlayerOne) ? 0 : 1;
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        foreach (var item in owner.GetCardsInZone(CardZone.DrawPile)
            .Where(x => x.CardType == CardType.Energy).Take(2).ToArray())
        {
            Assert.That(c.ZoneManager.TryTransferCard(item.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
            Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, item.InstanceId).Success, Is.True);
        }
        var card = owner.GetCardsInZone(CardZone.DrawPile).First(x => x.CardType == CardType.NowOrNever);
        Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(c.CompleteEnergyPhase(owner.PlayerId).Success, Is.True);
        int seed = Enumerable.Range(1, 1024).First(x =>
            new DiceService(new RandomService(x)).RollTwoD6().HasMatchingDice == matching);
        var dice = new DiceService(new RandomService(seed));
        var committed = c.NowOrNeverCommitments.TryCommit(owner.PlayerId, card.InstanceId);
        Assert.That(committed.Success, Is.True);
        var executed = new NowOrNeverExecutionResolver(c.NowOrNeverCommitments, dice).TryExecute(committed.Commitment);
        bool premature = r.HasFinalizedMatch;
        var result = c.RetryCommittedNowOrNeverResolution(owner.PlayerId, committed.Commitment);
        Assert.That(executed.Success, Is.True);
        Assert.That(premature, Is.False);
        Assert.That(result.Success, Is.True);
        Assert.That(result.IsMatchCompleted, Is.EqualTo(matching));
        if (!matching)
        {
            Assert.That(r.FinalizedMatch, Is.Null);
            Assert.That(c.AbortMatch().Success, Is.True);
            Assert.That(AssertTerminal(r, c).IsAborted, Is.True);
        }
        else
        {
            var f = AssertTerminal(r, c);
            AssertCompleteRecord(f, seat, VictoryReason.NowOrNever);
        }
        var stats = r.FinalizedMatch.CardStatistics.Records.Single(x => x.PlayerIndex == seat && x.CardId == card.CardId);
        Assert.That(stats.TimesResolved, Is.EqualTo(1));
        Assert.That(stats.EnergySpent, Is.EqualTo(2));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Finalization_PveMetadataRetainedFromActualDecisionHost(bool automated)
    {
        using var catalog = new EffectCatalogTestFixture();
        var baseline = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        using var c = MatchController.CreateReactionAware(new MatchSettings(baseline.Mode,
            MatchInputScheme.KeyboardMouse, AIDifficulty.Easy, baseline.Seed, baseline.CardDatabase,
            baseline.PlayerOneFighter, baseline.PlayerTwoFighter, baseline.ReactionClaimDurationSeconds,
            catalog.Catalog));
        using var r = Enabled();
        AttachAndStart(c, r);
        var host = automated ? MatchDecisionHost.CreateDevelopmentBatch(c) :
            new MatchDecisionHost(c, new LocalInputRouter(c, c.PlayerTwo.PlayerId, LocalInputDevice.KeyboardMouse));
        Assert.That(r.TryInitializeParticipants(host), Is.True);
        var metadata = r.Metadata;
        Assert.That(c.AbortMatch().Success, Is.True);
        var f = AssertTerminal(r, c);
        Assert.That(f.Metadata, Is.SameAs(metadata));
        Assert.That(f.Metadata.IsAutomatedPlaytest, Is.EqualTo(automated));
        Assert.That(f.Metadata.PlayerOne.ControllerType, Is.EqualTo("AI"));
        Assert.That(f.Metadata.PlayerTwo.ControllerType, Is.EqualTo(automated ? "AI" : "Human"));
        Assert.That(r.TryInitializeParticipants(host), Is.False);
    }

}
