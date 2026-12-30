using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Analytics;
using StrikeKings.Core;

public class AnalyticsCardStatisticsIntegrationTests : MatchFoundationIntegrationFixture
{
    private static AnalyticsRecorder Enabled() =>
        new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: true));

    [TestCase(MatchMode.LocalPlayerVsPlayer)]
    [TestCase(MatchMode.PlayerVsAI)]
    public void CardStatistics_EmptyAtCommittedStartWithoutHiddenHandCensus(MatchMode mode)
    {
        var c = CreateMatch("Abraxas", "Bones", mode);
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(r.HasInitializedCardStatistics, Is.False);
        Assert.That(r.CardStatistics, Is.Null);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(r.HasInitializedCardStatistics, Is.True);
        Assert.That(r.CardStatistics.Count, Is.Zero);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void CardStatistics_CopiesAggregateBySeatAndDefinition(int opener)
    {
        int seed = Enumerable.Range(0, 1000).First(x => new Random(x).Next(0, 2) == opener);
        var c = CreateMatch("Bones", "Bones", seed: seed);
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var before = r.CardStatistics;
        var owner = c.ActivePlayer;
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        var cards = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(x => x.CardType == CardType.Energy)
            .GroupBy(x => x.CardId).First(g => g.Count() >= 2).Take(2).ToArray();
        foreach (var card in cards)
        {
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.Hand), Is.True);
            Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, card.InstanceId).Success, Is.True);
        }
        Assert.That(owner.ResourceResolver.TrySpendEnergy(2).Success, Is.True);
        var record = r.CardStatistics.Records.Single(x =>
            x.PlayerIndex == opener && x.CardId == cards[0].CardId);
        Assert.That(record.TimesPlayed, Is.EqualTo(2));
        Assert.That(record.TimesDiscarded, Is.EqualTo(2));
        Assert.That(record.EnergySpent, Is.Zero); // Energy cards pay other actions.
        Assert.That(record.AttacksAttempted, Is.Zero);
        Assert.That(r.CardStatistics.Records.Any(x => x.PlayerIndex != opener), Is.False);
        Assert.That(before.Count, Is.Zero);
        Assert.That(r.CardStatistics.Records.Sum(x => x.TimesDrawn),
            Is.EqualTo(r.PlayerOneStatistics.CardsDrawn + r.PlayerTwoStatistics.CardsDrawn));
        Assert.That(r.CardStatistics.Records.Sum(x => x.TimesDiscarded),
            Is.EqualTo(r.PlayerOneStatistics.CardsDiscarded + r.PlayerTwoStatistics.CardsDiscarded));
    }

    [Test]
    public void CardStatistics_RetrievalAndRawTransfersNeverInventDraws()
    {
        var c = CreateMatch();
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var owner = c.Match.GetOpponent(c.ActivePlayer.PlayerId);
        var card = owner.GetCardsInZone(CardZone.Hand).First();
        Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.Hand,
            CardZone.DiscardPile), Is.True);
        Assert.That(owner.Cards.DiscardRetrieval.TryRetrieveCard(card.InstanceId,
            DrawPolicy.Unrestricted, out _), Is.True);
        Assert.That(r.CardStatistics.Count, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CardStatistics_FreezeOnAbortOrDetachment(bool abort)
    {
        var c = CreateMatch();
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        if (abort)
        {
            Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
            Assert.That(c.AbortMatch().Success, Is.True);
        }
        else
        {
            Assert.That(r.TryDetach(), Is.True);
            Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        }
        var before = r.CardStatistics;
        long accepted = r.AcceptedEventCount;
        foreach (var e in c.CreateGameplayHistorySnapshot().Events)
            ((IGameplayEventObserver)r).OnGameplayEvent(e);
        Assert.That(r.CardStatistics.Count, Is.EqualTo(before.Count));
        Assert.That(r.CardStatistics.Records.Sum(x => x.TimesDrawn),
            Is.EqualTo(before.Records.Sum(x => x.TimesDrawn)));
        Assert.That(r.AcceptedEventCount, Is.EqualTo(accepted));
        Assert.That(before.Count > 0, Is.EqualTo(abort));
    }

    [Test]
    public void CardStatistics_DisabledCollectionNeverInitializes()
    {
        var c = CreateMatch();
        using var r = new AnalyticsRecorder(new AnalyticsSettings(collectionEnabled: false,
            localPersistenceEnabled: true, localExportEnabled: true));
        Assert.That(r.TryAttach(c), Is.False);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(r.CardStatistics, Is.Null);
        Assert.That(r.AcceptedEventCount, Is.Zero);
    }

    [Test]
    public void CardStatistics_ActualNowOrNeverCostNotCountedAsOrdinaryAttack()
    {
        var c = CreateMatch("Bones", "Bones");
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        var player = c.ActivePlayer;
        int seat = ReferenceEquals(player, c.PlayerOne) ? 0 : 1;
        Assert.That(c.ResolveBeginDraw(player.PlayerId).Success, Is.True);
        var energy = player.GetCardsInZone(CardZone.DrawPile)
            .Where(x => x.CardType == CardType.Energy).Take(2).ToArray();
        foreach (var item in energy)
        {
            Assert.That(c.ZoneManager.TryTransferCard(item.InstanceId,
                CardZone.DrawPile, CardZone.Hand), Is.True);
            Assert.That(c.ResolveEnergyPlacement(player.PlayerId, item.InstanceId).Success, Is.True);
        }

        var card = player.GetCardsInZone(CardZone.DrawPile).First(x => x.CardType == CardType.NowOrNever);
        Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(c.CompleteEnergyPhase(player.PlayerId).Success, Is.True);
        Assert.That(c.PlayNowOrNever(player.PlayerId, card.InstanceId).Success, Is.True);
        var s = r.CardStatistics.Records.Single(x => x.PlayerIndex == seat && x.CardId == card.CardId);
        Assert.That(s.TimesPlayed, Is.EqualTo(1));
        Assert.That(s.TimesResolved, Is.EqualTo(1));
        Assert.That(s.TimesDiscarded, Is.EqualTo(1));
        Assert.That(s.EnergySpent, Is.EqualTo(2));
        Assert.That(s.AttacksAttempted, Is.Zero);
        Assert.That(s.DamageDealt, Is.Zero);
        Assert.That(s.AttackHitRate, Is.Zero);
        Assert.That(s.DamagePerEnergy, Is.Zero);
    }

    [Test]
    public void CardStatistics_IdenticalSeedDoesNotChangeDrawOrRandomStreams()
    {
        var c = CreateMatch(seed: 404);
        var control = CreateMatch(seed: 404);
        using var r = Enabled();
        Assert.That(r.TryAttach(c), Is.True);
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
