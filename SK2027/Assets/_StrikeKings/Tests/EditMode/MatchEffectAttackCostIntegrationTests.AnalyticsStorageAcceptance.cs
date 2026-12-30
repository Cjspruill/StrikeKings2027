using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static AnalyticsCaptureClosure PersistAndDiscoverAcceptanceCapture(AnalyticsRecorder recorder)
    {
        string root = Path.Combine(Path.GetTempPath(), "StrikeKings-Gameplay-Storage-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new AnalyticsLocalStorage(root, recorder.Settings);
            Assert.That(store.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.Saved));
            var discovery = new AnalyticsRecordDiscovery(new AnalyticsLocalStorage(root, new AnalyticsSettings()));
            var report = discovery.Discover();
            Assert.That(report.IsComplete, Is.True);
            Assert.That(report.Issues, Is.Empty);
            Assert.That(report.Records.Count, Is.EqualTo(1));
            var restored = report.Records.Single();
            Assert.That(restored.MatchId, Is.EqualTo(recorder.CaptureClosure.MatchId));
            Assert.That(discovery.Load(restored.MatchId, out var direct), Is.EqualTo(AnalyticsLoadResult.Loaded));
            Assert.That(AnalyticsStorageCodec.TrySerialize(recorder.Settings, direct.Capture, out var directJson), Is.True);
            Assert.That(AnalyticsStorageCodec.TrySerialize(recorder.Settings, restored.Capture, out var discoveredJson), Is.True);
            Assert.That(AnalyticsStorageCodec.TrySerialize(recorder.Settings, recorder.CaptureClosure, out var originalJson), Is.True);
            Assert.That(discoveredJson, Is.EqualTo(originalJson));
            Assert.That(directJson, Is.EqualTo(originalJson));
            Assert.That(store.SaveRecorderCapture(recorder), Is.EqualTo(AnalyticsSaveResult.AlreadyStored));
            return restored.Capture;
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Test]
    public void StorageAcceptance_ActualDamageAndPlayedCardSurviveDiskDiscovery()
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
        var stored = PersistAndDiscoverAcceptanceCapture(r);
        Assert.That(stored.CardStatistics.Records.Sum(x => x.DamageDealt), Is.GreaterThan(0));
        Assert.That(stored.CardStatistics.Records.Sum(x => x.DamageDealt), Is.EqualTo(r.CardStatistics.Records.Sum(x => x.DamageDealt)));
        Assert.That(stored.EventTally.GetCount(GameplayEventType.DamageApplied),
            Is.EqualTo(r.EventTally.GetCount(GameplayEventType.DamageApplied)));
        Assert.That(stored.PlayerOneStatistics.DamageDealt, Is.EqualTo(r.PlayerOneStatistics.DamageDealt));
        Assert.That(stored.PlayerTwoStatistics.DamageDealt, Is.EqualTo(r.PlayerTwoStatistics.DamageDealt));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void StorageAcceptance_GregReactionAndEffectAttributionSurviveDiskDiscovery(bool declineSecond)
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
        var stored = PersistAndDiscoverAcceptanceCapture(r);
        int seat = EffectParticipantIndex(c, owner);
        var reaction = stored.ReactionStatistics.Records.Single(x => x.PlayerIndex == seat);
        Assert.That(reaction.ReactionsResolved, Is.EqualTo(declineSecond ? 1 : 2));
        var obs = stored.ReactionObservations.Single(x => x.PlayerIndex == seat);
        var original = r.ReactionObservations.Single(x => x.PlayerIndex == seat);
        Assert.That(obs.AverageClaimSeconds, Is.EqualTo(original.AverageClaimSeconds));
        Assert.That(obs.DeclinedAfterClaim, Is.EqualTo(original.DeclinedAfterClaim));
        Assert.That(obs.AdditionalReactionsResolved, Is.EqualTo(original.AdditionalReactionsResolved));
        Assert.That(stored.EffectAttributions.Any(x => x.SourceCardId == first.CardId), Is.True);
        Assert.That(stored.EffectStatistics.Records.Sum(x => x.TimesApplied), Is.EqualTo(r.EffectStatistics.Records.Sum(x => x.TimesApplied)));
    }
}
