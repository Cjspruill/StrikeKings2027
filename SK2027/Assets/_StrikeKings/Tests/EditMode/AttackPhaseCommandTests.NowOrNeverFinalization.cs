using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    private NowOrNeverCommitment
        CreateExecutedNowOrNever(
            PlayerState player,
            int energyCount = 2)
    {
        var commitment =
            CreateNowOrNeverExecutionCommitment(
                player,
                energyCount);

        var result =
            controller.NowOrNeverExecutions
                .TryExecute(commitment);

        Assert.IsTrue(result.Success);

        return commitment;
    }

    [TestCase(true, 2)]
    [TestCase(true, 6)]
    [TestCase(false, 2)]
    public void FinalizeNowOrNever_ExecutedCommitment_Finalizes(
        bool playerOneStarts,
        int energyCount)
    {
        PlayerState player =
            playerOneStarts ? playerOne : playerTwo;

        try
        {
            var commitment =
                CreateExecutedNowOrNever(
                    player,
                    energyCount);

            var execution = commitment.Execution;

            int discardBefore = player.DiscardCount;

            var result =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.IsTrue(result.Success);

            Assert.AreEqual(
                NowOrNeverFinalizationOutcome.Finalized,
                result.Outcome);

            Assert.AreEqual(
                NowOrNeverExecutionState.Finalized,
                commitment.State);

            Assert.IsTrue(commitment.IsFinalized);

            Assert.AreSame(
                result.Finalization,
                commitment.Finalization);

            Assert.AreSame(
                execution,
                result.Finalization.Execution);

            Assert.AreEqual(
                CardZone.DiscardPile,
                zones.GetZone(
                    commitment.CardInstanceId));

            Assert.AreEqual(
                discardBefore + 1,
                player.DiscardCount);

            Assert.AreEqual(
                0,
                player.Energy.AvailableEnergy);

            Assert.IsTrue(result.HasVictoryEvidence);
            Assert.IsFalse(result.WasAborted);

            var evidence =
                result.Finalization.VictoryEvidence;

            Assert.AreSame(
                controller.Match,
                evidence.Match);

            Assert.AreSame(
                commitment.Card,
                evidence.Card);

            Assert.AreEqual(
                player.PlayerId,
                evidence.PlayerId);

            Assert.AreEqual(
                controller.TurnNumber,
                evidence.TurnNumber);

            Assert.AreEqual(
                energyCount,
                evidence.CostResult.EnergySpent);

            Assert.AreEqual(
                execution.FirstDie,
                evidence.FirstDie);

            Assert.AreEqual(
                execution.SecondDie,
                evidence.SecondDie);

            Assert.IsFalse(controller.IsResolving);

            Assert.IsFalse(
                controller.NowOrNeverCommitments
                    .HasActiveCommitment);

            Assert.IsTrue(
                controller.Match
                    .HasCommittedNowOrNeverThisTurn);

            Assert.IsTrue(controller.IsActive);

            Assert.AreEqual(
                MatchPhase.Attack,
                controller.CurrentPhase);

            Assert.IsNull(controller.Winner);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FinalizeNowOrNever_DiceOutcome_IsPreserved(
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

            Assert.IsTrue(
                resolver.TryExecute(commitment).Success);

            var result =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.IsTrue(result.Success);

            Assert.AreEqual(
                matchingDice,
                result.Finalization.HasMatchingDice);

            Assert.AreEqual(
                matchingDice,
                result.Finalization.VictoryEvidence
                    .HasMatchingDice);

            Assert.IsTrue(controller.IsActive);
            Assert.IsNull(controller.Winner);
            Assert.IsFalse(controller.IsResolving);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void FinalizeNowOrNever_NullCommitment_IsRejected()
    {
        EnterAttack(playerOne);

        var result =
            controller.NowOrNeverFinalizations
                .TryFinalize(null);

        Assert.AreEqual(
            NowOrNeverFinalizationOutcome.InvalidCommitment,
            result.Outcome);

        Assert.IsFalse(result.Success);
        Assert.IsNull(result.Finalization);
    }

    [Test]
    public void FinalizeNowOrNever_UnexecutedEligibleCommitment_IsRejected()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            var result =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.AreEqual(
                NowOrNeverFinalizationOutcome.InvalidState,
                result.Outcome);

            Assert.AreEqual(
                NowOrNeverExecutionState.Committed,
                commitment.State);

            Assert.AreEqual(
                CardZone.CommittedAttack,
                zones.GetZone(
                    commitment.CardInstanceId));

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

    [Test]
    public void FinalizeNowOrNever_RepeatedFinalization_IsRejected()
    {
        try
        {
            var commitment =
                CreateExecutedNowOrNever(playerOne);

            var first =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.IsTrue(first.Success);

            int discardCount =
                playerOne.DiscardCount;

            var second =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.AreEqual(
                NowOrNeverFinalizationOutcome
                    .InvalidCommitment,
                second.Outcome);

            Assert.IsFalse(second.Success);

            Assert.AreSame(
                first.Finalization,
                commitment.Finalization);

            Assert.AreEqual(
                discardCount,
                playerOne.DiscardCount);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void FinalizeNowOrNever_UnexpectedCardZone_IsRejected()
    {
        try
        {
            var commitment =
                CreateExecutedNowOrNever(playerOne);

            Assert.IsTrue(
                zones.TryTransferCard(
                    commitment.CardInstanceId,
                    CardZone.Resolving,
                    CardZone.DiscardPile));

            var result =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.AreEqual(
                NowOrNeverFinalizationOutcome
                    .InvalidCardZone,
                result.Outcome);

            Assert.IsTrue(controller.IsResolving);

            Assert.IsNull(commitment.Finalization);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void FinalizeNowOrNever_OtherUnresolvedCards_AreRejected(
        CardZone otherZone)
    {
        CardInstance extra = null;

        try
        {
            var commitment =
                CreateExecutedNowOrNever(playerOne);

            extra = RegisterCard(
                playerTwo,
                otherZone,
                attackDefinition);

            var result =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.AreEqual(
                NowOrNeverFinalizationOutcome
                    .OtherResolutionPending,
                result.Outcome);

            Assert.AreEqual(
                CardZone.Resolving,
                zones.GetZone(
                    commitment.CardInstanceId));

            Assert.IsTrue(controller.IsResolving);
        }
        finally
        {
            if (extra != null)
            {
                Assert.IsTrue(
                    zones.TryTransferCard(
                        extra.InstanceId,
                        otherZone,
                        CardZone.DiscardPile));
            }

            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void FinalizeNowOrNever_InsufficientEnergy_CleansAbortedCommitment()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            Assert.IsTrue(
                playerOne.ResourceResolver
                    .TrySpendEnergy(1).Success);

            var execution =
                controller.NowOrNeverExecutions
                    .TryExecute(commitment);

            Assert.AreEqual(
                NowOrNeverExecutionOutcome
                    .InsufficientEnergy,
                execution.Outcome);

            var result =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.IsTrue(result.Success);

            Assert.AreEqual(
                NowOrNeverFinalizationOutcome
                    .FinalizedWithoutExecution,
                result.Outcome);

            Assert.IsTrue(result.WasAborted);

            Assert.IsFalse(result.HasVictoryEvidence);

            Assert.IsNull(
                result.Finalization.VictoryEvidence);

            Assert.IsNull(
                result.Finalization.Execution);

            Assert.AreEqual(
                CardZone.DiscardPile,
                zones.GetZone(
                    commitment.CardInstanceId));

            Assert.AreEqual(
                1,
                playerOne.Energy.AvailableEnergy);

            Assert.IsFalse(controller.IsResolving);
            Assert.IsTrue(controller.IsActive);

            Assert.AreEqual(
                MatchPhase.Attack,
                controller.CurrentPhase);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void FinalizeNowOrNever_RejectedCost_CleansFailedExecution()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne,
                    3);

            NowOrNeverExecutionResult nested = default;

            playerOne.ResourceResolver
                .OnResourceTransactionCommitted += transaction =>
                {
                    if (transaction.Type ==
                        ResourceTransactionType
                            .EnergyExpenditure)
                    {
                        nested =
                            controller.NowOrNeverExecutions
                                .TryExecute(commitment);
                    }
                };

            Assert.IsTrue(
                playerOne.ResourceResolver
                    .TrySpendEnergy(1).Success);

            Assert.AreEqual(
                NowOrNeverExecutionOutcome.CostRejected,
                nested.Outcome);

            Assert.AreEqual(
                NowOrNeverExecutionState.Failed,
                commitment.State);

            var result =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(result.WasAborted);
            Assert.IsFalse(result.HasVictoryEvidence);

            Assert.IsTrue(
                result.Finalization.CostTransaction
                    .HasValue);

            Assert.IsFalse(
                result.Finalization.CostTransaction
                    .Value.Success);

            Assert.AreEqual(
                2,
                playerOne.Energy.AvailableEnergy);

            Assert.AreEqual(
                CardZone.DiscardPile,
                zones.GetZone(
                    commitment.CardInstanceId));

            Assert.IsFalse(controller.IsResolving);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void FinalizeNowOrNever_ReentrantDiscardNotification_IsRejected()
    {
        try
        {
            var commitment =
                CreateExecutedNowOrNever(playerOne);

            bool attempted = false;
            bool lockHeldDuringNotification = false;

            NowOrNeverFinalizationResult nested =
                default;

            zones.OnTransactionCommitted += changes =>
            {
                if (attempted ||
                    commitment.State !=
                        NowOrNeverExecutionState.Finalizing)
                {
                    return;
                }

                attempted = true;

                lockHeldDuringNotification =
                    controller.IsResolving;

                nested =
                    controller.NowOrNeverFinalizations
                        .TryFinalize(commitment);
            };

            var result =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(attempted);
            Assert.IsTrue(lockHeldDuringNotification);

            Assert.AreEqual(
                NowOrNeverFinalizationOutcome.InvalidState,
                nested.Outcome);

            Assert.IsFalse(controller.IsResolving);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void FinalizeNowOrNever_RejectedTransfer_CanRetry()
    {
        try
        {
            var commitment =
                CreateExecutedNowOrNever(playerOne);

            CardInstance extra =
                RegisterCard(
                    playerOne,
                    CardZone.Hand);

            bool attempted = false;

            NowOrNeverFinalizationResult nested =
                default;

            zones.OnTransactionCommitted += changes =>
            {
                if (attempted)
                    return;

                attempted = true;

                nested =
                    controller.NowOrNeverFinalizations
                        .TryFinalize(commitment);
            };

            Assert.IsTrue(
                zones.TryTransferCard(
                    extra.InstanceId,
                    CardZone.Hand,
                    CardZone.DiscardPile));

            Assert.IsTrue(attempted);

            Assert.AreEqual(
                NowOrNeverFinalizationOutcome
                    .TransferRejected,
                nested.Outcome);

            Assert.AreEqual(
                NowOrNeverExecutionState
                    .AwaitingFinalization,
                commitment.State);

            Assert.AreEqual(
                CardZone.Resolving,
                zones.GetZone(
                    commitment.CardInstanceId));

            Assert.IsTrue(controller.IsResolving);

            var result =
                controller.NowOrNeverFinalizations
                    .TryFinalize(commitment);

            Assert.IsTrue(result.Success);

            Assert.IsFalse(controller.IsResolving);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }
}