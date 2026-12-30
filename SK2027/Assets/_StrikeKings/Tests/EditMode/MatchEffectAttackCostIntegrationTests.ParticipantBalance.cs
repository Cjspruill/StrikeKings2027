using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(0)]
    [TestCase(1)]
    public void ParticipantBalance_ActualOverkillUsesCommittedDamageAndContact(int openingSeat)
    {
        int seed = Enumerable.Range(0, 1000).First(x => new Random(x).Next(0, 2) == openingSeat);
        using var c = MatchController.Create(CreateSettings("Abraxas", "Bones", MatchMode.LocalPlayerVsPlayer, seed));
        using var recorder = new AnalyticsRecorder(
            new AnalyticsSettings(collectionEnabled: true, localPersistenceEnabled: true),
            "balance-test", "rules-test");
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var defender = c.Match.GetOpponent(attacker.PlayerId);
        int before = defender.Durability.CurrentDurability;
        var selection = PrepareDamageSequence(c, attacker, 1000);
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, attack);
        Assert.That(recorder.CaptureClosure, Is.Not.Null);
        Assert.That(recorder.CaptureClosure.FinalizedMatch.IsCompleted, Is.True);
        string root = Path.Combine(Path.GetTempPath(), "StrikeKings-Balance-Actual-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AnalyticsLocalStorage(root, recorder.Settings);
            Assert.That(store.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
            var result = new AnalyticsBalanceAnalyzer(new AnalyticsLocalStorage(root,
                new AnalyticsSettings(localExportEnabled: true))).Analyze();
            Assert.That(result.Status, Is.EqualTo(AnalyticsBalanceAnalysisStatus.Success));
            var cohort = result.Cohorts.Single();
            var a = cohort.ParticipantSummaries[openingSeat].Metrics;
            var d = cohort.ParticipantSummaries[1 - openingSeat].Metrics;
            Assert.That(a.AttacksAttempted, Is.EqualTo(1));
            Assert.That(a.AttacksLanded, Is.EqualTo(1));
            Assert.That(a.ContactRate, Is.EqualTo(1d));
            Assert.That(a.DamageDealt, Is.EqualTo(before));
            Assert.That(d.DamageReceived, Is.EqualTo(before));
            Assert.That(d.TotalFinalDurability, Is.Zero);
            Assert.That(a.Wins, Is.EqualTo(1));
            Assert.That(d.Losses, Is.EqualTo(1));
            Assert.That(cohort.FighterSummaries[openingSeat].Metrics.DamageDealt, Is.EqualTo(before));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
