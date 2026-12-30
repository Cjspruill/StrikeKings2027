using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static AnalyticsParticipantStatistics StatsFor(AnalyticsRecorder recorder,
        MatchController controller, PlayerState owner) =>
        ReferenceEquals(owner, controller.PlayerOne) ?
            recorder.PlayerOneStatistics : recorder.PlayerTwoStatistics;

    [TestCase(AttackDefenseReaction.None, 12)]
    [TestCase(AttackDefenseReaction.Block, 7)]
    [TestCase(AttackDefenseReaction.PerfectBlock, 2)]
    [TestCase(AttackDefenseReaction.Evade, 0)]
    [TestCase(AttackDefenseReaction.SideStep, 0)]
    public void ParticipantStatistics_ContactAndActualDamageUseAuthoritativeOutcome(
        AttackDefenseReaction defense, int damage)
    {
        var c = CreateMatch();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var defender = c.Match.GetOpponent(attacker.PlayerId);
        var selection = PrepareDamageSequence(c, attacker, 12);
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        var execution = BeginAttempt(c, session, 0);
        Assert.That(StatsFor(recorder, c, attacker).AttacksAttempted, Is.Zero);
        int before = defender.Durability.CurrentDurability;
        var attack = ResolveDamageAttack(c, session, execution, defense);
        FinalizeDamageAttack(c, session, attack);
        var a = StatsFor(recorder, c, attacker);
        var d = StatsFor(recorder, c, defender);
        Assert.That(a.AttacksAttempted, Is.EqualTo(1));
        Assert.That(a.AttacksLanded, Is.EqualTo(damage > 0 ? 1 : 0));
        Assert.That(a.AttacksMissed, Is.EqualTo(damage > 0 ? 0 : 1));
        Assert.That(a.AttackHitRate, Is.EqualTo(damage > 0 ? 1d : 0d));
        Assert.That(a.DamageDealt, Is.EqualTo(damage));
        Assert.That(a.DamageReceived, Is.Zero);
        Assert.That(d.DamageReceived, Is.EqualTo(damage));
        Assert.That(d.DamageDealt, Is.Zero);
        Assert.That(d.AttacksAttempted, Is.Zero);
        Assert.That(d.FinalDurability, Is.EqualTo(before - damage));
        long count = recorder.AcceptedEventCount;
        c.FinalizeAttackAttempt(session, attack);
        foreach (var entry in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)recorder).OnGameplayEvent(entry);
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(count));
        Assert.That(StatsFor(recorder, c, attacker).DamageDealt, Is.EqualTo(damage));
        Assert.That(StatsFor(recorder, c, attacker).AttacksAttempted, Is.EqualTo(1));
    }

    [TestCase(3)]
    [TestCase(5)]
    [TestCase(12)]
    public void ParticipantStatistics_BiteDownCountsNetLossNotSubmittedDamage(int before)
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = CreateMatch();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var defender = c.Match.GetOpponent(attacker.PlayerId);
        Assert.That(defender.ResourceResolver.TryApplyDamage(
            defender.Durability.CurrentDurability - before).Success, Is.True);
        var selection = PrepareDamageSequence(c, attacker, 1000);
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        ArmBiteDown(c, defender, catalog);
        var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, attack);
        Assert.That(attack.DefeatPrevented, Is.True);
        var a = StatsFor(recorder, c, attacker);
        var d = StatsFor(recorder, c, defender);
        Assert.That(a.AttacksLanded, Is.EqualTo(1));
        Assert.That(a.DamageDealt, Is.EqualTo(Math.Max(0, before - 5)));
        Assert.That(d.DamageReceived, Is.EqualTo(a.DamageDealt));
        Assert.That(d.FinalDurability, Is.EqualTo(5));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ParticipantStatistics_CanceledRemainderExcludedFromHitRate(int resolvedCount)
    {
        var c = CreateMatch();
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var selection = PrepareDamageSequence(c, attacker, 12, 12);
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        if (resolvedCount == 1)
        {
            var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
            FinalizeDamageAttack(c, session, attack);
        }
        Assert.That(c.InterruptAttackSequence(session, resolvedCount).Success, Is.True);
        var s = StatsFor(recorder, c, attacker);
        Assert.That(s.AttacksAttempted, Is.EqualTo(resolvedCount));
        Assert.That(s.AttacksLanded, Is.EqualTo(resolvedCount));
        Assert.That(s.AttacksMissed, Is.Zero);
        Assert.That(s.AttackHitRate, Is.EqualTo((double)resolvedCount));
        Assert.That(c.CreateGameplayHistorySnapshot().Events.Count(e =>
            e.EventType == GameplayEventType.AttackCanceled), Is.EqualTo(2 - resolvedCount));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ParticipantStatistics_OverkillFreezesActualFinalDamageAndResources(int openingSeat)
    {
        int seed = Enumerable.Range(0, 1000).First(x => new Random(x).Next(0, 2) == openingSeat);
        var c = CreateMatch(seed: seed);
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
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
        Assert.That(recorder.HasTerminalEvent, Is.True);
        var a = StatsFor(recorder, c, attacker);
        var d = StatsFor(recorder, c, defender);
        Assert.That(a.PlayerIndex, Is.EqualTo(openingSeat));
        Assert.That(a.AttacksAttempted, Is.EqualTo(1));
        Assert.That(a.DamageDealt, Is.EqualTo(before));
        Assert.That(d.DamageReceived, Is.EqualTo(before));
        Assert.That(d.FinalDurability, Is.Zero);
        Assert.That(d.FinalEnergy, Is.EqualTo(defender.Energy.AvailableEnergy));
        Assert.That(a.FinalEnergy, Is.EqualTo(attacker.Energy.AvailableEnergy));
        Assert.That(a.FinalDurability, Is.EqualTo(attacker.Durability.CurrentDurability));
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(c.GameplayEventCount));
    }

    [Test]
    public void ParticipantStatistics_PaidAttackCostsCountOnceAndMixedHitRateIsFractional()
    {
        var c = CreateMatch("Bones", "Bones");
        using var recorder = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var energy = attacker.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType == CardType.Energy).Take(2).ToArray();
        Assert.That(energy.Length, Is.EqualTo(2));
        foreach (var card in energy)
        {
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.Hand), Is.True);
            Assert.That(c.ResolveEnergyPlacement(attacker.PlayerId, card.InstanceId).Success, Is.True);
        }
        var sequence = PrepareSequence(c, attacker, 1, AttackTier.Tier1, AttackTier.Tier2);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        var first = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, first);
        var second = ResolveDamageAttack(c, session, BeginAttempt(c, session, 1),
            AttackDefenseReaction.Evade);
        FinalizeDamageAttack(c, session, second);
        var result = StatsFor(recorder, c, attacker);
        Assert.That(result.AttacksAttempted, Is.EqualTo(2));
        Assert.That(result.AttacksLanded, Is.EqualTo(1));
        Assert.That(result.AttacksMissed, Is.EqualTo(1));
        Assert.That(result.AttackHitRate, Is.EqualTo(0.5d));
        Assert.That(result.EnergyGained, Is.EqualTo(2));
        Assert.That(result.EnergySpent, Is.EqualTo(2));
        Assert.That(result.FinalEnergy, Is.Zero);
        Assert.That(result.DamageDealt, Is.EqualTo(first.DurabilityLost));
    }

    [Test]
    public void ParticipantStatistics_AccumulatorDeduplicatesAttackIdentityAcrossRepeatedEvidence()
    {
        var c = CreateMatch();
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var defender = c.Match.GetOpponent(attacker.PlayerId);
        int before = defender.Durability.CurrentDurability;
        var accumulator = new AnalyticsParticipantAccumulator(
            c.PlayerOne.Durability.CurrentDurability, 0,
            c.PlayerTwo.Durability.CurrentDurability, 0);
        var sequence = PrepareDamageSequence(c, attacker, 12);
        EnterAttackPhase(c);
        var session = Declare(c, sequence);
        var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, attack);
        var entries = c.CreateGameplayHistorySnapshot().Events.Where(e =>
            e.EventType == GameplayEventType.AttackLanded ||
            e.EventType == GameplayEventType.DamageApplied).ToArray();
        Assert.That(entries.Length, Is.EqualTo(2));
        foreach (var entry in entries)
        {
            accumulator.Accumulate(entry);
            accumulator.Accumulate(entry);
        }
        int seat = ReferenceEquals(attacker, c.PlayerOne) ? 0 : 1;
        var a = accumulator.CreateSnapshot(seat);
        var d = accumulator.CreateSnapshot(1 - seat);
        Assert.That(a.AttacksAttempted, Is.EqualTo(1));
        Assert.That(a.DamageDealt, Is.EqualTo(before - defender.Durability.CurrentDurability));
        Assert.That(d.DamageReceived, Is.EqualTo(a.DamageDealt));
    }
}
