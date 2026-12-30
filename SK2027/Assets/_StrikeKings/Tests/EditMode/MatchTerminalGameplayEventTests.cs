using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

internal static class TerminalGameplayAssertions
{
    public static GameplayEvent[] Entries(MatchController c) =>
        c.CreateGameplayHistorySnapshot().Events.Where(e =>
            e.EventType == GameplayEventType.MatchCompleted ||
            e.EventType == GameplayEventType.MatchAborted).ToArray();

    private static GameplayEvent AssertTerminal(MatchController c, GameplayEventType type)
    {
        var snapshot = c.CreateGameplayHistorySnapshot();
        var entry = Entries(c).Single();
        Assert.That(snapshot.MatchId, Is.EqualTo(c.MatchId));
        Assert.That(snapshot.Events.Select(e => e.SequenceNumber),
            Is.EqualTo(Enumerable.Range(1, snapshot.Count).Select(i => (long)i)));
        Assert.That(snapshot.Events.Last().SequenceNumber, Is.EqualTo(entry.SequenceNumber));
        Assert.That(entry.EventType, Is.EqualTo(type));
        Assert.That(entry.TurnNumber, Is.EqualTo(c.TurnNumber));
        Assert.That(entry.RoundNumber, Is.EqualTo(c.RoundNumber));
        Assert.That(c.IsTerminal, Is.True);
        Assert.That(c.CurrentPhase, Is.EqualTo(MatchPhase.None));
        Assert.That(c.ActivePlayer, Is.Null);
        Assert.That(c.IsResolving, Is.False);
        if (c.TurnNumber > 0)
        {
            var phase = snapshot.Events.Last(e => e.EventType == GameplayEventType.PhaseChanged);
            Assert.That(((PhaseChangedGameplayEventPayload)phase.Payload).CurrentPhase,
                Is.EqualTo(MatchPhase.None.ToString()));
            Assert.That(phase.SequenceNumber, Is.LessThan(entry.SequenceNumber));
        }
        return entry;
    }

    public static GameplayEvent Completed(MatchController c, PlayerState winner, VictoryReason reason)
    {
        var entry = AssertTerminal(c, GameplayEventType.MatchCompleted);
        int index = ReferenceEquals(c.PlayerOne, winner) ? 0 : 1;
        Assert.That(c.Status, Is.EqualTo(MatchStatus.Completed));
        Assert.That(c.Winner, Is.SameAs(winner));
        Assert.That(c.VictoryReason, Is.EqualTo(reason));
        Assert.That(entry.SourcePlayerIndex, Is.EqualTo(index));
        Assert.That(entry.TargetPlayerIndex, Is.EqualTo(1 - index));
        Assert.That(entry.Payload, Is.TypeOf<MatchCompletedGameplayEventPayload>());
        var payload = (MatchCompletedGameplayEventPayload)entry.Payload;
        Assert.That(payload.WinnerPlayerIndex, Is.EqualTo(index));
        Assert.That(payload.LoserPlayerIndex, Is.EqualTo(1 - index));
        Assert.That(payload.VictoryReason, Is.EqualTo(reason.ToString()));
        Assert.That(payload.TotalTurns, Is.EqualTo(c.TurnNumber));
        Assert.That(payload.TotalRounds, Is.EqualTo(c.RoundNumber));
        return entry;
    }

    public static GameplayEvent Aborted(MatchController c, string reason = "Aborted")
    {
        var entry = AssertTerminal(c, GameplayEventType.MatchAborted);
        Assert.That(c.Status, Is.EqualTo(MatchStatus.Aborted));
        Assert.That(c.Winner, Is.Null);
        Assert.That(c.VictoryReason, Is.EqualTo(VictoryReason.None));
        Assert.That(entry.SourcePlayerIndex, Is.Null);
        Assert.That(entry.TargetPlayerIndex, Is.Null);
        Assert.That(entry.Payload, Is.TypeOf<MatchAbortedGameplayEventPayload>());
        Assert.That(((MatchAbortedGameplayEventPayload)entry.Payload).AbortReason, Is.EqualTo(reason));
        return entry;
    }

