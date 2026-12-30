using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchResourceGameplayEventTests : MatchFoundationIntegrationFixture
{
    private static int IndexOf(MatchController c, PlayerState owner) =>
        ReferenceEquals(c.PlayerOne, owner) ? 0 : 1;

    private static GameplayEvent[] ResourceEvents(MatchController c) =>
        c.CreateGameplayHistorySnapshot().Events
            .Where(e => e.Payload is ResourceGameplayEventPayload).ToArray();

    private static void AssertDelta(
        MatchController c, GameplayEvent entry, GameplayEventType type,
        PlayerState owner, int before, int after)
    {
        Assert.That(entry.EventType, Is.EqualTo(type));
        Assert.That(entry.SourcePlayerIndex, Is.EqualTo(IndexOf(c, owner)));
        Assert.That(entry.TargetPlayerIndex, Is.Null);
        Assert.That(entry.TurnNumber, Is.EqualTo(c.TurnNumber));
        Assert.That(entry.RoundNumber, Is.EqualTo(c.RoundNumber));
        Assert.That(entry.Payload, Is.TypeOf<ResourceGameplayEventPayload>());
        var payload = (ResourceGameplayEventPayload)entry.Payload;
        Assert.That(payload.PreviousValue, Is.EqualTo(before));
        Assert.That(payload.CurrentValue, Is.EqualTo(after));
    }

    private static CardInstance[] MoveEnergyFromDeck(
        MatchController c, PlayerState owner, int count, CardZone destination)
    {
        var cards = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType == CardType.Energy).Take(count).ToArray();
        Assert.That(cards.Length, Is.EqualTo(count));
        foreach (var card in cards)
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, destination), Is.True);
        return cards;
    }

    [TestCase(0)]
    [TestCase(1)]
    public void ResourceHistory_PlacementAndAggregatedSpendUseActualValues(int openingIndex)
    {
        int seed = Enumerable.Range(0, 1000)
            .First(s => new Random(s).Next(0, 2) == openingIndex);
        var c = StartMatch(seed: seed);
        var owner = c.ActivePlayer;
        Assert.That(IndexOf(c, owner), Is.EqualTo(openingIndex));
        Assert.That(ResourceEvents(c), Is.Empty);
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        var energy = MoveEnergyFromDeck(c, owner, 2, CardZone.Hand);
        Assert.That(ResourceEvents(c), Is.Empty);

        Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, energy[0].InstanceId).Success, Is.True);
        Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, energy[1].InstanceId).Success, Is.True);
        Assert.That(c.ResolveEnergyPlacement(owner.PlayerId, energy[1].InstanceId).Success, Is.False);

        Assert.That(owner.ResourceResolver.TrySpendEnergy(2).Success, Is.True);
        Assert.That(owner.ResourceResolver.TrySpendEnergy(1).Success, Is.False);
        var events = ResourceEvents(c);
        Assert.That(events.Length, Is.EqualTo(3));
        AssertDelta(c, events[0], GameplayEventType.EnergyGained, owner, 0, 1);
        AssertDelta(c, events[1], GameplayEventType.EnergyGained, owner, 1, 2);
        AssertDelta(c, events[2], GameplayEventType.EnergySpent, owner, 2, 0);

        var history = c.CreateGameplayHistorySnapshot();
        foreach (var e in events.Take(2))
        {
            var previous = history.Events.Single(a => a.SequenceNumber == e.SequenceNumber - 1);
            Assert.That(previous.EventType, Is.EqualTo(GameplayEventType.CardPlayed));
        }

        var discards = history.Events.Where(e => e.EventType == GameplayEventType.CardDiscarded).ToArray();
        Assert.That(discards.Length, Is.EqualTo(2));
        Assert.That(discards.All(e => e.SequenceNumber < events[2].SequenceNumber), Is.True);
        Assert.That(history.Events.Select(e => e.SequenceNumber),
            Is.EqualTo(Enumerable.Range(1, history.Count).Select(i => (long)i)));
    }

    [Test]
    public void ResourceHistory_DamageAndCappedRecoveryBelongToChangedParticipant()
    {
        var c = StartMatch();
        var owner = c.Match.GetOpponent(c.ActivePlayer.PlayerId);
        int initial = owner.Durability.CurrentDurability;
        Assert.That(owner.ResourceResolver.TryApplyDamage(7).Success, Is.True);
        Assert.That(owner.ResourceResolver.TryRestoreDurability(1000).Success, Is.True);

        var events = ResourceEvents(c);
        Assert.That(events.Length, Is.EqualTo(2));
        AssertDelta(c, events[0], GameplayEventType.DurabilityLost, owner, initial, initial - 7);
        AssertDelta(c, events[1], GameplayEventType.DurabilityGained, owner,
            initial - 7, owner.Durability.MaxDurability);
    }

    [Test]
    public void ResourceHistory_RejectedTransactionsAndCommittedNoOpsAreSilent()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        Assert.That(owner.ResourceResolver.TrySpendEnergy(1).Success, Is.False);
        Assert.That(owner.ResourceResolver.TryApplyDamage(-1).Success, Is.False);
        Assert.That(owner.ResourceResolver.TryRestoreDurability(-1).Success, Is.False);
        Assert.That(owner.ResourceResolver.TrySpendEnergy(0).Success, Is.True);
        Assert.That(owner.ResourceResolver.TryApplyDamage(0).Success, Is.True);
        Assert.That(owner.ResourceResolver.TryRestoreDurability(10).Success, Is.True);
        Assert.That(ResourceEvents(c), Is.Empty);
        Assert.That(c.GameplayEventCount, Is.EqualTo(4));
    }

    [TestCase(3)]
    [TestCase(5)]
    [TestCase(7)]
    public void ResourceHistory_BiteDownReportsOnlyNetCommittedDurability(int before)
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        // Fixture preparation bypasses authoritative transactions deliberately.
        owner.Durability.ApplyDamage(owner.Durability.CurrentDurability - before);
        Assert.That(ResourceEvents(c), Is.Empty);

        var result = owner.ResourceResolver.TryApplyDamage(100, authorizedBiteDown: true);
        Assert.That(result.Success, Is.True);
        Assert.That(result.DefeatPrevented, Is.True);
        Assert.That(owner.Durability.CurrentDurability, Is.EqualTo(5));

        var events = ResourceEvents(c);
        if (before == 5)
            Assert.That(events, Is.Empty);
        else
        {
            Assert.That(events.Length, Is.EqualTo(1));
            AssertDelta(c, events[0],
                before < 5 ? GameplayEventType.DurabilityGained : GameplayEventType.DurabilityLost,
                owner, before, 5);
        }
    }

    [TestCase(AttackContactType.Miss, false)]
    [TestCase(AttackContactType.ForcedMiss, false)]
    [TestCase(AttackContactType.Contact, true)]
    public void ResourceHistory_NeteruPreservationReportsOnlyActuallyPaidCost(
        AttackContactType contact, bool paid)
    {
        var c = StartMatch(fighterOne: "Neteru", fighterTwo: "Neteru");
        var owner = c.ActivePlayer;
        Assert.That(owner.ResourceResolver.PreservesEnergyOnOrdinaryAttackMiss, Is.True);
        MoveEnergyFromDeck(c, owner, 2, CardZone.Energy);
        Assert.That(ResourceEvents(c), Is.Empty);

        var transaction = owner.ResourceResolver.TryResolveAttackCost(1, contact);
        Assert.That(transaction.Success, Is.True);
        var events = ResourceEvents(c);
        Assert.That(events.Length, Is.EqualTo(paid ? 1 : 0));
        if (paid)
            AssertDelta(c, events[0], GameplayEventType.EnergySpent, owner, 2, 1);
    }

    [Test]
    public void ResourceHistory_EffectCostsAndRecoveryPublishOnlyAfterCommittedEffect()
    {
        var c = StartMatch();
        var owner = c.Match.GetOpponent(c.ActivePlayer.PlayerId);
        MoveEnergyFromDeck(c, owner, 1, CardZone.Energy);
        int initial = owner.Durability.CurrentDurability;
        owner.Durability.ApplyDamage(3);

        Assert.That(owner.ResourceResolver.TryResolveEffectEnergyDiscard(2, () => false).Success, Is.False);
        Assert.That(owner.ResourceResolver.TryResolveEffectRecovery(10, () => false).Success, Is.False);
        Assert.That(ResourceEvents(c), Is.Empty);

        Assert.That(owner.ResourceResolver.TryResolveEffectEnergyDiscard(2, () => true).Success, Is.True);
        Assert.That(owner.ResourceResolver.TryResolveEffectRecovery(10, () => true).Success, Is.True);
        var events = ResourceEvents(c);
        Assert.That(events.Length, Is.EqualTo(2));
        AssertDelta(c, events[0], GameplayEventType.EnergySpent, owner, 1, 0);
        AssertDelta(c, events[1], GameplayEventType.DurabilityGained, owner,
            initial - 3, initial);
        Assert.That(owner.ResourceResolver.TryResolveEffectEnergyDiscard(2, () => true).Success, Is.True);
        Assert.That(ResourceEvents(c).Length, Is.EqualTo(2));
    }

    [Test]
    public void ResourceHistory_PreActivationTransactionsAreSilent()
    {
        var c = CreateMatch();
        var owner = c.PlayerOne;
        Assert.That(owner.ResourceResolver.TryApplyDamage(1).Success, Is.True);
        Assert.That(owner.ResourceResolver.TryRestoreDurability(1).Success, Is.True);
        Assert.That(c.GameplayEventCount, Is.Zero);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.GameplayEventCount, Is.EqualTo(4));
        Assert.That(ResourceEvents(c), Is.Empty);
    }

    [Test]
    public void ResourceHistory_TerminatedMatchCannotAppendResourceEvents()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        Assert.That(c.AbortMatch().Success, Is.True);
        int count = c.GameplayEventCount;
        // Low-level resource resolver can still be used independently of
        // match commands; analytics must never reopen a terminated history.
        owner.ResourceResolver.TryApplyDamage(1);
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
        Assert.That(ResourceEvents(c), Is.Empty);
    }

    [Test]
    public void ResourceHistory_SnapshotsRemainImmutableAfterResourceChanges()
    {
        var c = StartMatch();
        var before = c.CreateGameplayHistorySnapshot();
        Assert.That(c.ActivePlayer.ResourceResolver.TryApplyDamage(2).Success, Is.True);
        Assert.That(before.Count, Is.EqualTo(4));
        Assert.That(before.Events.Any(e => e.Payload is ResourceGameplayEventPayload), Is.False);
        Assert.That(c.GameplayEventCount, Is.EqualTo(5));
    }
}
