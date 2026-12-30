using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static AnalyticsExportResult ExportCapturedGameplay(AnalyticsRecorder recorder, AnalyticsExportFormat format)
    {
        string root = Path.Combine(Path.GetTempPath(), "StrikeKings-Export-Gameplay-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AnalyticsLocalStorage(root, recorder.Settings);
            Assert.That(store.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
            var exporter = new AnalyticsExportBuilder(new AnalyticsLocalStorage(root,
                new AnalyticsSettings(localExportEnabled: true)));
            var exported = exporter.Build(format);
            Assert.That(exported.Status, Is.EqualTo(AnalyticsExportStatus.Success));
            Assert.That(exported.RecordCount, Is.EqualTo(1));
            Assert.That(exported.Issues, Is.Empty);
            return exported;
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static string[] CsvExportRows(AnalyticsExportResult result, string name) =>
        result.Files.Single(x => x.FileName == name).Content.Split(new[] { "\r\n" },
            StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();

    [Test]
    public void ExportFoundation_ActualDamageAndCardStatisticsReachCsvTables()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true));
        using var c = StartEffectAnalyticsMatch(catalog, r);
        var attacker = BeginTurn(c);
        var sequence = PrepareDamageSequence(c, attacker, 12);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, attack);
        if (c.IsActive) Assert.That(c.AbortMatch().Success, Is.True);
        var exported = ExportCapturedGameplay(r, AnalyticsExportFormat.Csv);
        var cardRows = CsvExportRows(exported, "card_statistics.csv");
        Assert.That(cardRows.Length, Is.EqualTo(r.CardStatistics.Records.Count()));
        // DamageDealt is column 10, after MatchId and PlayerIndex; card IDs
        // in the fixture are stable strings with no CSV delimiter.
        int damage = cardRows.Sum(x => int.Parse(x.Split(',')[10], System.Globalization.CultureInfo.InvariantCulture));
        Assert.That(damage, Is.GreaterThan(0));
        Assert.That(damage, Is.EqualTo(r.CardStatistics.Records.Sum(x => x.DamageDealt)));
        Assert.That(CsvExportRows(exported, "participant_statistics.csv").Length, Is.EqualTo(2));
        Assert.That(CsvExportRows(exported, "event_tally.csv").Any(x => x.Contains("\"DamageApplied\"")), Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ExportFoundation_GregReactionAndEffectAttributionsReachNormalizedTables(bool declineSecond)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true));
        using var c = StartReactionAnalyticsMatch(catalog, r, strict: false, firstFighter: "Greg");
        var owner = PrepareGregOwnTurn(c);
        ClearSchedulingFixtureHandSpecials(c);
        var first = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        var second = PrepareActualSpecialCard(c, owner, SpecialType.Calculate);
        var m = c.Reactions;
        int id = OpenGregContinuationWindow(m, CreateManagerOwnContext(c));
        var a = m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, first));
        Assert.That(a.Success && a.WindowContinues, Is.True);
        if (declineSecond)
            Assert.That(m.TryDecline(id, owner.PlayerId, 102d), Is.True);
        else
        {
            var b = m.TrySelectReactionChoice(id, owner.PlayerId, GetGregChoice(m, id, owner, second));
            Assert.That(b.Success, Is.True);
            Assert.That(b.WindowContinues, Is.False);
        }
        Assert.That(m.TryConsumeClosure(id, out _), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        var exported = ExportCapturedGameplay(r, AnalyticsExportFormat.Csv);
        var reactions = CsvExportRows(exported, "reaction_statistics.csv");
        Assert.That(reactions.Length, Is.EqualTo(r.ReactionStatistics.Records.Count()));
        int seat = EffectParticipantIndex(c, owner);
        var row = reactions.Single(x => x.Split(',')[1] == seat.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.That(int.Parse(row.Split(',')[8], System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(declineSecond ? 1 : 2));
        Assert.That(CsvExportRows(exported, "reaction_observations.csv").Length, Is.EqualTo(r.ReactionObservations.Count));
        var effectRows = CsvExportRows(exported, "effect_attributions.csv");
        Assert.That(effectRows.Length, Is.EqualTo(r.EffectAttributions.Count));
        Assert.That(effectRows.Any(x => x.Contains(first.CardId)), Is.True);
        Assert.That(CsvExportRows(exported, "effect_statistics.csv").Length, Is.EqualTo(r.EffectStatistics.Records.Count()));
    }
}
