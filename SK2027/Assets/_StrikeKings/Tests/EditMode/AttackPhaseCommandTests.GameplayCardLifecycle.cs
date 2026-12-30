using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    private GameplayEventType[] LifecycleForCard(int cardId)
    {
        return controller.CreateGameplayHistorySnapshot().Events
            .Where(e => e.Payload is CardGameplayEventPayload payload &&
                payload.CardInstanceId == cardId)
            .Select(e => e.EventType).ToArray();
    }

    [Test]
    public void CardLifecycle_OrdinaryAttackPublishesCommitDiscardAndResolutionOnce()
    {
        var session = CreateCommittedCommandSequence();
        int card = session.Chain.Sequence.Selections[0].CardInstanceId;
        Assert.That(LifecycleForCard(card), Is.EqualTo(new[] { GameplayEventType.CardPlayed }));

        int energy = playerOne.GetCardsInZone(CardZone.Energy).Single().InstanceId;
        var attack = ResolveCommandAttempt(session, 0);
        Assert.That(LifecycleForCard(energy), Is.EqualTo(new[] { GameplayEventType.CardDiscarded }));
        Assert.That(LifecycleForCard(card), Is.EqualTo(new[] { GameplayEventType.CardPlayed }));
        Assert.That(controller.FinalizeAttackAttempt(session, attack).Success, Is.True);
        Assert.That(LifecycleForCard(card), Is.EqualTo(new[]
        {
            GameplayEventType.CardPlayed,
            GameplayEventType.CardDiscarded,
            GameplayEventType.CardResolved
        }));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));

        int count = controller.GameplayEventCount;
        controller.FinalizeAttackAttempt(session, attack);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(count));
    }

    [Test]
    public void CardLifecycle_InterruptedAttackDiscardsButDoesNotResolveQueuedCards()
    {
        var session = CreateCommittedCommandSequence(attackCount: 2);
        var cards = session.Chain.Sequence.Selections.Select(s => s.CardInstanceId).ToArray();
        foreach (int card in cards)
            Assert.That(LifecycleForCard(card), Is.EqualTo(new[] { GameplayEventType.CardPlayed }));

        Assert.That(controller.InterruptAttackSequence(session, 0).Success, Is.True);
        foreach (int card in cards)
        {
            Assert.That(LifecycleForCard(card), Is.EqualTo(new[]
            {
                GameplayEventType.CardPlayed,
                GameplayEventType.CardDiscarded
            }));
        }
    }

    [Test]
    public void CardLifecycle_NowOrNeverResolvesOnlyAfterExecutedFinalization()
    {
        try
        {
            var card = PrepareNowOrNeverPlay(playerTwo, 2);
            var result = controller.PlayNowOrNever(playerTwo.PlayerId, card.InstanceId);
            Assert.That(result.Success, Is.True);
            Assert.That(result.WasExecuted, Is.True);
            Assert.That(result.WasFinalized, Is.True);
            Assert.That(LifecycleForCard(card.InstanceId), Is.EqualTo(new[]
            {
                GameplayEventType.CardPlayed,
                GameplayEventType.CardDiscarded,
                GameplayEventType.CardResolved
            }));
            var entries = controller.CreateGameplayHistorySnapshot().Events
                .Where(e => e.Payload is CardGameplayEventPayload payload &&
                    payload.CardInstanceId == card.InstanceId);
            Assert.That(entries.All(e => e.SourcePlayerIndex == 1), Is.True);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }
}