    public static void AssertFrozen(MatchController c)
    {
        int count = c.GameplayEventCount;
        Assert.That(c.CanAbortMatch(), Is.False);
        Assert.That(c.AbortMatch().Success, Is.False);
        Assert.That(c.Match.TryAbortMatch(), Is.False);
        c.Dispose();
        c.Dispose();
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
        Assert.That(Entries(c).Length, Is.EqualTo(1));
    }
}

public class MatchTerminalGameplayEventTests : MatchFoundationIntegrationFixture
{
    private static void EnterPhase(MatchController c, MatchPhase phase)
    {
        int id = c.ActivePlayer.PlayerId;
        if (phase == MatchPhase.BeginDraw) return;
        Assert.That(c.ResolveBeginDraw(id).Success, Is.True);
        if (phase == MatchPhase.EnergyPlacement) return;
        Assert.That(c.CompleteEnergyPhase(id).Success, Is.True);
        if (phase == MatchPhase.Attack) return;
        Assert.That(c.CompleteAttackPhase(id).Success, Is.True);
        if (phase == MatchPhase.Cleanup) return;
        Assert.That(c.ResolveCleanupExchange(id, null).Success, Is.True);
        int count = c.GetRequiredCleanupDiscardCount(id).Value;
        var selected = c.ActivePlayer.GetCardsInZone(CardZone.Hand)
            .Take(count).Select(x => x.InstanceId).ToArray();
        Assert.That(c.ResolveMandatoryCleanup(id, selected).Success, Is.True);
        Assert.That(c.CurrentPhase, Is.EqualTo(MatchPhase.End));
    }

