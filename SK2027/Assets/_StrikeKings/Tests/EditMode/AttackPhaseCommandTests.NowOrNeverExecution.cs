using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    private NowOrNeverCommitment
        CreateNowOrNeverExecutionCommitment(
            PlayerState player,
            int energyCount = 2)
    {
        EnterAttack(player);

        for (int i = 0; i < energyCount; i++)
        {
            RegisterCard(player, CardZone.Energy);
        }

        CardInstance card = RegisterCard(
            player,
            CardZone.Hand,
            nowOrNeverDefinition);

        var result =
            controller.NowOrNeverCommitments.TryCommit(
                player.PlayerId,
                card.InstanceId);

        Assert.IsTrue(result.Success);

        return result.Commitment;
    }

    private void CleanNowOrNeverExecutionFixture()
    {
        var commitment =
            controller.NowOrNeverCommitments
                .ActiveCommitment;

        if (commitment != null)
        {
            CardZone zone =
                zones.GetZone(
                    commitment.CardInstanceId);

            if (zone == CardZone.CommittedAttack ||
                zone == CardZone.Resolving)
            {
                Assert.IsTrue(
                    zones.TryTransferCard(
                        commitment.CardInstanceId,
                        zone,
                        CardZone.DiscardPile));
            }
        }

        if (controller.IsResolving)
        {
            Assert.IsTrue(
                controller.Match.TryEndResolution());
        }
    }

    [TestCase(true, 2)]
    [TestCase(true, 3)]
    [TestCase(true, 6)]
    [TestCase(false, 2)]
    public void ExecuteNowOrNever_ValidCommitment_Executes(
        bool playerOneStarts,
        int energyCount)
    {
        PlayerState player =
            playerOneStarts ? playerOne : playerTwo;

        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    player,
                    energyCount);

            int durabilityBefore =
                player.Durability.CurrentDurability;

            var result =
                controller.NowOrNeverExecutions
                    .TryExecute(commitment);

            Assert.IsTrue(result.Success);

            Assert.AreEqual(
                NowOrNeverExecutionOutcome.Executed,
                result.Outcome);

            Assert.AreEqual(
                NowOrNeverExecutionState
                    .AwaitingFinalization,
                commitment.State);

            Assert.AreSame(
                result.Execution,
                commitment.Execution);

            Assert.AreSame(
                commitment,
                result.Execution.Commitment);

            Assert.AreEqual(
                player.PlayerId,
                result.Execution.PlayerId);

            Assert.AreEqual(
                energyCount,
                result.Execution.EnergySpent);

            Assert.AreEqual(
                0,
                player.Energy.AvailableEnergy);

            Assert.AreEqual(
                durabilityBefore,
                player.Durability.CurrentDurability);

            Assert.AreEqual(
                CardZone.Resolving,
                zones.GetZone(
                    commitment.CardInstanceId));

            Assert.That(
                result.Execution.FirstDie,
                Is.InRange(1, 6));

            Assert.That(
                result.Execution.SecondDie,
                Is.InRange(1, 6));

            Assert.AreEqual(
                result.Execution.FirstDie ==
                    result.Execution.SecondDie,
                result.Execution.HasMatchingDice);

            Assert.AreEqual(
                2,
                result.Execution.Roll.DiceCount);

            Assert.IsTrue(
                result.CostTransaction.HasValue);

            Assert.AreEqual(
                ResourceTransactionType.NowOrNeverCost,
                result.CostTransaction.Value.Type);

            Assert.IsTrue(controller.IsResolving);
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

    [Test]
    public void ExecuteNowOrNever_NullCommitment_IsRejected()
    {
        EnterAttack(playerOne);

        var result =
            controller.NowOrNeverExecutions
                .TryExecute(null);

        Assert.AreEqual(
            NowOrNeverExecutionOutcome.InvalidCommitment,
            result.Outcome);

        Assert.IsFalse(result.Success);
        Assert.IsNull(result.Execution);
        Assert.IsFalse(result.CostTransaction.HasValue);
        Assert.IsFalse(controller.IsResolving);
    }

    [Test]
    public void ExecuteNowOrNever_RepeatedExecution_IsRejected()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            var first =
                controller.NowOrNeverExecutions
                    .TryExecute(commitment);

            Assert.IsTrue(first.Success);

            int discardCount = playerOne.DiscardCount;

            var second =
                controller.NowOrNeverExecutions
                    .TryExecute(commitment);

            Assert.AreEqual(
                NowOrNeverExecutionOutcome.InvalidState,
                second.Outcome);

            Assert.IsFalse(second.Success);
            Assert.IsNull(second.Execution);

            Assert.AreSame(
                first.Execution,
                commitment.Execution);

            Assert.AreEqual(
                discardCount,
                playerOne.DiscardCount);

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
    public void ExecuteNowOrNever_ReleasedCommitment_IsRejected()
    {
        var commitment =
            CreateNowOrNeverExecutionCommitment(
                playerOne);

        CleanNowOrNeverExecutionFixture();

        var result =
            controller.NowOrNeverExecutions
                .TryExecute(commitment);

        Assert.AreEqual(
            NowOrNeverExecutionOutcome.InvalidCommitment,
            result.Outcome);

        Assert.AreEqual(
            2,
            playerOne.Energy.AvailableEnergy);
    }

    [Test]
    public void ExecuteNowOrNever_MissingCommittedCard_IsRejected()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            Assert.IsTrue(
                zones.TryTransferCard(
                    commitment.CardInstanceId,
                    CardZone.CommittedAttack,
                    CardZone.DiscardPile));

            var result =
                controller.NowOrNeverExecutions
                    .TryExecute(commitment);

            Assert.AreEqual(
                NowOrNeverExecutionOutcome.CardNotCommitted,
                result.Outcome);

            Assert.AreEqual(
                2,
                playerOne.Energy.AvailableEnergy);

            Assert.IsNull(commitment.Execution);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void ExecuteNowOrNever_InsufficientCurrentEnergy_IsRejected()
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
                controller.NowOrNeverExecutions
                    .TryExecute(commitment);

            Assert.AreEqual(
                NowOrNeverExecutionOutcome
                    .InsufficientEnergy,
                result.Outcome);

            Assert.AreEqual(
                1,
                playerOne.Energy.AvailableEnergy);

            Assert.AreEqual(
                NowOrNeverExecutionState.Committed,
                commitment.State);

            Assert.IsNull(commitment.Execution);

            Assert.IsFalse(
                commitment.ExecutionCostTransaction
                    .HasValue);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void ExecuteNowOrNever_AdditionalEnergy_ConsumesAllCurrentEnergy()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            RegisterCard(playerOne, CardZone.Energy);

            var result =
                controller.NowOrNeverExecutions
                    .TryExecute(commitment);

            Assert.IsTrue(result.Success);

            Assert.AreEqual(
                2,
                commitment.AvailableEnergyAtCommitment);

            Assert.AreEqual(
                3,
                result.Execution.EnergySpent);

            Assert.AreEqual(
                0,
                playerOne.Energy.AvailableEnergy);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void ExecuteNowOrNever_OtherUnresolvedCards_AreRejected(
        CardZone otherZone)
    {
        CardInstance extra = null;

        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            extra = RegisterCard(
                playerTwo,
                otherZone,
                attackDefinition);

            var result =
                controller.NowOrNeverExecutions
                    .TryExecute(commitment);

            Assert.AreEqual(
                NowOrNeverExecutionOutcome
                    .OtherResolutionPending,
                result.Outcome);

            Assert.AreEqual(
                2,
                playerOne.Energy.AvailableEnergy);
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
    public void ExecuteNowOrNever_ReentrantZoneNotification_IsRejected()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            bool attempted = false;

            NowOrNeverExecutionResult nested = default;

            zones.OnTransactionCommitted += changes =>
            {
                if (attempted ||
                    commitment.State !=
                        NowOrNeverExecutionState.Executing)
                {
                    return;
                }

                attempted = true;

                nested =
                    controller.NowOrNeverExecutions
                        .TryExecute(commitment);
            };

            var result =
                controller.NowOrNeverExecutions
                    .TryExecute(commitment);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(attempted);

            Assert.AreEqual(
                NowOrNeverExecutionOutcome.InvalidState,
                nested.Outcome);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void ExecuteNowOrNever_ReentrantCostNotification_IsRejected()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            bool attempted = false;

            NowOrNeverExecutionResult nested = default;

            playerOne.ResourceResolver
                .OnResourceTransactionCommitted += transaction =>
                {
                    if (attempted ||
                        transaction.Type !=
                            ResourceTransactionType.NowOrNeverCost)
                    {
                        return;
                    }

                    attempted = true;

                    nested =
                        controller.NowOrNeverExecutions
                            .TryExecute(commitment);
                };

            var result =
                controller.NowOrNeverExecutions
                    .TryExecute(commitment);

            Assert.IsTrue(result.Success);
            Assert.IsTrue(attempted);

            Assert.AreEqual(
                NowOrNeverExecutionOutcome.InvalidState,
                nested.Outcome);

            Assert.AreEqual(
                2,
                result.Execution.EnergySpent);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void ExecuteNowOrNever_RollsExactlyTwoDice()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            var actualDice =
                new DiceService(
                    new RandomService(987));

            var expectedDice =
                new DiceService(
                    new RandomService(987));

            var resolver =
                new NowOrNeverExecutionResolver(
                    controller.NowOrNeverCommitments,
                    actualDice);

            DiceRollResult expected =
                expectedDice.RollTwoD6();

            var result =
                resolver.TryExecute(commitment);

            Assert.IsTrue(result.Success);

            Assert.AreEqual(
                expected.FirstDie,
                result.Execution.FirstDie);

            Assert.AreEqual(
                expected.SecondDie,
                result.Execution.SecondDie);

            Assert.IsFalse(
                resolver.TryExecute(commitment).Success);

            Assert.AreEqual(
                expectedDice.RollTwoD6().FirstDie,
                actualDice.RollTwoD6().FirstDie);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }

    [Test]
    public void ExecuteNowOrNever_TransferRejected_DoesNotSpendEnergy()
    {
        try
        {
            var commitment =
                CreateNowOrNeverExecutionCommitment(
                    playerOne);

            CardInstance extra =
                RegisterCard(
                    playerOne,
                    CardZone.Hand);

            bool attempted = false;

            NowOrNeverExecutionResult nested = default;

            zones.OnTransactionCommitted += changes =>
            {
                if (attempted)
                    return;

                attempted = true;

                nested =
                    controller.NowOrNeverExecutions
                        .TryExecute(commitment);
            };

            Assert.IsTrue(
                zones.TryTransferCard(
                    extra.InstanceId,
                    CardZone.Hand,
                    CardZone.DiscardPile));

            Assert.IsTrue(attempted);

            Assert.AreEqual(
                NowOrNeverExecutionOutcome.TransferRejected,
                nested.Outcome);

            Assert.AreEqual(
                NowOrNeverExecutionState.Committed,
                commitment.State);

            Assert.AreEqual(
                2,
                playerOne.Energy.AvailableEnergy);

            Assert.IsTrue(
                controller.NowOrNeverExecutions
                    .TryExecute(commitment).Success);
        }
        finally
        {
            CleanNowOrNeverExecutionFixture();
        }
    }
}