using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    private GameplayEvent[] NowOrNeverHistory()
        => controller.CreateGameplayHistorySnapshot().Events
            .Where(e => e.Payload is NowOrNeverGameplayEventPayload).ToArray();

    private void AssertNowOrNeverCoordinates(GameplayEvent entry, NowOrNeverCommitment commitment)
    {
        Assert.That(entry.TurnNumber, Is.EqualTo(commitment.TurnNumber));
        Assert.That(entry.RoundNumber, Is.EqualTo(commitment.RoundNumber));
        int source = commitment.PlayerId == playerOne.PlayerId ? 0 : 1;
        Assert.That(entry.SourcePlayerIndex, Is.EqualTo(source));
        Assert.That(entry.TargetPlayerIndex, Is.EqualTo(1 - source));
        Assert.That(((NowOrNeverGameplayEventPayload)entry.Payload).AttemptId,
            Is.EqualTo((long)commitment.TurnNumber));
    }

    private void AssertNowOrNeverAttempt(GameplayEvent entry, NowOrNeverCommitment commitment)
    {
        AssertNowOrNeverCoordinates(entry, commitment);
        Assert.That(entry.EventType, Is.EqualTo(GameplayEventType.NowOrNeverAttempted));
        var payload = (NowOrNeverGameplayEventPayload)entry.Payload;
        Assert.That(payload.AttemptId, Is.GreaterThan(0));
        Assert.That(payload.EnergySpent, Is.Zero);
        Assert.That(payload.HasDiceResults, Is.False);
        Assert.That(payload.FirstDiceRoll, Is.Null);
        Assert.That(payload.SecondDiceRoll, Is.Null);
        Assert.That(payload.DiceMatch, Is.Null);
    }

    private void AssertNowOrNeverResult(GameplayEvent entry, NowOrNeverExecution execution)
    {
        AssertNowOrNeverCoordinates(entry, execution.Commitment);
        Assert.That(entry.EventType, Is.EqualTo(execution.HasMatchingDice
            ? GameplayEventType.NowOrNeverSucceeded : GameplayEventType.NowOrNeverFailed));
        var payload = (NowOrNeverGameplayEventPayload)entry.Payload;
        Assert.That(payload.EnergySpent, Is.EqualTo(execution.EnergySpent));
        Assert.That(payload.HasDiceResults, Is.True);
        Assert.That(payload.FirstDiceRoll, Is.EqualTo(execution.FirstDie));
        Assert.That(payload.SecondDiceRoll, Is.EqualTo(execution.SecondDie));
        Assert.That(payload.DiceMatch, Is.EqualTo(execution.HasMatchingDice));
    }

    private static DiceService NowOrNeverHistoryDice(bool matching)
    {
        for (int seed = 1; seed <= 1024; seed++)
        {
            var candidate = new DiceService(new RandomService(seed));
            if (candidate.RollTwoD6().HasMatchingDice == matching)
                return new DiceService(new RandomService(seed));
        }

        throw new InvalidOperationException("Could not find requested test dice outcome.");
    }

    [TestCase(true, 2)]
    [TestCase(false, 6)]
    public void NowOrNeverHistory_CommitmentPublishesBeforeCostAndDice(bool firstPlayer, int energy)
    {
        var owner = firstPlayer ? playerOne : playerTwo;
        try
        {
            var commitment = CreateNowOrNeverExecutionCommitment(owner, energy);
            var entry = NowOrNeverHistory().Single();
            AssertNowOrNeverAttempt(entry, commitment);
            Assert.That(owner.Energy.AvailableEnergy, Is.EqualTo(energy));
            Assert.That(commitment.Execution, Is.Null);
            var played = controller.CreateGameplayHistorySnapshot().Events.Single(e =>
                e.EventType == GameplayEventType.CardPlayed &&
                ((CardGameplayEventPayload)e.Payload).CardInstanceId == commitment.CardInstanceId);
            Assert.That(played.SequenceNumber, Is.LessThan(entry.SequenceNumber));

            Assert.That(controller.NowOrNeverCommitments.TryCommit(owner.PlayerId,
                commitment.CardInstanceId).Success, Is.False);
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(1));
            Assert.That(controller.RetryCommittedNowOrNeverResolution(owner.PlayerId,
                commitment).Success, Is.True);
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(2));
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [TestCase(true, true, 2)]
    [TestCase(true, false, 6)]
    [TestCase(false, true, 6)]
    [TestCase(false, false, 2)]
    public void NowOrNeverHistory_FinalizedOutcomeUsesActualDiceAndCost(
        bool matching, bool firstPlayer, int energy)
    {
        var owner = firstPlayer ? playerOne : playerTwo;
        try
        {
            var commitment = CreateNowOrNeverExecutionCommitment(owner, energy);
            var resolver = new NowOrNeverExecutionResolver(controller.NowOrNeverCommitments,
                NowOrNeverHistoryDice(matching));
            var executed = resolver.TryExecute(commitment);
            Assert.That(executed.Success, Is.True);
            Assert.That(executed.Execution.HasMatchingDice, Is.EqualTo(matching));
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(1));
            var spent = controller.CreateGameplayHistorySnapshot().Events
                .Single(e => e.EventType == GameplayEventType.EnergySpent);

            var result = controller.RetryCommittedNowOrNeverResolution(owner.PlayerId, commitment);
            Assert.That(result.Success, Is.True);
            Assert.That(result.Execution, Is.SameAs(executed.Execution));
            Assert.That(result.ExecutionResult.HasValue, Is.False);
            Assert.That(result.IsMatchCompleted, Is.EqualTo(matching));
            Assert.That(result.FailedAttemptCompleted, Is.EqualTo(!matching));

            var entries = NowOrNeverHistory();
            Assert.That(entries.Length, Is.EqualTo(2));
            AssertNowOrNeverAttempt(entries[0], commitment);
            AssertNowOrNeverResult(entries[1], executed.Execution);
            Assert.That(entries[0].SequenceNumber, Is.LessThan(spent.SequenceNumber));
            Assert.That(spent.SequenceNumber, Is.LessThan(entries[1].SequenceNumber));
            var history = controller.CreateGameplayHistorySnapshot().Events;
            var cardResolved = history.Single(e => e.EventType == GameplayEventType.CardResolved &&
                ((CardGameplayEventPayload)e.Payload).CardInstanceId == commitment.CardInstanceId);
            Assert.That(cardResolved.SequenceNumber, Is.LessThan(entries[1].SequenceNumber));
            var phase = history.Last(e => e.EventType == GameplayEventType.PhaseChanged);
            Assert.That(entries[1].SequenceNumber, Is.LessThan(phase.SequenceNumber));
            Assert.That(history.Last().EventType, Is.EqualTo(matching
                ? GameplayEventType.MatchCompleted : GameplayEventType.PhaseChanged));
            Assert.That(owner.Energy.AvailableEnergy, Is.Zero);
            Assert.That(zones.GetZone(commitment.CardInstanceId), Is.EqualTo(CardZone.DiscardPile));

            int count = controller.GameplayEventCount;
            Assert.That(controller.RetryCommittedNowOrNeverResolution(owner.PlayerId,
                commitment).Success, Is.False);
            controller.ResolveNowOrNeverOutcome(result.Evidence);
            Assert.That(controller.GameplayEventCount, Is.EqualTo(count));
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NowOrNeverHistory_RejectedDeclarationAndQueriesAreSilent(bool wrongPlayer)
    {
        var card = PrepareNowOrNeverPlay(playerOne, wrongPlayer ? 2 : 1);
        var owner = playerOne;
        if (wrongPlayer)
        {
            owner = playerTwo;
            card = RegisterCard(owner, CardZone.Hand, nowOrNeverDefinition);
            RegisterCard(owner, CardZone.Energy);
            RegisterCard(owner, CardZone.Energy);
        }

        int before = controller.GameplayEventCount;
        Assert.That(controller.CanDeclareNowOrNever(owner.PlayerId, card.InstanceId), Is.False);
        Assert.That(controller.PlayNowOrNever(owner.PlayerId, card.InstanceId).Success, Is.False);
        Assert.That(controller.GameplayEventCount, Is.EqualTo(before));
        Assert.That(NowOrNeverHistory(), Is.Empty);
    }

    [Test]
    public void NowOrNeverHistory_BlockedFinalizationPublishesOnlyAfterRetry()
    {
        CardInstance extra = null;
        try
        {
            var commitment = CreateExecutedNowOrNever(playerOne);
            extra = RegisterCard(playerTwo, CardZone.Resolving, attackDefinition);
            var rejected = controller.RetryCommittedNowOrNeverResolution(playerOne.PlayerId, commitment);
            Assert.That(rejected.Success, Is.False);
            Assert.That(rejected.FinalizationResult.Value.Outcome,
                Is.EqualTo(NowOrNeverFinalizationOutcome.OtherResolutionPending));
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(1));
            Assert.That(zones.TryTransferCard(extra.InstanceId,
                CardZone.Resolving, CardZone.DiscardPile), Is.True);

            var result = controller.RetryCommittedNowOrNeverResolution(playerOne.PlayerId, commitment);
            Assert.That(result.Success, Is.True);
            Assert.That(result.ExecutionResult.HasValue, Is.False);
            var entries = NowOrNeverHistory();
            Assert.That(entries.Length, Is.EqualTo(2));
            AssertNowOrNeverResult(entries[1], commitment.Execution);
            Assert.That(controller.NowOrNeverFinalizations.TryFinalize(commitment).Success, Is.False);
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(2));
        }
        finally
        {
            if (extra != null && zones.GetZone(extra.InstanceId) == CardZone.Resolving)
                zones.TryTransferCard(extra.InstanceId, CardZone.Resolving, CardZone.DiscardPile);
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void NowOrNeverHistory_ExecutionReportsActualRemainingEnergyNotCommitmentEstimate()
    {
        try
        {
            var commitment = CreateNowOrNeverExecutionCommitment(playerOne, 3);
            AssertNowOrNeverAttempt(NowOrNeverHistory().Single(), commitment);
            Assert.That(playerOne.ResourceResolver.TrySpendEnergy(1).Success, Is.True);
            var result = controller.RetryCommittedNowOrNeverResolution(playerOne.PlayerId, commitment);
            Assert.That(result.Success, Is.True);
            Assert.That(result.Execution.EnergySpent, Is.EqualTo(2));
            AssertNowOrNeverResult(NowOrNeverHistory().Last(), result.Execution);
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(2));
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void NowOrNeverHistory_AbortedCommitmentDoesNotFabricateDiceOutcome()
    {
        try
        {
            var commitment = CreateNowOrNeverExecutionCommitment(playerOne);
            Assert.That(playerOne.ResourceResolver.TrySpendEnergy(1).Success, Is.True);
            var result = controller.RetryCommittedNowOrNeverResolution(playerOne.PlayerId, commitment);
            Assert.That(result.AbortedAttemptCompleted, Is.True);
            Assert.That(result.WasExecuted, Is.False);
            Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
            Assert.That(zones.GetZone(commitment.CardInstanceId), Is.EqualTo(CardZone.DiscardPile));
            AssertNowOrNeverAttempt(NowOrNeverHistory().Single(), commitment);
            Assert.That(controller.NowOrNeverFinalizations.TryFinalize(commitment).Success, Is.False);
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(1));
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void NowOrNeverHistory_FinalizedEvidenceReplayDoesNotCreateAnotherOutcome()
    {
        try
        {
            var commitment = CreateNowOrNeverExecutionCommitment(playerOne);
            var resolver = new NowOrNeverExecutionResolver(controller.NowOrNeverCommitments,
                NowOrNeverHistoryDice(false));
            Assert.That(resolver.TryExecute(commitment).Success, Is.True);
            var final = controller.NowOrNeverFinalizations.TryFinalize(commitment);
            Assert.That(final.Success, Is.True);
            var genuine = final.Finalization.VictoryEvidence;
            var fake = new NowOrNeverVictoryEvidence(genuine.Match, genuine.PlayerId,
                genuine.TurnNumber, genuine.Card, genuine.CostResult,
                genuine.FirstDie, genuine.SecondDie);
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(2));
            Assert.That(controller.ResolveNowOrNeverOutcome(fake).Success, Is.False);
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(2));
            Assert.That(controller.ResolveNowOrNeverOutcome(genuine).Success, Is.True);
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(2));
            Assert.That(controller.ResolveNowOrNeverOutcome(genuine).Success, Is.False);
            Assert.That(NowOrNeverHistory().Length, Is.EqualTo(2));
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void NowOrNeverHistory_LaterTurnHasDistinctAttemptIdentity()
    {
        try
        {
            EnterAttack(playerOne);
            var first = CreateAttempt(playerOne, 1, 2);
            Assert.That(controller.ResolveNowOrNeverOutcome(first).FailedAttemptCompleted, Is.True);
            Assert.That(controller.ResolveCleanupExchange(playerOne.PlayerId, null).Success, Is.True);
            int required = controller.GetRequiredCleanupDiscardCount(playerOne.PlayerId).Value;
            var selected = controller.GetEligibleMandatoryCleanupCards(playerOne.PlayerId)
                .Take(required).Select(card => card.InstanceId).ToArray();
            Assert.That(controller.ResolveMandatoryCleanup(playerOne.PlayerId, selected).Success, Is.True);
            Assert.That(controller.CompleteEndPhase(playerOne.PlayerId).Success, Is.True);

            RegisterCard(playerTwo, CardZone.DrawPile);
            RegisterCard(playerTwo, CardZone.DrawPile);
            Assert.That(controller.ResolveBeginDraw(playerTwo.PlayerId).Success, Is.True);
            Assert.That(controller.CompleteEnergyPhase(playerTwo.PlayerId).Success, Is.True);

            var second = CreateAttempt(playerTwo, 3, 4);
            Assert.That(controller.ResolveNowOrNeverOutcome(second).FailedAttemptCompleted, Is.True);
            var entries = NowOrNeverHistory();
            Assert.That(entries.Select(e => e.EventType), Is.EqualTo(new[]
            {
                GameplayEventType.NowOrNeverAttempted, GameplayEventType.NowOrNeverFailed,
                GameplayEventType.NowOrNeverAttempted, GameplayEventType.NowOrNeverFailed
            }));
            var ids = entries.Select(e => ((NowOrNeverGameplayEventPayload)e.Payload).AttemptId).ToArray();
            Assert.That(ids[0], Is.EqualTo(ids[1]));
            Assert.That(ids[2], Is.EqualTo(ids[3]));
            Assert.That(ids[2], Is.GreaterThan(ids[0]));
            Assert.That(entries[0].SourcePlayerIndex, Is.EqualTo(0));
            Assert.That(entries[2].SourcePlayerIndex, Is.EqualTo(1));
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void NowOrNeverHistory_DetachedResolversDoNotFeedMatchPipeline()
    {
        try
        {
            var card = PrepareNowOrNeverPlay(playerOne, 2);
            var evidence = NowOrNeverTestAttempt.CreateFinalized(controller.PhaseManager,
                playerOne, card, 1, 2);
            Assert.That(evidence.HasMatchingDice, Is.False);
            Assert.That(controller.IsResolving, Is.False);
            Assert.That(NowOrNeverHistory(), Is.Empty);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }
}

public partial class MatchEffectAttackCostIntegrationTests
{
    [Test]
    public void NowOrNeverHistory_ReactionAwareProcessorPublishesOnlyOneAttemptAndOutcome()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var c = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(c);
        var card = owner.GetCardsInZone(CardZone.Hand).Concat(owner.GetCardsInZone(CardZone.DrawPile))
            .First(item => item.CardType == CardType.NowOrNever);
        if (c.ZoneManager.GetZone(card.InstanceId) == CardZone.DrawPile)
            Assert.That(c.ZoneManager.TryTransferCard(card.InstanceId,
                CardZone.DrawPile, CardZone.Hand), Is.True);
        PrepareEnergy(c, owner, 2);

        var processor = c.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var command = processor.GetLegalActions(owner.PlayerId).Commands.Single(candidate =>
            candidate.Type == GameCommandType.PlayNowOrNever &&
            candidate.CardInstanceId == card.InstanceId);
        Assert.That(c.CreateGameplayHistorySnapshot().Events
            .Count(e => e.Payload is NowOrNeverGameplayEventPayload), Is.Zero);
        var result = processor.Submit(owner.PlayerId, command, 102d);
        Assert.That(result.Success, Is.True);
        var entries = c.CreateGameplayHistorySnapshot().Events
            .Where(e => e.Payload is NowOrNeverGameplayEventPayload).ToArray();
        Assert.That(entries.Length, Is.EqualTo(2));
        Assert.That(entries[0].EventType, Is.EqualTo(GameplayEventType.NowOrNeverAttempted));
        var outcome = (NowOrNeverGameplayEventPayload)entries[1].Payload;
        Assert.That(outcome.EnergySpent, Is.EqualTo(2));
        Assert.That(outcome.HasDiceResults, Is.True);
        Assert.That(outcome.AttemptId, Is.EqualTo(
            ((NowOrNeverGameplayEventPayload)entries[0].Payload).AttemptId));
        Assert.That(entries[1].EventType, Is.EqualTo(outcome.DiceMatch == true
            ? GameplayEventType.NowOrNeverSucceeded : GameplayEventType.NowOrNeverFailed));
        int before = c.GameplayEventCount;
        Assert.That(processor.Submit(owner.PlayerId, command, 103d).Success, Is.False);
        Assert.That(c.GameplayEventCount, Is.EqualTo(before));
    }
}
