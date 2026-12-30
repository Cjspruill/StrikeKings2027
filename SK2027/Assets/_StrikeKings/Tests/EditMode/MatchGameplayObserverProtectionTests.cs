using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchGameplayObserverProtectionTests : MatchFoundationIntegrationFixture
{
    private sealed class Observer : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> callback;
        public readonly List<GameplayEvent> Received = new List<GameplayEvent>();

        public Observer(Action<GameplayEvent> callback = null)
        {
            this.callback = callback;
        }

        public void OnGameplayEvent(GameplayEvent gameplayEvent)
        {
            Received.Add(gameplayEvent);
            callback?.Invoke(gameplayEvent);
        }
    }

    private static bool BlockedByException(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static void AssertContiguous(MatchController c)
    {
        var snapshot = c.CreateGameplayHistorySnapshot();
        Assert.That(snapshot.Events.Select(e => e.SequenceNumber),
            Is.EqualTo(Enumerable.Range(1, snapshot.Count).Select(i => (long)i)));
        Assert.That(c.IsNotifyingGameplayObservers, Is.False);
        Assert.That(GameplayObserverMutationGuard.IsActive, Is.False);
    }

    [Test]
    public void ObserverProtection_RegistrationIsUniqueAndHistoryIsNotReplayed()
    {
        var c = StartMatch();
        var observer = new Observer();
        int before = c.GameplayEventCount;
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        Assert.That(c.RegisterGameplayObserver(observer), Is.False);
        Assert.That(observer.Received, Is.Empty);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        var newHistory = c.CreateGameplayHistorySnapshot().Events.Skip(before).ToArray();
        Assert.That(observer.Received.Select(e => e.SequenceNumber),
            Is.EqualTo(newHistory.Select(e => e.SequenceNumber)));
        Assert.That(c.UnregisterGameplayObserver(observer), Is.True);
        Assert.That(c.UnregisterGameplayObserver(observer), Is.False);
        Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(observer.Received.Count, Is.EqualTo(newHistory.Length));
        AssertContiguous(c);
    }

    [Test]
    public void ObserverProtection_StartupNotificationsCannotAdvanceOrAbort()
    {
        var c = CreateMatch();
        bool sawGuard = false, abortRejected = false, advanceRejected = false;
        bool resolutionRejected = false, disposeRejected = false, initializeRejected = false;
        var observer = new Observer(e =>
        {
            if (e.EventType != GameplayEventType.MatchStarted) return;
            sawGuard = c.IsNotifyingGameplayObservers && c.IsExecutingCommand;
            abortRejected = !c.AbortMatch().Success && !c.Match.TryAbortMatch();
            advanceRejected = !c.Match.TryAdvancePhase(MatchPhase.EnergyPlacement);
            resolutionRejected = !c.Match.TryBeginResolution();
            disposeRejected = BlockedByException(c.Dispose);
            initializeRejected = !c.InitializeMatch().Success;
        });
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(sawGuard && abortRejected && advanceRejected && resolutionRejected &&
            disposeRejected && initializeRejected, Is.True);
        Assert.That(c.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(c.GameplayEventCount, Is.EqualTo(4));
        Assert.That(observer.Received.Count, Is.EqualTo(4));
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        AssertContiguous(c);
    }

    [Test]
    public void ObserverProtection_DirectResourcePublicationAlsoBlocksControllerCommands()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        bool commandRejected = false, stateRejected = false, sawGuard = false;
        var observer = new Observer(e =>
        {
            if (e.EventType != GameplayEventType.DurabilityLost) return;
            sawGuard = c.IsNotifyingGameplayObservers && c.IsExecutingCommand;
            commandRejected = !c.ResolveBeginDraw(owner.PlayerId).Success && !c.AbortMatch().Success;
            stateRejected = !c.Match.TryBeginResolution() && !c.Match.TryAbortMatch()
                && !c.TurnManager.TryInitializeCurrentTurn();
        });
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        Assert.That(owner.ResourceResolver.TryApplyDamage(1).Success, Is.True);
        Assert.That(sawGuard && commandRejected && stateRejected, Is.True);
        Assert.That(c.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        AssertContiguous(c);
    }

    [Test]
    public void ObserverProtection_CrossMatchResourceAndLifecycleMutationAreRejected()
    {
        var first = StartMatch();
        var second = StartMatch();
        var owner = second.ActivePlayer;
        int durability = owner.Durability.CurrentDurability;
        int count = second.GameplayEventCount;
        bool commandRejected = false, directRejected = false, disposalRejected = false;
        var observer = new Observer(e =>
        {
            commandRejected = !second.ResolveBeginDraw(owner.PlayerId).Success
                && !second.AbortMatch().Success;
            directRejected = !second.Match.TryBeginResolution()
                && !owner.ResourceResolver.TryApplyDamage(2).Success
                && owner.Durability.ApplyDamage(2) == 0;
            disposalRejected = BlockedByException(second.Dispose);
        });
        Assert.That(first.RegisterGameplayObserver(observer), Is.True);
        Assert.That(first.ResolveBeginDraw(first.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(commandRejected && directRejected && disposalRejected, Is.True);
        Assert.That(second.GameplayEventCount, Is.EqualTo(count));
        Assert.That(owner.Durability.CurrentDurability, Is.EqualTo(durability));
        Assert.That(second.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        AssertContiguous(first);
        AssertContiguous(second);
    }

    [Test]
    public void ObserverProtection_ZoneAndPlayerMutationsAreRejectedBeforeCommit()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        var card = owner.GetCardsInZone(CardZone.Hand).First();
        int before = c.ZoneManager.RegisteredCardCount;
        bool transferRejected = false, disposeRejected = false, shuffleRejected = false;
        var observer = new Observer(e =>
        {
            transferRejected = !c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.Hand, CardZone.DiscardPile);
            disposeRejected = BlockedByException(owner.Dispose)
                && BlockedByException(owner.Cards.Dispose)
                && BlockedByException(owner.Cards.Deck.Dispose);
            shuffleRejected = BlockedByException(owner.Cards.Deck.Shuffle);
        });
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        Assert.That(owner.ResourceResolver.TryApplyDamage(1).Success, Is.True);
        Assert.That(transferRejected && disposeRejected && shuffleRejected, Is.True);
        Assert.That(c.ZoneManager.RegisteredCardCount, Is.EqualTo(before));
        Assert.That(c.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(owner.IsDisposed, Is.False);
        Assert.That(owner.Cards.Deck.IsDisposed, Is.False);
        Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
            CardZone.Hand, CardZone.DiscardPile), Is.True);
        AssertContiguous(c);
    }

    [Test]
    public void ObserverProtection_AbilityUsageAndEffectMutationsAreBlocked()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        int uses = owner.Fighter.MatchAbilityUses;
        bool abilityRejected = false, effectRejected = false, energyRejected = false;
        var observer = new Observer(e =>
        {
            abilityRejected = BlockedByException(owner.Fighter.RecordAbilityUse)
                && BlockedByException(owner.Fighter.ResetTurnUsage);
            effectRejected = BlockedByException(() => owner.Effects.ExpireAtBoundary(
                new EffectExpirationContext(EffectExpirationBoundary.MatchEnd, c.TurnNumber, c.RoundNumber)));
            energyRejected = BlockedByException(() => owner.Energy.SetPlacementAllowance(5));
        });
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        Assert.That(owner.ResourceResolver.TryApplyDamage(1).Success, Is.True);
        Assert.That(abilityRejected && effectRejected && energyRejected, Is.True);
        Assert.That(owner.Fighter.MatchAbilityUses, Is.EqualTo(uses));
        Assert.That(owner.Energy.PlacementAllowance, Is.EqualTo(EnergySystem.BasePlacementAllowance));
        AssertContiguous(c);
    }

    [Test]
    public void ObserverProtection_RandomStreamsAndDeckOrderRemainDeterministic()
    {
        var observed = CreateMatch(seed: 555);
        var control = CreateMatch(seed: 555);
        var rejected = new List<bool>();
        var observer = new Observer(e =>
        {
            rejected.Add(BlockedByException(() => observed.Randomness.NextGameplay(1, 7)));
            rejected.Add(BlockedByException(() => observed.Randomness.NextPlanning(1, 7)));
            rejected.Add(BlockedByException(() => observed.Randomness.NextNonGameplay(1, 7)));
            rejected.Add(BlockedByException(() => observed.Randomness.GetDeckRandom(0)));
            rejected.Add(BlockedByException(() => observed.Dice.RollD6()));
            rejected.Add(BlockedByException(observed.PlayerOne.Cards.Deck.Shuffle));
        });
        Assert.That(observed.RegisterGameplayObserver(observer), Is.True);
        Assert.That(observed.InitializeMatch().Success, Is.True);
        Assert.That(control.InitializeMatch().Success, Is.True);
        Assert.That(rejected.Count, Is.GreaterThan(0));
        Assert.That(rejected.All(x => x), Is.True);
        Assert.That(observed.OpeningPlayer.PlayerId, Is.EqualTo(control.OpeningPlayer.PlayerId));
        Assert.That(GetHandIds(observed.PlayerOne), Is.EqualTo(GetHandIds(control.PlayerOne)));
        Assert.That(GetOrderedDeckIds(observed.PlayerOne), Is.EqualTo(GetOrderedDeckIds(control.PlayerOne)));
        Assert.That(GetOrderedDeckIds(observed.PlayerTwo), Is.EqualTo(GetOrderedDeckIds(control.PlayerTwo)));
        for (int i = 0; i < 12; i++)
        {
            Assert.That(observed.Randomness.NextGameplay(1, 7), Is.EqualTo(control.Randomness.NextGameplay(1, 7)));
            Assert.That(observed.Randomness.NextPlanning(1, 7), Is.EqualTo(control.Randomness.NextPlanning(1, 7)));
            Assert.That(observed.Randomness.NextNonGameplay(1, 7), Is.EqualTo(control.Randomness.NextNonGameplay(1, 7)));
        }
        AssertContiguous(observed);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ObserverProtection_ThrowingObserverDoesNotInterruptCommittedGameplay(bool throwFirst)
    {
        var c = CreateMatch();
        var healthy = new Observer();
        var faulty = new Observer(e => throw new InvalidOperationException("Fixture observer failure"));
        Assert.That(c.RegisterGameplayObserver(throwFirst ? faulty : healthy), Is.True);
        Assert.That(c.RegisterGameplayObserver(throwFirst ? healthy : faulty), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(healthy.Received.Count, Is.EqualTo(c.GameplayEventCount));
        Assert.That(faulty.Received.Count, Is.EqualTo(healthy.Received.Count));
        Assert.That(c.UnregisterGameplayObserver(faulty), Is.True);
        Assert.That(c.CompleteEnergyPhase(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(healthy.Received.Count, Is.EqualTo(c.GameplayEventCount));
        AssertContiguous(c);
    }

    [Test]
    public void ObserverProtection_SubscriptionChangesDuringNotificationAreRejected()
    {
        var c = CreateMatch();
        Observer first = null;
        var another = new Observer();
        var decisions = new List<bool>();
        first = new Observer(e =>
        {
            decisions.Add(c.RegisterGameplayObserver(another));
            decisions.Add(c.UnregisterGameplayObserver(first));
        });
        Assert.That(c.RegisterGameplayObserver(first), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(decisions.Count, Is.EqualTo(8));
        Assert.That(decisions.All(x => !x), Is.True);
        Assert.That(another.Received, Is.Empty);
        Assert.That(c.UnregisterGameplayObserver(first), Is.True);
        Assert.That(c.RegisterGameplayObserver(another), Is.True);
        Assert.That(c.ResolveBeginDraw(c.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(another.Received.Count, Is.GreaterThan(0));
        AssertContiguous(c);
    }

    [Test]
    public void ObserverProtection_ReentrantPrivatePublisherCannotAllocateHistory()
    {
        var c = CreateMatch();
        var publisher = typeof(MatchController).GetMethod("PublishGameplayRecord",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(publisher, Is.Not.Null);
        bool rejected = false;
        var observer = new Observer(e =>
        {
            if (e.EventType != GameplayEventType.MatchStarted) return;
            try
            {
                publisher.Invoke(c, new object[] { GameplayEventType.RoundStarted, 1, 1, null, null, null });
            }
            catch (TargetInvocationException exception)
            {
                rejected = exception.InnerException is InvalidOperationException;
            }
        });
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        Assert.That(c.InitializeMatch().Success, Is.True);
        Assert.That(rejected, Is.True);
        Assert.That(c.GameplayEventCount, Is.EqualTo(4));
        Assert.That(c.CreateGameplayHistorySnapshot().Events.Count(e =>
            e.EventType == GameplayEventType.RoundStarted), Is.EqualTo(1));
        AssertContiguous(c);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ObserverProtection_TerminalRecordIsFinalEvenWhenObserversThrow(bool victory)
    {
        var c = StartMatch();
        bool sawTerminal = false, disposalBlocked = false, registrationBlocked = false;
        var healthy = new Observer();
        var faulty = new Observer(e =>
        {
            if (e.EventType != GameplayEventType.MatchCompleted &&
                e.EventType != GameplayEventType.MatchAborted) return;
            sawTerminal = c.IsTerminal && c.IsNotifyingGameplayObservers;
            disposalBlocked = BlockedByException(c.Dispose);
            registrationBlocked = !c.RegisterGameplayObserver(new Observer());
            throw new InvalidOperationException("Terminal fixture observer failure");
        });
        Assert.That(c.RegisterGameplayObserver(faulty), Is.True);
        Assert.That(c.RegisterGameplayObserver(healthy), Is.True);
        if (victory)
        {
            var winner = c.ActivePlayer;
            var loser = c.Match.GetOpponent(winner.PlayerId);
            var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
            Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
            TerminalGameplayAssertions.Completed(c, winner, VictoryReason.DurabilityDepleted);
        }
        else
        {
            Assert.That(c.AbortMatch().Success, Is.True);
            TerminalGameplayAssertions.Aborted(c);
        }
        Assert.That(sawTerminal && disposalBlocked && registrationBlocked, Is.True);
        Assert.That(healthy.Received.Last().EventType,
            Is.EqualTo(victory ? GameplayEventType.MatchCompleted : GameplayEventType.MatchAborted));
        int count = c.GameplayEventCount;
        // Explicitly exercise the last-line history gate, independent of
        // the ordinary source publisher's active-match check.
        var publisher = typeof(MatchController).GetMethod("PublishGameplayRecord",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(publisher, Is.Not.Null);
        publisher.Invoke(c, new object[] { GameplayEventType.RoundStarted, 1, 1, null, null, null });
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
        Assert.That(c.AbortMatch().Success, Is.False);
        c.Dispose();
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
        Assert.That(c.RegisterGameplayObserver(new Observer()), Is.False);
        AssertContiguous(c);
    }

    [Test]
    public void ObserverProtection_RejectedCommandAndRetryDoNotDuplicateHistory()
    {
        var c = StartMatch();
        var owner = c.ActivePlayer;
        var opponent = c.Match.GetOpponent(owner.PlayerId);
        var observer = new Observer();
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        int count = c.GameplayEventCount;
        Assert.That(c.ResolveBeginDraw(opponent.PlayerId).Success, Is.False);
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
        Assert.That(observer.Received, Is.Empty);
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.True);
        int committed = c.GameplayEventCount;
        Assert.That(c.ResolveBeginDraw(owner.PlayerId).Success, Is.False);
        Assert.That(c.GameplayEventCount, Is.EqualTo(committed));
        Assert.That(observer.Received.Count, Is.EqualTo(committed - count));
        AssertContiguous(c);
    }
}

public partial class MatchEffectAttackCostIntegrationTests
{
    private sealed class ReactionMutationObserver : IGameplayEventObserver
    {
        private readonly Action<GameplayEvent> onEvent;
        public ReactionMutationObserver(Action<GameplayEvent> onEvent) { this.onEvent = onEvent; }
        public void OnGameplayEvent(GameplayEvent gameplayEvent) => onEvent(gameplayEvent);
    }

    [Test]
    public void ObserverProtection_ReactionOfferCannotBeClaimedOrAdvanceClockFromObserver()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartReactionAuthorityMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        var processor = c.ParticipantCommands;
        bool seen = false, claimRejected = false, clockRejected = false, pumpRejected = false;
        bool legalEmpty = false, automaticBlocked = false;
        var observer = new ReactionMutationObserver(e =>
        {
            if (e.EventType != GameplayEventType.ReactionWindowOffered) return;
            seen = true;
            int id = c.Reactions.CurrentWindowId.Value;
            claimRejected = !c.Reactions.TryClaim(id, owner.PlayerId, 103d);
            clockRejected = !c.ReactionScheduling.TryAdvanceAndConsume(1000d);
            pumpRejected = !processor.RefreshDecision(1000d);
            legalEmpty = !processor.GetLegalActions(owner.PlayerId).HasActions;
            automaticBlocked = processor.AdvanceAutomaticResolution(1000d).Outcome
                == AutomaticResolutionOutcome.Busy;
        });
        Assert.That(c.RegisterGameplayObserver(observer), Is.True);
        int window = OpenLifecycleOwnReaction(c, owner);
        Assert.That(seen && claimRejected && clockRejected && pumpRejected &&
            legalEmpty && automaticBlocked, Is.True);
        Assert.That(c.Reactions.CurrentState, Is.EqualTo(ReactionWindowState.Available));
        Assert.That(c.Reactions.TryClaim(window, owner.PlayerId, 103d), Is.True);
        Assert.That(c.Reactions.TryDecline(window, owner.PlayerId, 104d), Is.True);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(105d), Is.True);
        Assert.That(c.IsNotifyingGameplayObservers, Is.False);
        Assert.That(c.CreateGameplayHistorySnapshot().Events.Count(e =>
            e.EventType == GameplayEventType.ReactionWindowClaimed), Is.EqualTo(1));
    }
}
