using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;

// Shared test observer. Assertions are made outside notification because
// the dispatcher deliberately isolates exceptions (including NUnit failures).
internal sealed class AcceptanceGameplayObserver : IGameplayEventObserver
{
    private readonly Action<GameplayEvent> action;
    public readonly List<GameplayEvent> Events = new List<GameplayEvent>();

    internal AcceptanceGameplayObserver(Action<GameplayEvent> action = null)
    {
        this.action = action;
    }

    public void OnGameplayEvent(GameplayEvent entry)
    {
        Events.Add(entry);
        action?.Invoke(entry);
    }

    internal static bool IsBlocked(Action action)
    {
        try { action(); return false; }
        catch (InvalidOperationException) { return true; }
    }
}

public class MatchGameplayAcceptanceTests : MatchFoundationIntegrationFixture
{
    [Test]
    public void Acceptance_InstalledSchemaMatchesAllAuditedGameplayEventTypes()
    {
        var audited = new[]
        {
            GameplayEventType.AttackAttempted,
            GameplayEventType.AttackCanceled,
            GameplayEventType.AttackLanded,
            GameplayEventType.AttackMissed,
            GameplayEventType.AttackSequenceCompleted,
            GameplayEventType.AttackSequenceDeclared,
            GameplayEventType.AttackSequenceInterrupted,
            GameplayEventType.CardDiscarded,
            GameplayEventType.CardDrawn,
            GameplayEventType.CardPlayed,
            GameplayEventType.CardResolved,
            GameplayEventType.CardRetrieved,
            GameplayEventType.DamageApplied,
            GameplayEventType.DeckRefreshed,
            GameplayEventType.DurabilityGained,
            GameplayEventType.DurabilityLost,
            GameplayEventType.EffectApplied,
            GameplayEventType.EffectConsumed,
            GameplayEventType.EffectExpired,
            GameplayEventType.EffectRefreshed,
            GameplayEventType.EffectRemoved,
            GameplayEventType.EffectTriggered,
            GameplayEventType.EnergyGained,
            GameplayEventType.EnergySpent,
            GameplayEventType.FighterAbilityTriggered,
            GameplayEventType.MatchAborted,
            GameplayEventType.MatchCompleted,
            GameplayEventType.MatchStarted,
            GameplayEventType.NowOrNeverAttempted,
            GameplayEventType.NowOrNeverFailed,
            GameplayEventType.NowOrNeverSucceeded,
            GameplayEventType.PhaseChanged,
            GameplayEventType.ReactionResolved,
            GameplayEventType.ReactionSubmitted,
            GameplayEventType.ReactionWindowCanceled,
            GameplayEventType.ReactionWindowClaimed,
            GameplayEventType.ReactionWindowDeclined,
            GameplayEventType.ReactionWindowOffered,
            GameplayEventType.ReactionWindowTimedOut,
            GameplayEventType.RoundCompleted,
            GameplayEventType.RoundStarted,
            GameplayEventType.TurnCompleted,
            GameplayEventType.TurnStarted,
        };

        Assert.That(audited.Length, Is.EqualTo(43));
        Assert.That(audited.Distinct().Count(), Is.EqualTo(43));
        // A conventional None sentinel, if defined, is not a gameplay event.
        // Compare names as well as values so enum aliases cannot hide additions.
        var installedNames = Enum.GetNames(typeof(GameplayEventType))
            .Where(name => name != "None").ToArray();
        Assert.That(installedNames, Is.EquivalentTo(audited.Select(x => x.ToString())),
            "An event type was added, removed or aliased without updating the publication audit.");
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Acceptance_DeckStreamMatchesOriginalSeededRandom(int participant)
    {
        const int seed = 12345;
        var seedSource = new Random(seed);
        seedSource.Next(0, 2);
        int firstSeed = seedSource.Next();
        int secondSeed = seedSource.Next();
        var expected = new Random(participant == 0 ? firstSeed : secondSeed);
        var actual = new RandomService(seed).GetDeckRandom(participant);

        for (int i = 0; i < 12; i++)
        {
            Assert.That(actual.Next(), Is.EqualTo(expected.Next()));
            Assert.That(actual.Next(99), Is.EqualTo(expected.Next(99)));
            Assert.That(actual.Next(-50, 50), Is.EqualTo(expected.Next(-50, 50)));
            Assert.That(actual.NextDouble(), Is.EqualTo(expected.NextDouble()));
            var expectedBytes = new byte[19];
            var actualBytes = new byte[19];
            expected.NextBytes(expectedBytes);
            actual.NextBytes(actualBytes);
            Assert.That(actualBytes, Is.EqualTo(expectedBytes));
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    public void Acceptance_CachedDeckStreamCannotAdvanceDuringDelivery(int participant)
    {
        var c = CreateMatch(seed: 440);
        var control = CreateMatch(seed: 440);
        var cached = c.Randomness.GetDeckRandom(participant);
        var expected = control.Randomness.GetDeckRandom(participant);
        var rejected = new List<bool>();
        var observer = new AcceptanceGameplayObserver(e =>
        {
            rejected.Add(AcceptanceGameplayObserver.IsBlocked(() => cached.Next()));
            rejected.Add(AcceptanceGameplayObserver.IsBlocked(() => cached.Next(10)));
            rejected.Add(AcceptanceGameplayObserver.IsBlocked(() => cached.Next(1, 7)));
            rejected.Add(AcceptanceGameplayObserver.IsBlocked(() => cached.NextDouble()));
            rejected.Add(AcceptanceGameplayObserver.IsBlocked(() => cached.NextBytes(new byte[8])));
        });
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(control.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(control.ResolveBeginDraw(control.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(rejected.Count, Is.EqualTo(observer.Events.Count * 5));
        Assert.That(rejected.Count, Is.GreaterThan(0));
        Assert.That(rejected.All(x => x), Is.True);
        Assert.That(GetOrderedDeckIds(c.PlayerOne), Is.EqualTo(GetOrderedDeckIds(control.PlayerOne)));
        Assert.That(GetOrderedDeckIds(c.PlayerTwo), Is.EqualTo(GetOrderedDeckIds(control.PlayerTwo)));
        for (int i = 0; i < 16; i++)
            Assert.That(cached.Next(), Is.EqualTo(expected.Next()));
    }

    private static void CompleteAcceptanceTurn(MatchController c)
    {
        int id = c.ActivePlayer.PlayerId;
        int opponent = c.Match.GetOpponent(id).PlayerId;
        int count = c.GameplayEventCount;
        Assert.That(c.ResolveBeginDraw(opponent).Success, Is.False);
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));

        Assert.That(c.ResolveBeginDraw(id).Success, Is.True);
        count = c.GameplayEventCount;
        Assert.That(c.ResolveBeginDraw(id).Success, Is.False);
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));

        Assert.That(c.CompleteEnergyPhase(id).Success, Is.True);
        Assert.That(c.CompleteAttackPhase(id).Success, Is.True);
        Assert.That(c.ResolveCleanupExchange(id, null).Success, Is.True);
        int required = c.GetRequiredCleanupDiscardCount(id).Value;
        int[] cards = c.ActivePlayer.GetCardsInZone(CardZone.Hand)
            .OrderBy(x => x.InstanceId).Take(required).Select(x => x.InstanceId).ToArray();
        Assert.That(c.ResolveMandatoryCleanup(id, cards).Success, Is.True);
        Assert.That(c.CompleteEndPhase(id).Success, Is.True);
    }

    // Compare complete ordered event data, excluding only independent MatchId.
    // All payloads produced by this scenario have scalar public properties.
    private static void AssertEquivalentEvent(GameplayEvent actual, GameplayEvent expected)
    {
        Assert.That(actual.EventType, Is.EqualTo(expected.EventType));
        Assert.That(actual.SequenceNumber, Is.EqualTo(expected.SequenceNumber));
        Assert.That(actual.TurnNumber, Is.EqualTo(expected.TurnNumber));
        Assert.That(actual.RoundNumber, Is.EqualTo(expected.RoundNumber));
        Assert.That(actual.SourcePlayerIndex, Is.EqualTo(expected.SourcePlayerIndex));
        Assert.That(actual.TargetPlayerIndex, Is.EqualTo(expected.TargetPlayerIndex));
        if (expected.Payload == null)
        {
            Assert.That(actual.Payload, Is.Null);
            return;
        }
        Assert.That(actual.Payload, Is.Not.Null);
        Assert.That(actual.Payload.GetType(), Is.EqualTo(expected.Payload.GetType()));
        foreach (var property in expected.Payload.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || property.GetIndexParameters().Length != 0) continue;
            Assert.That(property.GetValue(actual.Payload), Is.EqualTo(property.GetValue(expected.Payload)),
                actual.EventType + "." + property.Name);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Acceptance_TwoTurnsWithFaultingObserverMatchUnobservedControl(bool victory)
    {
        var c = CreateMatch(seed: 955);
        var control = CreateMatch(seed: 955);
        var appendedBeforeNotification = new List<bool>();
        var probe = new AcceptanceGameplayObserver(e =>
        {
            var history = c.CreateGameplayHistorySnapshot();
            appendedBeforeNotification.Add(history.Count == e.SequenceNumber &&
                history.Events.Last().SequenceNumber == e.SequenceNumber);
        });
        var fault = new AcceptanceGameplayObserver(e => throw new InvalidOperationException("Acceptance observer failure"));
        Assert.That(c.RegisterGameplayObserver(fault), Is.True);
        Assert.That(c.RegisterGameplayObserver(probe), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(control.InitializeMatch().Success, Is.True);
        var initial = c.CreateGameplayHistorySnapshot();
        var initialTypes = initial.Events.Select(e => e.EventType).ToArray();

        foreach (var match in new[] { c, control })
        {
            for (int i = 0; i < 2; i++)
            {
                Assert.That(match.ActivePlayer.ResourceResolver.TryApplyDamage(1).Success, Is.True);
                CompleteAcceptanceTurn(match);
            }
            Assert.That(match.TurnNumber, Is.EqualTo(3));
            Assert.That(match.RoundNumber, Is.EqualTo(2));
            if (victory)
            {
                var loser = match.Match.GetOpponent(match.ActivePlayer.PlayerId);
                var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
                Assert.That(match.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
            }
            else
            {
                Assert.That(match.AbortMatch().Success, Is.True);
            }
        }

        var history = c.CreateGameplayHistorySnapshot();
        var expected = control.CreateGameplayHistorySnapshot();
        Assert.That(c.MatchId, Is.Not.EqualTo(control.MatchId));
        Assert.That(history.Count, Is.EqualTo(expected.Count));
        Assert.That(history.Count, Is.EqualTo(probe.Events.Count));
        Assert.That(history.Count, Is.EqualTo(fault.Events.Count));
        Assert.That(appendedBeforeNotification.Count, Is.EqualTo(history.Count));
        Assert.That(appendedBeforeNotification.All(x => x), Is.True);
        for (int i = 0; i < history.Count; i++)
        {
            var entry = history.Events[i];
            Assert.That(entry.MatchId, Is.EqualTo(c.MatchId));
            Assert.That(entry.SequenceNumber, Is.EqualTo(i + 1L));
            AssertEquivalentEvent(entry, expected.Events[i]);
            AssertEquivalentEvent(entry, probe.Events[i]);
            AssertEquivalentEvent(entry, fault.Events[i]);
        }
        Assert.That(initial.Count, Is.EqualTo(4));
        Assert.That(initial.Events.Select(e => e.EventType), Is.EqualTo(initialTypes));
        Assert.That(history.Events.Count(e => e.EventType == GameplayEventType.MatchStarted), Is.EqualTo(1));
        Assert.That(history.Events.Count(e => e.EventType == GameplayEventType.TurnCompleted), Is.EqualTo(2));
        Assert.That(history.Events.Count(e => e.EventType == GameplayEventType.RoundCompleted), Is.EqualTo(1));
        Assert.That(history.Events.Any(e => e.EventType == GameplayEventType.CardDrawn), Is.True);
        Assert.That(history.Events.Any(e => e.EventType == GameplayEventType.CardDiscarded), Is.True);
        Assert.That(history.Events.Any(e => e.EventType == GameplayEventType.DurabilityLost), Is.True);
        Assert.That(history.Events.Count(e => e.EventType == GameplayEventType.MatchCompleted ||
            e.EventType == GameplayEventType.MatchAborted), Is.EqualTo(1));
        Assert.That(history.Events.Last().EventType, Is.EqualTo(victory
            ? GameplayEventType.MatchCompleted : GameplayEventType.MatchAborted));
        Assert.That(c.AbortMatch().Success, Is.False);
        c.Dispose();
        Assert.That(c.GameplayEventCount, Is.EqualTo(history.Count));
        Assert.That(GameplayObserverMutationGuard.IsActive, Is.False);
    }

    [Test]
    public void Acceptance_RetainedReactionWindowCannotChangeStateDuringDelivery()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        var window = new ReactionWindow(1, owner.PlayerId, c.TurnNumber, c.RoundNumber,
            SpecialActivationTiming.OwnTurnOpenPhase, new[] { new ReactionChoice(1) });
        Assert.That(window.TryConfirmReadiness(1, owner.PlayerId, 100d), Is.True);
        var decisions = new List<bool>();
        var observer = new AcceptanceGameplayObserver(e =>
        {
            decisions.Add(window.TryAdvanceTo(1, 200d));
            decisions.Add(window.TryClaim(1, owner.PlayerId, 101d));
            decisions.Add(window.TryDecline(1, owner.PlayerId, 101d));
            decisions.Add(window.TryCancel(1));
        });
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        Assert.That(owner.ResourceResolver.TryApplyDamage(1).Success, Is.True);
        Assert.That(decisions.Count, Is.EqualTo(4));
        Assert.That(decisions.All(x => !x), Is.True);
        Assert.That(window.State, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(window.TryClaim(1, owner.PlayerId, 101d), Is.True);
        Assert.That(window.TryDecline(1, owner.PlayerId, 101d), Is.True);
    }
}

public partial class AttackPhaseCommandTests
{
    [Test]
    public void Acceptance_RetainedAttackAuthorityCannotAdvanceDuringPublication()
    {
        bool declarationSeen = false, attemptSeen = false, contactSeen = false;
        bool chainRejected = false, resolverRejected = false, setterRejected = false;
        bool completionRejected = false, contactRejected = false, finalizationRejected = false;
        var observer = new AcceptanceGameplayObserver(e =>
        {
            var session = controller.Attacks.ActiveSession;
            if (e.EventType == GameplayEventType.AttackSequenceDeclared)
            {
                declarationSeen = true;
                chainRejected = !session.Chain.TryInterrupt() && !session.Chain.TryEndChain();
                resolverRejected = controller.AttackChains.TryBeginNextAttempt(session).Outcome ==
                    AttackChainBeginOutcome.InvalidState;
                setterRejected = AcceptanceGameplayObserver.IsBlocked(() =>
                    session.State = AttackChainResolutionState.Failed);
            }
            if (e.EventType == GameplayEventType.AttackAttempted)
            {
                attemptSeen = true;
                completionRejected = !session.CurrentExecution.TryClaimCompletion();
                contactRejected = controller.AttackChains.TryResolveContact(session).Outcome ==
                    AttackChainContactOutcome.InvalidState;
            }
            if (e.EventType == GameplayEventType.AttackLanded)
            {
                contactSeen = true;
                finalizationRejected = controller.AttackChains.TryFinalizeCurrentAttempt(session).Outcome ==
                    AttackChainFinalizationOutcome.InvalidState;
            }
        });
        Assert.That(controller.RegisterGameplayObserver(observer), Is.True);
        var committed = CreateCommittedCommandSequence();
        var attack = ResolveCommandAttempt(committed, 0);
        Assert.That(controller.FinalizeAttackAttempt(committed, attack).Success, Is.True);
        Assert.That(declarationSeen && attemptSeen && contactSeen, Is.True);
        Assert.That(chainRejected && resolverRejected && setterRejected &&
            completionRejected && contactRejected && finalizationRejected, Is.True);
        Assert.That(AttackHistory().Count(e => e.EventType == GameplayEventType.AttackSequenceDeclared), Is.EqualTo(1));
        Assert.That(AttackHistory().Count(e => e.EventType == GameplayEventType.AttackAttempted), Is.EqualTo(1));
        Assert.That(AttackHistory().Count(e => e.EventType == GameplayEventType.AttackLanded), Is.EqualTo(1));
        Assert.That(AttackHistory().Count(e => e.EventType == GameplayEventType.AttackSequenceCompleted), Is.EqualTo(1));
        int count = controller.GameplayEventCount;
        controller.FinalizeAttackAttempt(committed, attack);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(count));
    }
}
