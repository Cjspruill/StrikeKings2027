using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private MatchController StartEffectAnalyticsMatch(EffectCatalogTestFixture catalog, AnalyticsRecorder recorder)
    {
        var baseline = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        var settings = new MatchSettings(baseline.Mode, baseline.InputScheme, baseline.Difficulty,
            baseline.Seed, baseline.CardDatabase, baseline.PlayerOneFighter, baseline.PlayerTwoFighter,
            baseline.ReactionClaimDurationSeconds, catalog.Catalog);
        var controller = MatchController.Create(settings);
        Assert.That(recorder.TryAttach(controller), Is.True);
        Assert.That(controller.InitializeMatch().Success, Is.True);
        return controller;
    }

    private static void AssertEffectCounters(AnalyticsEffectStatistics stats,
        int applied, int refreshed, int triggered, int consumed, int expired, int removed)
    {
        Assert.That(stats.TimesApplied, Is.EqualTo(applied));
        Assert.That(stats.TimesRefreshed, Is.EqualTo(refreshed));
        Assert.That(stats.TimesTriggered, Is.EqualTo(triggered));
        Assert.That(stats.TimesConsumed, Is.EqualTo(consumed));
        Assert.That(stats.TimesExpired, Is.EqualTo(expired));
        Assert.That(stats.TimesRemoved, Is.EqualTo(removed));
    }

    private static AnalyticsEffectStatistics EffectStatsFor(AnalyticsRecorder recorder,
        MatchController c, PlayerState target, string id) =>
        recorder.EffectStatistics.Records.Single(x =>
            x.PlayerIndex == EffectParticipantIndex(c, target) && x.EffectId == id);

    [Test]
    public void EffectStatistics_FlowCountsAllCommittedUsesAndRetainsSourceCard()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartEffectAnalyticsMatch(catalog, recorder);
        var owner = BeginTurn(c);
        PrepareEnergy(c, owner, 3);
        var sequence = PrepareSequence(c, owner, 2, AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        EnterAttackPhase(c);
        var card = PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        ResolveActualOpenSpecial(c, catalog, owner, card, SpecialType.Flow);
        var applied = EffectStatsFor(recorder, c, owner, "Special:Flow");
        AssertEffectCounters(applied, 1, 0, 0, 0, 0, 0);
        for (int i = 0; i < 10; i++)
            ModifierResolver.EvaluateAttackModifiers(owner.Effects, c.TurnNumber, c.RoundNumber);
        AssertEffectCounters(EffectStatsFor(recorder, c, owner, "Special:Flow"), 1, 0, 0, 0, 0, 0);
        var session = Declare(c, sequence);
        for (int i = 0; i < 3; i++)
            FinishAttempt(c, session, BeginAttempt(c, session, i));
        var s = EffectStatsFor(recorder, c, owner, "Special:Flow");
        AssertEffectCounters(s, 1, 0, 3, 0, 1, 0);
        AssertEffectCounters(applied, 1, 0, 0, 0, 0, 0);
        var origin = recorder.EffectAttributions.Single();
        Assert.That(origin.SourcePlayerIndex, Is.EqualTo(s.PlayerIndex));
        Assert.That(origin.TargetPlayerIndex, Is.EqualTo(s.PlayerIndex));
        Assert.That(origin.SourceCardId, Is.EqualTo(card.CardId));
        AssertEffectCounters(origin.Statistics, 1, 0, 3, 0, 1, 0);
    }

    [TestCase(SpecialType.DigDeep)]
    [TestCase(SpecialType.SecondWind)]
    public void EffectStatistics_ImmediateSpecialDoesNotInventPersistentApplication(SpecialType special)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartEffectAnalyticsMatch(catalog, recorder);
        var owner = BeginTurn(c);
        if (special == SpecialType.SecondWind)
            owner.Durability.ApplyDamage(15);
        var card = PrepareActualSpecialCard(c, owner, special);
        ResolveActualOpenSpecial(c, catalog, owner, card, special);
        var stats = EffectStatsFor(recorder, c, owner, "Special:" + special);
        AssertEffectCounters(stats, 0, 0, 1, 0, 0, 0);
        Assert.That(recorder.EffectAttributions.Single().SourceCardId, Is.EqualTo(card.CardId));
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertEffectCounters(EffectStatsFor(recorder, c, owner, "Special:" + special), 0, 0, 1, 0, 0, 0);
    }

    [Test]
    public void EffectStatistics_RefreshReplacementAndRemovalAreDifferentCounters()
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = CreateMatch();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = BeginTurn(c);
        EnterAttackPhase(c);
        var flow = catalog.GetSpecial(SpecialType.Flow);
        var burnout = catalog.GetSpecial(SpecialType.BurnOut);
        var first = new EffectInstance(10000, owner.PlayerId, owner.PlayerId,
            flow, c.TurnNumber, c.RoundNumber);
        var next = new EffectInstance(10001, owner.PlayerId, owner.PlayerId,
            flow, c.TurnNumber, c.RoundNumber);
        var replacement = new EffectInstance(10002, owner.PlayerId, owner.PlayerId,
            burnout, c.TurnNumber, c.RoundNumber);
        Assert.That(owner.Effects.TryApplyEffect(first), Is.EqualTo(EffectSlotChangeOutcome.Applied));
        Assert.That(owner.Effects.TryApplyEffect(first), Is.EqualTo(EffectSlotChangeOutcome.Rejected));
        Assert.That(owner.Effects.TryApplyEffect(next), Is.EqualTo(EffectSlotChangeOutcome.Refreshed));
        Assert.That(owner.Effects.TryRemoveEffect(first), Is.False);
        Assert.That(owner.Effects.TryApplyEffect(replacement), Is.EqualTo(EffectSlotChangeOutcome.Replaced));
        Assert.That(owner.Effects.TryRemoveEffect(replacement), Is.True);
        Assert.That(owner.Effects.TryRemoveEffect(replacement), Is.False);
        AssertEffectCounters(EffectStatsFor(recorder, c, owner, "Special:Flow"), 1, 1, 0, 0, 0, 1);
        AssertEffectCounters(EffectStatsFor(recorder, c, owner, "Special:BurnOut"), 1, 0, 0, 0, 0, 1);
        Assert.That(recorder.EffectAttributions.All(x => !x.HasSourceCard), Is.True);
    }

    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Confused)]
    [TestCase(FinisherType.Dazed)]
    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    [TestCase(FinisherType.Rocked)]
    [TestCase(FinisherType.Winded)]
    [TestCase(FinisherType.Stunned)]
    public void EffectStatistics_FinisherCreditsTargetAndPreservesAttackerProvenance(FinisherType finisher)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartEffectAnalyticsMatch(catalog, recorder);
        var attacker = BeginTurn(c);
        var defender = GetFinisherDefender(c);
        PrepareEnergy(c, defender, 3);
        var sequence = PrepareFinisherSequence(c, attacker, finisher);
        EnterAttackPhase(c);
        var execution = BeginFinalFinisherAttempt(c, sequence, out var session);
        var attack = ResolveDamageAttack(c, session, execution);
        Assert.That(attack.IsFinisherQualified, Is.True);
        Assert.That(recorder.EffectStatistics.Count, Is.Zero);
        FinalizeDamageAttack(c, session, attack);
        var s = EffectStatsFor(recorder, c, defender, "Finisher:" + finisher);
        bool immediate = finisher == FinisherType.Dazed || finisher == FinisherType.Winded;
        AssertEffectCounters(s, immediate ? 0 : 1, 0, immediate ? 1 : 0, 0, 0, 0);
        Assert.That(recorder.EffectStatistics.Count, Is.EqualTo(1));
        var origin = recorder.EffectAttributions.Single();
        Assert.That(origin.SourcePlayerIndex, Is.EqualTo(EffectParticipantIndex(c, attacker)));
        Assert.That(origin.TargetPlayerIndex, Is.EqualTo(EffectParticipantIndex(c, defender)));
        Assert.That(origin.SourceCardId, Is.EqualTo(attack.Context.Card.CardId));
        c.FinalizeAttackAttempt(session, attack);
        foreach (var entry in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)recorder).OnGameplayEvent(entry);
        AssertEffectCounters(EffectStatsFor(recorder, c, defender, "Finisher:" + finisher),
            immediate ? 0 : 1, 0, immediate ? 1 : 0, 0, 0, 0);
    }

    [TestCase(SpecialType.Block)]
    [TestCase(SpecialType.PerfectBlock)]
    [TestCase(SpecialType.Evade)]
    public void EffectStatistics_DefenseConsumptionAndExpirationBothCount(SpecialType special)
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = CreateMatch();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var defender = GetFinisherDefender(c);
        var sequence = PrepareDamageSequence(c, attacker, 12);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        var execution = BeginAttempt(c, session, 0);
        ActivateDefense(c, session, execution, catalog, special);
        var attack = ResolveDamageAttack(c, session, execution);
        FinalizeDamageAttack(c, session, attack);
        AssertEffectCounters(EffectStatsFor(recorder, c, defender, "Special:" + special),
            1, 0, 1, 1, 1, 0);
    }

    [Test]
    public void EffectStatistics_AdrenalineRushCountsRecoveryAndLaterConsumptionSeparately()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        using var c = StartEffectAnalyticsMatch(catalog, recorder);
        var owner = BeginTurn(c);
        owner.Durability.ApplyDamage(15);
        var sequence = PrepareDamageSequence(c, owner, 1);
        EnterAttackPhase(c);
        PlayActualOpenSpecial(c, catalog, owner, SpecialType.AdrenalineRush);
        AssertEffectCounters(EffectStatsFor(recorder, c, owner, "Special:AdrenalineRush"),
            1, 0, 1, 0, 0, 0);
        var session = Declare(c, sequence);
        FinishAttempt(c, session, BeginAttempt(c, session, 0));
        AssertEffectCounters(EffectStatsFor(recorder, c, owner, "Special:AdrenalineRush"),
            1, 0, 2, 1, 1, 0);
        AssertEffectCounters(recorder.EffectAttributions.Single().Statistics,
            1, 0, 2, 1, 1, 0);
    }

    [Test]
    public void EffectStatistics_BiteDownRepeatedTriggersAndDuplicateReplay()
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = CreateMatch();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var defender = GetFinisherDefender(c);
        var sequence = PrepareDamageSequence(c, attacker, 1, 1000, 1000);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        ArmBiteDown(c, defender, catalog);
        for (int i = 0; i < 3; i++)
        {
            var execution = BeginAttempt(c, session, i);
            var attack = ResolveDamageAttack(c, session, execution);
            FinalizeDamageAttack(c, session, attack);
        }
        AssertEffectCounters(EffectStatsFor(recorder, c, defender, "Special:BiteDown"), 1, 0, 2, 0, 1, 0);

        // The accumulator also rejects exact duplicate deliveries directly.
        var acc = new AnalyticsEffectAccumulator();
        var entries = c.CreateGameplayHistorySnapshot().Events;
        foreach (var entry in entries)
        {
            acc.Accumulate(entry);
            acc.Accumulate(entry);
        }
        foreach (var entry in entries)
            acc.Accumulate(entry);
        AssertEffectCounters(acc.CreateSnapshot().Records.Single(), 1, 0, 2, 0, 1, 0);
    }
}