    [TestCase(MatchPhase.BeginDraw)]
    [TestCase(MatchPhase.EnergyPlacement)]
    [TestCase(MatchPhase.Attack)]
    [TestCase(MatchPhase.Cleanup)]
    [TestCase(MatchPhase.End)]
    public void TerminalHistory_AbortFromAnyActivePhasePublishesOnce(MatchPhase phase)
    {
        var c = StartMatch();
        EnterPhase(c, phase);
        var before = c.CreateGameplayHistorySnapshot();
        Assert.That(TerminalGameplayAssertions.Entries(c), Is.Empty);
        Assert.That(c.CanAbortMatch(), Is.True);
        Assert.That(c.GameplayEventCount, Is.EqualTo(before.Count));
        Assert.That(c.AbortMatch().Success, Is.True);
        var entry = TerminalGameplayAssertions.Aborted(c);
        Assert.That(entry.SequenceNumber, Is.GreaterThan(before.Count));
        var history = c.CreateGameplayHistorySnapshot().Events;
        Assert.That(history.Count(e => e.EventType == GameplayEventType.TurnCompleted ||
            e.EventType == GameplayEventType.RoundCompleted), Is.Zero);
        Assert.That(((PhaseChangedGameplayEventPayload)history.Last(e =>
            e.EventType == GameplayEventType.PhaseChanged).Payload).PreviousPhase,
            Is.EqualTo(phase.ToString()));
        Assert.That(before.Events.Any(e => e.EventType == GameplayEventType.MatchAborted), Is.False);
        TerminalGameplayAssertions.AssertFrozen(c);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TerminalHistory_InitializationAbortDoesNotFabricateStartOrPhase(bool dispose)
    {
        var c = CreateMatch();
        Assert.That(c.Match.TryBeginInitialization(), Is.True);
        if (dispose) c.Dispose();
        else Assert.That(c.AbortMatch().Success, Is.True);
        var entry = TerminalGameplayAssertions.Aborted(c, "InitializationAborted");
        Assert.That(entry.TurnNumber, Is.Zero);
        Assert.That(entry.RoundNumber, Is.Zero);
        Assert.That(c.GameplayEventCount, Is.EqualTo(1));
        TerminalGameplayAssertions.AssertFrozen(c);
    }

    [Test]
    public void TerminalHistory_UnstartedRejectedAndDisposalAreSilent()
    {
        var c = CreateMatch();
        Assert.That(c.CanAbortMatch(), Is.False);
        Assert.That(c.AbortMatch().Success, Is.False);
        Assert.That(c.Match.TryCompleteMatch(c.PlayerOne.PlayerId, VictoryReason.NowOrNever), Is.False);
        c.Dispose();
        Assert.That(c.GameplayEventCount, Is.Zero);
    }

    [Test]
    public void TerminalHistory_ActiveDisposalAbortsButDoesNotLoseHistory()
    {
        var c = StartMatch();
        Guid id = c.MatchId;
        c.Dispose();
        Assert.That(c.IsDisposed, Is.True);
        Assert.That(c.MatchId, Is.EqualTo(id));
        TerminalGameplayAssertions.Aborted(c);
        TerminalGameplayAssertions.AssertFrozen(c);
    }

    [Test]
    public void TerminalHistory_ResolvingAbortRejectedUntilRelease()
    {
        var c = StartMatch();
        Assert.That(c.Match.TryBeginResolution(), Is.True);
        try
        {
            int count = c.GameplayEventCount;
            Assert.That(c.AbortMatch().Success, Is.False);
            Assert.Throws<InvalidOperationException>(() => c.Dispose());
            Assert.That(c.GameplayEventCount, Is.EqualTo(count));
        }
        finally
        {
            Assert.That(c.Match.TryEndResolution(), Is.True);
        }
        Assert.That(c.AbortMatch().Success, Is.True);
        TerminalGameplayAssertions.Aborted(c);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TerminalHistory_ResourceVictoryUsesWinnerPositionNotPlayerId(bool firstWins)
    {
        var settings = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        var zones = new CardZoneManager();
        using var first = new PlayerState(31, settings.PlayerOneFighter, zones, new Random(1));
        using var second = new PlayerState(82, settings.PlayerTwoFighter, zones, new Random(2));
        using var c = new MatchController(settings, first, second);
        Assert.That(c.InitializeMatch().Success, Is.True);
        EnterPhase(c, MatchPhase.Attack);
        var winner = firstWins ? first : second;
        var loser = firstWins ? second : first;
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(damage.IsDefeated, Is.True);
        Assert.That(TerminalGameplayAssertions.Entries(c), Is.Empty);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        var entry = TerminalGameplayAssertions.Completed(c, winner, VictoryReason.DurabilityDepleted);
        var loss = c.CreateGameplayHistorySnapshot().Events.Single(e => e.EventType == GameplayEventType.DurabilityLost);
        Assert.That(loss.SequenceNumber, Is.LessThan(entry.SequenceNumber));
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.False);
        TerminalGameplayAssertions.AssertFrozen(c);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TerminalHistory_PendingResourceVictoryCanRetryOrAbort(bool abort)
    {
        var c = StartMatch();
        EnterPhase(c, MatchPhase.Attack);
        var winner = c.ActivePlayer;
        var loser = c.Match.GetOpponent(winner.PlayerId);
        var blocker = winner.GetCardsInZone(CardZone.DrawPile).First();
        Assert.That(c.ZoneManager.TryTransferCard(blocker.InstanceId, CardZone.DrawPile, CardZone.Resolving), Is.True);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).Outcome,
            Is.EqualTo(MatchCommandOutcome.VictoryResolutionRejected));
        Assert.That(c.HasPendingResourceVictory, Is.True);
        Assert.That(c.RetryPendingResourceVictory(loser.PlayerId).IsMatchCompleted, Is.False);
        Assert.That(TerminalGameplayAssertions.Entries(c), Is.Empty);
        if (abort)
        {
            Assert.That(c.AbortMatch().Success, Is.True);
            TerminalGameplayAssertions.Aborted(c);
        }
        else
        {
            Assert.That(c.ZoneManager.TryTransferCard(blocker.InstanceId, CardZone.Resolving, CardZone.DiscardPile), Is.True);
            Assert.That(c.RetryPendingResourceVictory(loser.PlayerId).IsMatchCompleted, Is.True);
            TerminalGameplayAssertions.Completed(c, winner, VictoryReason.DurabilityDepleted);
        }
        Assert.That(c.HasPendingVictory, Is.False);
        Assert.That(c.RetryPendingResourceVictory(loser.PlayerId).IsMatchCompleted, Is.False);
        TerminalGameplayAssertions.AssertFrozen(c);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TerminalHistory_DeckExhaustionWaitsForResolutionCleanup(bool pending)
    {
        var c = StartMatch();
        var loser = c.ActivePlayer;
        var winner = c.Match.GetOpponent(loser.PlayerId);
        foreach (var card in loser.GetCardsInZone(CardZone.DrawPile).ToArray())
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.DiscardPile), Is.True);
        loser.Durability.ApplyDamage(loser.Durability.CurrentDurability - 5);
        CardInstance blocker = null;
        if (pending)
        {
            blocker = winner.GetCardsInZone(CardZone.DrawPile).First();
            Assert.That(c.ZoneManager.TryTransferCard(blocker.InstanceId, CardZone.DrawPile,
                CardZone.Resolving), Is.True);
        }
        var result = c.ResolveBeginDraw(loser.PlayerId);
        if (pending)
        {
            Assert.That(result.IsMatchCompleted, Is.False);
            Assert.That(c.HasPendingBeginDrawVictory, Is.True);
            Assert.That(TerminalGameplayAssertions.Entries(c), Is.Empty);
            Assert.That(c.ZoneManager.TryTransferCard(blocker.InstanceId, CardZone.Resolving,
                CardZone.DiscardPile), Is.True);
            result = c.RetryPendingBeginDrawVictory(loser.PlayerId);
        }
        Assert.That(result.IsMatchCompleted, Is.True);
        var end = TerminalGameplayAssertions.Completed(c, winner, VictoryReason.DeckExhaustion);
        var loss = c.CreateGameplayHistorySnapshot().Events.Single(e => e.EventType == GameplayEventType.DurabilityLost);
        Assert.That(loss.SequenceNumber, Is.LessThan(end.SequenceNumber));
        Assert.That(c.RetryPendingBeginDrawVictory(loser.PlayerId).IsMatchCompleted, Is.False);
        TerminalGameplayAssertions.AssertFrozen(c);
    }

    [Test]
    public void TerminalHistory_CleanupExchangeVictoryPreservesDiscardBeforeTerminal()
    {
        var c = StartMatch();
        EnterPhase(c, MatchPhase.Cleanup);
        var loser = c.ActivePlayer;
        var winner = c.Match.GetOpponent(loser.PlayerId);
        foreach (var card in loser.GetCardsInZone(CardZone.DrawPile).ToArray())
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile,
                CardZone.DiscardPile), Is.True);
        loser.Durability.ApplyDamage(loser.Durability.CurrentDurability - 5);
        var selected = c.GetEligibleCleanupExchangeCards(loser.PlayerId)[0];
        var exchange = c.ResolveCleanupExchange(loser.PlayerId, selected.InstanceId);
        Assert.That(exchange.IsMatchCompleted, Is.True);
        Assert.That(exchange.ExchangeRecorded, Is.True);
        Assert.That(c.ZoneManager.GetZone(selected.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        var end = TerminalGameplayAssertions.Completed(c, winner, VictoryReason.DeckExhaustion);
        var discarded = c.CreateGameplayHistorySnapshot().Events.Single(e =>
            e.EventType == GameplayEventType.CardDiscarded &&
            ((CardGameplayEventPayload)e.Payload).CardInstanceId == selected.InstanceId);
        Assert.That(discarded.SequenceNumber, Is.LessThan(end.SequenceNumber));
        TerminalGameplayAssertions.AssertFrozen(c);
    }

    [Test]
    public void TerminalHistory_ActualTurnAndRoundTotalsSurviveTermination()
    {
        var c = StartMatch();
        for (int i = 0; i < 2; i++)
        {
            EnterPhase(c, MatchPhase.End);
            Assert.That(c.CompleteEndPhase(c.ActivePlayer.PlayerId).Success, Is.True);
        }
        Assert.That(c.TurnNumber, Is.EqualTo(3));
        Assert.That(c.RoundNumber, Is.EqualTo(2));
        EnterPhase(c, MatchPhase.Attack);
        var winner = c.ActivePlayer;
        var loser = c.Match.GetOpponent(winner.PlayerId);
        var damage = loser.ResourceResolver.TryApplyDamage(loser.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(loser, damage).IsMatchCompleted, Is.True);
        var end = TerminalGameplayAssertions.Completed(c, winner, VictoryReason.DurabilityDepleted);
        Assert.That(end.TurnNumber, Is.EqualTo(3));
        Assert.That(end.RoundNumber, Is.EqualTo(2));
    }

    [Test]
    public void TerminalHistory_IndependentControllersRetainIndependentHistory()
    {
        var first = StartMatch();
        var second = StartMatch();
        int count = second.GameplayEventCount;
        Assert.That(first.AbortMatch().Success, Is.True);
        TerminalGameplayAssertions.Aborted(first);
        Assert.That(second.MatchId, Is.Not.EqualTo(first.MatchId));
        Assert.That(TerminalGameplayAssertions.Entries(second), Is.Empty);
        Assert.That(second.GameplayEventCount, Is.EqualTo(count));
        Assert.That(second.IsActive, Is.True);
    }
}

