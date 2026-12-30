using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsBalanceReportIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class Roots : IDisposable
    {
        public string BasePath { get; } = Path.Combine(Path.GetTempPath(), "StrikeKings-BalanceReport-" + Guid.NewGuid().ToString("N"));
        public string Source => Path.Combine(BasePath, "captures");
        public string Destination => Path.Combine(BasePath, "exports");
        public AnalyticsLocalStorage Writer => new AnalyticsLocalStorage(Source, Policy());
        public AnalyticsLocalStorage Reader(bool enabled = true) =>
            new AnalyticsLocalStorage(Source, new AnalyticsSettings(localExportEnabled: enabled));
        public AnalyticsBalanceReportBuilder Builder(bool enabled = true) => new AnalyticsBalanceReportBuilder(Reader(enabled));
        public AnalyticsExportPublisher Publisher(bool enabled = true) => new AnalyticsExportPublisher(Reader(enabled), Destination);
        public void Dispose()
        {
            if (Directory.Exists(BasePath)) Directory.Delete(BasePath, true);
            else if (File.Exists(BasePath)) File.Delete(BasePath);
        }
    }

    private sealed class Callback : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> action;
        public Callback(Action<GameplayEvent> action) { this.action = action; }
        public void OnGameplayEvent(GameplayEvent entry) => action(entry);
    }

    private static AnalyticsSettings Policy() => new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true);

    private AnalyticsCaptureClosure Save(Roots roots, AnalyticsStoredCaptureKind kind = AnalyticsStoredCaptureKind.Completed,
        string version = "balance-test", bool mirror = false)
    {
        using var c = MatchController.Create(CreateSettings("Abraxas", mirror ? "Abraxas" : "Bones",
            MatchMode.LocalPlayerVsPlayer, 123));
        using var r = new AnalyticsRecorder(Policy(), version, "rules-test");
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        if (kind == AnalyticsStoredCaptureKind.Completed)
        {
            Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
            Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
            var damage = c.PlayerTwo.ResourceResolver.TryApplyDamage(c.PlayerTwo.Durability.CurrentDurability);
            Assert.That(c.ResolveResourceVictory(c.PlayerTwo, damage).IsMatchCompleted, Is.True);
        }
        else if (kind == AnalyticsStoredCaptureKind.Aborted)
            Assert.That(c.AbortMatch().Success, Is.True);
        else
        {
            Assert.That(r.TryDetach(), Is.True);
            Assert.That(c.AbortMatch().Success, Is.True);
        }
        Assert.That(roots.Writer.SaveRecorderCapture(r), Is.EqualTo(AnalyticsSaveResult.Saved));
        return r.CaptureClosure;
    }

    private static string CapturePath(Roots roots, AnalyticsCaptureClosure capture, AnalyticsStoredCaptureKind kind) =>
        Path.Combine(roots.Source, kind == AnalyticsStoredCaptureKind.Completed ? AnalyticsLocalStorage.CompletedDirectory :
            kind == AnalyticsStoredCaptureKind.Aborted ? AnalyticsLocalStorage.AbortedDirectory : AnalyticsLocalStorage.PartialDirectory,
            capture.MatchId.ToString("N") + ".json");

    // Distinct numbers and identities detect swapped cells. This is a
    // deliberately historical partial-statistics fixture, not live gameplay.
    private static void Populate(Roots roots, AnalyticsCaptureClosure capture, string cardId = "card-test")
    {
        var w = AnalyticsStorageWire.Envelope.From(capture);
        w.PlayerTwoStatistics = null;
        w.FinalizedMatch.RecordAvailability = AnalyticsCompletedRecordAvailability.MissingStatistics.ToString();
        w.FinalizedMatch.RecordSchemaVersion = null;
        w.CardStatistics = new[] { new AnalyticsStorageWire.CardStats
        {
            PlayerIndex = 0, CardId = cardId, TimesDrawn = 3, TimesPlayed = 2, TimesDiscarded = 2, TimesResolved = 1,
            AttacksAttempted = 1, AttacksLanded = 1, DamageDealt = 7, EnergySpent = 2
        }};
        var effect = new AnalyticsStorageWire.EffectStats
        {
            PlayerIndex = 1, EffectId = "Finisher:Test", TimesApplied = 1, TimesRefreshed = 1,
            TimesTriggered = 3, TimesConsumed = 2, TimesExpired = 1
        };
        w.EffectStatistics = new[] { effect };
        w.EffectAttributions = new[] { new AnalyticsStorageWire.Attribution
        {
            SourcePlayerIndex = 0, SourceCardId = cardId, Statistics = effect
        }};
        var reaction = new AnalyticsStorageWire.ReactionStats
        {
            PlayerIndex = 0, WindowsOffered = 3, WindowsClaimed = 2, WindowsDeclined = 1,
            ReactionsSubmitted = 3, ReactionsResolved = 2
        };
        w.ReactionStatistics = new[] { reaction };
        w.ReactionObservations = new[] { new AnalyticsStorageWire.ReactionObservation
        {
            Statistics = reaction, ObservedWindowsOffered = 4, CanceledAfterClaim = 1,
            WindowsWithAdditionalSelections = 1, AdditionalReactionsSubmitted = 1,
            AdditionalReactionsResolved = 0, ClaimDurationSampleCount = 2, AverageClaimSeconds = 0.75d
        }};
        Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), w.ToCapture(), out string json), Is.True);
        File.WriteAllText(CapturePath(roots, capture, AnalyticsStoredCaptureKind.Completed), json);
    }

    private static AnalyticsExportResult Build(Roots roots, AnalyticsExportFormat format,
        AnalyticsRecordQuery query = null, bool skip = false)
    {
        var result = roots.Builder().Build(format, query, skip);
        Assert.That(result.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        Assert.That(result.Files.Count, Is.EqualTo(format == AnalyticsExportFormat.Json ? 1 : 13));
        Assert.That(result.TotalUtf8Bytes, Is.EqualTo(result.Files.Sum(f => Encoding.UTF8.GetByteCount(f.Content))));
        Assert.That(result.Files.All(f => f.Utf8ByteCount == Encoding.UTF8.GetByteCount(f.Content)), Is.True);
        return result;
    }

    // Independent JSON reader from the existing .NET JSON support; no
    // production projection helper used. Each normalized table is an array.
    private static XmlElement Json(AnalyticsExportResult report)
    {
        var doc = new XmlDocument { PreserveWhitespace = true };
        using (var reader = JsonReaderWriterFactory.CreateJsonReader(
            Encoding.UTF8.GetBytes(report.Files.Single().Content), XmlDictionaryReaderQuotas.Max))
            doc.Load(reader);
        return doc.DocumentElement;
    }

    private static XmlElement[] JsonRows(XmlElement root, string table) =>
        root[table].ChildNodes.OfType<XmlElement>().ToArray();

    private static List<string[]> Csv(string content)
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
                    if (i + 1 < content.Length && content[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else cell.Append(ch);
            }
            else if (ch == '"') { Assert.That(cell.Length, Is.Zero); quoted = true; }
            else if (ch == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (ch == '\r')
            {
                Assert.That(i + 1 < content.Length && content[i + 1] == '\n', Is.True);
                i++; row.Add(cell.ToString()); cell.Clear(); rows.Add(row.ToArray()); row.Clear();
            }
            else { Assert.That(ch, Is.Not.EqualTo('\n')); cell.Append(ch); }
        }
        Assert.That(quoted, Is.False);
        Assert.That(cell.Length + row.Count, Is.Zero);
        Assert.That(rows, Is.Not.Empty);
        Assert.That(rows.All(x => x.Length == rows[0].Length), Is.True);
        return rows;
    }

    private static Dictionary<string, object> Scalars(object value)
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var p in value.GetType().GetProperties())
        {
            var type = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
            if (type == typeof(int) || type == typeof(long) || type == typeof(double) ||
                type == typeof(bool) || type == typeof(string))
                result.Add(p.Name, p.GetValue(value));
        }
        return result;
    }

    private static Dictionary<string, object> Linked(int cohort, object value, object metrics = null)
    {
        var fields = Scalars(value);
        fields.Add("CohortIndex", cohort);
        if (metrics != null)
            foreach (var p in Scalars(metrics)) fields.Add(p.Key, p.Value);
        return fields;
    }

    private static string Cell(object value)
    {
        if (value == null) return "";
        if (value is bool b) return b ? "true" : "false";
        if (value is double d) return d.ToString("R", CultureInfo.InvariantCulture);
        return Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private static void Check(AnalyticsExportResult csv, XmlElement json, string file, string table,
        IEnumerable<Dictionary<string, object>> expected)
    {
        var parsed = Csv(csv.Files.Single(x => x.FileName == "balance_" + file + ".csv").Content);
        var rows = JsonRows(json, table);
        var all = expected.ToArray();
        Assert.That(parsed.Count - 1, Is.EqualTo(all.Length), table);
        Assert.That(rows.Length, Is.EqualTo(all.Length), table);
        Assert.That(parsed[0].Distinct().Count(), Is.EqualTo(parsed[0].Length));
        for (int i = 0; i < all.Length; i++)
        {
            var fields = all[i];
            Assert.That(parsed[0], Is.EquivalentTo(fields.Keys), table);
            Assert.That(parsed[i + 1], Is.EqualTo(parsed[0].Select(key => Cell(fields[key])).ToArray()), table);
            Assert.That(rows[i].ChildNodes.OfType<XmlElement>().Select(x => x.Name), Is.EquivalentTo(fields.Keys), table);
            foreach (var pair in fields)
            {
                var field = rows[i][pair.Key];
                Assert.That(field, Is.Not.Null, pair.Key);
                string type = pair.Value == null ? "null" : pair.Value is string ? "string" :
                    pair.Value is bool ? "boolean" : "number";
                Assert.That(field.GetAttribute("type"), Is.EqualTo(type), pair.Key);
                Assert.That(field.InnerText, Is.EqualTo(Cell(pair.Value)), pair.Key);
            }
        }
    }

    [Test]
    public void BalanceReport_JsonAndCsvPreserveEveryScalarAndJoinKey()
    {
        using var roots = new Roots();
        Populate(roots, Save(roots));
        Save(roots, mirror: true);
        Save(roots, AnalyticsStoredCaptureKind.Aborted);
        Save(roots, AnalyticsStoredCaptureKind.Partial);
        var a = new AnalyticsBalanceAnalyzer(roots.Reader()).Analyze();
        Assert.That(a.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
        var csv = Build(roots, AnalyticsExportFormat.Csv);
        var json = Json(Build(roots, AnalyticsExportFormat.Json));
        var cohorts = a.Cohorts.Select((c, i) => (c, i)).ToArray();
        Assert.That(cohorts.Length, Is.EqualTo(2));
        Check(csv, json, "cohorts", "Cohorts", cohorts.Select(x =>
        {
            var fields = Linked(x.i, x.c, x.c.Key);
            foreach (var pair in Scalars(x.c.MatchMetrics)) fields.Add(pair.Key, pair.Value);
            return fields;
        }));
        Check(csv, json, "match_ids", "MatchIds", cohorts.SelectMany(x => x.c.MatchIds.Select(id =>
            new Dictionary<string, object> { ["CohortIndex"] = x.i, ["MatchId"] = id.ToString("D") })));
        Check(csv, json, "participants", "ParticipantSummaries",
            cohorts.SelectMany(x => x.c.ParticipantSummaries.Select(y => Linked(x.i, y, y.Metrics))));
        Check(csv, json, "fighters", "FighterSummaries",
            cohorts.SelectMany(x => x.c.FighterSummaries.Select((y, j) =>
            {
                var d = Linked(x.i, y, y.Metrics); d["FighterIndex"] = j; return d;
            })));
        Check(csv, json, "fighter_seats", "FighterSeats",
            cohorts.SelectMany(x => x.c.FighterSummaries.SelectMany((y, j) => y.PlayerIndices.Select(seat =>
                new Dictionary<string, object> { ["CohortIndex"] = x.i, ["FighterIndex"] = j, ["PlayerIndex"] = seat }))));
        Check(csv, json, "cards", "CardSummaries", cohorts.SelectMany(x => x.c.CardSummaries.Select(y => Linked(x.i, y))));
        Check(csv, json, "effects", "EffectSummaries", cohorts.SelectMany(x => x.c.EffectSummaries.Select(y => Linked(x.i, y, y.Metrics))));
        Check(csv, json, "effect_attributions", "EffectAttributionSummaries",
            cohorts.SelectMany(x => x.c.EffectAttributionSummaries.Select(y => Linked(x.i, y, y.Metrics))));
        Check(csv, json, "reactions", "ReactionSummaries",
            cohorts.SelectMany(x => x.c.ReactionSummaries.Select(y => Linked(x.i, y))));
        Check(csv, json, "exit_reasons", "ExitReasons",
            cohorts.SelectMany(x => x.c.ExitReasons.Select(y => Linked(x.i, y))));
        Assert.That(JsonRows(json, "EffectSummaries").Length, Is.EqualTo(1));
        Assert.That(JsonRows(json, "EffectAttributionSummaries").Length, Is.EqualTo(1));
        Assert.That(JsonRows(json, "ReactionSummaries").Length, Is.EqualTo(4));
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void BalanceReport_EmptyReportContainsVersionAndAllTablesWithoutInventedRows(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        var report = Build(roots, format);
        Assert.That(report.RecordCount, Is.Zero);
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
        if (format == AnalyticsExportFormat.Json)
        {
            var json = Json(report);
            Assert.That(json.ChildNodes.OfType<XmlElement>().Count(), Is.EqualTo(13));
            Assert.That(JsonRows(json, "Manifest").Single()["ReportVersion"].InnerText, Is.EqualTo("2"));
            Assert.That(JsonRows(json, "Manifest").Single()["AnalysisVersion"].InnerText, Is.EqualTo("2"));
            Assert.That(json.ChildNodes.OfType<XmlElement>().Where(x => x.Name != "Manifest")
                .All(x => x.ChildNodes.Count == 0), Is.True);
        }
        else
        {
            var manifest = Csv(report.Files.Single(x => x.FileName == "balance_manifest.csv").Content);
            Assert.That(manifest.Count, Is.EqualTo(2));
            Assert.That(manifest[1][Array.IndexOf(manifest[0], "ReportVersion")], Is.EqualTo("2"));
            Assert.That(report.Files.Where(x => x.FileName != "balance_manifest.csv").All(x => Csv(x.Content).Count == 1), Is.True);
        }
    }

    [Test]
    public void BalanceReport_ManifestCapturesQueryExclusionsAndDiagnosticPolicy()
    {
        using var roots = new Roots();
        var included = Save(roots);
        var excludedCapture = Save(roots, version: AnalyticsRecorder.UnspecifiedVersion);
        // CreateSettings accepts the asset name, but the discovery filter
        // must use the exact authoritative FighterData.FighterId.
        const string fighterId = "fighter_abraxas";
        Assert.That(included.StartInfo.PlayerOneFighterId, Is.EqualTo(fighterId));
        Assert.That(excludedCapture.StartInfo.PlayerOneFighterId, Is.EqualTo(fighterId));
        Save(roots, AnalyticsStoredCaptureKind.Aborted);
        var bad = Save(roots);
        File.WriteAllText(CapturePath(roots, bad, AnalyticsStoredCaptureKind.Completed), "{bad");
        var query = new AnalyticsRecordQuery(kind: AnalyticsStoredCaptureKind.Completed, fighterId: fighterId,
            matchMode: MatchMode.LocalPlayerVsPlayer.ToString(), dateBasis: AnalyticsRecordDateBasis.CaptureClosedAtUtc);
        var strict = roots.Builder().Build(AnalyticsExportFormat.Json, query);
        Assert.That(strict.Status, Is.EqualTo(AnalyticsExportStatus.InvalidStoredRecords));
        Assert.That(strict.Files, Is.Empty);
        var valid = Build(roots, AnalyticsExportFormat.Json, query, true);
        var csv = Build(roots, AnalyticsExportFormat.Csv, query, true);
        var json = Json(valid);
        var manifest = JsonRows(json, "Manifest").Single();
        Assert.That(manifest["MatchedRecordCount"].InnerText, Is.EqualTo("2"));
        Assert.That(manifest["GroupedCaptureCount"].InnerText, Is.EqualTo("1"));
        Assert.That(manifest["ExcludedCaptureCount"].InnerText, Is.EqualTo("1"));
        Assert.That(manifest["CandidateFileCount"].InnerText, Is.EqualTo("4"));
        Assert.That(manifest["ValidRecordCount"].InnerText, Is.EqualTo("3"));
        Assert.That(manifest["SkipInvalidRecordsRequested"].InnerText, Is.EqualTo("true"));
        Assert.That(manifest["SkippedInvalidRecords"].InnerText, Is.EqualTo("true"));
        Assert.That(manifest["KindFilter"].InnerText, Is.EqualTo("Completed"));
        Assert.That(manifest["FighterIdFilter"].InnerText, Is.EqualTo(fighterId));
        Assert.That(manifest["DateBasis"].InnerText, Is.EqualTo("CaptureClosedAtUtc"));
        Assert.That(JsonRows(json, "ExcludedCaptures").Single()["Reason"].InnerText, Is.EqualTo("UnspecifiedVersion"));
        Assert.That(JsonRows(json, "Issues").Length, Is.EqualTo(valid.Issues.Count));
        Assert.That(Csv(csv.Files.Single(x => x.FileName == "balance_issues.csv").Content).Count, Is.EqualTo(valid.Issues.Count + 1));
        Assert.That(valid.RecordCount, Is.EqualTo(2));
    }

    [Test]
    public void BalanceReport_DateRangeIsRecordedInUtcAndFiltersBeforeGrouping()
    {
        using var roots = new Roots();
        var capture = Save(roots);
        var actual = capture.StartInfo.StartedAtUtc;
        var from = actual.AddMinutes(-1).ToOffset(TimeSpan.FromHours(-6));
        var to = actual.AddMinutes(1).ToOffset(TimeSpan.FromHours(-6));
        var query = new AnalyticsRecordQuery(fromInclusiveUtc: from, toExclusiveUtc: to);
        var report = Build(roots, AnalyticsExportFormat.Json, query);
        var manifest = JsonRows(Json(report), "Manifest").Single();
        Assert.That(manifest["FromInclusiveUtc"].InnerText,
            Is.EqualTo(from.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)));
        Assert.That(manifest["ToExclusiveUtc"].InnerText,
            Is.EqualTo(to.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)));
        Assert.That(report.RecordCount, Is.EqualTo(1));
        var excluded = Build(roots, AnalyticsExportFormat.Json,
            new AnalyticsRecordQuery(fromInclusiveUtc: actual.AddMinutes(2)));
        Assert.That(excluded.RecordCount, Is.Zero);
        Assert.That(JsonRows(Json(excluded), "Cohorts"), Is.Empty);
    }

    [Test]
    public void BalanceReport_JsonLosslessAndCsvFormulaSafe()
    {
        using var roots = new Roots();
        const string id = "=SUM(1,2) \"雪\"\r\ncard";
        Populate(roots, Save(roots), id);
        var json = Json(Build(roots, AnalyticsExportFormat.Json));
        Assert.That(JsonRows(json, "CardSummaries").Single()["CardId"].InnerText, Is.EqualTo(id));
        Assert.That(JsonRows(json, "EffectAttributionSummaries").Single()["SourceCardId"].InnerText, Is.EqualTo(id));
        var csv = Csv(Build(roots, AnalyticsExportFormat.Csv).Files.Single(x => x.FileName == "balance_cards.csv").Content);
        Assert.That(csv[1][Array.IndexOf(csv[0], "CardId")], Is.EqualTo("'" + id));
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void BalanceReport_UndefinedMetricsRemainNullOrBlank(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        Save(roots, AnalyticsStoredCaptureKind.Aborted);
        var report = Build(roots, format);
        if (format == AnalyticsExportFormat.Json)
        {
            var row = JsonRows(Json(report), "ReactionSummaries")[0];
            Assert.That(row["ClaimRate"].GetAttribute("type"), Is.EqualTo("null"));
            Assert.That(row["WindowsClaimed"].InnerText, Is.EqualTo("0"));
        }
        else
        {
            var rows = Csv(report.Files.Single(x => x.FileName == "balance_reactions.csv").Content);
            Assert.That(rows[1][Array.IndexOf(rows[0], "ClaimRate")], Is.Empty);
            Assert.That(rows[1][Array.IndexOf(rows[0], "WindowsClaimed")], Is.EqualTo("0"));
        }
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void BalanceReport_DeterministicAcrossCultureAndNoSourceMutation(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        Populate(roots, Save(roots));
        var paths = Directory.GetFiles(roots.Source, "*", SearchOption.AllDirectories);
        var bytes = paths.Select(File.ReadAllBytes).ToArray();
        var first = Build(roots, format);
        var prior = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            var second = Build(roots, format);
            Assert.That(second.Files.Select(x => x.Content), Is.EqualTo(first.Files.Select(x => x.Content)));
        }
        finally { CultureInfo.CurrentCulture = prior; }
        Assert.That(Directory.GetFiles(roots.Source, "*", SearchOption.AllDirectories), Is.EquivalentTo(paths));
        for (int i = 0; i < paths.Length; i++) Assert.That(File.ReadAllBytes(paths[i]), Is.EqualTo(bytes[i]));
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)first.Files).Clear());
        Assert.That(Directory.Exists(roots.Destination), Is.False);
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void BalanceReport_ByteBudgetCountsWholeBundle(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        Populate(roots, Save(roots));
        var query = new AnalyticsRecordQuery();
        var analysis = new AnalyticsBalanceAnalyzer(roots.Reader()).Analyze(query);
        var files = AnalyticsBalanceReportProjection.Build(analysis, format, query, false, int.MaxValue);
        int exact = files.Sum(x => Encoding.UTF8.GetByteCount(x.Content));
        Assert.That(AnalyticsBalanceReportProjection.Build(analysis, format, query, false, exact).Sum(x => x.Utf8ByteCount), Is.EqualTo(exact));
        Assert.Throws<AnalyticsExportBuilder.ExportLimitException>(() =>
            AnalyticsBalanceReportProjection.Build(analysis, format, query, false, exact - 1));
    }

    [Test]
    public void BalanceReport_DisabledInvalidFormatAndIncompleteScanProduceNoFiles()
    {
        using var roots = new Roots();
        Assert.That(roots.Builder(false).Build(AnalyticsExportFormat.Json).Status, Is.EqualTo(AnalyticsExportStatus.Disabled));
        var invalid = roots.Builder().Build((AnalyticsExportFormat)99);
        Assert.That(invalid.Status, Is.EqualTo(AnalyticsExportStatus.InvalidFormat));
        Assert.That(invalid.Files, Is.Empty);
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
        Directory.CreateDirectory(roots.BasePath);
        File.WriteAllText(roots.Source, "blocked");
        var incomplete = roots.Builder().Build(AnalyticsExportFormat.Json, skipInvalidRecords: true);
        Assert.That(incomplete.Status, Is.EqualTo(AnalyticsExportStatus.DiscoveryIncomplete));
        Assert.That(incomplete.Files, Is.Empty);
        Assert.That(File.ReadAllText(roots.Source), Is.EqualTo("blocked"));
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void BalanceReport_AtomicPublicationAndExactRetry(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        Populate(roots, Save(roots));
        Guid id = Guid.NewGuid();
        var publisher = roots.Publisher();
        var first = publisher.PublishBalance(id, format);
        Assert.That(first.Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
        Assert.That(first.BuildResult.RecordCount, Is.EqualTo(1));
        Assert.That(Directory.GetFiles(first.PublishedDirectory).Select(Path.GetFileName),
            Is.EquivalentTo(first.BuildResult.Files.Select(x => x.FileName)));
        foreach (var f in first.BuildResult.Files)
            Assert.That(File.ReadAllBytes(Path.Combine(first.PublishedDirectory, f.FileName)), Is.EqualTo(Encoding.UTF8.GetBytes(f.Content)));
        var retry = publisher.PublishBalance(id, format);
        Assert.That(retry.Status, Is.EqualTo(AnalyticsExportPublicationStatus.AlreadyPublished));
        Assert.That(publisher.Publish(id, format).Status, Is.EqualTo(AnalyticsExportPublicationStatus.IdentityConflict));
        Assert.That(Directory.GetDirectories(roots.Destination).Length, Is.EqualTo(1));
    }

    [Test]
    public void BalanceReport_RawBundleCannotBeOverwrittenByBalanceBundle()
    {
        using var roots = new Roots();
        var publisher = roots.Publisher();
        var id = Guid.NewGuid();
        Assert.That(publisher.Publish(id, AnalyticsExportFormat.Json).Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
        Assert.That(publisher.PublishBalance(id, AnalyticsExportFormat.Json).Status, Is.EqualTo(AnalyticsExportPublicationStatus.IdentityConflict));
        Assert.That(File.Exists(Path.Combine(roots.Destination, id.ToString("N"), "analytics.json")), Is.True);
    }

    [Test]
    public void BalanceReport_StagingFailureLeavesNoPublishedBundleAndCanRetry()
    {
        using var roots = new Roots();
        Save(roots);
        var publisher = roots.Publisher();
        var id = Guid.NewGuid();
        var failed = publisher.PublishBalance(id, AnalyticsExportFormat.Csv, null, false, count =>
        {
            if (count == 2) throw new IOException("Injected staged-file failure");
        });
        Assert.That(failed.Status, Is.EqualTo(AnalyticsExportPublicationStatus.StorageUnavailable));
        Assert.That(failed.PublishedDirectory, Is.Null);
        Assert.That(Directory.GetDirectories(roots.Destination), Is.Empty);
        Assert.That(publisher.PublishBalance(id, AnalyticsExportFormat.Csv).Status, Is.EqualTo(AnalyticsExportPublicationStatus.Published));
    }

    [Test]
    public void BalanceReport_DisabledPublicationAndEmptyIdentityDoNotTouchFilesystem()
    {
        using var roots = new Roots();
        Assert.That(roots.Publisher(false).PublishBalance(Guid.NewGuid(), AnalyticsExportFormat.Json).Status,
            Is.EqualTo(AnalyticsExportPublicationStatus.Disabled));
        Assert.That(roots.Publisher().PublishBalance(Guid.Empty, AnalyticsExportFormat.Json).Status,
            Is.EqualTo(AnalyticsExportPublicationStatus.InvalidIdentity));
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
    }

    [Test]
    public void BalanceReport_PublicationRevalidatesSourceBeforeRetry()
    {
        using var roots = new Roots();
        var capture = Save(roots);
        var p = roots.Publisher(); var id = Guid.NewGuid();
        var first = p.PublishBalance(id, AnalyticsExportFormat.Json);
        var path = Path.Combine(first.PublishedDirectory, "balance_report.json");
        var bytes = File.ReadAllBytes(path);
        File.WriteAllText(CapturePath(roots, capture, AnalyticsStoredCaptureKind.Completed), "{bad");
        var retry = p.PublishBalance(id, AnalyticsExportFormat.Json);
        Assert.That(retry.Status, Is.EqualTo(AnalyticsExportPublicationStatus.BuildRejected));
        Assert.That(retry.BuildResult.Status, Is.EqualTo(AnalyticsExportStatus.InvalidStoredRecords));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
    }

    [Test]
    public void BalanceReport_GameplayObserverCannotBuildOrPublish()
    {
        using var roots = new Roots();
        var c = CreateMatch();
        var builder = roots.Builder(); var publisher = roots.Publisher();
        AnalyticsExportResult built = null;
        AnalyticsExportPublicationResult published = null;
        var callback = new Callback(e =>
        {
            if (e.EventType != GameplayEventType.MatchStarted) return;
            built = builder.Build(AnalyticsExportFormat.Json);
            published = publisher.PublishBalance(Guid.NewGuid(), AnalyticsExportFormat.Json);
        });
        Assert.That(c.RegisterGameplayObserver(callback), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(built.Status, Is.EqualTo(AnalyticsExportStatus.DeferredDuringGameplayPublication));
        Assert.That(published.Status, Is.EqualTo(AnalyticsExportPublicationStatus.DeferredDuringGameplayPublication));
        Assert.That(Directory.Exists(roots.BasePath), Is.False);
        Assert.That(c.AbortMatch().Success, Is.True);
    }

    private static void RewriteAcceptance(Roots roots, AnalyticsCaptureClosure capture,
        AnalyticsStorageWire.Envelope wire, AnalyticsStoredCaptureKind kind = AnalyticsStoredCaptureKind.Completed)
    {
        Assert.That(AnalyticsStorageCodec.TrySerialize(Policy(), wire.ToCapture(), out string json), Is.True);
        File.WriteAllText(CapturePath(roots, capture, kind), json);
    }

    [Test]
    public void BalanceAcceptance_ActualCapturesSeparateTerminalLengthsAndExitReasons()
    {
        using var roots = new Roots();
        var a = Save(roots);
        var b = Save(roots);
        var aborted = Save(roots, AnalyticsStoredCaptureKind.Aborted);
        var partial = Save(roots, AnalyticsStoredCaptureKind.Partial);
        var result = new AnalyticsBalanceAnalyzer(roots.Reader()).Analyze();
        Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
        var group = result.Cohorts.Single();
        Assert.That(group.MatchIds, Is.EquivalentTo(new[] { a.MatchId, b.MatchId, aborted.MatchId, partial.MatchId }));
        Assert.That(group.WinRateDenominator, Is.EqualTo(2));
        Assert.That(group.MatchMetrics.CompletedLengthSampleCount, Is.EqualTo(2));
        Assert.That(group.MatchMetrics.TotalTurns, Is.EqualTo((long)a.FinalizedMatch.TotalTurns + b.FinalizedMatch.TotalTurns));
        Assert.That(group.MatchMetrics.TotalRounds, Is.EqualTo((long)a.FinalizedMatch.TotalRounds + b.FinalizedMatch.TotalRounds));
        Assert.That(group.MatchMetrics.AverageTurns, Is.EqualTo(group.MatchMetrics.TotalTurns / 2d));
        Assert.That(group.MatchMetrics.AverageRounds, Is.EqualTo(group.MatchMetrics.TotalRounds / 2d));
        Assert.That(group.ExitReasons.Sum(x => x.CaptureCount), Is.EqualTo(4));
        Assert.That(group.ExitReasons.Single(x => x.Kind == "Completed").Reason, Is.EqualTo(a.FinalizedMatch.VictoryReason));
        Assert.That(group.ExitReasons.Single(x => x.Kind == "Completed").CaptureCount, Is.EqualTo(2));
        Assert.That(group.ExitReasons.Single(x => x.Kind == "Aborted").Reason, Is.EqualTo(aborted.FinalizedMatch.AbortReason));
        Assert.That(group.ExitReasons.Single(x => x.Kind == "Partial").Reason, Is.EqualTo(partial.Reason.ToString()));
        Assert.Throws<NotSupportedException>(() => ((System.Collections.IList)group.ExitReasons).Clear());
        foreach (var seat in group.ParticipantSummaries)
            Assert.That(seat.Metrics.StatisticsSampleCount, Is.EqualTo(2));
        Assert.That(group.CardStatisticsSampleCount, Is.EqualTo(2));
        Assert.That(group.EffectStatisticsSampleCount, Is.EqualTo(2));
        Assert.That(group.ReactionSummaries.All(x => x.StatisticsSampleCount == 2), Is.True);
    }

    // Historical wire fixture: independently controlled wall-clock and
    // monotonic durations, including a reversed clock and absent measurement.
    private static void SetAcceptanceTiming(AnalyticsStorageWire.Envelope wire,
        AnalyticsCaptureClosure capture, double observedSeconds, double? elapsedSeconds)
    {
        var start = capture.StartInfo.StartedAtUtc;
        var observed = start.AddSeconds(observedSeconds);
        var end = observed < start ? start : observed;
        wire.FinalizedMatch.EndedAtUtc = end.ToString("O", CultureInfo.InvariantCulture);
        wire.FinalizedMatch.ObservedEndedAtUtc = observed.ToString("O", CultureInfo.InvariantCulture);
        wire.CaptureClosedAtUtc = wire.FinalizedMatch.ObservedEndedAtUtc;
        wire.FinalizedMatch.ElapsedTicks = elapsedSeconds.HasValue
            ? (long?)TimeSpan.FromSeconds(elapsedSeconds.Value).Ticks : null;
        wire.CapturedElapsedTicks = wire.FinalizedMatch.ElapsedTicks;
        if (wire.FinalizedMatch.Outcome != null)
            wire.FinalizedMatch.Outcome.CompletedAtUtc = wire.FinalizedMatch.EndedAtUtc;
    }

    [TestCase(0d, 0d, false)]
    [TestCase(8d, 3d, false)]
    [TestCase(-5d, 2d, true)]
    public void BalanceAcceptance_WallClockAndElapsedRemainIndependent(double wall, double elapsed, bool adjusted)
    {
        using var roots = new Roots();
        var capture = Save(roots);
        var wire = AnalyticsStorageWire.Envelope.From(capture);
        SetAcceptanceTiming(wire, capture, wall, elapsed);
        RewriteAcceptance(roots, capture, wire);
        var group = new AnalyticsBalanceAnalyzer(roots.Reader()).Analyze().Cohorts.Single();
        var m = group.MatchMetrics;
        Assert.That(m.WallClockSampleCount, Is.EqualTo(adjusted ? 0 : 1));
        Assert.That(m.AdjustedWallClockCount, Is.EqualTo(adjusted ? 1 : 0));
        Assert.That(m.MissingWallClockCount, Is.Zero);
        if (adjusted) Assert.That(m.AverageWallClockSeconds, Is.Null);
        else Assert.That(m.AverageWallClockSeconds, Is.EqualTo(wall));
        Assert.That(m.ElapsedSampleCount, Is.EqualTo(1));
        Assert.That(m.AverageElapsedSeconds, Is.EqualTo(elapsed));
        Assert.That(m.ActiveDurationSampleCount, Is.Zero);
        Assert.That(m.AverageActiveSeconds, Is.Null);
    }

    [Test]
    public void BalanceAcceptance_MissingElapsedDoesNotDiluteMeasuredTimeOrEraseTerminalLength()
    {
        using var roots = new Roots();
        var a = Save(roots); var b = Save(roots); var c = Save(roots);
        var x = AnalyticsStorageWire.Envelope.From(a);
        var y = AnalyticsStorageWire.Envelope.From(b);
        var z = AnalyticsStorageWire.Envelope.From(c);
        SetAcceptanceTiming(x, a, 4, 2);
        SetAcceptanceTiming(y, b, 8, null);
        SetAcceptanceTiming(z, c, -1, 6);
        y.PlayerTwoStatistics = null;
        y.FinalizedMatch.RecordAvailability = AnalyticsCompletedRecordAvailability.MissingStatistics.ToString();
        y.FinalizedMatch.RecordSchemaVersion = null;
        RewriteAcceptance(roots, a, x); RewriteAcceptance(roots, b, y); RewriteAcceptance(roots, c, z);
        var group = new AnalyticsBalanceAnalyzer(roots.Reader()).Analyze().Cohorts.Single();
        var m = group.MatchMetrics;
        Assert.That(group.CompletedWithoutFullRecordCount, Is.EqualTo(1));
        Assert.That(m.CompletedLengthSampleCount, Is.EqualTo(3));
        Assert.That(m.WallClockSampleCount, Is.EqualTo(2));
        Assert.That(m.AdjustedWallClockCount, Is.EqualTo(1));
        Assert.That(m.TotalWallClockSeconds, Is.EqualTo(12d));
        Assert.That(m.AverageWallClockSeconds, Is.EqualTo(6d));
        Assert.That(m.ElapsedSampleCount, Is.EqualTo(2));
        Assert.That(m.MissingElapsedCount, Is.EqualTo(1));
        Assert.That(m.TotalElapsedSeconds, Is.EqualTo(8d));
        Assert.That(m.AverageElapsedSeconds, Is.EqualTo(4d));
        Assert.That(group.ParticipantSummaries[1].Metrics.StatisticsSampleCount, Is.EqualTo(2));
    }

    [Test]
    public void BalanceAcceptance_FaultedPrefixAndAbortAreNotLengthSamples()
    {
        using var roots = new Roots();
        Save(roots, AnalyticsStoredCaptureKind.Aborted);
        var capture = Save(roots, AnalyticsStoredCaptureKind.Partial);
        var wire = AnalyticsStorageWire.Envelope.From(capture);
        wire.HasProcessingFault = true;
        wire.LastFullyProcessedSequence = Math.Max(0, wire.LastSequenceNumber - 1);
        wire.Reason = AnalyticsCaptureCloseReason.ProcessingFault.ToString();
        RewriteAcceptance(roots, capture, wire, AnalyticsStoredCaptureKind.Partial);
        var group = new AnalyticsBalanceAnalyzer(roots.Reader()).Analyze().Cohorts.Single();
        Assert.That(group.ProcessingFaultCount, Is.EqualTo(1));
        Assert.That(group.MatchMetrics.CompletedLengthSampleCount, Is.Zero);
        Assert.That(group.MatchMetrics.AverageTurns, Is.Null);
        Assert.That(group.MatchMetrics.AverageWallClockSeconds, Is.Null);
        Assert.That(group.MatchMetrics.AverageElapsedSeconds, Is.Null);
        Assert.That(group.ExitReasons.Single(x => x.Kind == "Partial").Reason, Is.EqualTo("ProcessingFault"));
        Assert.That(group.ParticipantSummaries.All(x => x.Metrics.StatisticsSampleCount == 0), Is.True);
        Assert.That(group.CardStatisticsSampleCount, Is.Zero);
        Assert.That(group.EffectStatisticsSampleCount, Is.Zero);
        Assert.That(group.ReactionSummaries.All(x => x.StatisticsSampleCount == 0), Is.True);
    }

    [TestCase(AnalyticsExportFormat.Json)]
    [TestCase(AnalyticsExportFormat.Csv)]
    public void BalanceAcceptance_BoundedReportRejectsBeforeAggregationAndAllowsExactLimit(AnalyticsExportFormat format)
    {
        using var roots = new Roots();
        Save(roots); Save(roots, AnalyticsStoredCaptureKind.Aborted);
        var analyzer = new AnalyticsBalanceAnalyzer(roots.Reader());
        var a = analyzer.Analyze(null, false, 1);
        Assert.That(a.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.PayloadTooLarge));
        Assert.That(a.MatchedRecordCount, Is.EqualTo(2));
        Assert.That(a.Cohorts, Is.Empty);
        Assert.That(a.ExcludedCaptures, Is.Empty);
        Assert.That(a.GroupedCaptureCount, Is.Zero);
        Assert.That(a.CompletedCaptureCount, Is.Zero);
        var rejected = roots.Builder().Build(format, null, false, 1);
        Assert.That(rejected.Status, Is.EqualTo(AnalyticsExportStatus.PayloadTooLarge));
        Assert.That(rejected.Files, Is.Empty);
        Assert.That(rejected.RecordCount, Is.Zero);
        var exact = roots.Builder().Build(format, null, false, 2);
        Assert.That(exact.Status, Is.EqualTo(AnalyticsExportStatus.Success));
        Assert.That(exact.RecordCount, Is.EqualTo(2));
        Assert.That(roots.Builder().Build(format, new AnalyticsRecordQuery(kind: AnalyticsStoredCaptureKind.Completed),
            false, 1).RecordCount, Is.EqualTo(1));
        Assert.That(Directory.Exists(roots.Destination), Is.False);
    }

    [Test]
    public void BalanceAcceptance_StrictDiagnosticsTakePrecedenceOverRecordBudget()
    {
        using var roots = new Roots();
        Save(roots); var corrupt = Save(roots);
        File.WriteAllText(CapturePath(roots, corrupt, AnalyticsStoredCaptureKind.Completed), "{bad");
        var strict = roots.Builder().Build(AnalyticsExportFormat.Json, null, false, 0);
        Assert.That(strict.Status, Is.EqualTo(AnalyticsExportStatus.InvalidStoredRecords));
        Assert.That(strict.Issues.Count, Is.EqualTo(1));
        var bounded = roots.Builder().Build(AnalyticsExportFormat.Json, null, true, 0);
        Assert.That(bounded.Status, Is.EqualTo(AnalyticsExportStatus.PayloadTooLarge));
        Assert.That(bounded.Issues.Count, Is.EqualTo(1));
        Assert.That(bounded.Files, Is.Empty);
    }

    [TestCase(1, true)]
    [TestCase(2, false)]
    public void BalanceAcceptance_OnlyOneAdditionalSubmissionPerAdditionalSelectionWindow(int extra, bool valid)
    {
        using var roots = new Roots();
        var capture = Save(roots);
        var wire = AnalyticsStorageWire.Envelope.From(capture);
        var row = new AnalyticsStorageWire.ReactionStats
        {
            PlayerIndex = 0, WindowsOffered = 2, WindowsClaimed = 2,
            ReactionsSubmitted = 1 + extra, ReactionsResolved = 1
        };
        wire.ReactionStatistics = new[] { row };
        wire.ReactionObservations = new[] { new AnalyticsStorageWire.ReactionObservation
        {
            Statistics = row, ObservedWindowsOffered = 2, WindowsWithAdditionalSelections = 1,
            AdditionalReactionsSubmitted = extra, AdditionalReactionsResolved = 0
        }};
        wire.CardStatistics = null;
        wire.FinalizedMatch.RecordAvailability = AnalyticsCompletedRecordAvailability.MissingStatistics.ToString();
        wire.FinalizedMatch.RecordSchemaVersion = null;
        RewriteAcceptance(roots, capture, wire);
        var summary = new AnalyticsBalanceAnalyzer(roots.Reader()).Analyze().Cohorts.Single().ReactionSummaries[0];
        Assert.That(summary.StatisticsSampleCount, Is.EqualTo(1));
        Assert.That(summary.ReactionsSubmitted, Is.EqualTo(1 + extra));
        Assert.That(summary.ObservationSampleCount, Is.EqualTo(valid ? 1 : 0));
        Assert.That(summary.InconsistentObservationCount, Is.EqualTo(valid ? 0 : 1));
        Assert.That(summary.AdditionalReactionsSubmitted, Is.EqualTo(valid ? 1 : 0));
    }

    [Test]
    public void BalanceAcceptance_ExitReasonAndTimingDoNotDoubleCountDuplicateIdentity()
    {
        using var roots = new Roots();
        var good = Save(roots); var duplicate = Save(roots);
        string source = CapturePath(roots, duplicate, AnalyticsStoredCaptureKind.Completed);
        string alias = CapturePath(roots, duplicate, AnalyticsStoredCaptureKind.Partial);
        Directory.CreateDirectory(Path.GetDirectoryName(alias));
        File.Copy(source, alias);
        var analyzer = new AnalyticsBalanceAnalyzer(roots.Reader());
        Assert.That(analyzer.Analyze().Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.InvalidStoredRecords));
        var accepted = analyzer.Analyze(skipInvalidRecords: true);
        Assert.That(accepted.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
        var group = accepted.Cohorts.Single();
        Assert.That(group.MatchIds.Single(), Is.EqualTo(good.MatchId));
        Assert.That(group.MatchMetrics.CompletedLengthSampleCount, Is.EqualTo(1));
        Assert.That(group.ExitReasons.Single().CaptureCount, Is.EqualTo(1));
    }
}
