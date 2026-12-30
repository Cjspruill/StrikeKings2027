using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public class GameplayEventTypeTests
{
    [Test]
    public void None_HasZeroValue()
    {
        Assert.That(
            (int)GameplayEventType.None,
            Is.Zero);
    }

    [Test]
    public void AllEventTypes_HaveUniqueValues()
    {
        var values = new HashSet<int>();

        foreach (GameplayEventType eventType in
            Enum.GetValues(typeof(GameplayEventType)))
        {
            Assert.That(
                values.Add((int)eventType),
                Is.True,
                $"Duplicate event value: {eventType}");
        }
    }

    [Test]
    public void AllEventTypes_HaveNonNegativeValues()
    {
        foreach (GameplayEventType eventType in
            Enum.GetValues(typeof(GameplayEventType)))
        {
            Assert.That(
                (int)eventType,
                Is.GreaterThanOrEqualTo(0));
        }
    }

    [TestCase(GameplayEventType.MatchStarted, 100)]
    [TestCase(GameplayEventType.MatchCompleted, 101)]
    [TestCase(GameplayEventType.MatchAborted, 102)]

    [TestCase(GameplayEventType.TurnStarted, 200)]
    [TestCase(GameplayEventType.TurnCompleted, 201)]
    [TestCase(GameplayEventType.RoundStarted, 202)]
    [TestCase(GameplayEventType.RoundCompleted, 203)]
    [TestCase(GameplayEventType.PhaseChanged, 204)]

    [TestCase(GameplayEventType.CardDrawn, 300)]
    [TestCase(GameplayEventType.CardPlayed, 301)]
    [TestCase(GameplayEventType.CardDiscarded, 302)]
    [TestCase(GameplayEventType.CardRetrieved, 303)]
    [TestCase(GameplayEventType.CardResolved, 304)]
    [TestCase(GameplayEventType.DeckRefreshed, 305)]

    [TestCase(GameplayEventType.EnergyGained, 400)]
    [TestCase(GameplayEventType.EnergySpent, 401)]
    [TestCase(GameplayEventType.DurabilityGained, 402)]
    [TestCase(GameplayEventType.DurabilityLost, 403)]

    [TestCase(GameplayEventType.AttackSequenceDeclared, 500)]
    [TestCase(GameplayEventType.AttackSequenceCompleted, 501)]
    [TestCase(GameplayEventType.AttackAttempted, 502)]
    [TestCase(GameplayEventType.AttackLanded, 503)]
    [TestCase(GameplayEventType.AttackMissed, 504)]
    [TestCase(GameplayEventType.AttackCanceled, 505)]
    [TestCase(GameplayEventType.AttackSequenceInterrupted, 506)]
    [TestCase(GameplayEventType.DamageApplied, 507)]

    [TestCase(GameplayEventType.EffectApplied, 600)]
    [TestCase(GameplayEventType.EffectRefreshed, 601)]
    [TestCase(GameplayEventType.EffectTriggered, 602)]
    [TestCase(GameplayEventType.EffectConsumed, 603)]
    [TestCase(GameplayEventType.EffectExpired, 604)]
    [TestCase(GameplayEventType.EffectRemoved, 605)]

    [TestCase(GameplayEventType.ReactionWindowOffered, 700)]
    [TestCase(GameplayEventType.ReactionWindowClaimed, 701)]
    [TestCase(GameplayEventType.ReactionWindowDeclined, 702)]
    [TestCase(GameplayEventType.ReactionWindowTimedOut, 703)]
    [TestCase(GameplayEventType.ReactionWindowCanceled, 704)]
    [TestCase(GameplayEventType.ReactionSubmitted, 705)]
    [TestCase(GameplayEventType.ReactionResolved, 706)]

    [TestCase(GameplayEventType.FighterAbilityTriggered, 800)]

    [TestCase(GameplayEventType.NowOrNeverAttempted, 900)]
    [TestCase(GameplayEventType.NowOrNeverSucceeded, 901)]
    [TestCase(GameplayEventType.NowOrNeverFailed, 902)]
    public void EventType_PreservesStableIdentifier(
        GameplayEventType eventType,
        int expected)
    {
        Assert.That(
            (int)eventType,
            Is.EqualTo(expected));
    }
}