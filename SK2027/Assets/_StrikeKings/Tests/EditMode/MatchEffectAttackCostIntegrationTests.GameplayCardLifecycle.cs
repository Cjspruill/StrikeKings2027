using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void CardLifecycle_ActualSpecialPublishesSuccessfulResolutionOnce()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartFinisherCatalogMatch(catalog);
        BeginTurn(controller);
        var owner = controller.ActivePlayer;
        EnterAttackPhase(controller);
        int before = controller.GameplayEventCount;

        PlayActualOpenSpecial(controller, catalog, owner, SpecialType.Flow);

        var events = controller.CreateGameplayHistorySnapshot().Events.Skip(before)
            .Where(e => e.Payload is CardGameplayEventPayload).ToArray();
        var played = events.Single(e => e.EventType == GameplayEventType.CardPlayed);
        var payload = (CardGameplayEventPayload)played.Payload;
        var lifecycle = events.Where(e =>
            ((CardGameplayEventPayload)e.Payload).CardInstanceId == payload.CardInstanceId).ToArray();
        Assert.That(lifecycle.Select(e => e.EventType), Is.EqualTo(new[]
        {
            GameplayEventType.CardPlayed,
            GameplayEventType.CardDiscarded,
            GameplayEventType.CardResolved
        }));
        Assert.That(lifecycle.All(e => e.SourcePlayerIndex ==
            (ReferenceEquals(owner, controller.PlayerOne) ? 0 : 1)), Is.True);
    }
    [Test]
    public void CardLifecycle_CyrusCommandReportsRetrievalAndAbilityAndRejectsReplay()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog, "Cyrus", "Cyrus");
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var energy = owner.GetCardsInZone(CardZone.DrawPile)
            .Where(card => card.CardType == CardType.Energy).Take(2).ToArray();
        foreach (var card in energy)
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.DiscardPile), Is.True);

        int before = controller.GameplayEventCount;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var command = processor.GetLegalActions(owner.PlayerId).Commands.Single(c =>
            c.Type == GameCommandType.RetrieveDiscardedEnergy &&
            c.CardInstanceId == energy[0].InstanceId);
        Assert.That(processor.Submit(owner.PlayerId, command, 102d).Success, Is.True);
        var history = controller.CreateGameplayHistorySnapshot();
        Assert.That(history.Count, Is.EqualTo(before + 2));
        var published = history.Events.Skip(before).ToArray();
        Assert.That(published.Select(e => e.EventType), Is.EquivalentTo(new[]
        {
            GameplayEventType.CardRetrieved,
            GameplayEventType.FighterAbilityTriggered
        }));
        var entry = published.Single(e => e.EventType == GameplayEventType.CardRetrieved);
        var ability = published.Single(e => e.EventType == GameplayEventType.FighterAbilityTriggered);
        Assert.That(ability.Payload, Is.TypeOf<FighterAbilityGameplayEventPayload>());
        Assert.That(ability.SourcePlayerIndex, Is.EqualTo(
            ReferenceEquals(owner, controller.PlayerOne) ? 0 : 1));
        Assert.That(((CardGameplayEventPayload)entry.Payload).CardInstanceId,
            Is.EqualTo((long)energy[0].InstanceId));
        Assert.That(entry.SourcePlayerIndex, Is.EqualTo(
            ReferenceEquals(owner, controller.PlayerOne) ? 0 : 1));
        Assert.That(processor.Submit(owner.PlayerId, command, 103d).Success, Is.False);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(history.Count));
    }
}
