using System;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsRecordDiscoveryIntegrationTests : MatchFoundationIntegrationFixture
{
    private sealed class TempStore : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(),
            "StrikeKings-Discovery-" + Guid.NewGuid().ToString("N"));
        public AnalyticsLocalStorage Writer { get; }
        public AnalyticsRecordDiscovery Reader { get; }

        public TempStore()
        {
            Writer = new AnalyticsLocalStorage(Root, Settings());
            Reader = new AnalyticsRecordDiscovery(new AnalyticsLocalStorage(Root, new AnalyticsSettings()));
        }

        public string FilePath(AnalyticsStoredCaptureKind kind, Guid id) =>
            Path.Combine(Root, Folder(kind), id.ToString("N") + ".json");

        public void Dispose()
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, true);
            else if (File.Exists(Root)) File.Delete(Root);
        }
    }

    private static AnalyticsSettings Settings() => new AnalyticsSettings(
        collectionEnabled: true, localPersistenceEnabled: true);

    private static string Folder(AnalyticsStoredCaptureKind kind)
    {
        switch (kind)
        {
            case AnalyticsStoredCaptureKind.Completed: return AnalyticsLocalStorage.CompletedDirectory;
            case AnalyticsStoredCaptureKind.Aborted: return AnalyticsLocalStorage.AbortedDirectory;
            case AnalyticsStoredCaptureKind.Partial: return AnalyticsLocalStorage.PartialDirectory;
            default: throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private AnalyticsCaptureClosure Capture(AnalyticsStoredCaptureKind kind,
        string first = "Abraxas", string second = "Bones", bool start = true,
        MatchMode mode = MatchMode.LocalPlayerVsPlayer)
    {
        var c = CreateMatch(first, second, mode);
        using var recorder = new AnalyticsRecorder(Settings(), "discovery-test", "rules-test");
        Assert.That(recorder.TryAttach(c), Is.True);
        if (start) Assert.That(c.InitializeMatch().Success, Is.True);
        if (kind == AnalyticsStoredCaptureKind.Completed)
        {
            Assert.That(start, Is.True);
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
            Assert.That(recorder.TryDetach(), Is.True);
            if (start) Assert.That(c.AbortMatch().Success, Is.True);
        }
        Assert.That(recorder.CaptureClosure, Is.Not.Null);
        return recorder.CaptureClosure;
    }

    private static void Save(TempStore store, AnalyticsCaptureClosure capture) =>
        Assert.That(store.Writer.Save(capture), Is.EqualTo(AnalyticsSaveResult.Saved));

    [Test]
    public void Discovery_AbsentRootDoesNotCreateFiles()
    {
        using var store = new TempStore();
        var report = store.Reader.Discover();
        Assert.That(report.IsComplete, Is.True);
        Assert.That(report.Records, Is.Empty);
        Assert.That(report.Issues, Is.Empty);
        Assert.That(report.CandidateFileCount, Is.Zero);
        Assert.That(report.ValidRecordCount, Is.Zero);
        Assert.That(Directory.Exists(store.Root), Is.False);
    }

    [Test]
    public void Discovery_AllCategoriesReadWithoutCollectionAndPreserveRecords()
    {
        using var store = new TempStore();
        var completed = Capture(AnalyticsStoredCaptureKind.Completed);
        var aborted = Capture(AnalyticsStoredCaptureKind.Aborted);
        var partial = Capture(AnalyticsStoredCaptureKind.Partial);
        Save(store, completed); Save(store, aborted); Save(store, partial);
        var report = store.Reader.Discover();
        Assert.That(report.IsComplete, Is.True);
        Assert.That(report.Issues, Is.Empty);
        Assert.That(report.CandidateFileCount, Is.EqualTo(3));
        Assert.That(report.ValidRecordCount, Is.EqualTo(3));
        Assert.That(report.MatchedRecordCount, Is.EqualTo(3));
        Assert.That(report.Records.Select(x => x.MatchId), Is.EquivalentTo(new[] { completed.MatchId, aborted.MatchId, partial.MatchId }));
        Assert.That(report.Records.Single(x => x.MatchId == completed.MatchId).CompletedRecord, Is.Not.Null);
        Assert.That(report.Records.Single(x => x.MatchId == aborted.MatchId).CompletedRecord, Is.Null);
        Assert.That(report.Records.Single(x => x.MatchId == partial.MatchId).Capture.IsPartial, Is.True);
    }

    [TestCase(AnalyticsStoredCaptureKind.Completed)]
    [TestCase(AnalyticsStoredCaptureKind.Aborted)]
    [TestCase(AnalyticsStoredCaptureKind.Partial)]
    public void Discovery_CategoryFilterDoesNotChangeValidationTotals(AnalyticsStoredCaptureKind kind)
    {
        using var store = new TempStore();
        foreach (AnalyticsStoredCaptureKind value in Enum.GetValues(typeof(AnalyticsStoredCaptureKind)))
            Save(store, Capture(value));
        var report = store.Reader.Discover(new AnalyticsRecordQuery(kind: kind));
        Assert.That(report.ValidRecordCount, Is.EqualTo(3));
        Assert.That(report.CandidateFileCount, Is.EqualTo(3));
        Assert.That(report.MatchedRecordCount, Is.EqualTo(1));
        Assert.That(report.Records.Single().Kind, Is.EqualTo(kind));
        Assert.That(report.Issues, Is.Empty);
    }

    [TestCase("fighter_abraxas", 1)]
    [TestCase("fighter_bones", 2)]
    [TestCase("not-a-fighter", 0)]
    [TestCase("FIGHTER_ABRAXAS", 0)]
    public void Discovery_FighterFilterUsesEitherSeatAndExactId(string fighter, int expected)
    {
        using var store = new TempStore();
        var first = Capture(AnalyticsStoredCaptureKind.Aborted, "Abraxas", "Bones");
        var second = Capture(AnalyticsStoredCaptureKind.Partial, "Bones", "Bones");
        // CreateMatch uses asset names, but analytics uses the authoritative
        // FighterData.FighterId published by MatchStarted.
        Assert.That(first.StartInfo.PlayerOneFighterId, Is.EqualTo("fighter_abraxas"));
        Assert.That(first.StartInfo.PlayerTwoFighterId, Is.EqualTo("fighter_bones"));
        Assert.That(second.StartInfo.PlayerOneFighterId, Is.EqualTo("fighter_bones"));
        Assert.That(second.StartInfo.PlayerTwoFighterId, Is.EqualTo("fighter_bones"));
        Save(store, first);
        Save(store, second);
        var report = store.Reader.Discover(new AnalyticsRecordQuery(fighterId: fighter));
        Assert.That(report.ValidRecordCount, Is.EqualTo(2));
        Assert.That(report.MatchedRecordCount, Is.EqualTo(expected));
    }

    [Test]
    public void Discovery_CombinedCategoryFighterAndModeFiltersAreANDed()
    {
        using var store = new TempStore();
        var wanted = Capture(AnalyticsStoredCaptureKind.Aborted);
        Save(store, wanted);
        Save(store, Capture(AnalyticsStoredCaptureKind.Partial));
        Save(store, Capture(AnalyticsStoredCaptureKind.Aborted, "Bones", "Bones"));
        Save(store, Capture(AnalyticsStoredCaptureKind.Aborted, mode: MatchMode.PlayerVsAI));
        var report = store.Reader.Discover(new AnalyticsRecordQuery(
            kind: AnalyticsStoredCaptureKind.Aborted, fighterId: "fighter_abraxas",
            matchMode: MatchMode.LocalPlayerVsPlayer.ToString()));
        Assert.That(report.Records.Select(x => x.MatchId), Is.EqualTo(new[] { wanted.MatchId }));
        Assert.That(report.ValidRecordCount, Is.EqualTo(4));
    }

    [Test]
    public void Discovery_PveModeKnownWithoutTrustedDifficultyAndNoGuessing()
    {
        using var store = new TempStore();
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted, mode: MatchMode.PlayerVsAI);
        Assert.That(capture.Metadata, Is.Null);
        Save(store, capture);
        Assert.That(store.Reader.Discover(new AnalyticsRecordQuery(
            matchMode: MatchMode.PlayerVsAI.ToString())).MatchedRecordCount, Is.EqualTo(1));
        Assert.That(store.Reader.Discover(new AnalyticsRecordQuery(
            aiDifficulty: AIDifficulty.Easy.ToString())).MatchedRecordCount, Is.Zero);
    }

    [TestCase(AIDifficulty.Easy)]
    [TestCase(AIDifficulty.Medium)]
    [TestCase(AIDifficulty.Hard)]
    public void Discovery_DifficultyUsesTrustedParticipantMetadata(AIDifficulty difficulty)
    {
        using var store = new TempStore();
        using var catalog = new EffectCatalogTestFixture();
        var settings = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        using var c = MatchController.CreateReactionAware(new MatchSettings(
            settings.Mode, MatchInputScheme.KeyboardMouse, difficulty, settings.Seed,
            settings.CardDatabase, settings.PlayerOneFighter, settings.PlayerTwoFighter,
            settings.ReactionClaimDurationSeconds, catalog.Catalog));
        using var recorder = new AnalyticsRecorder(Settings());
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var host = MatchDecisionHost.CreateDevelopmentBatch(c);
        Assert.That(recorder.TryInitializeParticipants(host), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Save(store, recorder.CaptureClosure);
        Save(store, Capture(AnalyticsStoredCaptureKind.Aborted));
        var report = store.Reader.Discover(new AnalyticsRecordQuery(aiDifficulty: difficulty.ToString()));
        Assert.That(report.Records.Select(x => x.MatchId), Is.EqualTo(new[] { c.MatchId }));
        Assert.That(store.Reader.Discover(new AnalyticsRecordQuery(aiDifficulty: AIDifficulty.None.ToString())).MatchedRecordCount, Is.Zero);
    }

    [Test]
    public void Discovery_UnknownStartExcludedOnlyWhenStartEvidenceRequired()
    {
        using var store = new TempStore();
        var capture = Capture(AnalyticsStoredCaptureKind.Partial, start: false);
        Save(store, capture);
        Assert.That(capture.StartInfo, Is.Null);
        Assert.That(store.Reader.Discover().MatchedRecordCount, Is.EqualTo(1));
        Assert.That(store.Reader.Discover(new AnalyticsRecordQuery(fighterId: "fighter_abraxas")).MatchedRecordCount, Is.Zero);
        Assert.That(store.Reader.Discover(new AnalyticsRecordQuery(matchMode: MatchMode.LocalPlayerVsPlayer.ToString())).MatchedRecordCount, Is.Zero);
        Assert.That(store.Reader.Discover(new AnalyticsRecordQuery(fromInclusiveUtc: DateTimeOffset.MinValue)).MatchedRecordCount, Is.Zero);
        Assert.That(store.Reader.Discover(new AnalyticsRecordQuery(
            dateBasis: AnalyticsRecordDateBasis.CaptureClosedAtUtc,
            fromInclusiveUtc: capture.CaptureClosedAtUtc)).MatchedRecordCount, Is.EqualTo(1));
    }

    [Test]
    public void Discovery_DateRangeInclusiveStartExclusiveEndAndOffsetNormalization()
    {
        using var store = new TempStore();
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        Save(store, capture);
        var start = capture.StartInfo.StartedAtUtc;
        var report = store.Reader.Discover(new AnalyticsRecordQuery(
            fromInclusiveUtc: start.ToOffset(TimeSpan.FromHours(-6)),
            toExclusiveUtc: start.AddTicks(1)));
        Assert.That(report.MatchedRecordCount, Is.EqualTo(1));
        Assert.That(store.Reader.Discover(new AnalyticsRecordQuery(toExclusiveUtc: start)).MatchedRecordCount, Is.Zero);
        Assert.That(store.Reader.Discover(new AnalyticsRecordQuery(fromInclusiveUtc: start.AddTicks(1))).MatchedRecordCount, Is.Zero);
    }

    [TestCase(AnalyticsRecordDateBasis.StartedAtUtc)]
    [TestCase(AnalyticsRecordDateBasis.CaptureClosedAtUtc)]
    public void Discovery_OrderingUsesStoredDateThenCanonicalIdentity(AnalyticsRecordDateBasis basis)
    {
        using var store = new TempStore();
        var captures = new[]
        {
            Capture(AnalyticsStoredCaptureKind.Partial, start: false),
            Capture(AnalyticsStoredCaptureKind.Aborted),
            Capture(AnalyticsStoredCaptureKind.Completed)
        };
        foreach (var capture in captures.Reverse()) Save(store, capture);
        var expected = captures.OrderByDescending(x => basis == AnalyticsRecordDateBasis.CaptureClosedAtUtc
                ? (DateTimeOffset?)x.CaptureClosedAtUtc : x.StartInfo?.StartedAtUtc)
            .ThenBy(x => x.MatchId.ToString("N"), StringComparer.Ordinal).Select(x => x.MatchId).ToArray();
        var query = new AnalyticsRecordQuery(dateBasis: basis);
        Assert.That(store.Reader.Discover(query).Records.Select(x => x.MatchId), Is.EqualTo(expected));
        Assert.That(store.Reader.Discover(query).Records.Select(x => x.MatchId), Is.EqualTo(expected));
    }

    [Test]
    public void Discovery_EqualStartDateBreaksTiesByOrdinalIdentity()
    {
        using var store = new TempStore();
        var captures = new[] { Capture(AnalyticsStoredCaptureKind.Aborted), Capture(AnalyticsStoredCaptureKind.Aborted) };
        var shared = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero).ToString("O", CultureInfo.InvariantCulture);
        foreach (var capture in captures.OrderByDescending(x => x.MatchId.ToString("N"), StringComparer.Ordinal))
        {
            Assert.That(AnalyticsStorageCodec.TrySerialize(Settings(), capture, out var json), Is.True);
            string original = capture.StartInfo.StartedAtUtc.ToString("O", CultureInfo.InvariantCulture);
            Assert.That(json, Does.Contain(original));
            Assert.That(AnalyticsStorageCodec.TryDeserialize(json.Replace(original, shared), out var changed), Is.True);
            Save(store, changed.Capture);
        }
        var report = store.Reader.Discover();
        Assert.That(report.Records.Select(x => x.MatchId), Is.EqualTo(
            captures.OrderBy(x => x.MatchId.ToString("N"), StringComparer.Ordinal).Select(x => x.MatchId)));
    }

    [Test]
    public void Discovery_DuplicateAcrossCategoriesExcludedEvenWhenFiltered()
    {
        using var store = new TempStore();
        var duplicate = Capture(AnalyticsStoredCaptureKind.Aborted);
        var valid = Capture(AnalyticsStoredCaptureKind.Completed);
        Save(store, duplicate); Save(store, valid);
        var path = store.FilePath(AnalyticsStoredCaptureKind.Partial, duplicate.MatchId);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.Copy(store.FilePath(AnalyticsStoredCaptureKind.Aborted, duplicate.MatchId), path);
        var report = store.Reader.Discover(new AnalyticsRecordQuery(kind: AnalyticsStoredCaptureKind.Completed));
        Assert.That(report.Records.Select(x => x.MatchId), Is.EqualTo(new[] { valid.MatchId }));
        Assert.That(report.CandidateFileCount, Is.EqualTo(3));
        Assert.That(report.ValidRecordCount, Is.EqualTo(1));
        Assert.That(report.Issues.Single().Kind, Is.EqualTo(AnalyticsDiscoveryIssueKind.IdentityConflict));
        Assert.That(report.Issues.Single().MatchId, Is.EqualTo(duplicate.MatchId));
    }

    [TestCase("malformed")]
    [TestCase("unsupported")]
    [TestCase("wrong-location")]
    [TestCase("wrong-identity")]
    public void Discovery_InvalidRecordIsolatedWithoutSuppressingValidRecords(string fault)
    {
        using var store = new TempStore();
        var bad = Capture(AnalyticsStoredCaptureKind.Aborted);
        var good = Capture(AnalyticsStoredCaptureKind.Completed);
        Save(store, bad); Save(store, good);
        string path = store.FilePath(AnalyticsStoredCaptureKind.Aborted, bad.MatchId);
        Guid issueId = bad.MatchId;
        if (fault == "malformed") File.WriteAllText(path, "{ invalid");
        else if (fault == "unsupported")
        {
            var json = File.ReadAllText(path);
            Assert.That(json, Does.Contain("\"StorageVersion\":1"));
            File.WriteAllText(path, json.Replace("\"StorageVersion\":1", "\"StorageVersion\":999"));
        }
        else if (fault == "wrong-location")
        {
            string wrong = store.FilePath(AnalyticsStoredCaptureKind.Partial, bad.MatchId);
            Directory.CreateDirectory(Path.GetDirectoryName(wrong));
            File.Move(path, wrong);
            path = wrong;
        }
        else
        {
            issueId = Guid.NewGuid();
            string wrong = store.FilePath(AnalyticsStoredCaptureKind.Aborted, issueId);
            File.Move(path, wrong);
            path = wrong;
        }
        byte[] original = File.ReadAllBytes(path);
        var report = store.Reader.Discover();
        Assert.That(report.IsComplete, Is.True);
        Assert.That(report.Records.Select(x => x.MatchId), Is.EqualTo(new[] { good.MatchId }));
        Assert.That(report.Issues.Single().Kind, Is.EqualTo(AnalyticsDiscoveryIssueKind.InvalidOrUnsupportedRecord));
        Assert.That(report.Issues.Single().MatchId, Is.EqualTo(issueId));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
    }

    [Test]
    public void Discovery_IgnoresTemporaryAndNestedFilesButReportsInvalidJsonFilename()
    {
        using var store = new TempStore();
        Save(store, Capture(AnalyticsStoredCaptureKind.Aborted));
        string folder = Path.Combine(store.Root, AnalyticsLocalStorage.AbortedDirectory);
        File.WriteAllText(Path.Combine(folder, ".abandoned.tmp"), "partial write");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "unrelated");
        File.WriteAllText(Path.Combine(folder, "not-an-id.json"), "invalid");
        Directory.CreateDirectory(Path.Combine(folder, "nested"));
        File.WriteAllText(Path.Combine(folder, "nested", Guid.NewGuid().ToString("N") + ".json"), "ignored");
        var report = store.Reader.Discover();
        Assert.That(report.CandidateFileCount, Is.EqualTo(2));
        Assert.That(report.ValidRecordCount, Is.EqualTo(1));
        Assert.That(report.Issues.Single().Kind, Is.EqualTo(AnalyticsDiscoveryIssueKind.InvalidFileName));
        Assert.That(report.Issues.Single().FileName, Is.EqualTo("not-an-id.json"));
    }

    [Test]
    public void Discovery_ParseableAliasCannotHideDuplicateIdentity()
    {
        using var store = new TempStore();
        var capture = Capture(AnalyticsStoredCaptureKind.Aborted);
        Save(store, capture);
        string correct = store.FilePath(AnalyticsStoredCaptureKind.Aborted, capture.MatchId);
        var alias = Path.Combine(Path.GetDirectoryName(correct), capture.MatchId.ToString("D") + ".json");
        File.Copy(correct, alias);
        var report = store.Reader.Discover();
        Assert.That(report.Records, Is.Empty);
        Assert.That(report.CandidateFileCount, Is.EqualTo(2));
        Assert.That(report.Issues.Select(x => x.Kind), Is.EquivalentTo(new[] {
            AnalyticsDiscoveryIssueKind.InvalidFileName, AnalyticsDiscoveryIssueKind.IdentityConflict }));
    }

    [Test]
    public void Discovery_BlockedRootReportedWithoutModification()
    {
        using var store = new TempStore();
        File.WriteAllText(store.Root, "not a directory");
        var report = store.Reader.Discover();
        Assert.That(report.IsComplete, Is.False);
        Assert.That(report.Records, Is.Empty);
        Assert.That(report.Issues.Single().Kind, Is.EqualTo(AnalyticsDiscoveryIssueKind.StorageUnavailable));
        Assert.That(File.ReadAllText(store.Root), Is.EqualTo("not a directory"));
    }

    [Test]
    public void Discovery_BlockedCategoryCannotSilentlyProduceCompleteReport()
    {
        using var store = new TempStore();
        Directory.CreateDirectory(store.Root);
        string category = Path.Combine(store.Root, AnalyticsLocalStorage.PartialDirectory);
        File.WriteAllText(category, "blocked");
        var report = store.Reader.Discover();
        Assert.That(report.IsComplete, Is.False);
        Assert.That(report.Issues.Single().Category, Is.EqualTo(AnalyticsStoredCaptureKind.Partial));
        Assert.That(report.Issues.Single().Kind, Is.EqualTo(AnalyticsDiscoveryIssueKind.StorageUnavailable));
        Assert.That(File.ReadAllText(category), Is.EqualTo("blocked"));
    }

    [Test]
    public void Discovery_LoadDelegatesCanonicalIdentityLookupWithoutWriting()
    {
        using var store = new TempStore();
        var capture = Capture(AnalyticsStoredCaptureKind.Partial);
        Save(store, capture);
        string path = store.FilePath(AnalyticsStoredCaptureKind.Partial, capture.MatchId);
        byte[] bytes = File.ReadAllBytes(path);
        Assert.That(store.Reader.Load(capture.MatchId, out var result), Is.EqualTo(AnalyticsLoadResult.Loaded));
        Assert.That(result.MatchId, Is.EqualTo(capture.MatchId));
        Assert.That(store.Reader.Load(Guid.Empty, out _), Is.EqualTo(AnalyticsLoadResult.InvalidIdentity));
        Assert.That(store.Reader.Load(Guid.NewGuid(), out _), Is.EqualTo(AnalyticsLoadResult.NotFound));
        Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
    }

    [Test]
    public void Discovery_QueryRejectsInvalidBoundsAndBlankFilters()
    {
        Assert.Throws<ArgumentException>(() => new AnalyticsRecordQuery(fighterId: ""));
        Assert.Throws<ArgumentException>(() => new AnalyticsRecordQuery(matchMode: " "));
        Assert.Throws<ArgumentException>(() => new AnalyticsRecordQuery(aiDifficulty: "\t"));
        var date = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Assert.Throws<ArgumentException>(() => new AnalyticsRecordQuery(fromInclusiveUtc: date, toExclusiveUtc: date));
        Assert.Throws<ArgumentException>(() => new AnalyticsRecordQuery(fromInclusiveUtc: date.AddDays(1), toExclusiveUtc: date));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalyticsRecordQuery(kind: (AnalyticsStoredCaptureKind)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnalyticsRecordQuery(dateBasis: (AnalyticsRecordDateBasis)99));
    }
}
