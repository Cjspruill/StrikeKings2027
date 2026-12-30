using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsEffectStatisticsIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsRecorder Enabled() =>
        new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));

    [TestCase(MatchMode.LocalPlayerVsPlayer)]
    [TestCase(MatchMode.PlayerVsAI)]
    public void EffectStatistics_InitializeOnlyAtCommittedMatchStart(MatchMode mode)
    {
        var c = CreateMatch("Abraxas", "Bones", mode);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(recorder.HasInitializedEffectStatistics, Is.False);
        Assert.That(recorder.EffectStatistics, Is.Null);
        Assert.That(recorder.EffectAttributions, Is.Null);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(recorder.HasInitializedEffectStatistics, Is.True);
        Assert.That(recorder.EffectStatistics.Count, Is.Zero);
        Assert.That(recorder.EffectAttributions.Count, Is.Zero);
    }

    [Test]
    public void EffectStatistics_CollectionDisabledRegardlessOfExportOrPersistence()
    {
        var c = CreateMatch();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: false,
            localPersistenceEnabled: true, localExportEnabled: true));
        Assert.That(recorder.TryAttach(c), Is.False);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(recorder.HasInitializedEffectStatistics, Is.False);
        Assert.That(recorder.EffectStatistics, Is.Null);
        Assert.That(recorder.EffectAttributions, Is.Null);
    }

    [Test]
    public void EffectStatistics_InitializationAbortDoesNotInventEffects()
    {
        var c = CreateMatch();
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.Match.TryBeginInitialization(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(recorder.HasTerminalEvent, Is.True);
        Assert.That(recorder.EffectStatistics, Is.Null);
        Assert.That(recorder.EffectAttributions, Is.Null);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void EffectStatistics_TargetAttributionAndInstanceIdsRemainSeparateAcrossSeats(int sourceSeat)
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = CreateMatch();
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var source = sourceSeat == 0 ? c.PlayerOne : c.PlayerTwo;
        var target = c.Match.GetOpponent(source.PlayerId);
        var definition = catalog.GetSpecial(SpecialType.Flow);
        // Legacy fixtures can independently allocate the same numeric ID
        // on each owner. No cross-seat conflation or invented card source.
        var first = new EffectInstance(10000, source.PlayerId, source.PlayerId,
            definition, c.TurnNumber, c.RoundNumber);
        var second = new EffectInstance(10000, target.PlayerId, target.PlayerId,
            definition, c.TurnNumber, c.RoundNumber);
        Assert.That(source.Effects.TryApplyEffect(first), Is.EqualTo(EffectSlotChangeOutcome.Applied));
        Assert.That(target.Effects.TryApplyEffect(second), Is.EqualTo(EffectSlotChangeOutcome.Applied));
        var collection = recorder.EffectStatistics;
        Assert.That(collection.Count, Is.EqualTo(2));
        Assert.That(collection.Records.Select(x => x.PlayerIndex), Is.EqualTo(new[] { 0, 1 }));
        Assert.That(collection.Records.All(x => x.TimesApplied == 1), Is.True);
        Assert.That(recorder.EffectAttributions.All(x => x.SourcePlayerIndex == x.TargetPlayerIndex), Is.True);
        Assert.That(recorder.EffectAttributions.All(x => !x.HasSourceCard), Is.True);
        Assert.That(target.Effects.TryRemoveEffect(second), Is.True);
        Assert.That(recorder.EffectStatistics.Records.Single(x =>
            x.PlayerIndex == 1 - sourceSeat).TimesRemoved, Is.EqualTo(1));
        Assert.That(recorder.EffectStatistics.Records.Single(x =>
            x.PlayerIndex == sourceSeat).TimesRemoved, Is.Zero);
        Assert.That(collection.Records.All(x => x.TimesRemoved == 0), Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void EffectStatistics_AbortExpiresButDetachFreezesObservedPrefix(bool abort)
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = CreateMatch();
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = c.ActivePlayer;
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        Assert.That(c.CompleteEnergyPhase(owner.PlayerId).Success, Is.True);
        var instance = new EffectInstance(10000, owner.PlayerId, owner.PlayerId,
            catalog.GetSpecial(SpecialType.Flow), c.TurnNumber, c.RoundNumber);
        Assert.That(owner.Effects.TryApplyEffect(instance), Is.EqualTo(EffectSlotChangeOutcome.Applied));
        var before = recorder.EffectStatistics.Records.Single();
        var attribution = recorder.EffectAttributions.Single();
        if (!abort)
            Assert.That(recorder.TryDetach(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(recorder.EffectStatistics.Records.Single().TimesExpired,
            Is.EqualTo(abort ? 1 : 0));
        Assert.That(before.TimesExpired, Is.Zero);
        Assert.That(attribution.Statistics.TimesExpired, Is.Zero);
        Assert.That(recorder.HasTerminalEvent, Is.EqualTo(abort));
        long accepted = recorder.AcceptedEventCount;
        c.AbortMatch();
        foreach (var entry in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)recorder).OnGameplayEvent(entry);
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(accepted));
        Assert.That(recorder.EffectStatistics.Records.Single().TimesExpired,
            Is.EqualTo(abort ? 1 : 0));
    }

    [Test]
    public void EffectStatistics_DoesNotAdvanceGameplayRandomStreams()
    {
        var c = CreateMatch(seed: 404);
        var control = CreateMatch(seed: 404);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(control.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(control.ResolveBeginDraw(control.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(GetHandIds(c.ActivePlayer), Is.EqualTo(GetHandIds(control.ActivePlayer)));
        Assert.That(GetOrderedDeckIds(c.ActivePlayer), Is.EqualTo(GetOrderedDeckIds(control.ActivePlayer)));
        Assert.That(c.GameplayEventCount, Is.EqualTo(control.GameplayEventCount));
        for (int i = 0; i < 8; i++)
        {
            Assert.That(c.Randomness.NextGameplay(1, 7), Is.EqualTo(control.Randomness.NextGameplay(1, 7)));
            Assert.That(c.Randomness.NextPlanning(1, 7), Is.EqualTo(control.Randomness.NextPlanning(1, 7)));
            Assert.That(c.Randomness.NextNonGameplay(1, 7), Is.EqualTo(control.Randomness.NextNonGameplay(1, 7)));
        }
    }
}
