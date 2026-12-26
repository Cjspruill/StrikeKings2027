using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchVictoryIntegrationTests
    : MatchFoundationIntegrationFixture
{
    #region Helpers

    private PlayerState EnterAttack(
        MatchController controller,
        bool placeEnergy = false)
    {
        PlayerState player = controller.ActivePlayer;

        Assert.IsNotNull(player);

        BeginDrawCommandResult draw =
            controller.ResolveBeginDraw(player.PlayerId);

        Assert.IsTrue(draw.Success);
        Assert.IsFalse(draw.IsMatchCompleted);

        if (placeEnergy)
        {
            while (true)
            {
                var eligible =
                    controller.GetEligibleEnergyCards(
                        player.PlayerId);

                if (eligible.Count == 0)
                    break;

                CardInstance selected =
                    eligible.OrderBy(card => card.InstanceId)
                        .First();

                Assert.IsTrue(
                    controller.ResolveEnergyPlacement(
                        player.PlayerId,
                        selected.InstanceId).Success);
            }
        }

        Assert.IsTrue(
            controller.CompleteEnergyPhase(
                player.PlayerId).Success);

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);

        return player;
    }

    private int SelectionPriority(CardInstance card)
    {
        // Retain energy and Now or Never cards when
        // possible during automated test turns.
        if (card.CardType == CardType.NowOrNever)
            return 2;

        if (card.CardType == CardType.Energy)
            return 1;

        return 0;
    }

    private CleanupExchangePhaseOutcome FinishCleanupAndEnd(
        MatchController controller,
        bool exchangeCard)
    {
        PlayerState player = controller.ActivePlayer;

        int? selectedId = null;

        if (exchangeCard)
        {
            var eligible =
                controller.GetEligibleCleanupExchangeCards(
                    player.PlayerId);

            Assert.Greater(eligible.Count, 0);

            selectedId =
                eligible.OrderBy(SelectionPriority)
                    .ThenBy(card => card.InstanceId)
                    .First()
                    .InstanceId;
        }

        CleanupExchangeCommandResult exchange =
            controller.ResolveCleanupExchange(
                player.PlayerId,
                selectedId);

        Assert.IsTrue(exchange.Success);
        Assert.IsFalse(exchange.IsMatchCompleted);

        int required =
            controller.GetRequiredCleanupDiscardCount(
                player.PlayerId).Value;

        int[] selection =
            player.GetCardsInZone(CardZone.Hand)
                .OrderBy(SelectionPriority)
                .ThenBy(card => card.InstanceId)
                .Take(required)
                .Select(card => card.InstanceId)
                .ToArray();

        Assert.IsTrue(
            controller.ResolveMandatoryCleanup(
                player.PlayerId,
                selection).Success);

        Assert.IsTrue(
            controller.CompleteEndPhase(
                player.PlayerId).Success);

        return exchange.PhaseResult.Outcome;
    }

    private void FinishNormalTurn(
        MatchController controller,
        bool exchangeCard = false)
    {
        int playerId =
            controller.ActivePlayer.PlayerId;

        Assert.IsTrue(
            controller.CompleteAttackPhase(playerId).Success);

        FinishCleanupAndEnd(
            controller,
            exchangeCard);
    }

    private void ReduceDurabilityToFive(
        MatchController controller,
        PlayerState player)
    {
        int amount =
            player.Durability.CurrentDurability - 5;

        ResourceTransactionResult damage =
            player.ResourceResolver.TryApplyDamage(amount);

        ResourceVictoryCommandResult result =
            controller.ResolveResourceVictory(
                player,
                damage);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            VictoryResolutionOutcome.NoVictory,
            result.VictoryResult.Outcome);

        Assert.AreEqual(
            5,
            player.Durability.CurrentDurability);
    }

    private ResourceVictoryCommandResult ApplyLethalDamage(
        MatchController controller,
        PlayerState loser)
    {
        ResourceTransactionResult damage =
            loser.ResourceResolver.TryApplyDamage(
                loser.Durability.CurrentDurability);

        Assert.IsTrue(damage.IsDefeated);

        return controller.ResolveResourceVictory(
            loser,
            damage);
    }

    private CardInstance FindAttackCardInHand(
        MatchController controller)
    {
        return controller.PlayerOne
            .GetCardsInZone(CardZone.Hand)
            .Concat(
                controller.PlayerTwo.GetCardsInZone(
                    CardZone.Hand))
            .FirstOrDefault(card =>
                card.CardType == CardType.Attack);
    }

    private NowOrNeverVictoryEvidence PrepareNowOrNever(
        MatchController controller,
        int firstDie,
        int secondDie,
        bool requireUnresolvedAttackCard = false)
    {
        for (int turn = 0; turn < 60; turn++)
        {
            PlayerState player =
                EnterAttack(
                    controller,
                    placeEnergy: true);

            CardInstance nowOrNever =
                player.GetCardsInZone(CardZone.Hand)
                    .FirstOrDefault(card =>
                        card.CardType == CardType.NowOrNever);

            bool hasRequiredAttackCard =
                !requireUnresolvedAttackCard ||
                FindAttackCardInHand(controller) != null;

            if (nowOrNever != null &&
                player.Energy.AvailableEnergy >= 2 &&
                hasRequiredAttackCard)
            {
                ResourceTransactionResult cost =
                    player.ResourceResolver
                        .TrySpendNowOrNeverCost();

                Assert.IsTrue(cost.Success);

                Assert.IsTrue(
                    controller.ZoneManager.TryTransferCard(
                        nowOrNever.InstanceId,
                        CardZone.Hand,
                        CardZone.Resolving));

                Assert.IsTrue(
                    controller.ZoneManager.TryTransferCard(
                        nowOrNever.InstanceId,
                        CardZone.Resolving,
                        CardZone.DiscardPile));

                return new NowOrNeverVictoryEvidence(
                    controller.Match,
                    player.PlayerId,
                    controller.TurnNumber,
                    nowOrNever,
                    cost,
                    firstDie,
                    secondDie);
            }

            FinishNormalTurn(
                controller,
                exchangeCard: true);
        }

        throw new InvalidOperationException(
            "Unable to prepare a valid Now or Never " +
            "attempt within the test turn limit.");
    }

    private void PlayToDeckBoundary(
        MatchController controller,
        int skippedExchangeRounds,
        bool placeEnergy,
        bool reduceNextPlayerToFive = false)
    {
        // Each Bones participant starts with 120 cards
        // remaining in the draw pile.
        //
        // 30 own turns * 3 normal draws = 90 cards.
        // 30 exchanges = 30 additional cards.
        //
        // Skipping N exchanges leaves exactly N cards.

        for (int turn = 1; turn <= 60; turn++)
        {
            PlayerState active = EnterAttack(
                controller,
                placeEnergy);

            if (turn == 60 &&
                reduceNextPlayerToFive)
            {
                PlayerState nextPlayer =
                    controller.Match.GetOpponent(
                        active.PlayerId);

                ReduceDurabilityToFive(
                    controller,
                    nextPlayer);
            }

            bool exchangeCard =
                controller.RoundNumber >
                    skippedExchangeRounds;

            FinishNormalTurn(
                controller,
                exchangeCard);
        }

        Assert.AreEqual(61, controller.TurnNumber);
        Assert.AreEqual(31, controller.RoundNumber);

        Assert.AreEqual(
            skippedExchangeRounds,
            controller.PlayerOne.DeckCount);

        Assert.AreEqual(
            skippedExchangeRounds,
            controller.PlayerTwo.DeckCount);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);

        AssertCardRegistryIntegrity(controller);
    }

    private void AssertTerminalVictory(
        MatchController controller,
        PlayerState winner,
        VictoryReason reason)
    {
        Assert.AreEqual(
            MatchStatus.Completed,
            controller.Status);

        Assert.AreEqual(
            reason,
            controller.VictoryReason);

        Assert.AreSame(winner, controller.Winner);

        Assert.IsNull(controller.ActivePlayer);

        Assert.AreEqual(
            MatchPhase.None,
            controller.CurrentPhase);

        Assert.IsTrue(controller.IsTerminal);

        Assert.IsFalse(controller.IsActive);
        Assert.IsFalse(controller.HasPendingVictory);
        Assert.IsFalse(controller.IsExecutingCommand);
        Assert.IsFalse(controller.IsResolving);

        int turn = controller.TurnNumber;
        int round = controller.RoundNumber;

        foreach (PlayerState player in new[]
        {
            controller.PlayerOne,
            controller.PlayerTwo
        })
        {
            int playerId = player.PlayerId;

            Assert.AreEqual(
                MatchCommandOutcome.InvalidContext,
                controller.ResolveBeginDraw(playerId).Outcome);

            Assert.AreEqual(
                MatchCommandOutcome.InvalidContext,
                controller.ResolveEnergyPlacement(
                    playerId,
                    1).Outcome);

            Assert.AreEqual(
                MatchCommandOutcome.InvalidContext,
                controller.CompleteEnergyPhase(
                    playerId).Outcome);

            Assert.AreEqual(
                MatchCommandOutcome.InvalidContext,
                controller.CompleteAttackPhase(
                    playerId).Outcome);

            Assert.AreEqual(
                MatchCommandOutcome.InvalidContext,
                controller.ResolveCleanupExchange(
                    playerId,
                    null).Outcome);

            Assert.AreEqual(
                MatchCommandOutcome.InvalidContext,
                controller.ResolveMandatoryCleanup(
                    playerId,
                    Array.Empty<int>()).Outcome);

            Assert.AreEqual(
                MatchCommandOutcome.InvalidContext,
                controller.CompleteEndPhase(
                    playerId).Outcome);

            Assert.AreEqual(
                MatchCommandOutcome.InvalidContext,
                controller.ResolveResourceVictory(
                    player,
                    default).Outcome);

            AssertManifestComposition(player);
        }

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.ResolveNowOrNeverOutcome(null).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.AbortMatch().Outcome);

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidContext,
            controller.InitializeMatch().Outcome);

        Assert.AreEqual(turn, controller.TurnNumber);
        Assert.AreEqual(round, controller.RoundNumber);

        Assert.AreSame(winner, controller.Winner);

        AssertCardRegistryIntegrity(controller);
    }

    #endregion

    #region Durability Victory Integration

    [TestCase(MatchMode.PlayerVsAI, true)]
    [TestCase(MatchMode.PlayerVsAI, false)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, true)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, false)]
    public void LethalDamage_CompletesInitializedMatch(
        MatchMode mode,
        bool defeatActivePlayer)
    {
        MatchController controller = StartMatch(
            "Titan",
            "Greg",
            mode);

        EnterAttack(controller, true);
        FinishNormalTurn(controller, true);

        PlayerState active =
            EnterAttack(controller, true);

        PlayerState opponent =
            controller.Match.GetOpponent(active.PlayerId);

        PlayerState loser =
            defeatActivePlayer ? active : opponent;

        PlayerState winner =
            controller.Match.GetOpponent(loser.PlayerId);

        ResourceVictoryCommandResult result =
            ApplyLethalDamage(controller, loser);

        Assert.IsTrue(result.IsMatchCompleted);

        Assert.IsTrue(loser.IsDefeated);

        AssertTerminalVictory(
            controller,
            winner,
            VictoryReason.DurabilityDepleted);
    }

    [Test]
    public void PreventedDefeat_AllowsFutureTurnAndVictory()
    {
        MatchController controller = StartMatch(
            "Abraxas",
            "Cyrus");

        PlayerState winner =
            EnterAttack(controller, true);

        PlayerState loser =
            controller.Match.GetOpponent(winner.PlayerId);

        var prevented =
            loser.ResourceResolver.TryApplyDamage(
                loser.Durability.CurrentDurability,
                true);

        Assert.IsTrue(prevented.DefeatPrevented);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            controller.ResolveResourceVictory(
                loser,
                prevented).Outcome);

        Assert.AreEqual(
            5,
            loser.Durability.CurrentDurability);

        FinishNormalTurn(controller, true);

        Assert.AreSame(
            loser,
            controller.ActivePlayer);

        EnterAttack(controller, true);

        Assert.IsTrue(
            ApplyLethalDamage(controller, loser)
                .IsMatchCompleted);

        AssertTerminalVictory(
            controller,
            winner,
            VictoryReason.DurabilityDepleted);
    }

    #endregion

    #region Deck Exhaustion Integration

    [TestCase(0, false, true)]
    [TestCase(2, false, true)]
    [TestCase(0, false, false)]
    [TestCase(0, true, false)]
    public void BeginDraw_ResolvesRealDeckExhaustion(
        int remainingDeckCards,
        bool placeEnergy,
        bool lethal)
    {
        MatchController controller = StartMatch(
            "Bones",
            "Bones");

        PlayToDeckBoundary(
            controller,
            remainingDeckCards,
            placeEnergy,
            reduceNextPlayerToFive: lethal);

        PlayerState player =
            controller.ActivePlayer;

        PlayerState opponent =
            controller.Match.GetOpponent(player.PlayerId);

        int durabilityBefore =
            player.Durability.CurrentDurability;

        int energyBefore =
            player.Energy.AvailableEnergy;

        int handBefore =
            player.HandCount;

        if (placeEnergy)
        {
            Assert.Greater(energyBefore, 0);
        }
        else
        {
            Assert.AreEqual(0, energyBefore);
        }

        BeginDrawCommandResult result =
            controller.ResolveBeginDraw(
                player.PlayerId);

        if (lethal)
        {
            Assert.IsTrue(result.IsMatchCompleted);

            Assert.AreEqual(
                remainingDeckCards,
                result.PhaseResult.DrawResult.DrawnCount);

            Assert.AreEqual(
                handBefore + remainingDeckCards,
                player.HandCount);

            Assert.AreEqual(
                0,
                player.Durability.CurrentDurability);

            AssertTerminalVictory(
                controller,
                opponent,
                VictoryReason.DeckExhaustion);
        }
        else
        {
            Assert.IsTrue(result.Success);
            Assert.IsFalse(result.IsMatchCompleted);

            Assert.AreEqual(
                3,
                result.PhaseResult.DrawResult.DrawnCount);

            Assert.AreEqual(
                MatchPhase.EnergyPlacement,
                controller.CurrentPhase);

            Assert.AreEqual(
                placeEnergy
                    ? durabilityBefore
                    : durabilityBefore - 5,
                player.Durability.CurrentDurability);

            Assert.AreEqual(
                placeEnergy
                    ? energyBefore - 1
                    : energyBefore,
                player.Energy.AvailableEnergy);

            Assert.IsTrue(controller.IsActive);

            AssertCardRegistryIntegrity(controller);
        }
    }

    [TestCase(MatchMode.PlayerVsAI)]
    [TestCase(MatchMode.LocalPlayerVsPlayer)]
    public void CleanupExchange_ResolvesRealDeckExhaustion(
        MatchMode mode)
    {
        MatchController controller = StartMatch(
            "Bones",
            "Bones",
            mode);

        PlayToDeckBoundary(
            controller,
            skippedExchangeRounds: 3,
            placeEnergy: false);

        PlayerState loser =
            EnterAttack(controller);

        Assert.AreEqual(
            0,
            loser.DeckCount);

        ReduceDurabilityToFive(
            controller,
            loser);

        PlayerState winner =
            controller.Match.GetOpponent(loser.PlayerId);

        Assert.IsTrue(
            controller.CompleteAttackPhase(
                loser.PlayerId).Success);

        CardInstance selected =
            controller.GetEligibleCleanupExchangeCards(
                loser.PlayerId)[0];

        CleanupExchangeCommandResult exchange =
            controller.ResolveCleanupExchange(
                loser.PlayerId,
                selected.InstanceId);

        Assert.IsTrue(exchange.IsMatchCompleted);
        Assert.IsTrue(exchange.ExchangeRecorded);

        Assert.AreEqual(
            CardZone.DiscardPile,
            controller.ZoneManager.GetZone(
                selected.InstanceId));

        AssertTerminalVictory(
            controller,
            winner,
            VictoryReason.DeckExhaustion);
    }

    #endregion

    #region Now Or Never Integration

    [TestCase(MatchMode.PlayerVsAI, true)]
    [TestCase(MatchMode.PlayerVsAI, false)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, true)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, false)]
    public void ActualRegisteredNowOrNeverCard_ResolvesOutcome(
        MatchMode mode,
        bool matchingDice)
    {
        MatchController controller = StartMatch(
            "Bones",
            "Bones",
            mode);

        NowOrNeverVictoryEvidence evidence =
            PrepareNowOrNever(
                controller,
                3,
                matchingDice ? 3 : 4);

        PlayerState player =
            controller.ActivePlayer;

        PlayerState opponent =
            controller.Match.GetOpponent(player.PlayerId);

        Assert.AreEqual(
            CardType.NowOrNever,
            evidence.Card.CardType);

        Assert.AreSame(
            evidence.Card,
            controller.ZoneManager.GetCard(
                evidence.Card.InstanceId));

        NowOrNeverCommandResult result =
            controller.ResolveNowOrNeverOutcome(
                evidence);

        Assert.AreEqual(
            0,
            player.Energy.AvailableEnergy);

        if (matchingDice)
        {
            Assert.IsTrue(result.IsMatchCompleted);

            Assert.IsFalse(opponent.IsDefeated);

            AssertTerminalVictory(
                controller,
                player,
                VictoryReason.NowOrNever);
        }
        else
        {
            Assert.IsTrue(result.FailedAttemptCompleted);

            Assert.AreEqual(
                CleanupExchangePhaseOutcome.Skipped,
                FinishCleanupAndEnd(
                    controller,
                    exchangeCard: false));

            Assert.AreSame(
                opponent,
                controller.ActivePlayer);

            EnterAttack(controller, true);

            Assert.IsTrue(
                ApplyLethalDamage(controller, player)
                    .IsMatchCompleted);

            AssertTerminalVictory(
                controller,
                opponent,
                VictoryReason.DurabilityDepleted);
        }
    }

    #endregion

    #region Pending Victory Integration

    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void PendingDamageVictory_UsesActualRegisteredCard(
        CardZone unresolvedZone)
    {
        MatchController controller = StartMatch(
            "Titan",
            "Greg");

        EnterAttack(controller, true);

        CardInstance unresolved =
            FindAttackCardInHand(controller);

        Assert.IsNotNull(unresolved);

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                unresolved.InstanceId,
                CardZone.Hand,
                unresolvedZone));

        PlayerState winner =
            controller.ActivePlayer;

        PlayerState loser =
            controller.Match.GetOpponent(winner.PlayerId);

        ResourceVictoryCommandResult initial =
            ApplyLethalDamage(controller, loser);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            initial.Outcome);

        Assert.IsTrue(controller.HasPendingResourceVictory);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.CompleteAttackPhase(
                winner.PlayerId).Outcome);

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                unresolved.InstanceId,
                unresolvedZone,
                CardZone.DiscardPile));

        ResourceVictoryCommandResult retry =
            controller.RetryPendingResourceVictory(
                loser.PlayerId);

        Assert.IsTrue(retry.IsMatchCompleted);

        AssertTerminalVictory(
            controller,
            winner,
            VictoryReason.DurabilityDepleted);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void PendingNowOrNever_RetainsOriginalAttempt(
        bool matchingDice)
    {
        MatchController controller = StartMatch(
            "Bones",
            "Bones");

        NowOrNeverVictoryEvidence evidence =
            PrepareNowOrNever(
                controller,
                4,
                matchingDice ? 4 : 5,
                requireUnresolvedAttackCard: true);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance unresolved =
            FindAttackCardInHand(controller);

        Assert.IsNotNull(unresolved);

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                unresolved.InstanceId,
                CardZone.Hand,
                CardZone.Resolving));

        NowOrNeverCommandResult initial =
            controller.ResolveNowOrNeverOutcome(
                evidence);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            initial.Outcome);

        Assert.IsTrue(
            controller.HasPendingNowOrNeverResolution);

        Assert.AreEqual(
            MatchCommandOutcome.PendingVictory,
            controller.CompleteAttackPhase(
                player.PlayerId).Outcome);

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                unresolved.InstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile));

        NowOrNeverCommandResult retry =
            controller.RetryPendingNowOrNeverResolution(
                player.PlayerId);

        Assert.AreSame(
            evidence,
            retry.Evidence);

        if (matchingDice)
        {
            Assert.IsTrue(retry.IsMatchCompleted);

            AssertTerminalVictory(
                controller,
                player,
                VictoryReason.NowOrNever);
        }
        else
        {
            Assert.IsTrue(retry.FailedAttemptCompleted);

            Assert.AreEqual(
                CleanupExchangePhaseOutcome.Skipped,
                FinishCleanupAndEnd(
                    controller,
                    exchangeCard: false));

            Assert.IsTrue(controller.IsActive);
            Assert.IsFalse(controller.HasPendingVictory);

            AssertCardRegistryIntegrity(controller);
        }
    }

    #endregion

    #region Abortion And Disposal

    [Test]
    public void InitializedMatch_CanAbortAndDispose()
    {
        MatchController controller = StartMatch(
            "Creature",
            "Neteru");

        for (int turn = 0; turn < 4; turn++)
        {
            EnterAttack(controller, true);
            FinishNormalTurn(controller, true);
        }

        int[] firstDeck =
            GetOrderedDeckIds(controller.PlayerOne);

        int[] secondDeck =
            GetOrderedDeckIds(controller.PlayerTwo);

        Assert.IsTrue(
            controller.AbortMatch().Success);

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);

        Assert.IsNull(controller.Winner);

        Assert.AreEqual(5, controller.TurnNumber);
        Assert.AreEqual(3, controller.RoundNumber);

        CollectionAssert.AreEqual(
            firstDeck,
            GetOrderedDeckIds(controller.PlayerOne));

        CollectionAssert.AreEqual(
            secondDeck,
            GetOrderedDeckIds(controller.PlayerTwo));

        AssertCardRegistryIntegrity(controller);

        Assert.IsFalse(controller.PlayerOne.IsDisposed);
        Assert.IsFalse(controller.PlayerTwo.IsDisposed);

        controller.Dispose();

        Assert.IsTrue(controller.IsDisposed);

        Assert.IsTrue(controller.PlayerOne.IsDisposed);
        Assert.IsTrue(controller.PlayerTwo.IsDisposed);

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);
    }

    [Test]
    public void PendingVictory_CanAbortWithoutLosingCardState()
    {
        MatchController controller = StartMatch();

        PlayerState active =
            EnterAttack(controller);

        CardInstance unresolved =
            FindAttackCardInHand(controller);

        Assert.IsNotNull(unresolved);

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                unresolved.InstanceId,
                CardZone.Hand,
                CardZone.Resolving));

        PlayerState loser =
            controller.Match.GetOpponent(active.PlayerId);

        Assert.AreEqual(
            MatchCommandOutcome.VictoryResolutionRejected,
            ApplyLethalDamage(controller, loser).Outcome);

        Assert.IsTrue(controller.HasPendingVictory);

        Assert.IsTrue(controller.AbortMatch().Success);

        Assert.AreEqual(
            MatchStatus.Aborted,
            controller.Status);

        Assert.IsNull(controller.Winner);
        Assert.IsFalse(controller.HasPendingVictory);

        Assert.AreEqual(
            MatchCommandOutcome.InvalidContext,
            controller.RetryPendingResourceVictory(
                loser.PlayerId).Outcome);

        AssertCardRegistryIntegrity(controller);
    }

    #endregion

    #region Deterministic Terminal Outcomes

    [Test]
    public void IdenticalMatches_ReproduceTerminalOutcome()
    {
        MatchController first =
            StartMatch("Titan", "Cyrus", seed: 123);

        MatchController second =
            StartMatch("Titan", "Cyrus", seed: 123);

        for (int turn = 0; turn < 4; turn++)
        {
            EnterAttack(first, true);
            FinishNormalTurn(first, true);

            EnterAttack(second, true);
            FinishNormalTurn(second, true);
        }

        PlayerState firstWinner =
            EnterAttack(first, true);

        PlayerState secondWinner =
            EnterAttack(second, true);

        PlayerState firstLoser =
            first.Match.GetOpponent(firstWinner.PlayerId);

        PlayerState secondLoser =
            second.Match.GetOpponent(secondWinner.PlayerId);

        Assert.IsTrue(
            ApplyLethalDamage(first, firstLoser)
                .IsMatchCompleted);

        Assert.IsTrue(
            ApplyLethalDamage(second, secondLoser)
                .IsMatchCompleted);

        AssertTerminalVictory(
            first,
            firstWinner,
            VictoryReason.DurabilityDepleted);

        AssertTerminalVictory(
            second,
            secondWinner,
            VictoryReason.DurabilityDepleted);

        Assert.AreEqual(
            first.Winner.PlayerId,
            second.Winner.PlayerId);

        Assert.AreEqual(
            first.TurnNumber,
            second.TurnNumber);

        Assert.AreEqual(
            first.RoundNumber,
            second.RoundNumber);

        CollectionAssert.AreEqual(
            GetOrderedDeckIds(first.PlayerOne),
            GetOrderedDeckIds(second.PlayerOne));

        CollectionAssert.AreEqual(
            GetOrderedDeckIds(first.PlayerTwo),
            GetOrderedDeckIds(second.PlayerTwo));
    }

    #endregion
}