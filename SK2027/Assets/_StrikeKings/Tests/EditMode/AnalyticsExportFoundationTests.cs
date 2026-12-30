using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsExportFoundationTests : MatchFoundationIntegrationFixture
{
    private sealed class Root : IDisposable
    {
        public string PathName { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-Export-" + Guid.NewGuid().ToString("N"));
        public AnalyticsLocalStorage Writer { get; }
        public Root() { Writer = new AnalyticsLocalStorage(PathName, CapturePolicy()); }
        public AnalyticsExportBuilder Exporter(AnalyticsSettings settings = null) =>
            new AnalyticsExportBuilder(new AnalyticsLocalStorage(PathName,
                settings ?? new AnalyticsSettings(localExportEnabled: true)));
        public void Dispose()
        {
            if (Directory.Exists(PathName)) Directory.Delete(PathName, true);
            else if (File.Exists(PathName)) File.Delete(PathName);
        }
    }

    private sealed class Callback : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> action;
        public Callback(Action<GameplayEvent> action) { this.action = action; }
        public void OnGameplayEvent(GameplayEvent entry) => action(entry);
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

    private static AnalyticsSettings CapturePolicy() => new AnalyticsSettings(
        collectionEnabled: true, localPersistenceEnabled: true);

    private static JsonProbe ReadJson(AnalyticsExportResult result)
    {
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        Assert.That(result.Files.Count, Is.EqualTo(1));
        Assert.That(result.Files[0].FileName, Is.EqualTo("analytics.json"));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(result.Files[0].Content));
        return (JsonProbe)new DataContractJsonSerializer(typeof(JsonProbe)).ReadObject(stream);
    }

    private static string FileText(AnalyticsExportResult result, string name) =>
        result.Files.Single(x => x.FileName == name).Content;

    private static int DataRows(AnalyticsExportResult result, string name) =>
        FileText(result, name).Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Length - 1;

    private AnalyticsCaptureClosure Save(Root root, AnalyticsStoredCaptureKind kind, bool start = true,
        string gameVersion = "export-test")
    {
        var c = CreateMatch("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer);
        using var r = new AnalyticsRecorder(CapturePolicy(), gameVersion, "rules-test");
        Assert.That(r.TryAttach(c), Is.True);
        if (start) Assert.That(c.InitializeMatch().Success, Is.True);
        if (kind == AnalyticsStoredCaptureKind.Completed)
        {
            Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
            Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
            var loser = c.PlayerTwo;
            var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
            Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        }
        else if (kind == AnalyticsStoredCaptureKind.Aborted)
        {
            if (!start) Assert.That(c.Match.TryBeginInitialization(), Is.True);
            Assert.That(c.AbortMatch().Success, Is.True);
        }
        else
        {
            Assert.That(r.TryDetach(), Is.True);
            if (start) Assert.That(c.AbortMatch().Success, Is.True);
        }
        Assert.That(root.Writer.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
        return r.CaptureClosure;
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportFoundation_ExportDisabledNeverReadsOrCreatesRoot(AnalyticsExportFormat format)
    {
        using var root = new Root();
        var result = root.Exporter(new AnalyticsSettings(collectionEnabled: true,
            localPersistenceEnabled: true, localExportEnabled: false,
            developmentHiddenHandDetailsRequested: true)).Build(format);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportStatus.Disabled));
        Assert.That(result.Files, Is.Empty);
        Assert.That(result.RecordCount, Is.Zero);
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportFoundation_ExportOnlyPolicyCanReadPriorStoredMatchesWithoutChangingDisk(AnalyticsExportFormat format)
    {
        using var root = new Root();
        var capture = Save(root, AnalyticsStoredCaptureKind.Aborted);
        string path = Path.Combine(root.PathName, AnalyticsLocalStorage.AbortedDirectory, capture.MatchId.ToString("N") + ".json");
        byte[] original = File.ReadAllBytes(path);
        string[] files = Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories);
        var result = root.Exporter().Build(format);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        Assert.That(result.RecordCount, Is.EqualTo(1));
        Assert.That(result.TotalUtf8Bytes, Is.EqualTo(result.Files.Sum(x => Encoding.UTF8.GetByteCount(x.Content))));
        Assert.That(result.Files.All(x => x.Utf8ByteCount == Encoding.UTF8.GetByteCount(x.Content)), Is.True);
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
        Assert.That(Directory.GetFiles(root.PathName, "*", SearchOption.AllDirectories), Is.EquivalentTo(files));
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportFoundation_EmptyRootProducesValidEmptyPayloadWithoutWriting(AnalyticsExportFormat format)
    {
        using var root = new Root();
        var result = root.Exporter().Build(format);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        Assert.That(result.RecordCount, Is.Zero);
        Assert.That(Directory.Exists(root.PathName), Is.False);
        if (format == AnalyticsExportFormat.Json) Assert.That(ReadJson(result).Records, Is.Empty);
        else
        {
            Assert.That(result.Files.Count, Is.EqualTo(14));
            Assert.That(DataRows(result, "manifest.csv"), Is.EqualTo(1));
            Assert.That(DataRows(result, "matches.csv"), Is.Zero);
            Assert.That(DataRows(result, "card_statistics.csv"), Is.Zero);
        }
    }

    [Test]
    public void ExportFoundation_JsonBundlePreservesAllCaptureFieldsAndOrdering()
    {
        using var root = new Root();
        var captures = new[]
        {
            Save(root, AnalyticsStoredCaptureKind.Completed),
            Save(root, AnalyticsStoredCaptureKind.Aborted),
            Save(root, AnalyticsStoredCaptureKind.Partial),
            Save(root, AnalyticsStoredCaptureKind.Aborted, start: false)
        };
        var result = root.Exporter().Build(AnalyticsExportFormat.Json);
        var bundle = ReadJson(result);
        Assert.That(bundle.ExportVersion, Is.EqualTo(AnalyticsExportBuilder.CurrentExportVersion));
        Assert.That(bundle.StorageVersion, Is.EqualTo(AnalyticsStorageCodec.CurrentStorageVersion));
        Assert.That(bundle.RecordCount, Is.EqualTo(4));
        Assert.That(bundle.Records.Length, Is.EqualTo(4));
        Assert.That(bundle.SkippedInvalidRecords, Is.False);
        var ordered = captures.OrderByDescending(x => x.StartInfo?.StartedAtUtc)
            .ThenBy(x => x.MatchId.ToString("N"), StringComparer.Ordinal).ToArray();
        Assert.That(bundle.Records.Select(x => x.MatchId), Is.EqualTo(ordered.Select(x => x.MatchId.ToString("D"))));
        foreach (var row in bundle.Records)
        {
            var original = captures.Single(x => x.MatchId.ToString("D") == row.MatchId);
            Assert.That(AnalyticsStorageCodec.TrySerialize(CapturePolicy(), original, out var expected), Is.True);
            Assert.That(AnalyticsStorageCodec.TrySerialize(CapturePolicy(), row.ToCapture(), out var actual), Is.True);
            Assert.That(actual, Is.EqualTo(expected));
        }
        Assert.That(root.Exporter().Build(AnalyticsExportFormat.Json).Files.Single().Content,
            Is.EqualTo(result.Files.Single().Content));
    }

    [Test]
    public void ExportFoundation_CsvNormalizedTablesPreserveCategoryAndCollectionPresence()
    {
        using var root = new Root();
        var completed = Save(root, AnalyticsStoredCaptureKind.Completed);
        var aborted = Save(root, AnalyticsStoredCaptureKind.Aborted);
        var partial = Save(root, AnalyticsStoredCaptureKind.Partial, start: false);
        var result = root.Exporter().Build(AnalyticsExportFormat.Csv);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        Assert.That(result.Files.Count, Is.EqualTo(14));
        Assert.That(result.Files.Select(x => x.FileName).Distinct().Count(), Is.EqualTo(14));
        Assert.That(DataRows(result, "matches.csv"), Is.EqualTo(3));
        Assert.That(DataRows(result, "match_start.csv"), Is.EqualTo(2));
        Assert.That(DataRows(result, "match_terminal.csv"), Is.EqualTo(2));
        Assert.That(DataRows(result, "match_outcome.csv"), Is.EqualTo(1));
        Assert.That(DataRows(result, "participants.csv"), Is.EqualTo(4));
        Assert.That(DataRows(result, "participant_statistics.csv"), Is.EqualTo(4));
        Assert.That(DataRows(result, "card_statistics.csv"), Is.EqualTo(
            completed.CardStatistics.Records.Count() + aborted.CardStatistics.Records.Count()));
        Assert.That(DataRows(result, "event_tally.csv"), Is.EqualTo(
            completed.EventTally.Records.Count + aborted.EventTally.Records.Count + partial.EventTally.Records.Count));
        Assert.That(FileText(result, "matches.csv"), Does.Contain("HasCardStatistics"));
        Assert.That(FileText(result, "matches.csv"), Does.Contain("\"Partial\""));
        Assert.That(FileText(result, "match_outcome.csv"), Does.Contain(completed.MatchId.ToString("D")));
        Assert.That(FileText(result, "match_outcome.csv"), Does.Not.Contain(aborted.MatchId.ToString("D")));
        Assert.That(root.Exporter().Build(AnalyticsExportFormat.Csv).Files.Select(x => x.Content),
            Is.EqualTo(result.Files.Select(x => x.Content)));
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportFoundation_QueryFiltersValidatedMatches(AnalyticsExportFormat format)
    {
        using var root = new Root();
        var wanted = Save(root, AnalyticsStoredCaptureKind.Completed);
        var other = Save(root, AnalyticsStoredCaptureKind.Aborted);
        var result = root.Exporter().Build(format, new AnalyticsRecordQuery(
            kind: AnalyticsStoredCaptureKind.Completed, fighterId: "fighter_abraxas"));
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        Assert.That(result.RecordCount, Is.EqualTo(1));
        Assert.That(result.Files.Any(x => x.Content.Contains(wanted.MatchId.ToString("D"))), Is.True);
        Assert.That(result.Files.Any(x => x.Content.Contains(other.MatchId.ToString("D"))), Is.False);
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportFoundation_InvalidStoredRecordsRequireExplicitSkipAndManifestDisclosure(AnalyticsExportFormat format)
    {
        using var root = new Root();
        var good = Save(root, AnalyticsStoredCaptureKind.Completed);
        var bad = Save(root, AnalyticsStoredCaptureKind.Aborted);
        string path = Path.Combine(root.PathName, AnalyticsLocalStorage.AbortedDirectory, bad.MatchId.ToString("N") + ".json");
        File.WriteAllText(path, "{broken");
        var exporter = root.Exporter();
        var strict = exporter.Build(format, new AnalyticsRecordQuery(kind: AnalyticsStoredCaptureKind.Completed));
        Assert.That(strict.Status, Is.EqualTo(AnalyticsExportStatus.InvalidStoredRecords));
        Assert.That(strict.Files, Is.Empty);
        Assert.That(strict.Issues.Single().MatchId, Is.EqualTo(bad.MatchId));
        var skipped = exporter.Build(format, skipInvalidRecords: true);
        Assert.That(skipped.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        Assert.That(skipped.RecordCount, Is.EqualTo(1));
        Assert.That(skipped.Issues.Count, Is.EqualTo(1));
        Assert.That(skipped.Files.Any(x => x.Content.Contains(good.MatchId.ToString("D"))), Is.True);
        if (format == AnalyticsExportFormat.Json)
        {
            var probe = ReadJson(skipped);
            Assert.That(probe.SkippedInvalidRecords, Is.True);
            Assert.That(probe.DiscoveryIssueCount, Is.EqualTo(1));
            Assert.That(probe.CandidateFileCount, Is.EqualTo(2));
        }
        else Assert.That(FileText(skipped, "manifest.csv"), Does.Contain("1,1,1,2,1,1,true"));
        Assert.That(File.ReadAllText(path), Is.EqualTo("{broken"));
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void ExportFoundation_IncompleteScanNeverExportsEvenWhenSkippingInvalid(AnalyticsExportFormat format)
    {
        using var root = new Root();
        File.WriteAllText(root.PathName, "not a directory");
        var result = root.Exporter().Build(format, skipInvalidRecords: true);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportStatus.DiscoveryIncomplete));
        Assert.That(result.Files, Is.Empty);
        Assert.That(result.Issues.Single().Kind, Is.EqualTo(AnalyticsDiscoveryIssueKind.StorageUnavailable));
        Assert.That(File.ReadAllText(root.PathName), Is.EqualTo("not a directory"));
    }

    [Test]
    public void ExportFoundation_UnknownFormatRejectedBeforeDiscovery()
    {
        using var root = new Root();
        var result = root.Exporter().Build((AnalyticsExportFormat)99);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportStatus.InvalidFormat));
        Assert.That(result.Files, Is.Empty);
        Assert.That(Directory.Exists(root.PathName), Is.False);
    }

    [Test]
    public void ExportFoundation_CallbackCannotReadOrBuildExport()
    {
        using var root = new Root();
        Save(root, AnalyticsStoredCaptureKind.Aborted);
        var c = CreateMatch();
        var exporter = root.Exporter();
        AnalyticsExportResult result = null;
        var callback = new Callback(e =>
        {
            if (e.EventType == GameplayEventType.MatchStarted)
                result = exporter.Build(AnalyticsExportFormat.Json);
        });
        Assert.That(c.RegisterGameplayObserver(callback), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(result, Is.Not.Null);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportStatus.DeferredDuringGameplayPublication));
        Assert.That(result.Files, Is.Empty);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(exporter.Build(AnalyticsExportFormat.Json).Status, Is.EqualTo(AnalyticsExportStatus.Success));
    }

    [TestCase("=1+1", "\"'=1+1\"")]
    [TestCase("+2+2", "\"'+2+2\"")]
    [TestCase("-2+3", "\"'-2+3\"")]
    [TestCase("@SUM(1,2)", "\"'@SUM(1,2)\"")]
    [TestCase("  =1", "\"'  =1\"")]
    [TestCase("\ttext", "\"'\ttext\"")]
    [TestCase("a,\"b\"", "\"a,\"\"b\"\"\"")]
    [TestCase("", "\"\"")]
    public void ExportFoundation_CsvTextIsQuotedAndFormulaLikeContentNeutralized(string input, string expected)
    {
        Assert.That(AnalyticsCsvExportProjection.Format(input), Is.EqualTo(expected));
    }

    [Test]
    public void ExportFoundation_JsonPreservesRawTextWhileCsvNeutralizesIt()
    {
        using var root = new Root();
        const string version = "=1+1";
        Save(root, AnalyticsStoredCaptureKind.Aborted, gameVersion: version);
        var json = ReadJson(root.Exporter().Build(AnalyticsExportFormat.Json));
        Assert.That(json.Records.Single().StartInfo.GameVersion, Is.EqualTo(version));
        var csv = root.Exporter().Build(AnalyticsExportFormat.Csv);
        Assert.That(FileText(csv, "match_start.csv"), Does.Contain("\"'=1+1\""));
        Assert.That(FileText(csv, "match_start.csv"), Does.Not.Contain(",\"=1+1\","));
    }

    [Test]
    public void ExportFoundation_CsvNumericCultureAndNullRemainStable()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            Assert.That(AnalyticsCsvExportProjection.Format(1.25d), Is.EqualTo("1.25"));
            Assert.That(AnalyticsCsvExportProjection.Format(-7), Is.EqualTo("-7"));
            Assert.That(AnalyticsCsvExportProjection.Format(true), Is.EqualTo("true"));
            Assert.That(AnalyticsCsvExportProjection.Format(null), Is.Empty);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }
}
