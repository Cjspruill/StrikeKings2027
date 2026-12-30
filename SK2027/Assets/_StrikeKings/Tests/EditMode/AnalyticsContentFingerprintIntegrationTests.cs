using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;
using UnityEditor;

public class AnalyticsContentFingerprintIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsSettings Policy() => new AnalyticsSettings(collectionEnabled: true,
        localPersistenceEnabled: true, localExportEnabled: true);

    private MatchSettings Settings(FighterData one = null, FighterData two = null,
        EffectDefinitionCatalog effects = null, int seed = 123) =>
        new MatchSettings(MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse,
            AIDifficulty.None, seed, Database, one ?? LoadFighter("Abraxas"), two ?? LoadFighter("Bones"),
            MatchSettings.DefaultReactionClaimDurationSeconds, effects);

    private static string Fingerprint(MatchSettings settings)
    {
        Assert.That(AnalyticsContentFingerprint.TryCreate(settings, out var value), Is.True);
        Assert.That(AnalyticsContentFingerprint.IsValid(value), Is.True);
        return value;
    }

    private AttackCardData Attack => CatalogDefinitions.OfType<AttackCardData>().First();

    private static void SetInt(UnityEngine.Object target, string field, int value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(field).intValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetString(UnityEngine.Object target, string field, string value)
    {
        var serialized = new SerializedObject(target);
        serialized.FindProperty(field).stringValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    [Test]
    public void Fingerprint_IndependentSeedsSeatsAndCatalogOrderingRetainSameContent()
    {
        using var effects = new EffectCatalogTestFixture();
        var a = LoadFighter("Abraxas");
        var b = LoadFighter("Bones");
        var original = Fingerprint(Settings(a, b, effects.Catalog));
        ApplyCatalog(CatalogDefinitions.AsEnumerable().Reverse().ToArray());
        Assert.That(Fingerprint(Settings(b, a, effects.Catalog, 987)), Is.EqualTo(original));
        Assert.That(Fingerprint(Settings(a, a, effects.Catalog)), Is.Not.EqualTo(original));
    }

    [TestCase("energyCost")]
    [TestCase("accuracy")]
    [TestCase("damage")]
    public void Fingerprint_InPlaceAttackValueChangeIsDetected(string field)
    {
        var original = Fingerprint(Settings());
        var serialized = new SerializedObject(Attack);
        int before = serialized.FindProperty(field).intValue;
        SetInt(Attack, field, before + 1);
        Assert.That(Fingerprint(Settings()), Is.Not.EqualTo(original));
        SetInt(Attack, field, before);
        Assert.That(Fingerprint(Settings()), Is.EqualTo(original));
    }

    [Test]
    public void Fingerprint_SpecialValueAndDatabaseRevisionAreMeaningful()
    {
        var special = CatalogDefinitions.OfType<SpecialCardData>().First();
        var original = Fingerprint(Settings());
        SetInt(special, "energyCost", special.EnergyCost + 1);
        var changed = Fingerprint(Settings());
        Assert.That(changed, Is.Not.EqualTo(original));
        SetString(Database, "dataRevision", "balance-revision-2");
        Assert.That(Fingerprint(Settings()), Is.Not.EqualTo(changed));
    }

    [Test]
    public void Fingerprint_FighterGameplayValuesMatterButNamesDoNot()
    {
        var fighter = UnityEngine.Object.Instantiate(LoadFighter("Abraxas"));
        try
        {
            var original = Fingerprint(Settings(fighter));
            SetString(fighter, "displayName", "Test presentation-only title");
            SetString(Attack, "displayName", "Test presentation-only card");
            Assert.That(Fingerprint(Settings(fighter)), Is.EqualTo(original));
            SetInt(fighter, "startingDurability", fighter.StartingDurability + 1);
            Assert.That(Fingerprint(Settings(fighter)), Is.Not.EqualTo(original));
        }
        finally { UnityEngine.Object.DestroyImmediate(fighter); }
    }

    [Test]
    public void Fingerprint_ExcludedBacklogDoesNotAffectGameplayDigest()
    {
        var original = Fingerprint(Settings());
        var extra = CreateDefinition(CardType.Attack, "__excluded_fingerprint_fixture__");
        var serialized = new SerializedObject(Database);
        var excluded = serialized.FindProperty("excludedCards");
        excluded.arraySize = 1;
        excluded.GetArrayElementAtIndex(0).objectReferenceValue = extra;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        Assert.That(Fingerprint(Settings()), Is.EqualTo(original));
        SetInt(extra, "damage", 17);
        Assert.That(Fingerprint(Settings()), Is.EqualTo(original));
    }

    [Test]
    public void Fingerprint_OptionalEffectCatalogPresenceAndMembershipAreDistinct()
    {
        using var effects = new EffectCatalogTestFixture();
        var original = Fingerprint(Settings(effects: effects.Catalog));
        Assert.That(Fingerprint(Settings()), Is.Not.EqualTo(original));
        var clone = UnityEngine.Object.Instantiate(effects.Catalog);
        try
        {
            Assert.That(Fingerprint(Settings(effects: clone)), Is.EqualTo(original));
            var serialized = new SerializedObject(clone);
            var definitions = serialized.FindProperty("definitions");
            Assert.That(definitions.arraySize, Is.GreaterThan(0));
            definitions.MoveArrayElement(0, definitions.arraySize - 1);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(Fingerprint(Settings(effects: clone)), Is.EqualTo(original));
            serialized.Update();
            definitions = serialized.FindProperty("definitions");
            definitions.arraySize--;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(Fingerprint(Settings(effects: clone)), Is.Not.EqualTo(original));
        }
        finally { UnityEngine.Object.DestroyImmediate(clone); }
    }

    [Test]
    public void Fingerprint_InvalidCatalogOrMissingSettingsDoesNotInventEvidence()
    {
        Assert.That(AnalyticsContentFingerprint.TryCreate(null, out var missing), Is.False);
        Assert.That(missing, Is.Null);
        ApplyCatalog(CatalogDefinitions.Concat(new[] { CatalogDefinitions[0] }).ToArray());
        Assert.That(AnalyticsContentFingerprint.TryCreate(Settings(), out var duplicate), Is.False);
        Assert.That(duplicate, Is.Null);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("skcf2:1234")]
    [TestCase("skcf1:ABCDEF")]
    public void Fingerprint_InvalidFormatRejected(string text)
    {
        Assert.That(AnalyticsContentFingerprint.IsValid(text), Is.False);
    }

    private AnalyticsCaptureClosure Complete()
    {
        var settings = Settings();
        using var c = MatchController.Create(settings);
        using var r = new AnalyticsRecorder(Policy(), "game", "rules", "manual-label");
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(r.StartInfo.ContentFingerprint, Is.EqualTo(Fingerprint(settings)));
        Assert.That(r.StartInfo.CardDatabaseRevision, Is.EqualTo(Database.DataRevision));
        Assert.That(r.StartInfo.ContentRevision, Is.EqualTo("manual-label"));
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
        var damage = c.PlayerTwo.ResourceResolver.TryApplyDamage(c.PlayerTwo.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(c.PlayerTwo, damage).IsMatchCompleted, Is.True);
        return r.CaptureClosure;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Fingerprint_StartEvidenceRoundTripsAndMalformedPairsAreRejected(bool legacy)
    {
        var capture = Complete();
        var wire = AnalyticsStorageWire.Envelope.From(capture);
        if (legacy)
        {
            wire.StartInfo.CardDatabaseRevision = null;
            wire.StartInfo.ContentFingerprint = null;
        }
        var decoded = AnalyticsStorageIntegrationTests.RoundTrip(wire.ToCapture()).Capture;
        Assert.That(decoded.StartInfo.ContentFingerprint,
            Is.EqualTo(legacy ? null : capture.StartInfo.ContentFingerprint));
        Assert.That(decoded.StartInfo.CardDatabaseRevision,
            Is.EqualTo(legacy ? null : capture.StartInfo.CardDatabaseRevision));
        Assert.That(decoded.StartInfo.ContentRevision, Is.EqualTo("manual-label"));

        wire.StartInfo.ContentFingerprint = "invalid";
        Assert.Throws<ArgumentException>(() => wire.ToCapture());
        wire.StartInfo.ContentFingerprint = capture.StartInfo.ContentFingerprint;
        wire.StartInfo.CardDatabaseRevision = null;
        Assert.Throws<ArgumentException>(() => wire.ToCapture());
    }

    [Test]
    public void Fingerprint_ChangedAndUnknownContentNeverMergeIntoKnownCohort()
    {
        string path = Path.Combine(Path.GetTempPath(), "SK-Fingerprint-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new AnalyticsLocalStorage(path, Policy());
            var first = Complete();
            Assert.That(storage.Save(first), Is.EqualTo(AnalyticsSaveResult.Saved));
            SetInt(Attack, "damage", Attack.Damage + 1);
            var second = Complete();
            Assert.That(storage.Save(second), Is.EqualTo(AnalyticsSaveResult.Saved));
            var legacy = AnalyticsStorageWire.Envelope.From(Complete());
            legacy.StartInfo.ContentFingerprint = null;
            legacy.StartInfo.CardDatabaseRevision = null;
            Assert.That(storage.Save(legacy.ToCapture()), Is.EqualTo(AnalyticsSaveResult.Saved));
            var result = new AnalyticsBalanceAnalyzer(storage).Analyze();
            Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
            Assert.That(result.Cohorts.Count, Is.EqualTo(3));
            Assert.That(result.Cohorts.Select(c => c.Key.ContentFingerprint),
                Is.EquivalentTo(new[] { first.StartInfo.ContentFingerprint, second.StartInfo.ContentFingerprint, null }));
            var csv = new AnalyticsExportBuilder(storage).Build(AnalyticsExportFormat.Csv);
            Assert.That(csv.Status, Is.EqualTo(AnalyticsExportStatus.Success));
            Assert.That(csv.Files.Single(x => x.FileName == "match_start.csv").Content,
                Does.Contain(first.StartInfo.ContentFingerprint).And.Contain("CardDatabaseRevision"));
            var report = new AnalyticsBalanceReportBuilder(storage).Build(AnalyticsExportFormat.Json);
            Assert.That(report.Status, Is.EqualTo(AnalyticsExportStatus.Success));
            Assert.That(report.Files.Single().Content, Does.Contain(first.StartInfo.ContentFingerprint)
                .And.Contain(second.StartInfo.ContentFingerprint));
        }
        finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
    }

    [TestCase("card")]
    [TestCase("fighter")]
    [TestCase("revision")]
    [TestCase("presentation")]
    public void Fingerprint_BatchRejectsInPlaceGameplayDriftButNotPresentation(string change)
    {
        using var effects = new EffectCatalogTestFixture();
        var fighter = UnityEngine.Object.Instantiate(LoadFighter("Abraxas"));
        try
        {
            var plan = AnalyticsBatchPlan.Create(new[] { fighter.FighterId }, new[] { AIDifficulty.Easy },
                1, 123, "batch", "rules");
            MatchSettings Factory(AnalyticsBatchMatchPlan e) => new MatchSettings(MatchMode.PlayerVsAI,
                MatchInputScheme.KeyboardMouse, e.Difficulty, e.Seed, Database, fighter, fighter,
                MatchSettings.DefaultReactionClaimDurationSeconds, effects.Catalog);
            var coordinator = new AnalyticsBatchCoordinator(plan, Factory, Policy(),
                continueOnFailure: true, maximumTicks: 1);
            var first = coordinator.Advance();
            Assert.That(first.Entries[0].AcceptedCapture, Is.Not.Null);
            Assert.That(first.Entries[0].AcceptedCapture.StartInfo.ContentFingerprint, Is.Not.Null);
            switch (change)
            {
                case "card": SetInt(Attack, "damage", Attack.Damage + 1); break;
                case "fighter": SetInt(fighter, "startingDurability", fighter.StartingDurability + 1); break;
                case "revision": SetString(Database, "dataRevision", "changed-revision"); break;
                case "presentation": SetString(Attack, "displayName", "new-title"); break;
            }
            var last = coordinator.Advance();
            if (change == "presentation")
            {
                Assert.That(last.AcceptedCaptureCount, Is.EqualTo(2));
                Assert.That(last.Entries[1].AcceptedCapture.StartInfo.ContentFingerprint,
                    Is.EqualTo(first.Entries[0].AcceptedCapture.StartInfo.ContentFingerprint));
            }
            else
            {
                Assert.That(last.Entries[1].Status, Is.EqualTo(AnalyticsBatchEntryStatus.ConfigurationChanged));
                Assert.That(last.Entries[1].RunResult, Is.Null);
                Assert.That(last.AcceptedCaptureCount, Is.EqualTo(1));
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(fighter); }
    }
}
