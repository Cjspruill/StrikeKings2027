using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static AnalyticsCardStatistics CardStatsFor(AnalyticsRecorder recorder,
        MatchController controller, PlayerState owner, string cardId)
    {
        int seat = ReferenceEquals(owner, controller.PlayerOne) ? 0 : 1;
        return recorder.CardStatistics.Records.Single(x => x.PlayerIndex == seat && x.CardId == cardId);
    }

    [TestCase(AttackDefenseReaction.None, 12)]
    [TestCase(AttackDefenseReaction.Block, 7)]
    [TestCase(AttackDefenseReaction.PerfectBlock, 2)]
    [TestCase(AttackDefenseReaction.Evade, 0)]
    [TestCase(AttackDefenseReaction.SideStep, 0)]
    public void CardStatistics_ActualOutcomeAndLifecycle(AttackDefenseReaction defense, int damage)
    {
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var selection = PrepareDamageSequence(c, attacker, 12);
        var id = c.ZoneManager.GetCard(selection.Selections[0].CardInstanceId).CardId;
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        var execution = BeginAttempt(c, session, 0);
        var before = CardStatsFor(r, c, attacker, id);
        Assert.That(before.TimesPlayed, Is.EqualTo(1));
        Assert.That(before.AttacksAttempted, Is.Zero);
        var attack = ResolveDamageAttack(c, session, execution, defense);
        FinalizeDamageAttack(c, session, attack);
        var s = CardStatsFor(r, c, attacker, id);
        Assert.That(s.TimesPlayed, Is.EqualTo(1));
        Assert.That(s.TimesResolved, Is.EqualTo(1));
        Assert.That(s.TimesDiscarded, Is.EqualTo(1));
        Assert.That(s.AttacksAttempted, Is.EqualTo(1));
        Assert.That(s.AttacksLanded, Is.EqualTo(damage > 0 ? 1 : 0));
        Assert.That(s.AttacksMissed, Is.EqualTo(damage > 0 ? 0 : 1));
        Assert.That(s.DamageDealt, Is.EqualTo(damage));
        Assert.That(s.AttackHitRate, Is.EqualTo(damage > 0 ? 1d : 0d));
        Assert.That(s.AverageDamagePerAttempt, Is.EqualTo((double)damage));
        Assert.That(s.AverageDamagePerHit, Is.EqualTo((double)damage));
        Assert.That(s.DamagePerEnergy, Is.Zero);
        Assert.That(before.AttacksAttempted, Is.Zero);
        c.FinalizeAttackAttempt(session, attack);
        foreach (var entry in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)r).OnGameplayEvent(entry);
        Assert.That(CardStatsFor(r, c, attacker, id).TimesResolved, Is.EqualTo(1));
        Assert.That(CardStatsFor(r, c, attacker, id).DamageDealt, Is.EqualTo(damage));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void CardStatistics_CanceledCardsPlayedAndDiscardedButNeverResolved(int resolved)
    {
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var selection = PrepareDamageSequence(c, attacker, 12, 12);
        var ids = selection.Selections.Select(x => c.ZoneManager.GetCard(x.CardInstanceId).CardId).ToArray();
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        if (resolved == 1)
        {
            var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
            FinalizeDamageAttack(c, session, attack);
        }
        Assert.That(c.InterruptAttackSequence(session, resolved).Success, Is.True);
        for (int i = 0; i < ids.Length; i++)
        {
            var s = CardStatsFor(r, c, attacker, ids[i]);
            Assert.That(s.TimesPlayed, Is.EqualTo(1));
            Assert.That(s.TimesDiscarded, Is.EqualTo(1));
            Assert.That(s.TimesResolved, Is.EqualTo(i < resolved ? 1 : 0));
            Assert.That(s.AttacksAttempted, Is.EqualTo(i < resolved ? 1 : 0));
            Assert.That(s.DamageDealt, Is.EqualTo(i < resolved ? 12 : 0));
        }
    }

    [Test]
    public void CardStatistics_ActualPaidCostOnceForEachAttackAndNoEnergyCardAttribution()
    {
        var c = CreateMatch("Bones", "Bones");
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var energy = attacker.GetCardsInZone(CardZone.DrawPile)
            .Where(x => x.CardType == CardType.Energy).Take(2).ToArray();
        foreach (var card in energy)
        {
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
            Assert.That(c.ResolveEnergyPlacement(attacker.PlayerId, card.InstanceId).Success, Is.True);
        }
        var selection = PrepareSequence(c, attacker, 1, AttackTier.Tier1, AttackTier.Tier2);
        var ids = selection.Selections.Select(x => c.ZoneManager.GetCard(x.CardInstanceId).CardId).ToArray();
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        var first = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, first);
        var second = ResolveDamageAttack(c, session, BeginAttempt(c, session, 1), AttackDefenseReaction.Evade);
        FinalizeDamageAttack(c, session, second);
        var a = CardStatsFor(r, c, attacker, ids[0]);
        var b = CardStatsFor(r, c, attacker, ids[1]);
        Assert.That(a.EnergySpent, Is.EqualTo(1));
        Assert.That(b.EnergySpent, Is.EqualTo(1));
        Assert.That(a.DamagePerEnergy, Is.EqualTo((double)first.DurabilityLost));
        Assert.That(b.DamagePerEnergy, Is.Zero);
        Assert.That(r.CardStatistics.Records.Sum(x => x.EnergySpent), Is.EqualTo(2));
        foreach (var card in energy)
            Assert.That(CardStatsFor(r, c, attacker, card.CardId).EnergySpent, Is.Zero);
    }

    [TestCase(3)]
    [TestCase(5)]
    [TestCase(12)]
    public void CardStatistics_BiteDownUsesActualLossEvenForZeroDamageContact(int before)
    {
        using var catalog = new EffectCatalogTestFixture();
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var attacker = BeginTurn(c);
        var defender = c.Match.GetOpponent(attacker.PlayerId);
        Assert.That(defender.ResourceResolver.TryApplyDamage(
            defender.Durability.CurrentDurability - before).Success, Is.True);
        var selection = PrepareDamageSequence(c, attacker, 1000);
        var id = c.ZoneManager.GetCard(selection.Selections[0].CardInstanceId).CardId;
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        ArmBiteDown(c, defender, catalog);
        var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, attack);
        var s = CardStatsFor(r, c, attacker, id);
        Assert.That(s.AttacksLanded, Is.EqualTo(1));
        Assert.That(s.AttacksAttempted, Is.EqualTo(1));
        Assert.That(s.DamageDealt, Is.EqualTo(Math.Max(0, before - 5)));
    }

    [Test]
    public void CardStatistics_SameDefinitionRemainsSeparateForBothSeats()
    {
        var c = CreateMatch("Bones", "Bones");
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var first = BeginTurn(c);
        var second = c.Match.GetOpponent(first.PlayerId);
        var firstCard = first.GetCardsInZone(CardZone.DrawPile)
            .First(x => x.CardType == CardType.Energy &&
                second.GetCardsInZone(CardZone.DrawPile).Any(y => y.CardId == x.CardId));
        string id = firstCard.CardId;
        Assert.That(c.ZoneManager.TryTransferCard(firstCard.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(c.ResolveEnergyPlacement(first.PlayerId, firstCard.InstanceId).Success, Is.True);
        FinishTurn(c);
        Assert.That(BeginTurn(c), Is.SameAs(second));
        var secondCard = second.GetCardsInZone(CardZone.DrawPile).FirstOrDefault(x => x.CardId == id);
        if (secondCard == null)
            secondCard = second.GetCardsInZone(CardZone.Hand).First(x => x.CardId == id);
        else
            Assert.That(c.ZoneManager.TryTransferCard(secondCard.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(c.ResolveEnergyPlacement(second.PlayerId, secondCard.InstanceId).Success, Is.True);
        Assert.That(r.CardStatistics.Records.Count(x => x.CardId == id), Is.EqualTo(2));
        Assert.That(CardStatsFor(r, c, first, id).TimesPlayed, Is.EqualTo(1));
        Assert.That(CardStatsFor(r, c, second, id).TimesPlayed, Is.EqualTo(1));
    }

    [Test]
    public void CardStatistics_DuplicateHistoryDoesNotAccumulateAgain()
    {
        var c = CreateMatch();
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = BeginTurn(c);
        var selection = PrepareDamageSequence(c, owner, 12);
        EnterAttackPhase(c);
        var session = Declare(c, selection);
        var attack = ResolveDamageAttack(c, session, BeginAttempt(c, session, 0));
        FinalizeDamageAttack(c, session, attack);
        var entries = c.CreateGameplayHistorySnapshot().Events;
        var acc = new AnalyticsCardAccumulator();
        foreach (var entry in entries)
        {
            acc.Accumulate(entry);
            acc.Accumulate(entry);
        }
        var snapshot = acc.CreateSnapshot();
        foreach (var entry in entries)
            acc.Accumulate(entry);
        Assert.That(acc.CreateSnapshot().Records.Sum(x => x.AttacksAttempted), Is.EqualTo(1));
        Assert.That(acc.CreateSnapshot().Records.Sum(x => x.DamageDealt), Is.EqualTo(attack.DurabilityLost));
        Assert.That(acc.CreateSnapshot().Records.Sum(x => x.TimesResolved), Is.EqualTo(1));
        Assert.That(snapshot.Records.Sum(x => x.TimesResolved), Is.EqualTo(1));
    }
}
