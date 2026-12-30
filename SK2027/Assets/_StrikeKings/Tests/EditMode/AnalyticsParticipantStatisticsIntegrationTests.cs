using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsParticipantStatisticsIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsRecorder Enabled() =>
        new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));

    private static AnalyticsParticipantStatistics Stats(AnalyticsRecorder recorder,
        MatchController controller, PlayerState owner) =>
        ReferenceEquals(owner, controller.PlayerOne) ?
            recorder.PlayerOneStatistics : recorder.PlayerTwoStatistics;

    private static void AssertNoAttacks(AnalyticsParticipantStatistics stats)
    {
        Assert.That(stats.AttacksAttempted, Is.Zero);
        Assert.That(stats.AttacksLanded, Is.Zero);
        Assert.That(stats.AttacksMissed, Is.Zero);
        Assert.That(stats.AttackHitRate, Is.Zero);
        Assert.That(stats.DamageDealt, Is.Zero);
        Assert.That(stats.DamageReceived, Is.Zero);
    }

    [TestCase(MatchMode.LocalPlayerVsPlayer)]
    [TestCase(MatchMode.PlayerVsAI)]
    public void ParticipantStatistics_InitializedOnlyAtCommittedStart(MatchMode mode)
    {
        var c = CreateMatch("Abraxas", "Bones", mode);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(recorder.HasInitializedParticipantStatistics, Is.False);
        Assert.That(recorder.PlayerOneStatistics, Is.Null);
        Assert.That(recorder.PlayerTwoStatistics, Is.Null);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(recorder.HasInitializedParticipantStatistics, Is.True);
        var players = new[] { c.PlayerOne, c.PlayerTwo };
        for (int i = 0; i < players.Length; i++)
        {
            var s = Stats(recorder, c, players[i]);
            Assert.That(s.PlayerIndex, Is.EqualTo(i));
            Assert.That(s.FinalDurability, Is.EqualTo(players[i].Durability.CurrentDurability));
            Assert.That(s.FinalEnergy, Is.EqualTo(players[i].Energy.AvailableEnergy));
            AssertNoAttacks(s);
            Assert.That(s.CardsDrawn, Is.Zero);
            Assert.That(s.CardsDiscarded, Is.Zero);
            Assert.That(s.DeckRefreshes, Is.Zero);
            Assert.That(s.EnergyGained, Is.Zero);
            Assert.That(s.EnergySpent, Is.Zero);
        }

        if (mode == MatchMode.PlayerVsAI)
            Assert.That(recorder.Metadata, Is.Null); // Counters need no AI classification.
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ParticipantStatistics_ActualResourceAndCardDeltasBelongToOwner(int opener)
    {
        int seed = Enumerable.Range(0, 1000).First(x => new Random(x).Next(0, 2) == opener);
        var c = CreateMatch(seed: seed);
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = c.ActivePlayer;
        var other = c.Match.GetOpponent(owner.PlayerId);
        var before = Stats(recorder, c, owner);
        Assert.That(before.PlayerIndex, Is.EqualTo(opener));
        int draw = owner.Fighter.AbilityType == FighterAbilityType.AdditionalTurnDraw ? 3 : 2;
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        var cards = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(x => x.CardType == CardType.Energy).Take(2).ToArray();
        Assert.That(cards.Length, Is.EqualTo(2));
        foreach (var card in cards)
        {
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.Hand), Is.True);
            Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, card.InstanceId).Success, Is.True);
        }
        Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, cards[0].InstanceId).Success, Is.False);
        Assert.That(owner.ResourceResolver.TrySpendEnergy(2).Success, Is.True);
        Assert.That(owner.ResourceResolver.TrySpendEnergy(1).Success, Is.False);
        Assert.That(owner.ResourceResolver.TrySpendEnergy(0).Success, Is.True);
        var s = Stats(recorder, c, owner);
        Assert.That(s.CardsDrawn, Is.EqualTo(draw));
        Assert.That(s.CardsDiscarded, Is.EqualTo(2));
        Assert.That(s.EnergyGained, Is.EqualTo(2));
        Assert.That(s.EnergySpent, Is.EqualTo(2));
        Assert.That(s.FinalEnergy, Is.Zero);
        Assert.That(before.CardsDrawn, Is.Zero);
        Assert.That(before.EnergySpent, Is.Zero);
        Assert.That(Stats(recorder, c, other).CardsDrawn, Is.Zero);
        Assert.That(Stats(recorder, c, other).EnergySpent, Is.Zero);
        AssertNoAttacks(s);
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(c.GameplayEventCount));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ParticipantStatistics_NonAttackLossAndRecoveryDoNotInventDamage(int seat)
    {
        var c = CreateMatch();
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var p = seat == 0 ? c.PlayerOne : c.PlayerTwo;
        int before = p.Durability.CurrentDurability;
        Assert.That(p.ResourceResolver.TryApplyDamage(7).Success, Is.True);
        var loss = Stats(recorder, c, p);
        Assert.That(loss.FinalDurability, Is.EqualTo(before - 7));
        Assert.That(p.ResourceResolver.TryRestoreDurability(1000).Success, Is.True);
        Assert.That(Stats(recorder, c, p).FinalDurability, Is.EqualTo(p.Durability.MaxDurability));
        Assert.That(loss.FinalDurability, Is.EqualTo(before - 7));
        AssertNoAttacks(recorder.PlayerOneStatistics);
        AssertNoAttacks(recorder.PlayerTwoStatistics);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ParticipantStatistics_RefreshCountIsNotRecycledCardsOrRepeatedCost(bool useEnergy)
    {
        var c = CreateMatch();
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = c.ActivePlayer;
        int durability = owner.Durability.CurrentDurability;
        foreach (var card in owner.GetCardsInZone(CardZone.DrawPile).ToArray())
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.DiscardPile), Is.True);
        if (useEnergy)
        {
            var card = owner.GetCardsInZone(CardZone.DiscardPile)
                .First(x => x.CardType == CardType.Energy);
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DiscardPile, CardZone.Energy), Is.True);
        }
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        var s = Stats(recorder, c, owner);
        Assert.That(s.DeckRefreshes, Is.EqualTo(1));
        Assert.That(s.EnergySpent, Is.EqualTo(useEnergy ? 1 : 0));
        Assert.That(s.FinalEnergy, Is.Zero);
        Assert.That(s.FinalDurability, Is.EqualTo(durability - (useEnergy ? 0 : 5)));
        Assert.That(s.CardsDrawn, Is.EqualTo(
            owner.Fighter.AbilityType == FighterAbilityType.AdditionalTurnDraw ? 3 : 2));
        Assert.That(s.CardsDiscarded, Is.Zero);
        AssertNoAttacks(s);
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.False);
        Assert.That(Stats(recorder, c, owner).DeckRefreshes, Is.EqualTo(1));
    }

    [TestCase(AttackContactType.Miss, 0)]
    [TestCase(AttackContactType.ForcedMiss, 0)]
    [TestCase(AttackContactType.Contact, 1)]
    public void ParticipantStatistics_NeteruRecordsOnlyActuallyPaidEnergy(AttackContactType contact,
        int paid)
    {
        var c = CreateMatch("Neteru", "Neteru");
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = c.ActivePlayer;
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        var card = owner.GetCardsInZone(CardZone.DrawPile).First(x => x.CardType == CardType.Energy);
        Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, card.InstanceId).Success, Is.True);
        Assert.That(owner.ResourceResolver.TryResolveAttackCost(1, contact).Success, Is.True);
        var s = Stats(recorder, c, owner);
        Assert.That(s.EnergyGained, Is.EqualTo(1));
        Assert.That(s.EnergySpent, Is.EqualTo(paid));
        Assert.That(s.FinalEnergy, Is.EqualTo(1 - paid));
        AssertNoAttacks(s); // A resource payment alone is not an attack outcome.
    }

    [Test]
    public void ParticipantStatistics_RetrievalAndRawTransfersAreNotDrawOrDiscard()
    {
        var c = CreateMatch();
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = c.ActivePlayer;
        var card = owner.GetCardsInZone(CardZone.Hand).First();
        Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
            CardZone.Hand, CardZone.DiscardPile), Is.True);
        Assert.That(owner.Cards.DiscardRetrieval.TryRetrieveCard(
            card.InstanceId, DrawPolicy.Unrestricted, out _), Is.True);
        Assert.That(Stats(recorder, c, owner).CardsDrawn, Is.Zero);
        Assert.That(Stats(recorder, c, owner).CardsDiscarded, Is.Zero);
    }

    [Test]
    public void ParticipantStatistics_CleanupCountsCommittedExchangeAndMandatoryDiscard()
    {
        var c = CreateMatch("Bones", "Bones");
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = c.ActivePlayer;
        int id = owner.PlayerId;
        Assert.That(c.ResolveBeginDraw(id).Success, Is.True);
        Assert.That(c.CompleteEnergyPhase(id).Success, Is.True);
        Assert.That(c.CompleteAttackPhase(id).Success, Is.True);
        var chosen = c.GetEligibleCleanupExchangeCards(id).First();
        Assert.That(c.ResolveCleanupExchange(id, chosen.InstanceId).Success, Is.True);
        int required = c.GetRequiredCleanupDiscardCount(id).Value;
        var cards = owner.GetCardsInZone(CardZone.Hand).Take(required).Select(x => x.InstanceId).ToArray();
        Assert.That(c.ResolveMandatoryCleanup(id, cards).Success, Is.True);
        var s = Stats(recorder, c, owner);
        Assert.That(s.CardsDrawn, Is.EqualTo(4));
        Assert.That(s.CardsDiscarded, Is.EqualTo(required + 1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ParticipantStatistics_FrozenOnDetachOrTerminalAbort(bool terminal)
    {
        var c = CreateMatch();
        using var recorder = Enabled();
        Assert.That(recorder.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = c.ActivePlayer;
        Assert.That(owner.ResourceResolver.TryApplyDamage(2).Success, Is.True);
        int expected = owner.Durability.CurrentDurability;
        if (terminal)
        {
            // The terminal snapshot samples committed final balances, not
            // just the last resource event (this raw test mutation is silent).
            owner.Durability.ApplyDamage(1);
            expected--;
            Assert.That(c.AbortMatch().Success, Is.True);
            Assert.That(recorder.HasTerminalEvent, Is.True);
        }
        else
        {
            Assert.That(recorder.TryDetach(), Is.True);
            Assert.That(owner.ResourceResolver.TryApplyDamage(1).Success, Is.True);
        }
        long count = recorder.AcceptedEventCount;
        foreach (var entry in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)recorder).OnGameplayEvent(entry);
        Assert.That(recorder.AcceptedEventCount, Is.EqualTo(count));
        Assert.That(Stats(recorder, c, owner).FinalDurability, Is.EqualTo(expected));
        AssertNoAttacks(Stats(recorder, c, owner));
    }

    [Test]
    public void ParticipantStatistics_DisabledOrPrestartAbortHasNoInventedStatistics()
    {
        var c = CreateMatch();
        using var disabled = new AnalyticsRecorder(new AnalyticsSettings(
            collectionEnabled: false, localPersistenceEnabled: true, localExportEnabled: true));
        Assert.That(disabled.TryAttach(c), Is.False);
        using var enabled = Enabled();
        Assert.That(enabled.TryAttach(c), Is.True);
        Assert.That(c.Match.TryBeginInitialization(), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        Assert.That(enabled.HasTerminalEvent, Is.True);
        foreach (var recorder in new[] { enabled, disabled })
        {
            Assert.That(recorder.HasInitializedParticipantStatistics, Is.False);
            Assert.That(recorder.PlayerOneStatistics, Is.Null);
            Assert.That(recorder.PlayerTwoStatistics, Is.Null);
        }
    }

    [Test]
    public void ParticipantStatistics_ObserversDoNotChangeGameplayOrShareCounters()
    {
        var c = CreateMatch(seed: 404);
        var control = CreateMatch(seed: 404);
        using var first = Enabled();
        using var second = Enabled();
        Assert.That(first.TryAttach(c), Is.True);
        Assert.That(second.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(control.InitializeMatch().Success, Is.True);
        Assert.That(first.TryDetach(), Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(control.ResolveBeginDraw(control.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(GetHandIds(c.ActivePlayer), Is.EqualTo(GetHandIds(control.ActivePlayer)));
        Assert.That(GetOrderedDeckIds(c.ActivePlayer), Is.EqualTo(GetOrderedDeckIds(control.ActivePlayer)));
        Assert.That(c.GameplayEventCount, Is.EqualTo(control.GameplayEventCount));
        Assert.That(Stats(first, c, c.ActivePlayer).CardsDrawn, Is.Zero);
        Assert.That(Stats(second, c, c.ActivePlayer).CardsDrawn, Is.GreaterThan(0));
        for (int i = 0; i < 8; i++)
        {
            Assert.That(c.Randomness.NextGameplay(1, 7), Is.EqualTo(control.Randomness.NextGameplay(1, 7)));
            Assert.That(c.Randomness.NextPlanning(1, 7), Is.EqualTo(control.Randomness.NextPlanning(1, 7)));
            Assert.That(c.Randomness.NextNonGameplay(1, 7), Is.EqualTo(control.Randomness.NextNonGameplay(1, 7)));
        }
    }
}
