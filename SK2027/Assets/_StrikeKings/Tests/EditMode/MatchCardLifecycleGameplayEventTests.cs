using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchCardLifecycleGameplayEventTests : MatchFoundationIntegrationFixture
{
    private static int OwnerIndex(MatchController c, PlayerState p) =>
        ReferenceEquals(c.PlayerOne, p) ? 0 : 1;

    private static GameplayEvent[] CardEvents(MatchController c, GameplayEventType type) =>
        c.CreateGameplayHistorySnapshot().Events.Where(e => e.EventType == type).ToArray();

    private static void AssertCard(
        MatchController c, GameplayEvent entry, GameplayEventType type, CardInstance card)
    {
        Assert.That(entry.EventType, Is.EqualTo(type));
        Assert.That(entry.TurnNumber, Is.EqualTo(c.TurnNumber));
        Assert.That(entry.RoundNumber, Is.EqualTo(c.RoundNumber));
        Assert.That(entry.SourcePlayerIndex,
            Is.EqualTo(OwnerIndex(c, c.Match.GetPlayer(card.OwnerId))));
        Assert.That(entry.TargetPlayerIndex, Is.Null);
        Assert.That(entry.Payload, Is.TypeOf<CardGameplayEventPayload>());
        var payload = (CardGameplayEventPayload)entry.Payload;
        Assert.That(payload.CardId, Is.EqualTo(card.CardId));
        Assert.That(payload.CardInstanceId, Is.EqualTo((long)card.InstanceId));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void CardLifecycle_InitialHandsSilentAndTurnDrawPublishesInDeckOrder(int openingIndex)
    {
        int seed = Enumerable.Range(0, 1000)
            .First(s => new Random(s).Next(0, 2) == openingIndex);
        var c = StartMatch(seed: seed);
        var owner = c.ActivePlayer;
        Assert.That(c.GameplayEventCount, Is.EqualTo(4));
        Assert.That(CardEvents(c, GameplayEventType.CardDrawn), Is.Empty);

        int expectedCount = owner.Fighter.AbilityType == FighterAbilityType.AdditionalTurnDraw ? 3 : 2;
        var expected = owner.Cards.Deck.GetOrderedCards().Take(expectedCount).ToArray();
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);

        var events = CardEvents(c, GameplayEventType.CardDrawn);
        Assert.That(events.Length, Is.EqualTo(expected.Length));
        for (int i = 0; i < expected.Length; i++)
            AssertCard(c, events[i], GameplayEventType.CardDrawn, expected[i]);

        var history = c.CreateGameplayHistorySnapshot();
        Assert.That(history.Events.Last().EventType, Is.EqualTo(GameplayEventType.PhaseChanged));
        Assert.That(events.Last().SequenceNumber, Is.LessThan(history.Events.Last().SequenceNumber));
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.False);
        Assert.That(c.GameplayEventCount, Is.EqualTo(history.Count));
    }

    [Test]
    public void CardLifecycle_RawTransfersAreSilentButEnergyPlacementIsPlayedOnce()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        var energy = owner.GetCardsInZone(CardZone.DrawPile)
            .First(card => card.CardType == CardType.Energy);

        int before = c.GameplayEventCount;
        Assert.That(c.ZoneManager.TryTransferCard(energy.InstanceId,
            CardZone.DrawPile, CardZone.Hand), Is.True);
        Assert.That(c.GameplayEventCount, Is.EqualTo(before));

        Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, energy.InstanceId).Success, Is.True);
        var played = CardEvents(c, GameplayEventType.CardPlayed);
        Assert.That(played.Length, Is.EqualTo(1));
        AssertCard(c, played[0], GameplayEventType.CardPlayed, energy);
        var gain = CardEvents(c, GameplayEventType.EnergyGained).Single();
        Assert.That(gain.SequenceNumber, Is.EqualTo(played[0].SequenceNumber + 1));
        Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, energy.InstanceId).Success, Is.False);
        Assert.That(c.GameplayEventCount, Is.EqualTo(before + 2));
    }

    [Test]
    public void CardLifecycle_CleanupExchangeAndMandatoryDiscardHaveCommittedOrdering()
    {
        var c = StartMatch(fighterOne: "Bones", fighterTwo: "Bones");
        var owner = c.ActivePlayer;
        int id = owner.PlayerId;
        Assert.That(c.ResolveBeginDraw(id).Success, Is.True);
        Assert.That(c.CompleteEnergyPhase(id).Success, Is.True);
        Assert.That(c.CompleteAttackPhase(id).Success, Is.True);

        var selected = c.GetEligibleCleanupExchangeCards(id).First();
        var drawn = owner.Cards.Deck.GetOrderedCards().First();
        int before = c.GameplayEventCount;
        Assert.That(c.ResolveCleanupExchange(id, selected.InstanceId).Success, Is.True);
        var snapshot = c.CreateGameplayHistorySnapshot();
        Assert.That(snapshot.Count, Is.EqualTo(before + 2));
        AssertCard(c, snapshot.Events[before], GameplayEventType.CardDiscarded, selected);
        AssertCard(c, snapshot.Events[before + 1], GameplayEventType.CardDrawn, drawn);

        int required = c.GetRequiredCleanupDiscardCount(id).Value;
        Assert.That(required, Is.GreaterThan(0));
        var discard = owner.GetCardsInZone(CardZone.Hand).Take(required).ToArray();
        Assert.That(c.ResolveMandatoryCleanup(id, discard.Select(a => a.InstanceId).ToArray()).Success,
            Is.True);
        var after = c.CreateGameplayHistorySnapshot();
        for (int i = 0; i < discard.Length; i++)
            AssertCard(c, after.Events[snapshot.Count + i], GameplayEventType.CardDiscarded, discard[i]);
        Assert.That(after.Count, Is.EqualTo(snapshot.Count + discard.Length + 1));
        Assert.That(after.Events.Last().EventType, Is.EqualTo(GameplayEventType.PhaseChanged));
    }

    [Test]
    public void CardLifecycle_RetrievalUsesOwnerAndRejectsDuplicate()
    {
        var c = StartMatch();
        var owner = c.Match.GetOpponent(c.ActivePlayer.PlayerId);
        var card = owner.GetCardsInZone(CardZone.Hand).First();
        Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.Hand, CardZone.DiscardPile),
            Is.True);
        int before = c.GameplayEventCount;

        Assert.That(owner.Cards.DiscardRetrieval.TryRetrieveCard(
            card.InstanceId, DrawPolicy.Unrestricted, out var retrieved), Is.True);
        Assert.That(retrieved, Is.SameAs(card));
        var history = c.CreateGameplayHistorySnapshot();
        Assert.That(history.Count, Is.EqualTo(before + 1));
        AssertCard(c, history.Events.Last(), GameplayEventType.CardRetrieved, card);
        Assert.That(owner.Cards.DiscardRetrieval.TryRetrieveCard(
            card.InstanceId, DrawPolicy.Unrestricted, out _), Is.False);
        Assert.That(c.GameplayEventCount, Is.EqualTo(history.Count));
    }

    [Test]
    public void CardLifecycle_EffectRetrievalBatchIsAtomicAndReportsEachCardOnce()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        var energy = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType == CardType.Energy).Take(2).ToArray();
        foreach (var card in energy)
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.DiscardPile), Is.True);
        int count = c.GameplayEventCount;

        owner.CardOperations.TryResolveFlightRetrieval(() => false);
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
        Assert.That(energy.All(card => c.ZoneManager.GetZone(card.InstanceId) == CardZone.DiscardPile), Is.True);
        owner.CardOperations.TryResolveFlightRetrieval(() => true);
        var retrieved = CardEvents(c, GameplayEventType.CardRetrieved);
        Assert.That(retrieved.Length, Is.EqualTo(2));
        AssertCard(c, retrieved[0], GameplayEventType.CardRetrieved, energy[0]);
        AssertCard(c, retrieved[1], GameplayEventType.CardRetrieved, energy[1]);
        Assert.That(c.GameplayEventCount, Is.EqualTo(count + 2));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void CardLifecycle_RefreshPublishesActualCostsBeforeFurtherDraw(bool useEnergy)
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        foreach (var card in owner.GetCardsInZone(CardZone.DrawPile).ToArray())
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);
        if (useEnergy)
        {
            var energy = owner.GetCardsInZone(CardZone.DiscardPile).First(a => a.CardType == CardType.Energy);
            Assert.That(c.ZoneManager.TryTransferCard(energy.InstanceId, CardZone.DiscardPile, CardZone.Energy), Is.True);
        }

        int recycled = owner.DiscardCount + (useEnergy ? 1 : 0);
        Assert.That(c.GameplayEventCount, Is.EqualTo(4));
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        var history = c.CreateGameplayHistorySnapshot();
        var refresh = CardEvents(c, GameplayEventType.DeckRefreshed).Single();
        var cost = CardEvents(c, useEnergy
            ? GameplayEventType.EnergySpent : GameplayEventType.DurabilityLost).Single();
        Assert.That(cost.SequenceNumber, Is.EqualTo(5L));
        Assert.That(refresh.SequenceNumber, Is.EqualTo(cost.SequenceNumber + 1));
        Assert.That(refresh.SourcePlayerIndex, Is.EqualTo(OwnerIndex(c, owner)));
        Assert.That(refresh.TurnNumber, Is.EqualTo(1));
        Assert.That(refresh.RoundNumber, Is.EqualTo(1));
        var payload = (DeckRefreshGameplayEventPayload)refresh.Payload;
        Assert.That(payload.CardsRecycled, Is.EqualTo(recycled));
        Assert.That(payload.EnergySpent, Is.EqualTo(useEnergy ? 1 : 0));
        Assert.That(payload.DurabilityLost, Is.EqualTo(useEnergy ? 0 : 5));
        Assert.That(CardEvents(c, GameplayEventType.CardDrawn).First().SequenceNumber,
            Is.GreaterThan(refresh.SequenceNumber));
        Assert.That(CardEvents(c, GameplayEventType.CardDiscarded), Is.Empty);
        Assert.That(history.Events.Last().EventType, Is.EqualTo(GameplayEventType.PhaseChanged));
    }

    [Test]
    public void CardLifecycle_PenaltyOnlyEmptyRefreshDoesNotInventRecycledCards()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        foreach (var card in owner.GetCardsInZone(CardZone.DrawPile).ToArray())
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        int before = owner.Durability.CurrentDurability;
        var result = owner.Cards.DeckRefresh.TryRefresh(1);
        Assert.That(result.WasRefreshed, Is.True);
        Assert.That(result.RecycledCardCount, Is.Zero);
        Assert.That(owner.Durability.CurrentDurability, Is.EqualTo(before - 5));
        Assert.That(CardEvents(c, GameplayEventType.DeckRefreshed), Is.Empty);
        var loss = CardEvents(c, GameplayEventType.DurabilityLost).Single();
        var payload = (ResourceGameplayEventPayload)loss.Payload;
        Assert.That(payload.PreviousValue, Is.EqualTo(before));
        Assert.That(payload.CurrentValue, Is.EqualTo(before - 5));
        Assert.That(c.GameplayEventCount, Is.EqualTo(5));
    }

    [Test]
    public void CardLifecycle_LethalDeckRefreshDoesNotPublishRefreshOrDraw()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        foreach (var card in owner.GetCardsInZone(CardZone.DrawPile).ToArray())
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);
        owner.Durability.ApplyDamage(owner.Durability.CurrentDurability - 5);

        var result = c.ResolveBeginDraw(owner.PlayerId);
        Assert.That(result.IsMatchCompleted, Is.True);
        Assert.That(c.VictoryReason, Is.EqualTo(VictoryReason.DeckExhaustion));
        Assert.That(CardEvents(c, GameplayEventType.DeckRefreshed), Is.Empty);
        Assert.That(CardEvents(c, GameplayEventType.CardDrawn), Is.Empty);
        var loss = CardEvents(c, GameplayEventType.DurabilityLost).Single();
        var payload = (ResourceGameplayEventPayload)loss.Payload;
        Assert.That(payload.PreviousValue, Is.EqualTo(5));
        Assert.That(payload.CurrentValue, Is.Zero);
        var history = c.CreateGameplayHistorySnapshot().Events;
        var terminalPhase = history.Last(e => e.EventType == GameplayEventType.PhaseChanged);
        Assert.That(loss.SequenceNumber, Is.LessThan(terminalPhase.SequenceNumber));
        Assert.That(history.Last().EventType, Is.EqualTo(GameplayEventType.MatchCompleted));
        Assert.That(terminalPhase.SequenceNumber, Is.LessThan(history.Last().SequenceNumber));
    }

    [Test]
    public void CardLifecycle_RejectedAtomicBatchDoesNotPublishAnyRecords()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        var card = owner.GetCardsInZone(CardZone.Hand).First();
        var requests = new[]
        {
            new CardTransferRequest(card.InstanceId, CardZone.Hand, CardZone.DiscardPile),
            new CardTransferRequest(card.InstanceId, CardZone.Hand, CardZone.DiscardPile)
        };
        Assert.That(c.ZoneManager.TryTransferCards(requests, GameplayEventType.CardDiscarded), Is.False);
        Assert.That(c.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(c.GameplayEventCount, Is.EqualTo(4));
    }
}
