using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchTurnPhaseGameplayEventTests : MatchFoundationIntegrationFixture
{
    // Phase/card streams share one global sequence. Compare the boundary
    // subsequence and independently verify the entire stream is contiguous.
    private static GameplayEvent[] Boundaries(MatchController controller) =>
        controller.CreateGameplayHistorySnapshot().Events.Where(e =>
            e.EventType == GameplayEventType.MatchStarted ||
            e.EventType == GameplayEventType.RoundStarted ||
            e.EventType == GameplayEventType.RoundCompleted ||
            e.EventType == GameplayEventType.TurnStarted ||
            e.EventType == GameplayEventType.TurnCompleted ||
            e.EventType == GameplayEventType.PhaseChanged).ToArray();

    private static int BoundaryCount(MatchController controller) =>
        Boundaries(controller).Length;

    private static int IndexOf(MatchController controller, PlayerState player) =>
        ReferenceEquals(controller.PlayerOne, player) ? 0 : 1;

    private static void AssertEvent(
        MatchController controller, int index, GameplayEventType type,
        int turn, int round, int? source = null,
        MatchPhase? previousPhase = null, MatchPhase? currentPhase = null)
    {
        var history = controller.CreateGameplayHistorySnapshot();
        var entry = Boundaries(controller)[index];
        Assert.That(history.Events.Select(e => e.SequenceNumber),
            Is.EqualTo(Enumerable.Range(1, history.Count).Select(i => (long)i)));
        Assert.That(entry.EventType, Is.EqualTo(type));
        Assert.That(entry.TurnNumber, Is.EqualTo(turn));
        Assert.That(entry.RoundNumber, Is.EqualTo(round));
        Assert.That(entry.SourcePlayerIndex, Is.EqualTo(source));
        Assert.That(entry.TargetPlayerIndex, Is.Null);

        if (type == GameplayEventType.PhaseChanged)
        {
            Assert.That(entry.Payload, Is.TypeOf<PhaseChangedGameplayEventPayload>());
            var phase = (PhaseChangedGameplayEventPayload)entry.Payload;
            Assert.That(phase.PreviousPhase, Is.EqualTo(previousPhase.ToString()));
            Assert.That(phase.CurrentPhase, Is.EqualTo(currentPhase.ToString()));
        }
        else if (type != GameplayEventType.MatchStarted)
        {
            Assert.That(entry.Payload, Is.Null);
        }
    }

    private static void AssertStartup(MatchController controller)
    {
        int owner = IndexOf(controller, controller.ActivePlayer);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(4));
        AssertEvent(controller, 0, GameplayEventType.MatchStarted, 0, 0);
        AssertEvent(controller, 1, GameplayEventType.RoundStarted, 1, 1);
        AssertEvent(controller, 2, GameplayEventType.TurnStarted, 1, 1, owner);
        AssertEvent(controller, 3, GameplayEventType.PhaseChanged, 1, 1, owner,
            MatchPhase.None, MatchPhase.BeginDraw);
    }

    private static void AssertPhase(
        MatchController controller, int index, MatchPhase before, MatchPhase after)
    {
        Assert.That(BoundaryCount(controller), Is.EqualTo(index + 1));
        Assert.That(controller.CurrentPhase, Is.EqualTo(after));
        AssertEvent(controller, index, GameplayEventType.PhaseChanged,
            controller.TurnNumber, controller.RoundNumber,
            IndexOf(controller, controller.ActivePlayer), before, after);
    }

    private static void PlayToEnd(MatchController controller)
    {
        int owner = controller.ActivePlayer.PlayerId;
        int index = BoundaryCount(controller);

        Assert.That(controller.ResolveBeginDraw(owner).Success, Is.True);
        AssertPhase(controller, index++, MatchPhase.BeginDraw, MatchPhase.EnergyPlacement);

        Assert.That(controller.CompleteEnergyPhase(owner).Success, Is.True);
        AssertPhase(controller, index++, MatchPhase.EnergyPlacement, MatchPhase.Attack);

        Assert.That(controller.CompleteAttackPhase(owner).Success, Is.True);
        AssertPhase(controller, index++, MatchPhase.Attack, MatchPhase.Cleanup);

        Assert.That(controller.ResolveCleanupExchange(owner, null).Success, Is.True);
        Assert.That(BoundaryCount(controller), Is.EqualTo(index));

        int required = controller.GetRequiredCleanupDiscardCount(owner).Value;
        int[] selection = controller.ActivePlayer.GetCardsInZone(CardZone.Hand)
            .OrderBy(card => card.InstanceId)
            .Take(required).Select(card => card.InstanceId).ToArray();

        Assert.That(controller.ResolveMandatoryCleanup(owner, selection).Success, Is.True);
        AssertPhase(controller, index, MatchPhase.Cleanup, MatchPhase.End);
    }

    private static int GetOpeningSeed(int openingIndex)
    {
        return Enumerable.Range(0, 1000)
            .First(seed => new Random(seed).Next(0, 2) == openingIndex);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void GameplayLifecycle_TwoTurnsPublishOrderedRoundAndTurnBoundaries(int openingIndex)
    {
        var controller = StartMatch(seed: GetOpeningSeed(openingIndex));
        Assert.That(IndexOf(controller, controller.OpeningPlayer), Is.EqualTo(openingIndex));
        AssertStartup(controller);

        var initialHistory = controller.CreateGameplayHistorySnapshot();
        int opponentIndex = 1 - openingIndex;
        PlayToEnd(controller);
        Assert.That(BoundaryCount(controller), Is.EqualTo(8));

        Assert.That(controller.CompleteEndPhase(controller.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(BoundaryCount(controller), Is.EqualTo(11));
        AssertEvent(controller, 8, GameplayEventType.TurnCompleted, 1, 1, openingIndex);
        AssertEvent(controller, 9, GameplayEventType.TurnStarted, 2, 1, opponentIndex);
        AssertEvent(controller, 10, GameplayEventType.PhaseChanged, 2, 1, opponentIndex,
            MatchPhase.End, MatchPhase.BeginDraw);

        PlayToEnd(controller);
        Assert.That(BoundaryCount(controller), Is.EqualTo(15));

        Assert.That(controller.CompleteEndPhase(controller.ActivePlayer.PlayerId).Success, Is.True);
        Assert.That(BoundaryCount(controller), Is.EqualTo(20));
        AssertEvent(controller, 15, GameplayEventType.TurnCompleted, 2, 1, opponentIndex);
        AssertEvent(controller, 16, GameplayEventType.RoundCompleted, 2, 1);
        AssertEvent(controller, 17, GameplayEventType.RoundStarted, 3, 2);
        AssertEvent(controller, 18, GameplayEventType.TurnStarted, 3, 2, openingIndex);
        AssertEvent(controller, 19, GameplayEventType.PhaseChanged, 3, 2, openingIndex,
            MatchPhase.End, MatchPhase.BeginDraw);

        Assert.That(controller.TurnNumber, Is.EqualTo(3));
        Assert.That(controller.RoundNumber, Is.EqualTo(2));
        Assert.That(initialHistory.Count, Is.EqualTo(4));
        Assert.That(initialHistory.Events[3].EventType, Is.EqualTo(GameplayEventType.PhaseChanged));
    }

    [Test]
    public void GameplayLifecycle_RejectedCommandsAndStateTransitionsDoNotPublish()
    {
        var controller = StartMatch();
        AssertStartup(controller);
        int owner = controller.ActivePlayer.PlayerId;
        int opponent = controller.Match.GetOpponent(owner).PlayerId;

        Assert.That(controller.InitializeMatch().Success, Is.False);
        Assert.That(controller.ResolveBeginDraw(opponent).Success, Is.False);
        Assert.That(controller.CompleteEnergyPhase(owner).Success, Is.False);
        Assert.That(controller.CompleteEndPhase(owner).Success, Is.False);
        Assert.That(controller.Match.TryAdvancePhase(MatchPhase.Attack), Is.False);
        Assert.That(controller.Match.TryBeginNextTurn(opponent, 2, 1), Is.False);
        Assert.That(BoundaryCount(controller), Is.EqualTo(4));

        Assert.That(controller.Match.TryBeginResolution(), Is.True);
        Assert.That(controller.Match.TryAdvancePhase(MatchPhase.EnergyPlacement), Is.False);
        Assert.That(BoundaryCount(controller), Is.EqualTo(4));
        Assert.That(controller.Match.TryEndResolution(), Is.True);

        Assert.That(controller.ResolveBeginDraw(owner).Success, Is.True);
        Assert.That(controller.ResolveBeginDraw(owner).Success, Is.False);
        Assert.That(BoundaryCount(controller), Is.EqualTo(5));
        Assert.That(controller.CompleteEnergyPhase(owner).Success, Is.True);
        Assert.That(controller.CompleteEnergyPhase(owner).Success, Is.False);
        Assert.That(BoundaryCount(controller), Is.EqualTo(6));
    }

    [Test]
    public void GameplayLifecycle_RejectedEndAndRetryDoNotDuplicateBoundaries()
    {
        var controller = StartMatch();
        PlayToEnd(controller);
        int owner = controller.ActivePlayer.PlayerId;
        int opponent = controller.Match.GetOpponent(owner).PlayerId;
        int count = BoundaryCount(controller);

        Assert.That(controller.Match.TryBeginNextTurn(owner, 2, 1), Is.False);
        Assert.That(controller.Match.TryBeginNextTurn(opponent, 3, 1), Is.False);
        Assert.That(controller.Match.TryBeginNextTurn(opponent, 2, 2), Is.False);
        Assert.That(controller.CompleteEndPhase(opponent).Success, Is.False);
        Assert.That(BoundaryCount(controller), Is.EqualTo(count));

        Assert.That(controller.CompleteEndPhase(owner).Success, Is.True);
        Assert.That(controller.CompleteEndPhase(owner).Success, Is.False);
        Assert.That(BoundaryCount(controller), Is.EqualTo(count + 3));
    }

    [Test]
    public void GameplayLifecycle_AbortPublishesExitWithoutEndingTurnOrRound()
    {
        var controller = StartMatch();
        int owner = IndexOf(controller, controller.ActivePlayer);

        Assert.That(controller.AbortMatch().Success, Is.True);
        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Aborted));
        Assert.That(BoundaryCount(controller), Is.EqualTo(5));
        AssertEvent(controller, 4, GameplayEventType.PhaseChanged, 1, 1, owner,
            MatchPhase.BeginDraw, MatchPhase.None);
        Assert.That(controller.AbortMatch().Success, Is.False);
        Assert.That(BoundaryCount(controller), Is.EqualTo(5));
    }

    [Test]
    public void GameplayLifecycle_CompletionPublishesExitWithoutEndingTurnOrRound()
    {
        var controller = StartMatch();
        int index = IndexOf(controller, controller.ActivePlayer);
        int owner = controller.ActivePlayer.PlayerId;

        Assert.That(controller.ResolveBeginDraw(owner).Success, Is.True);
        Assert.That(controller.CompleteEnergyPhase(owner).Success, Is.True);
        // Exercise the authoritative terminal commit directly; victory evidence
        // and NowOrNever resolution are already tested by their own suites.
        Assert.That(controller.Match.TryCompleteMatch(owner, VictoryReason.NowOrNever), Is.True);
        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Completed));
        Assert.That(BoundaryCount(controller), Is.EqualTo(7));
        AssertEvent(controller, 6, GameplayEventType.PhaseChanged, 1, 1, index,
            MatchPhase.Attack, MatchPhase.None);
        Assert.That(controller.Match.TryCompleteMatch(owner, VictoryReason.NowOrNever), Is.False);
        Assert.That(BoundaryCount(controller), Is.EqualTo(7));
    }

    [Test]
    public void GameplayLifecycle_NonstandardPlayerIdsUseParticipantIndexes()
    {
        var settings = CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123);
        var zones = new CardZoneManager();
        using var first = new PlayerState(31, settings.PlayerOneFighter, zones, new Random(1));
        using var second = new PlayerState(82, settings.PlayerTwoFighter, zones, new Random(2));
        using var controller = new MatchController(settings, first, second);

        Assert.That(controller.InitializeMatch().Success, Is.True);
        AssertStartup(controller);
        PlayToEnd(controller);
        int previous = IndexOf(controller, controller.ActivePlayer);
        Assert.That(controller.CompleteEndPhase(controller.ActivePlayer.PlayerId).Success, Is.True);
        AssertEvent(controller, 8, GameplayEventType.TurnCompleted, 1, 1, previous);
        AssertEvent(controller, 9, GameplayEventType.TurnStarted, 2, 1, 1 - previous);
    }

    [Test]
    public void GameplayLifecycle_InitializationAbortDoesNotInventPhaseExit()
    {
        var controller = CreateMatch();
        Assert.That(controller.Match.TryBeginInitialization(), Is.True);
        Assert.That(controller.Match.TryAbortMatch(), Is.True);
        Assert.That(BoundaryCount(controller), Is.Zero);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(1));
        Assert.That(controller.CreateGameplayHistorySnapshot().Events.Single().EventType,
            Is.EqualTo(GameplayEventType.MatchAborted));
    }
}
