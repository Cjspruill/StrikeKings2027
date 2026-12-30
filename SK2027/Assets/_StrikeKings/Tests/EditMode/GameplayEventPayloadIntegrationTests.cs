using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class GameplayEventPayloadIntegrationTests
{
    private static readonly Guid MatchId =
        new Guid("12345678-1234-1234-1234-123456789012");

    private static GameplayEvent Create(
        GameplayEventType eventType,
        GameplayEventPayload payload = null)
    {
        return new GameplayEvent(
            MatchId,
            1,
            eventType,
            1,
            1,
            payload: payload);
    }

    private static GameplayEventPayload ValidPayload(
        GameplayEventType eventType)
    {
        switch (eventType)
        {
            case GameplayEventType.MatchStarted:
                return new MatchStartedGameplayEventPayload(
                    12345, "PvE", 0, "FighterA", "FighterB");

            case GameplayEventType.MatchCompleted:
                return new MatchCompletedGameplayEventPayload(
                    0, "DurabilityDepleted", 10, 5);

            case GameplayEventType.MatchAborted:
                return new MatchAbortedGameplayEventPayload(
                    "UserCanceled");

            case GameplayEventType.TurnStarted:
            case GameplayEventType.TurnCompleted:
            case GameplayEventType.RoundStarted:
            case GameplayEventType.RoundCompleted:
                return null;

            case GameplayEventType.PhaseChanged:
                return new PhaseChangedGameplayEventPayload(
                    "Draw", "Placement");

            case GameplayEventType.CardDrawn:
            case GameplayEventType.CardPlayed:
            case GameplayEventType.CardDiscarded:
            case GameplayEventType.CardRetrieved:
            case GameplayEventType.CardResolved:
                return new CardGameplayEventPayload(
                    "CardA", 1);

            case GameplayEventType.DeckRefreshed:
                return new DeckRefreshGameplayEventPayload(
                    30, 1, 0);

            case GameplayEventType.EnergyGained:
            case GameplayEventType.DurabilityGained:
                return new ResourceGameplayEventPayload(
                    5, 10);

            case GameplayEventType.EnergySpent:
            case GameplayEventType.DurabilityLost:
                return new ResourceGameplayEventPayload(
                    10, 5);

            case GameplayEventType.AttackSequenceDeclared:
                return new AttackSequenceGameplayEventPayload(
                    1, 3, 0, 0);

            case GameplayEventType.AttackSequenceCompleted:
                return new AttackSequenceGameplayEventPayload(
                    1, 3, 2, 1);

            case GameplayEventType.AttackSequenceInterrupted:
                return new AttackSequenceGameplayEventPayload(
                    1, 3, 1, 2);

            case GameplayEventType.AttackAttempted:
            case GameplayEventType.AttackLanded:
            case GameplayEventType.AttackMissed:
            case GameplayEventType.AttackCanceled:
                return new AttackGameplayEventPayload(
                    1, 0, "CardA", 1, 3, null, 2);

            case GameplayEventType.DamageApplied:
                return new DamageGameplayEventPayload(
                    1, 0, "CardA", 1, 10, 8);

            case GameplayEventType.EffectApplied:
            case GameplayEventType.EffectRefreshed:
            case GameplayEventType.EffectTriggered:
            case GameplayEventType.EffectConsumed:
            case GameplayEventType.EffectExpired:
            case GameplayEventType.EffectRemoved:
                return new EffectGameplayEventPayload(
                    "EffectA", 1);

            case GameplayEventType.ReactionWindowOffered:
            case GameplayEventType.ReactionWindowClaimed:
            case GameplayEventType.ReactionWindowDeclined:
            case GameplayEventType.ReactionWindowTimedOut:
            case GameplayEventType.ReactionWindowCanceled:
                return new ReactionWindowGameplayEventPayload(
                    1, "WindowA");

            case GameplayEventType.ReactionSubmitted:
            case GameplayEventType.ReactionResolved:
                return new ReactionGameplayEventPayload(
                    1, 1, "ReactionA");

            case GameplayEventType.FighterAbilityTriggered:
                return new FighterAbilityGameplayEventPayload(
                    "FighterA", "AbilityA");

            case GameplayEventType.NowOrNeverAttempted:
                return new NowOrNeverGameplayEventPayload(
                    1, 5);

            case GameplayEventType.NowOrNeverSucceeded:
                return new NowOrNeverGameplayEventPayload(
                    1, 5, 4, 4);

            case GameplayEventType.NowOrNeverFailed:
                return new NowOrNeverGameplayEventPayload(
                    1, 5, 4, 5);

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(eventType));
        }
    }

    private static IEnumerable<GameplayEventType> EventTypes()
    {
        foreach (GameplayEventType eventType in
            Enum.GetValues(typeof(GameplayEventType)))
        {
            if (eventType != GameplayEventType.None)
                yield return eventType;
        }
    }

    private static IEnumerable<GameplayEventType>
        PayloadRequiredEventTypes()
    {
        foreach (var eventType in EventTypes())
        {
            if (ValidPayload(eventType) != null)
                yield return eventType;
        }
    }

    private static IEnumerable<GameplayEventPayload>
        AllPayloadTypes()
    {
        yield return new MatchStartedGameplayEventPayload(
            12345, "PvE", 0, "FighterA", "FighterB");

        yield return new MatchCompletedGameplayEventPayload(
            0, "DurabilityDepleted", 10, 5);

        yield return new MatchAbortedGameplayEventPayload(
            "UserCanceled");

        yield return new PhaseChangedGameplayEventPayload(
            "Draw", "Placement");

        yield return new CardGameplayEventPayload(
            "CardA", 1);

        yield return new DeckRefreshGameplayEventPayload(
            30, 1, 0);

        yield return new ResourceGameplayEventPayload(
            5, 10);

        yield return new AttackSequenceGameplayEventPayload(
            1, 3, 0, 0);

        yield return new AttackGameplayEventPayload(
            1, 0, "CardA", 1, 3, null, 2);

        yield return new DamageGameplayEventPayload(
            1, 0, "CardA", 1, 10, 8);

        yield return new EffectGameplayEventPayload(
            "EffectA", 1);

        yield return new ReactionWindowGameplayEventPayload(
            1, "WindowA");

        yield return new ReactionGameplayEventPayload(
            1, 1, "ReactionA");

        yield return new FighterAbilityGameplayEventPayload(
            "FighterA", "AbilityA");

        yield return new NowOrNeverGameplayEventPayload(
            1, 5, 4, 4);
    }

    private static IEnumerable<TestCaseData>
        IncompatiblePayloadCases()
    {
        foreach (var eventType in EventTypes())
        {
            var validPayload = ValidPayload(eventType);

            foreach (var candidate in AllPayloadTypes())
            {
                if (validPayload != null &&
                    validPayload.GetType() == candidate.GetType())
                {
                    continue;
                }

                yield return new TestCaseData(
                    eventType,
                    candidate)
                    .SetName(
                        $"Rejects_{eventType}_" +
                        $"{candidate.GetType().Name}");
            }
        }
    }

    [TestCaseSource(nameof(EventTypes))]
    public void Constructor_AcceptsCompatiblePayload(
        GameplayEventType eventType)
    {
        var payload = ValidPayload(eventType);

        var gameplayEvent = Create(
            eventType,
            payload);

        Assert.That(
            gameplayEvent.EventType,
            Is.EqualTo(eventType));

        Assert.That(
            gameplayEvent.HasPayload,
            Is.EqualTo(payload != null));

        Assert.That(
            gameplayEvent.Payload,
            Is.SameAs(payload));
    }

    [TestCaseSource(nameof(PayloadRequiredEventTypes))]
    public void Constructor_RejectsMissingRequiredPayload(
        GameplayEventType eventType)
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                Create(eventType));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("payload"));
    }

    [TestCaseSource(nameof(IncompatiblePayloadCases))]
    public void Constructor_RejectsIncompatiblePayload(
        GameplayEventType eventType,
        GameplayEventPayload payload)
    {
        var exception =
            Assert.Throws<ArgumentException>(() =>
                Create(eventType, payload));

        Assert.That(
            exception.ParamName,
            Is.EqualTo("payload"));
    }

    [TestCase(GameplayEventType.EnergyGained)]
    [TestCase(GameplayEventType.DurabilityGained)]
    public void IncreaseEvent_RejectsResourceDecrease(
        GameplayEventType eventType)
    {
        var payload =
            new ResourceGameplayEventPayload(10, 5);

        Assert.Throws<ArgumentException>(() =>
            Create(eventType, payload));
    }

    [TestCase(GameplayEventType.EnergySpent)]
    [TestCase(GameplayEventType.DurabilityLost)]
    public void DecreaseEvent_RejectsResourceIncrease(
        GameplayEventType eventType)
    {
        var payload =
            new ResourceGameplayEventPayload(5, 10);

        Assert.Throws<ArgumentException>(() =>
            Create(eventType, payload));
    }

    [TestCase(1, 0)]
    [TestCase(0, 1)]
    [TestCase(1, 1)]
    public void DeclaredSequence_RejectsAccountedAttacks(
        int resolved,
        int canceled)
    {
        var payload =
            new AttackSequenceGameplayEventPayload(
                1, 3, resolved, canceled);

        Assert.Throws<ArgumentException>(() =>
            Create(
                GameplayEventType.AttackSequenceDeclared,
                payload));
    }

    [TestCase(0, 0)]
    [TestCase(1, 0)]
    [TestCase(1, 1)]
    public void CompletedSequence_RejectsRemainingAttacks(
        int resolved,
        int canceled)
    {
        var payload =
            new AttackSequenceGameplayEventPayload(
                1, 3, resolved, canceled);

        Assert.Throws<ArgumentException>(() =>
            Create(
                GameplayEventType.AttackSequenceCompleted,
                payload));
    }

    [TestCase(3, 0)]
    [TestCase(2, 1)]
    [TestCase(1, 2)]
    [TestCase(0, 3)]
    public void CompletedSequence_AcceptsAccountedAttacks(
        int resolved,
        int canceled)
    {
        var payload =
            new AttackSequenceGameplayEventPayload(
                1, 3, resolved, canceled);

        Assert.DoesNotThrow(() =>
            Create(
                GameplayEventType.AttackSequenceCompleted,
                payload));
    }

    [TestCase(1, 0)]
    [TestCase(1, 2)]
    public void InterruptedSequence_AcceptsPartialOrFinalState(
        int resolved,
        int canceled)
    {
        var payload =
            new AttackSequenceGameplayEventPayload(
                1, 3, resolved, canceled);

        Assert.DoesNotThrow(() =>
            Create(
                GameplayEventType.AttackSequenceInterrupted,
                payload));
    }

    [TestCase(GameplayEventType.NowOrNeverSucceeded)]
    [TestCase(GameplayEventType.NowOrNeverFailed)]
    public void ResolvedNowOrNever_RequiresDiceResults(
        GameplayEventType eventType)
    {
        var payload =
            new NowOrNeverGameplayEventPayload(1, 5);

        Assert.Throws<ArgumentException>(() =>
            Create(eventType, payload));
    }

    [TestCase(1, 2)]
    [TestCase(3, 4)]
    [TestCase(5, 6)]
    public void SuccessfulNowOrNever_RejectsDifferentDice(
        int first,
        int second)
    {
        var payload =
            new NowOrNeverGameplayEventPayload(
                1, 5, first, second);

        Assert.Throws<ArgumentException>(() =>
            Create(
                GameplayEventType.NowOrNeverSucceeded,
                payload));
    }

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(6)]
    public void FailedNowOrNever_RejectsMatchingDice(
        int roll)
    {
        var payload =
            new NowOrNeverGameplayEventPayload(
                1, 5, roll, roll);

        Assert.Throws<ArgumentException>(() =>
            Create(
                GameplayEventType.NowOrNeverFailed,
                payload));
    }

    [Test]
    public void AttemptedNowOrNever_AllowsAvailableDiceResults()
    {
        var payload =
            new NowOrNeverGameplayEventPayload(
                1, 5, 4, 4);

        Assert.DoesNotThrow(() =>
            Create(
                GameplayEventType.NowOrNeverAttempted,
                payload));
    }

    [Test]
    public void TryGetPayload_ReturnsMatchingPayload()
    {
        var expected =
            new CardGameplayEventPayload("CardA", 1);

        var gameplayEvent = Create(
            GameplayEventType.CardDrawn,
            expected);

        bool found =
            gameplayEvent.TryGetPayload<CardGameplayEventPayload>(
                out var actual);

        Assert.That(found, Is.True);
        Assert.That(actual, Is.SameAs(expected));
    }

    [Test]
    public void TryGetPayload_ReturnsFalseForWrongType()
    {
        var gameplayEvent = Create(
            GameplayEventType.CardDrawn,
            new CardGameplayEventPayload("CardA", 1));

        bool found =
            gameplayEvent.TryGetPayload<ResourceGameplayEventPayload>(
                out var actual);

        Assert.That(found, Is.False);
        Assert.That(actual, Is.Null);
    }

    [Test]
    public void TryGetPayload_ReturnsFalseWhenPayloadAbsent()
    {
        var gameplayEvent = Create(
            GameplayEventType.TurnStarted);

        bool found =
            gameplayEvent.TryGetPayload<CardGameplayEventPayload>(
                out var actual);

        Assert.That(found, Is.False);
        Assert.That(actual, Is.Null);
    }

    [Test]
    public void TryGetPayload_SupportsBaseContract()
    {
        var expected =
            new CardGameplayEventPayload("CardA", 1);

        var gameplayEvent = Create(
            GameplayEventType.CardDrawn,
            expected);

        bool found =
            gameplayEvent.TryGetPayload<GameplayEventPayload>(
                out var actual);

        Assert.That(found, Is.True);
        Assert.That(actual, Is.SameAs(expected));
    }

    [Test]
    public void GetPayload_ReturnsMatchingPayload()
    {
        var expected =
            new CardGameplayEventPayload("CardA", 1);

        var gameplayEvent = Create(
            GameplayEventType.CardDrawn,
            expected);

        Assert.That(
            gameplayEvent.GetPayload<CardGameplayEventPayload>(),
            Is.SameAs(expected));
    }

    [Test]
    public void GetPayload_RejectsWrongType()
    {
        var gameplayEvent = Create(
            GameplayEventType.CardDrawn,
            new CardGameplayEventPayload("CardA", 1));

        Assert.Throws<InvalidOperationException>(() =>
            gameplayEvent.GetPayload<ResourceGameplayEventPayload>());
    }

    [Test]
    public void GetPayload_RejectsAbsentPayload()
    {
        var gameplayEvent = Create(
            GameplayEventType.TurnStarted);

        Assert.Throws<InvalidOperationException>(() =>
            gameplayEvent.GetPayload<CardGameplayEventPayload>());
    }

    [Test]
    public void GetPayload_SupportsBaseContract()
    {
        var expected =
            new CardGameplayEventPayload("CardA", 1);

        var gameplayEvent = Create(
            GameplayEventType.CardDrawn,
            expected);

        Assert.That(
            gameplayEvent.GetPayload<GameplayEventPayload>(),
            Is.SameAs(expected));
    }
}