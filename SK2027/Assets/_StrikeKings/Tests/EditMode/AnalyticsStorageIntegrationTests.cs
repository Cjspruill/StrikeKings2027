using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsStorageIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsSettings Persistence() => new AnalyticsSettings(
        collectionEnabled: true, localPersistenceEnabled: true);

    private static AnalyticsRecorder Recorder() => new AnalyticsRecorder(
        Persistence(), "storage-test", "rules-test");

    internal static AnalyticsStoredCapture RoundTrip(AnalyticsCaptureClosure capture)
    {
        Assert.That(capture, Is.Not.Null);
        Assert.That(AnalyticsStorageCodec.TrySerialize(Persistence(), capture, out var json), Is.True);
        Assert.That(json, Is.Not.Empty);
        Assert.That(AnalyticsStorageCodec.TryDeserialize(json, out var stored), Is.True);
        Assert.That(stored.StorageVersion, Is.EqualTo(AnalyticsStorageCodec.CurrentStorageVersion));
        Assert.That(stored.MatchId, Is.EqualTo(capture.MatchId));
        Assert.That(stored.Capture, Is.Not.SameAs(capture));
        // Re-encoding the reconstructed contracts must retain every v1 field.
        Assert.That(AnalyticsStorageCodec.TrySerialize(Persistence(), stored.Capture, out var again), Is.True);
        Assert.That(again, Is.EqualTo(json));
        return stored;
    }

    private static void Begin(MatchController c, AnalyticsRecorder r)
    {
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        int player = c.ActivePlayer.PlayerId;
        Assert.That(c.ResolveBeginDraw(player).Success, Is.True);
        Assert.That(c.CompleteEnergyPhase(player).Success, Is.True);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Storage_CompletedRecordPreservesAuthoritativeWinnerAndStatistics(int winner)
    {
        var c = CreateMatch(mode: MatchMode.LocalPlayerVsPlayer);
        using var r = Recorder();
        Begin(c, r);
        var loser = winner == 0 ? c.PlayerTwo : c.PlayerOne;
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        var stored = RoundTrip(r.CaptureClosure);
        Assert.That(stored.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Completed));
        Assert.That(stored.CompletedRecord, Is.Not.Null);
        Assert.That(stored.CompletedRecord.SchemaVersion, Is.EqualTo(r.CompletedRecord.SchemaVersion));
        Assert.That(stored.CompletedRecord.Outcome.WinnerPlayerIndex, Is.EqualTo(winner));
        Assert.That(stored.CompletedRecord.Outcome.VictoryReason, Is.EqualTo(VictoryReason.DurabilityDepleted.ToString()));
        Assert.That(stored.CompletedRecord.Duration, Is.EqualTo(r.CompletedRecord.Duration));
        Assert.That(stored.Capture.FinalizedMatch.ElapsedDuration, Is.EqualTo(r.FinalizedMatch.ElapsedDuration));
        Assert.That(stored.Capture.Metadata.GameVersion, Is.EqualTo("storage-test"));
        Assert.That(stored.Capture.EventTally.TotalEvents, Is.EqualTo(r.AcceptedEventCount));
        Assert.That(stored.Capture.CardStatistics.Records.Sum(x => x.TimesDrawn),
            Is.EqualTo(r.CardStatistics.Records.Sum(x => x.TimesDrawn)));
        Assert.That(stored.CompletedRecord.CardStatistics, Is.SameAs(stored.Capture.CardStatistics));
    }

    [Test]
    public void Storage_CompletedWithoutTrustedParticipantMetadataRetainsOutcome()
    {
        var c = CreateMatch();
        using var r = Recorder();
        Begin(c, r);
        var loser = c.PlayerTwo;
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        var stored = RoundTrip(r.CaptureClosure);
        Assert.That(stored.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Completed));
        Assert.That(stored.Capture.Metadata, Is.Null);
        Assert.That(stored.CompletedRecord, Is.Null);
        Assert.That(stored.Capture.FinalizedMatch.RecordAvailability,
            Is.EqualTo(AnalyticsCompletedRecordAvailability.MissingParticipantMetadata));
        Assert.That(stored.Capture.FinalizedMatch.Outcome.WinnerPlayerIndex, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Storage_AbortNeverBecomesVictoryRecord(bool initialization)
    {
        var c = CreateMatch();
        using var r = Recorder();
        if (initialization)
        {
            Assert.That(r.TryAttach(c), Is.True);
            Assert.That(c.Match.TryBeginInitialization(), Is.True);
        }
        else Begin(c, r);
        Assert.That(c.AbortMatch().Success, Is.True);
        var stored = RoundTrip(r.CaptureClosure);
        Assert.That(stored.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Aborted));
        Assert.That(stored.CompletedRecord, Is.Null);
        Assert.That(stored.Capture.FinalizedMatch.Outcome, Is.Null);
        Assert.That(stored.Capture.FinalizedMatch.WinnerPlayerIndex, Is.Null);
        Assert.That(stored.Capture.FinalizedMatch.AbortReason,
            Is.EqualTo(initialization ? "InitializationAborted" : "Aborted"));
        Assert.That(stored.Capture.StartInfo == null, Is.EqualTo(initialization));
        Assert.That(stored.Capture.PlayerOneStatistics == null, Is.EqualTo(initialization));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Storage_InterruptedPrefixRetainsObservedEvidenceWithoutTerminal(bool start)
    {
        var c = CreateMatch();
        using var r = Recorder();
        if (start) Begin(c, r);
        else Assert.That(r.TryAttach(c), Is.True);
        Assert.That(r.TryDetach(), Is.True);
        var stored = RoundTrip(r.CaptureClosure);
        Assert.That(stored.Kind, Is.EqualTo(AnalyticsStoredCaptureKind.Partial));
        Assert.That(stored.Capture.Reason, Is.EqualTo(AnalyticsCaptureCloseReason.Detached));
        Assert.That(stored.Capture.HasStarted, Is.EqualTo(start));
        Assert.That(stored.Capture.HasTerminalEvent, Is.False);
        Assert.That(stored.Capture.FinalizedMatch, Is.Null);
        Assert.That(stored.CompletedRecord, Is.Null);
        Assert.That(stored.Capture.LastSequenceNumber, Is.EqualTo(r.CaptureClosure.LastSequenceNumber));
        Assert.That(stored.Capture.LastFullyProcessedSequence, Is.EqualTo(r.CaptureClosure.LastFullyProcessedSequence));
        Assert.That(stored.Capture.CapturedElapsedDuration, Is.EqualTo(r.CaptureClosure.CapturedElapsedDuration));
        Assert.That(stored.Capture.EventTally.TotalEvents, Is.EqualTo(r.CaptureClosure.EventTally.TotalEvents));
    }

    [TestCase(false, false, false)]
    [TestCase(false, true, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, true)]
    public void Storage_NewPersistenceRequiresBothPermissions(bool collect, bool persist, bool expected)
    {
        var c = CreateMatch();
        using var r = Recorder();
        Begin(c, r);
        Assert.That(c.AbortMatch().Success, Is.True);
        var settings = new AnalyticsSettings(collect, persist, localExportEnabled: true,
            developmentHiddenHandDetailsRequested: true);
        Assert.That(AnalyticsStorageCodec.TrySerialize(settings, r.CaptureClosure, out var json), Is.EqualTo(expected));
        Assert.That(json == null, Is.EqualTo(!expected));
        if (expected)
            Assert.That(AnalyticsStorageCodec.TryDeserialize(json, out _), Is.True);
    }

    [Test]
    public void Storage_NullInputsFailClosedAndDoNotEmitDocuments()
    {
        Assert.That(AnalyticsStorageCodec.TrySerialize(null, null, out var json), Is.False);
        Assert.That(json, Is.Null);
        Assert.That(AnalyticsStorageCodec.TrySerialize(Persistence(), null, out json), Is.False);
        Assert.That(json, Is.Null);
        Assert.That(AnalyticsStorageCodec.TryDeserialize(null, out var result), Is.False);
        Assert.That(result, Is.Null);
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("null")]
    [TestCase("{}")]
    [TestCase("{ invalid")]
    [TestCase("[]")]
    public void Storage_MalformedOrIncompletePayloadIsRejected(string input)
    {
        Assert.That(AnalyticsStorageCodec.TryDeserialize(input, out var stored), Is.False);
        Assert.That(stored, Is.Null);
    }

    [TestCase("\"StorageVersion\":1", "\"StorageVersion\":999")]
    [TestCase("\"Kind\":\"Aborted\"", "\"Kind\":\"Completed\"")]
    [TestCase("\"LastSequenceNumber\":", "\"UnrecognizedSequence\":")]
    [TestCase("\"HasTerminalEvent\":true", "\"HasTerminalEvent\":false")]
    [TestCase("\"RecordAvailability\":\"Aborted\"", "\"RecordAvailability\":\"Available\"")]
    public void Storage_RejectsUnsupportedOrContradictoryEnvelope(string original, string changed)
    {
        var c = CreateMatch();
        using var r = Recorder();
        Begin(c, r);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(AnalyticsStorageCodec.TrySerialize(Persistence(), r.CaptureClosure, out var json), Is.True);
        Assert.That(json, Does.Contain(original));
        Assert.That(AnalyticsStorageCodec.TryDeserialize(json.Replace(original, changed), out var stored), Is.False);
        Assert.That(stored, Is.Null);
        Assert.That(AnalyticsStorageCodec.TryDeserialize(json, out _), Is.True);
    }

    [Test]
    public void Storage_EncodingCannotModifyGameplayOrCapture()
    {
        var c = CreateMatch();
        using var r = Recorder();
        Begin(c, r);
        Assert.That(r.TryDetach(), Is.True);
        var closure = r.CaptureClosure;
        var eventCount = c.GameplayEventCount;
        var status = c.Status;
        var active = c.ActivePlayer;
        var first = RoundTrip(closure);
        var second = RoundTrip(closure);
        Assert.That(c.Status, Is.EqualTo(status));
        Assert.That(c.GameplayEventCount, Is.EqualTo(eventCount));
        Assert.That(c.ActivePlayer, Is.SameAs(active));
        Assert.That(r.CaptureClosure, Is.SameAs(closure));
        Assert.That(first.MatchId, Is.EqualTo(second.MatchId));
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(first.Capture.IsPartial, Is.True);
    }
}
