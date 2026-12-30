using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsExportAcceptanceTests : MatchFoundationIntegrationFixture
{
    private sealed class Roots : IDisposable
    {
        public string BasePath { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-Export-Acceptance-" + Guid.NewGuid().ToString("N"));
        public string Source => Path.Combine(BasePath, "captures");
        public string Destination => Path.Combine(BasePath, "exports");
        public AnalyticsLocalStorage Writer => new AnalyticsLocalStorage(Source, Policy());
        public AnalyticsExportPublisher Publisher(bool enabled = true) =>
            new AnalyticsExportPublisher(new AnalyticsLocalStorage(Source,
                new AnalyticsSettings(localExportEnabled: enabled)), Destination);
        public string Bundle(Guid id) => Path.Combine(Destination, id.ToString("N"));
        public void Dispose()
        {
            if (Directory.Exists(BasePath)) Directory.Delete(BasePath, true);
        }
    }

    [DataContract]
    private sealed class JsonProbe
    {
        [DataMember(Order = 1)] public int ExportVersion;
        [DataMember(Order = 2)] public int StorageVersion;
        [DataMember(Order = 3)] public int RecordCount;
        [DataMember(Order = 4)] public int CandidateFileCount;
        [DataMember(Order = 5)] public int ValidRecordCount;
        [DataMember(Order = 6)] public int DiscoveryIssueCount;
        [DataMember(Order = 7)] public bool SkippedInvalidRecords;
        [DataMember(Order = 8)] public AnalyticsStorageWire.Envelope[] Records;
    }

    private static AnalyticsSettings Policy() =>
        new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true);

    private AnalyticsCaptureClosure Save(Roots roots, AnalyticsStoredCaptureKind kind,
        string version = "release-test", bool initialize = true)
    {
        var c = CreateMatch("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer);
        using var recorder = new AnalyticsRecorder(Policy(), version, "rules-test");
        Assert.That(recorder.TryAttach(c), Is.True);
        if (initialize) Assert.That(c.InitializeMatch().Success, Is.True);
        if (kind == AnalyticsStoredCaptureKind.Completed)
        {
            Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
            Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
            var loser = c.PlayerTwo;
            var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
            Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        }
        else if (kind == AnalyticsStoredCaptureKind.Aborted)
            Assert.That(c.AbortMatch().Success, Is.True);
        else
        {
            Assert.That(recorder.TryDetach(), Is.True);
            if (initialize) Assert.That(c.AbortMatch().Success, Is.True);
        }
        Assert.That(roots.Writer.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
        return recorder.CaptureClosure;
    }

    // Parse CSV independently of the production formatter. In particular,
    // embedded newlines and doubled quotes must stay in their own cell.
    private static List<string[]> ParseCsv(string content)
    {
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < content.Length; i++)
        {
            char ch = content[i];
            if (quoted)
            {
                if (ch == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else cell.Append(ch);
            }
            else if (ch == '"')
            {
                Assert.That(cell.Length, Is.Zero);
                quoted = true;
            }
            else if (ch == ',')
            {
                row.Add(cell.ToString()); cell.Clear();
            }
            else if (ch == '\r')
            {
                Assert.That(i + 1 < content.Length && content[i + 1] == '\n', Is.True);
                i++;
                row.Add(cell.ToString()); cell.Clear();
                rows.Add(row.ToArray()); row.Clear();
            }
            else
            {
                Assert.That(ch, Is.Not.EqualTo('\n'));
                cell.Append(ch);
            }
        }
        Assert.That(quoted, Is.False);
        Assert.That(cell.Length, Is.Zero);
        Assert.That(row.Count, Is.Zero);
        Assert.That(rows, Is.Not.Empty);
        Assert.That(rows.All(x => x.Length == rows[0].Length), Is.True);
        return rows;
    }

    private static string Cell(object value)
    {
        if (value == null) return "";
        if (value is bool boolean) return boolean ? "true" : "false";
        if (value is double number) return number.ToString("R", CultureInfo.InvariantCulture);
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static Dictionary<string, object> Fields(object value, params string[] exclude) =>
        value.GetType().GetFields().Where(x => !exclude.Contains(x.Name))
            .ToDictionary(x => x.Name, x => x.GetValue(value), StringComparer.Ordinal);

    private static Dictionary<string, object> Linked(string matchId, object value, params string[] exclude)
    {
        var data = Fields(value, exclude);
        data["MatchId"] = matchId;
        return data;
    }

    private static void Merge(Dictionary<string, object> into, Dictionary<string, object> fields)
    {
        foreach (var pair in fields) into.Add(pair.Key, pair.Value);
    }

    private static void CheckTable(IReadOnlyList<AnalyticsExportFile> files, string name,
        IEnumerable<Dictionary<string, object>> expected)
    {
        var parsed = ParseCsv(files.Single(x => x.FileName == name).Content);
        var header = parsed[0];
        Assert.That(header.Distinct(StringComparer.Ordinal).Count(), Is.EqualTo(header.Length), name);
        var rows = expected.ToArray();
        Assert.That(parsed.Count - 1, Is.EqualTo(rows.Length), name);
        for (int i = 0; i < rows.Length; i++)
        {
            Assert.That(header, Is.EquivalentTo(rows[i].Keys), name);
            Assert.That(parsed[i + 1], Is.EqualTo(header.Select(x => Cell(rows[i][x])).ToArray()), name + " row " + i);
        }
    }

    // Test-only wire values. Deliberately distinct scalar values detect
    // swapped/missing columns; never passed through actual storage validation.
    private static T ScalarFields<T>() where T : new()
    {
        var result = new T();
        int i = 0;
        foreach (var field in typeof(T).GetFields())
        {
            i++;
            var type = Nullable.GetUnderlyingType(field.FieldType) ?? field.FieldType;
            if (type == typeof(int)) field.SetValue(result, i * 7);
            else if (type == typeof(long)) field.SetValue(result, 10000000000L + i);
            else if (type == typeof(double)) field.SetValue(result, i + 0.125d);
            else if (type == typeof(string)) field.SetValue(result, "value-" + field.Name);
            else if (type == typeof(bool)) field.SetValue(result, i % 2 == 0);
        }
        return result;
    }

    [Test]
    public void ExportAcceptance_AllFourteenCsvTablesMatchWireFields()
    {
        var e = ScalarFields<AnalyticsStorageWire.Envelope>();
        e.StartInfo = ScalarFields<AnalyticsStorageWire.Start>();
        e.StartInfo.MatchId = e.MatchId;
        e.Metadata = ScalarFields<AnalyticsStorageWire.Metadata>();
        e.Metadata.PlayerOne = ScalarFields<AnalyticsStorageWire.Participant>();
        e.Metadata.PlayerTwo = ScalarFields<AnalyticsStorageWire.Participant>();
        e.Metadata.PlayerTwo.PlayerIndex = 1;
        e.FinalizedMatch = ScalarFields<AnalyticsStorageWire.Terminal>();
        e.FinalizedMatch.Outcome = ScalarFields<AnalyticsStorageWire.Outcome>();
        e.PlayerOneStatistics = ScalarFields<AnalyticsStorageWire.ParticipantStats>();
        e.PlayerTwoStatistics = ScalarFields<AnalyticsStorageWire.ParticipantStats>();
        e.PlayerTwoStatistics.PlayerIndex = 1;
        e.CardStatistics = new[] { ScalarFields<AnalyticsStorageWire.CardStats>() };
        e.EffectStatistics = new[] { ScalarFields<AnalyticsStorageWire.EffectStats>() };
        e.EffectAttributions = new[] { ScalarFields<AnalyticsStorageWire.Attribution>() };
        e.EffectAttributions[0].Statistics = ScalarFields<AnalyticsStorageWire.EffectStats>();
        e.ReactionStatistics = new[] { ScalarFields<AnalyticsStorageWire.ReactionStats>() };
        e.ReactionObservations = new[] { ScalarFields<AnalyticsStorageWire.ReactionObservation>() };
        e.ReactionObservations[0].Statistics = ScalarFields<AnalyticsStorageWire.ReactionStats>();
        e.EventTally = new[] { ScalarFields<AnalyticsStorageWire.EventCount>() };

        var report = new AnalyticsDiscoveryReport(new List<AnalyticsStoredCapture>(),
            new List<AnalyticsDiscoveryIssue>(), 1, 1, true);
        var files = AnalyticsCsvExportProjection.Build(new[] { e }, report);
        Assert.That(files.Count(), Is.EqualTo(14));
        CheckTable(files, "manifest.csv", new[] { new Dictionary<string, object> {
            ["ExportVersion"] = AnalyticsExportBuilder.CurrentExportVersion,
            ["StorageVersion"] = AnalyticsStorageCodec.CurrentStorageVersion,
            ["RecordCount"] = 1, ["CandidateFileCount"] = 1, ["ValidRecordCount"] = 1,
            ["DiscoveryIssueCount"] = 0, ["SkippedInvalidRecords"] = false } });
        var matches = Fields(e, "StartInfo", "Metadata", "FinalizedMatch", "PlayerOneStatistics",
            "PlayerTwoStatistics", "CardStatistics", "EffectStatistics", "EffectAttributions",
            "ReactionStatistics", "ReactionObservations", "EventTally");
        foreach (var field in new[] { "StartInfo", "Metadata", "FinalizedMatch", "PlayerOneStatistics",
            "PlayerTwoStatistics", "CardStatistics", "EffectStatistics", "EffectAttributions",
            "ReactionStatistics", "ReactionObservations", "EventTally" })
            matches.Add("Has" + field, true);
        CheckTable(files, "matches.csv", new[] { matches });
        CheckTable(files, "match_start.csv", new[] { Fields(e.StartInfo) });
        CheckTable(files, "match_metadata.csv", new[] { Linked(e.MatchId, e.Metadata, "PlayerOne", "PlayerTwo") });
        CheckTable(files, "participants.csv", new[] { Linked(e.MatchId, e.Metadata.PlayerOne), Linked(e.MatchId, e.Metadata.PlayerTwo) });
        var terminal = Linked(e.MatchId, e.FinalizedMatch, "Outcome");
        terminal.Add("HasOutcome", true);
        CheckTable(files, "match_terminal.csv", new[] { terminal });
        CheckTable(files, "match_outcome.csv", new[] { Linked(e.MatchId, e.FinalizedMatch.Outcome) });
        CheckTable(files, "participant_statistics.csv", new[] { Linked(e.MatchId, e.PlayerOneStatistics), Linked(e.MatchId, e.PlayerTwoStatistics) });
        CheckTable(files, "card_statistics.csv", new[] { Linked(e.MatchId, e.CardStatistics[0]) });
        CheckTable(files, "effect_statistics.csv", new[] { Linked(e.MatchId, e.EffectStatistics[0]) });
        var attribution = Linked(e.MatchId, e.EffectAttributions[0], "Statistics");
        var effect = Fields(e.EffectAttributions[0].Statistics);
        effect.Add("TargetPlayerIndex", effect["PlayerIndex"]); effect.Remove("PlayerIndex");
        Merge(attribution, effect);
        CheckTable(files, "effect_attributions.csv", new[] { attribution });
        CheckTable(files, "reaction_statistics.csv", new[] { Linked(e.MatchId, e.ReactionStatistics[0]) });
        var observation = Linked(e.MatchId, e.ReactionObservations[0], "Statistics");
        Merge(observation, Fields(e.ReactionObservations[0].Statistics));
        CheckTable(files, "reaction_observations.csv", new[] { observation });
        CheckTable(files, "event_tally.csv", new[] { Linked(e.MatchId, e.EventTally[0]) });
    }

    [TestCase("＝1+1")]
    [TestCase("＋2")]
    [TestCase("－2")]
    [TestCase("＠SUM(1,2)")]
    [TestCase(" \ttext")]
    [TestCase("\u200B\rtext")]
    [TestCase(" \ntext")]
    [TestCase("\uFEFF＝1")]
    public void ExportAcceptance_AdditionalLeadingFormulaAndControlTextIsNeutralized(string value)
    {
        var formatted = AnalyticsCsvExportProjection.Format(value);
        Assert.That(ParseCsv(formatted + "\r\n").Single().Single(), Is.EqualTo("'" + value));
    }

    [TestCase("normal text")]
    [TestCase("text\tvalue")]
    [TestCase("a,\"b\"\r\nc")]
    [TestCase("  text")]
    [TestCase("日本語")]
    public void ExportAcceptance_OrdinaryTextAndEmbeddedDelimitersStayIntact(string value)
    {
        Assert.That(ParseCsv(AnalyticsCsvExportProjection.Format(value) + "\r\n").Single().Single(), Is.EqualTo(value));
    }

    [Test]
    public void ExportAcceptance_PublishedMixedCapturesAgreeAcrossFormats()
    {
        using var roots = new Roots();
        const string version = "version, \"test\"\r\n日本語";
        var captures = new[] {
            Save(roots, AnalyticsStoredCaptureKind.Completed, version),
            Save(roots, AnalyticsStoredCaptureKind.Aborted, version),
            Save(roots, AnalyticsStoredCaptureKind.Partial, initialize: false)
        };
        var json = roots.Publisher().Publish(Guid.NewGuid(), AnalyticsExportFormat.Json);
        var csv = roots.Publisher().Publish(Guid.NewGuid(), AnalyticsExportFormat.Csv);
        Assert.That(json.Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
        Assert.That(csv.Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
        using var stream = File.OpenRead(Path.Combine(json.PublishedDirectory, "analytics.json"));
        var probe = (JsonProbe)new DataContractJsonSerializer(typeof(JsonProbe)).ReadObject(stream);
        Assert.That(probe.ExportVersion, Is.EqualTo(1));
        Assert.That(probe.StorageVersion, Is.EqualTo(1));
        Assert.That(probe.RecordCount, Is.EqualTo(3));
        Assert.That(probe.CandidateFileCount, Is.EqualTo(3));
        Assert.That(probe.ValidRecordCount, Is.EqualTo(3));
        Assert.That(probe.DiscoveryIssueCount, Is.Zero);
        Assert.That(probe.SkippedInvalidRecords, Is.False);
        foreach (var wire in probe.Records)
        {
            var original = captures.Single(x => x.MatchId.ToString("D") == wire.MatchId);
            Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), original, out var expected), Is.True);
            Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), wire.ToCapture(), out var actual), Is.True);
            Assert.That(actual, Is.EqualTo(expected));
        }
        var csvFiles = csv.BuildResult.Files;
        foreach (var file in csvFiles)
            Assert.That(File.ReadAllBytes(Path.Combine(csv.PublishedDirectory, file.FileName)),
                Is.EqualTo(new UTF8Encoding(false, true).GetBytes(file.Content)));
        CheckTable(csvFiles, "match_start.csv", probe.Records.Where(x => x.StartInfo != null).Select(x => Fields(x.StartInfo)));
        CheckTable(csvFiles, "participants.csv", probe.Records.Where(x => x.Metadata != null).SelectMany(x =>
            new[] { Linked(x.MatchId, x.Metadata.PlayerOne), Linked(x.MatchId, x.Metadata.PlayerTwo) }));
        CheckTable(csvFiles, "participant_statistics.csv", probe.Records.SelectMany(x =>
            new[] { x.PlayerOneStatistics, x.PlayerTwoStatistics }.Where(y => y != null).Select(y => Linked(x.MatchId, y))));
        CheckTable(csvFiles, "card_statistics.csv", probe.Records.Where(x => x.CardStatistics != null)
            .SelectMany(x => x.CardStatistics.Select(y => Linked(x.MatchId, y))));
        CheckTable(csvFiles, "event_tally.csv", probe.Records.Where(x => x.EventTally != null)
            .SelectMany(x => x.EventTally.Select(y => Linked(x.MatchId, y))));
    }

    [TestCase(AnalyticsExportFormat.Json, 1)]
    [TestCase(AnalyticsExportFormat.Csv, 1)]
    [TestCase(AnalyticsExportFormat.Csv, 7)]
    [TestCase(AnalyticsExportFormat.Csv, 14)]
    public void ExportAcceptance_StagedIoFailureCleansOwnedFilesAndAllowsRetry(AnalyticsExportFormat format, int failAt)
    {
        using var roots = new Roots();
        Guid id = Guid.NewGuid();
        var publisher = roots.Publisher();
        int reached = 0;
        var failed = publisher.Publish(id, format, null, false, count =>
        {
            reached = count;
            Assert.That(Directory.Exists(roots.Bundle(id)), Is.False);
            Assert.That(Directory.GetFiles(Directory.GetDirectories(roots.Destination).Single()).Length,
                Is.EqualTo(count));
            if (count == failAt) throw new IOException("Injected post-flush staging failure.");
        });
        Assert.That(reached, Is.EqualTo(failAt));
        Assert.That(failed.Status, Is.EqualTo(AnalyticsExportPublicationStatus.StorageUnavailable));
        Assert.That(failed.PublishedDirectory, Is.Null);
        Assert.That(failed.BuildResult.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        Assert.That(Directory.GetDirectories(roots.Destination), Is.Empty);
        Assert.That(Directory.GetFiles(roots.Destination).Select(Path.GetFileName),
            Is.EquivalentTo(new[] { AnalyticsExportPublisher.WriterLockFileName }));
        Assert.That(publisher.Publish(id, format).Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
    }

    [Test]
    public void ExportAcceptance_RenameFailurePreservesObstructionAndCleansStaging()
    {
        using var roots = new Roots();
        Guid id = Guid.NewGuid();
        var publisher = roots.Publisher();
        string obstruction = Path.Combine(roots.Bundle(id), "do-not-delete.txt");
        var failed = publisher.Publish(id, AnalyticsExportFormat.Csv, null, false, count =>
        {
            if (count != 14) return;
            Directory.CreateDirectory(roots.Bundle(id));
            File.WriteAllText(obstruction, "existing data");
        });
        Assert.That(failed.Status, Is.EqualTo(AnalyticsExportPublicationStatus.StorageUnavailable));
        Assert.That(failed.PublishedDirectory, Is.Null);
        Assert.That(File.ReadAllText(obstruction), Is.EqualTo("existing data"));
        Assert.That(Directory.GetDirectories(roots.Destination), Is.EquivalentTo(new[] { roots.Bundle(id) }));
        Assert.That(publisher.Publish(id, AnalyticsExportFormat.Csv).Status, Is.EqualTo(AnalyticsExportPublicationStatus.IdentityConflict));
    }

    [Test]
    public void ExportAcceptance_ExistingBundleCannotBypassNewSourceValidation()
    {
        using var roots = new Roots();
        var capture = Save(roots, AnalyticsStoredCaptureKind.Aborted);
        Guid id = Guid.NewGuid();
        var publisher = roots.Publisher();
        var first = publisher.Publish(id, AnalyticsExportFormat.Json);
        Assert.That(first.Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
        string published = Path.Combine(first.PublishedDirectory, "analytics.json");
        var original = File.ReadAllBytes(published);
        string stored = Path.Combine(roots.Source, AnalyticsLocalStorage.AbortedDirectory, capture.MatchId.ToString("N") + ".json");
        File.WriteAllText(stored, "{corrupt");
        var retry = publisher.Publish(id, AnalyticsExportFormat.Json);
        Assert.That(retry.Status, Is.EqualTo(AnalyticsExportPublicationStatus.BuildRejected));
        Assert.That(retry.BuildResult.Status, Is.EqualTo(AnalyticsExportStatus.InvalidStoredRecords));
        Assert.That(retry.PublishedDirectory, Is.Null);
        Assert.That(File.ReadAllBytes(published), Is.EqualTo(original));
    }

    [Test]
    public void ExportAcceptance_DisabledOrExactRetryNeverInvokeStagingCheckpoint()
    {
        using var roots = new Roots();
        Guid id = Guid.NewGuid();
        Action<int> forbidden = _ => Assert.Fail("Unexpected staging checkpoint.");
        Assert.That(roots.Publisher(false).Publish(id, AnalyticsExportFormat.Json, null, false, forbidden).Status,
            Is.EqualTo(AnalyticsExportPublicationStatus.Disabled));
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
        var publisher = roots.Publisher();
        Assert.That(publisher.Publish(id, AnalyticsExportFormat.Json).Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
        Assert.That(publisher.Publish(id, AnalyticsExportFormat.Json, null, false, forbidden).Status,
            Is.EqualTo(AnalyticsExportPublicationStatus.AlreadyPublished));
    }
}
