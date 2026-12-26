using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    private CardInstance PrepareNowOrNeverPlay(
        PlayerState player,
        int energyCount)
    {
        EnterAttack(player);

        for (int i = 0; i < energyCount; i++)
        {
            RegisterCard(player, CardZone.Energy);
        }

        return RegisterCard(
            player,
            CardZone.Hand,
            nowOrNeverDefinition);
    }

    [TestCase(true, 2)]
    [TestCase(true, 6)]
    [TestCase(false, 2)]
    [TestCase(false, 6)]
    public void PlayNowOrNever_ValidDeclaration_CompletesLifecycle(
        bool playerOneStarts,
        int energyCount)
    {
        PlayerState player =
            playerOneStarts ? playerOne : playerTwo;

        try
        {
            CardInstance card =
                PrepareNowOrNeverPlay(
                    player,
                    energyCount);

            var result =
                controller.PlayNowOrNever(
                    player.PlayerId,
                    card.InstanceId);

            Assert.IsTrue(result.Success);

            Assert.IsTrue(result.WasCommitted);
            Assert.IsTrue(result.WasExecuted);
            Assert.IsTrue(result.WasFinalized);
            Assert.IsFalse(result.WasAborted);

            Assert.IsTrue(
                result.CommitmentResult.Value.Success);

            Assert.IsTrue(
                result.ExecutionResult.Value.Success);

            Assert.IsTrue(
                result.FinalizationResult.Value.Success);

            Assert.AreSame(
                result.Finalization,
                controller.Match
                    .LatestNowOrNeverFinalization);

            Assert.AreSame(
                result.Finalization.VictoryEvidence,
                result.Evidence);

            Assert.AreEqual(
                energyCount,
                result.Execution.EnergySpent);

            Assert.AreEqual(
                0,
                player.Energy.AvailableEnergy);

            Assert.AreEqual(
                CardZone.DiscardPile,
                zones.GetZone(card.InstanceId));

            Assert.IsFalse(controller.IsResolving);
            Assert.IsFalse(controller.IsExecutingCommand);

            Assert.IsFalse(
                controller.HasPendingNowOrNeverResolution);

            if (result.Execution.HasMatchingDice)
            {
                Assert.IsTrue(result.IsMatchCompleted);
                Assert.AreSame(player, controller.Winner);

                Assert.AreEqual(
                    VictoryReason.NowOrNever,
                    controller.VictoryReason);
            }
            else
            {
                Assert.IsTrue(result.FailedAttemptCompleted);

                Assert.AreEqual(
                    MatchPhase.Cleanup,
                    controller.CurrentPhase);

                Assert.IsTrue(
                    controller.PhaseManager
                        .FailedNowOrNeverThisTurn);

                Assert.IsFalse(
                    controller.PhaseManager
                        .CanOfferCleanupExchange(
                            player.PlayerId));
            }
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void PlayNowOrNever_InsufficientEnergy_IsRejected()
    {
        CardInstance card =
            PrepareNowOrNeverPlay(playerOne, 1);

        var result =
            controller.PlayNowOrNever(
                playerOne.PlayerId,
                card.InstanceId);

        Assert.IsFalse(result.Success);
        Assert.IsFalse(result.WasCommitted);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            result.Outcome);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(card.InstanceId));

        Assert.AreEqual(
            1,
            playerOne.Energy.AvailableEnergy);

        Assert.IsFalse(controller.IsResolving);
    }

    [Test]
    public void PlayNowOrNever_WrongPlayer_IsRejected()
    {
        PrepareNowOrNeverPlay(playerOne, 2);

        CardInstance card =
            RegisterCard(
                playerTwo,
                CardZone.Hand,
                nowOrNeverDefinition);

        RegisterCard(playerTwo, CardZone.Energy);
        RegisterCard(playerTwo, CardZone.Energy);

        var result =
            controller.PlayNowOrNever(
                playerTwo.PlayerId,
                card.InstanceId);

        Assert.IsFalse(result.Success);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(card.InstanceId));

        Assert.AreEqual(
            2,
            playerTwo.Energy.AvailableEnergy);

        Assert.IsFalse(controller.IsResolving);
    }

    [Test]
    public void PlayNowOrNever_OrdinaryCommitment_IsRejected()
    {
        CardInstance card =
            PrepareNowOrNeverPlay(playerOne, 2);

        RecordTestAttackCommitment(
            AttackCommitmentKind.OrdinarySequence);

        var result =
            controller.PlayNowOrNever(
                playerOne.PlayerId,
                card.InstanceId);

        Assert.IsFalse(result.Success);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(card.InstanceId));

        Assert.AreEqual(
            2,
            playerOne.Energy.AvailableEnergy);
    }

    [Test]
    public void PlayNowOrNever_SecondDeclaration_IsRejected()
    {
        try
        {
            CardInstance first =
                PrepareNowOrNeverPlay(playerOne, 2);

            CardInstance second =
                RegisterCard(
                    playerOne,
                    CardZone.Hand,
                    nowOrNeverDefinition);

            Assert.IsTrue(
                controller.PlayNowOrNever(
                    playerOne.PlayerId,
                    first.InstanceId).Success);

            var result =
                controller.PlayNowOrNever(
                    playerOne.PlayerId,
                    second.InstanceId);

            Assert.IsFalse(result.Success);

            Assert.AreEqual(
                CardZone.Hand,
                zones.GetZone(second.InstanceId));

            Assert.AreEqual(
                0,
                playerOne.Energy.AvailableEnergy);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void PlayNowOrNever_ReentrantCommands_AreRejected()
    {
        try
        {
            CardInstance card =
                PrepareNowOrNeverPlay(playerOne, 2);

            bool zoneAttempted = false;
            bool resourceAttempted = false;

            NowOrNeverCommandResult zoneResult = null;
            NowOrNeverCommandResult resourceResult = null;

            zones.OnTransactionCommitted += changes =>
            {
                if (zoneAttempted ||
                    !controller.Match
                        .HasCommittedNowOrNeverThisTurn)
                {
                    return;
                }

                zoneAttempted = true;

                zoneResult =
                    controller.PlayNowOrNever(
                        playerOne.PlayerId,
                        card.InstanceId);
            };

            playerOne.ResourceResolver
                .OnResourceTransactionCommitted += transaction =>
                {
                    if (resourceAttempted ||
                        transaction.Type !=
                            ResourceTransactionType
                                .NowOrNeverCost)
                    {
                        return;
                    }

                    resourceAttempted = true;

                    resourceResult =
                        controller.PlayNowOrNever(
                            playerOne.PlayerId,
                            card.InstanceId);
                };

            var result =
                controller.PlayNowOrNever(
                    playerOne.PlayerId,
                    card.InstanceId);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(zoneAttempted);
            Assert.IsTrue(resourceAttempted);

            Assert.AreEqual(
                MatchCommandOutcome.CommandInProgress,
                zoneResult.Outcome);

            Assert.AreEqual(
                MatchCommandOutcome.CommandInProgress,
                resourceResult.Outcome);

            Assert.IsFalse(controller.IsExecutingCommand);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void ResolveNowOrNeverOutcome_SubstitutedEvidence_IsRejected()
    {
        try
        {
            var commitment =
                CreateExecutedNowOrNever(playerOne);

            var finalized =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.IsTrue(finalized.Success);

            var authentic =
                finalized.Finalization.VictoryEvidence;

            var substituted =
                new NowOrNeverVictoryEvidence(
                    authentic.Match,
                    authentic.PlayerId,
                    authentic.TurnNumber,
                    authentic.Card,
                    authentic.CostResult,
                    authentic.FirstDie,
                    authentic.SecondDie);

            var rejected =
                controller.ResolveNowOrNeverOutcome(
                    substituted);

            Assert.AreEqual(
                MatchCommandOutcome
                    .VictoryResolutionRejected,
                rejected.Outcome);

            Assert.AreEqual(
                VictoryResolutionOutcome.InvalidEvidence,
                rejected.VictoryResult.Outcome);

            Assert.IsFalse(
                controller.HasPendingNowOrNeverResolution);

            Assert.IsTrue(controller.IsActive);

            var accepted =
                controller.ResolveNowOrNeverOutcome(
                    authentic);

            Assert.IsTrue(accepted.Success);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void RetryCommittedNowOrNever_UnexecutedCommitment_Executes()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            var result =
                controller.RetryCommittedNowOrNeverResolution(
                    playerOne.PlayerId,
                    commitment);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(result.WasExecuted);
            Assert.IsTrue(result.WasFinalized);

            Assert.AreEqual(
                2,
                result.Execution.EnergySpent);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void RetryCommittedNowOrNever_ExecutedAttempt_PreservesDice(
        bool matchingDice)
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            int selectedSeed = -1;

            for (int seed = 1; seed <= 1024; seed++)
            {
                var candidate =
                    new DiceService(
                        new RandomService(seed));

                if (candidate.RollTwoD6()
                        .HasMatchingDice == matchingDice)
                {
                    selectedSeed = seed;
                    break;
                }
            }

            Assert.Greater(selectedSeed, 0);

            var resolver =
                new NowOrNeverExecutionResolver(
                    controller.NowOrNeverCommitments,
                    new DiceService(
                        new RandomService(selectedSeed)));

            var executed =
                resolver.TryExecute(commitment);

            Assert.IsTrue(executed.Success);

            var result =
                controller.RetryCommittedNowOrNeverResolution(
                    playerOne.PlayerId,
                    commitment);

            Assert.IsTrue(result.Success);

            Assert.IsFalse(
                result.ExecutionResult.HasValue);

            Assert.AreSame(
                executed.Execution,
                result.Execution);

            Assert.AreEqual(
                matchingDice,
                result.IsMatchCompleted);

            Assert.AreEqual(
                !matchingDice,
                result.FailedAttemptCompleted);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void RetryCommittedNowOrNever_InsufficientEnergy_CompletesAbortedCleanup()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            Assert.IsTrue(
                playerOne.ResourceResolver
                    .TrySpendEnergy(1).Success);

            var result =
                controller.RetryCommittedNowOrNeverResolution(
                    playerOne.PlayerId,
                    commitment);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(result.WasAborted);
            Assert.IsTrue(result.WasFinalized);

            Assert.IsFalse(result.WasExecuted);
            Assert.IsFalse(result.FailedAttemptCompleted);

            Assert.IsTrue(result.AbortedAttemptCompleted);

            Assert.IsNull(result.Evidence);
            Assert.IsNull(result.VictoryResult);

            Assert.AreEqual(
                MatchPhase.Cleanup,
                controller.CurrentPhase);

            Assert.AreEqual(
                1,
                playerOne.Energy.AvailableEnergy);

            Assert.IsFalse(controller.IsResolving);
            Assert.IsNull(controller.Winner);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void RetryCommittedNowOrNever_BlockedFinalization_CanRetry()
    {
        CardInstance extra = null;

        try
        {
            var commitment =
                CreateExecutedNowOrNever(playerOne);

            var execution = commitment.Execution;

            extra = RegisterCard(
                playerTwo,
                CardZone.Resolving,
                attackDefinition);

            var rejected =
                controller.RetryCommittedNowOrNeverResolution(
                    playerOne.PlayerId,
                    commitment);

            Assert.IsFalse(rejected.Success);

            Assert.AreEqual(
                NowOrNeverFinalizationOutcome
                    .OtherResolutionPending,
                rejected.FinalizationResult.Value.Outcome);

            Assert.IsTrue(controller.IsResolving);

            Assert.IsTrue(
                zones.TryTransferCard(
                    extra.InstanceId,
                    CardZone.Resolving,
                    CardZone.DiscardPile));

            var retried =
                controller.RetryCommittedNowOrNeverResolution(
                    playerOne.PlayerId,
                    commitment);

            Assert.IsTrue(retried.Success);

            Assert.AreSame(
                execution,
                retried.Execution);

            Assert.IsFalse(
                retried.ExecutionResult.HasValue);

            Assert.IsFalse(controller.IsResolving);
        }
        finally
        {
            if (extra != null &&
                zones.GetZone(extra.InstanceId) ==
                    CardZone.Resolving)
            {
                zones.TryTransferCard(
                    extra.InstanceId,
                    CardZone.Resolving,
                    CardZone.DiscardPile);
            }

            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void RetryCommittedNowOrNever_WrongPlayer_IsRejected()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            var result =
                controller.RetryCommittedNowOrNeverResolution(
                    playerTwo.PlayerId,
                    commitment);

            Assert.AreEqual(
                MatchCommandOutcome.InvalidContext,
                result.Outcome);

            Assert.AreEqual(
                NowOrNeverExecutionState.Committed,
                commitment.State);

            Assert.AreEqual(
                2,
                playerOne.Energy.AvailableEnergy);

            Assert.IsTrue(controller.IsResolving);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }
}