public partial class AttackPhaseCommandTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void TerminalHistory_NowOrNeverOutcomePublishesOnlyMatchingVictory(bool matching)
    {
        try
        {
            EnterAttack(playerOne);
            var evidence = CreateAttempt(playerOne, 3, matching ? 3 : 4);
            Assert.That(TerminalGameplayAssertions.Entries(controller), Is.Empty);
            var result = controller.ResolveNowOrNeverOutcome(evidence);
            Assert.That(result.IsMatchCompleted, Is.EqualTo(matching));
            if (!matching)
            {
                Assert.That(result.FailedAttemptCompleted, Is.True);
                Assert.That(TerminalGameplayAssertions.Entries(controller), Is.Empty);
                return;
            }
            var end = TerminalGameplayAssertions.Completed(controller, playerOne, VictoryReason.NowOrNever);
            var outcome = controller.CreateGameplayHistorySnapshot().Events.Single(e =>
                e.EventType == GameplayEventType.NowOrNeverSucceeded);
            Assert.That(outcome.SequenceNumber, Is.LessThan(end.SequenceNumber));
            Assert.That(controller.ResolveNowOrNeverOutcome(evidence).Success, Is.False);
            Assert.That(TerminalGameplayAssertions.Entries(controller).Length, Is.EqualTo(1));
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void TerminalHistory_LethalAttackWaitsForCardAndSequenceFinalization()
    {
        var session = CreateCommittedCommandSequence();
        var attack = ResolveCommandAttempt(session, 0, effectDamageModifier: 10000);
        var blocker = RegisterCard(playerTwo, CardZone.Resolving, attackDefinition);
        var rejected = controller.FinalizeAttackAttempt(session, attack);
        bool noTerminal = TerminalGameplayAssertions.Entries(controller).Length == 0;
        bool removed = zones.TryTransferCard(blocker.InstanceId, CardZone.Resolving, CardZone.DiscardPile);
        var retry = controller.FinalizeAttackAttempt(session, attack);
        Assert.That(rejected.Success, Is.False);
        Assert.That(noTerminal, Is.True);
        Assert.That(removed, Is.True);
        Assert.That(retry.IsMatchCompleted, Is.True);
        var end = TerminalGameplayAssertions.Completed(controller, playerOne, VictoryReason.DurabilityDepleted);
        var closed = controller.CreateGameplayHistorySnapshot().Events.Single(e =>
            e.EventType == GameplayEventType.AttackSequenceCompleted);
        Assert.That(closed.SequenceNumber, Is.LessThan(end.SequenceNumber));
        int count = controller.GameplayEventCount;
        controller.FinalizeAttackAttempt(session, attack);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(count));
    }
}

public partial class MatchEffectAttackCostIntegrationTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void TerminalHistory_ReactionCancellationPrecedesAbortPublication(bool claim)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartReactionAuthorityMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        if (claim)
            Assert.That(c.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);
        Assert.That(c.AbortMatch().Success, Is.True);
        AssertLifecycleDrained(c, id, ReactionWindowCloseReason.Cancelled, 0);
        var end = TerminalGameplayAssertions.Aborted(c);
        var cancelled = c.CreateGameplayHistorySnapshot().Events.Single(e =>
            e.EventType == GameplayEventType.ReactionWindowCanceled);
        Assert.That(cancelled.SequenceNumber, Is.LessThan(end.SequenceNumber));
        TerminalGameplayAssertions.AssertFrozen(c);
    }

    [Test]
    public void TerminalHistory_VictoryCancelsOpenReactionBeforePublication()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartReactionAuthorityMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(c);
        var opponent = GetFinisherDefender(c);
        PrepareActualSpecialCard(c, owner, SpecialType.Flow);
        int id = OpenLifecycleOwnReaction(c, owner);
        var damage = opponent.ResourceResolver.TryApplyDamage(opponent.Durability.CurrentDurability);
        Assert.That(c.ResolveResourceVictory(opponent, damage).IsMatchCompleted, Is.True);
        AssertLifecycleDrained(c, id, ReactionWindowCloseReason.Cancelled, 0);
        var end = TerminalGameplayAssertions.Completed(c, owner, VictoryReason.DurabilityDepleted);
        var cancelled = c.CreateGameplayHistorySnapshot().Events.Single(e =>
            e.EventType == GameplayEventType.ReactionWindowCanceled);
        Assert.That(cancelled.SequenceNumber, Is.LessThan(end.SequenceNumber));
        TerminalGameplayAssertions.AssertFrozen(c);
    }

    [Test]
    public void TerminalHistory_FatalSpecialPublishesAfterDeferredReactionDrain()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartReactionAuthorityMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(c);
        var opponent = GetFinisherDefender(c);
        var card = PrepareActualSpecialCard(c, owner, SpecialType.DigDeep);
        foreach (CardZone zone in new[] { CardZone.DrawPile, CardZone.DiscardPile })
        {
            foreach (var item in owner.GetCardsInZone(zone).ToArray())
                Assert.That(c.ZoneManager.TryTransferCard(item.InstanceId, zone, CardZone.Hand), Is.True);
        }
        Assert.That(owner.Energy.AvailableEnergy, Is.Zero);
        owner.Durability.ApplyDamage(owner.Durability.CurrentDurability - 5);
        int id = OpenLifecycleOwnReaction(c, owner);
        Assert.That(c.Reactions.TryClaim(id, owner.PlayerId, 103d), Is.True);
        var selected = c.Reactions.TrySelectReactionChoice(id, owner.PlayerId,
            GetGregChoice(c.Reactions, id, owner, card));
        Assert.That(selected.IsMatchCompleted, Is.True);
        AssertLifecycleDrained(c, id, ReactionWindowCloseReason.Resolved, 1);
        var end = TerminalGameplayAssertions.Completed(c, opponent, VictoryReason.DeckExhaustion);
        var resolved = c.CreateGameplayHistorySnapshot().Events.Single(e =>
            e.EventType == GameplayEventType.ReactionResolved);
        Assert.That(resolved.SequenceNumber, Is.LessThan(end.SequenceNumber));
        Assert.That(c.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        int count = c.GameplayEventCount;
        Assert.That(c.ResolveReactionSpecialVictory(selected.Finalization).IsMatchCompleted, Is.False);
        Assert.That(c.ReactionScheduling.TryAdvanceAndConsume(104d), Is.True);
        Assert.That(c.GameplayEventCount, Is.EqualTo(count));
        TerminalGameplayAssertions.AssertFrozen(c);
    }
}
