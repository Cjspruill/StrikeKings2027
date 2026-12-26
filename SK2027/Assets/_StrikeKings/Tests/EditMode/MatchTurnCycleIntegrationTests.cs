using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchTurnCycleIntegrationTests
    : MatchFoundationIntegrationFixture
{
    private sealed class TurnMetrics
    {
        public int DrawnCards;
        public int PlacedEnergy;
        public int MandatoryDiscards;
        public bool ExchangedCard;
    }

    public static IEnumerable<TestCaseData> RosterCases()
    {
        MatchMode[] modes =
        {
            MatchMode.PlayerVsAI,
            MatchMode.LocalPlayerVsPlayer
        };

        foreach (MatchMode mode in modes)
        {
            for (int i = 0; i < FighterNames.Length; i++)
            {
                string fighterOne = FighterNames[i];

                string fighterTwo =
                    FighterNames[(i + 1) % FighterNames.Length];

                yield return new TestCaseData(
                    mode,
                    fighterOne,
                    fighterTwo,
                    1000 + i)
                    .SetName(
                        $"FullTurns_{mode}_" +
                        $"{fighterOne}_vs_{fighterTwo}");
            }
        }
    }

    #region Turn Execution Helpers

    private int FindOpeningSeed(bool playerOneStarts)
    {
        for (int seed = 0; seed < 1000; seed++)
        {
            bool opensFirst =
                new System.Random(seed).Next(0, 2) == 0;

            if (opensFirst == playerOneStarts)
                return seed;
        }

        throw new InvalidOperationException(
            "Unable to find opening-player seed.");
    }

    private TurnMetrics ExecuteFullTurn(
        MatchController controller,
        bool placeEnergy,
        bool exchangeCard)
    {
        Assert.IsTrue(controller.IsActive);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);

        PlayerState player = controller.ActivePlayer;

        PlayerState opponent =
            controller.Match.GetOpponent(player.PlayerId);

        int playerId = player.PlayerId;

        int originalTurn = controller.TurnNumber;
        int originalRound = controller.RoundNumber;

        int originalDurability =
            player.Durability.CurrentDurability;

        int opponentDurability =
            opponent.Durability.CurrentDurability;

        int expectedDraw =
            player.Fighter.AbilityType ==
                FighterAbilityType.AdditionalTurnDraw
                ? 3
                : 2;

        int deckBeforeDraw = player.DeckCount;
        int handBeforeDraw = player.HandCount;

        // These scenarios are deliberately bounded so
        // that no deck refresh is required.
        Assert.GreaterOrEqual(
            deckBeforeDraw,
            expectedDraw);

        // BEGIN DRAW

        Assert.IsTrue(
            controller.CanResolveBeginDraw(playerId));

        BeginDrawCommandResult draw =
            controller.ResolveBeginDraw(playerId);

        Assert.IsTrue(draw.Success);
        Assert.IsFalse(draw.IsMatchCompleted);

        Assert.AreEqual(
            MatchCommandOutcome.Completed,
            draw.Outcome);

        Assert.AreEqual(
            expectedDraw,
            draw.PhaseResult.DrawResult.DrawnCount);

        Assert.AreEqual(
            deckBeforeDraw - expectedDraw,
            player.DeckCount);

        Assert.AreEqual(
            handBeforeDraw + expectedDraw,
            player.HandCount);

        Assert.AreEqual(
            0,
            player.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            controller.CurrentPhase);

        // ENERGY PLACEMENT

        int energyBefore =
            player.Energy.AvailableEnergy;

        int placedEnergy = 0;

        if (placeEnergy)
        {
            while (true)
            {
                var eligible =
                    controller.GetEligibleEnergyCards(playerId);

                if (eligible.Count == 0)
                    break;

                Assert.Less(
                    placedEnergy,
                    EnergySystem.BasePlacementAllowance);

                CardInstance selected = eligible
                    .OrderBy(card => card.InstanceId)
                    .First();

                Assert.IsTrue(
                    controller.CanPlaceEnergy(
                        playerId,
                        selected.InstanceId));

                EnergyPlacementCommandResult placement =
                    controller.ResolveEnergyPlacement(
                        playerId,
                        selected.InstanceId);

                Assert.IsTrue(placement.Success);

                Assert.AreEqual(
                    CardZone.Energy,
                    controller.ZoneManager.GetZone(
                        selected.InstanceId));

                placedEnergy++;
            }
        }

        Assert.AreEqual(
            placedEnergy,
            player.Energy.EnergyPlacedThisTurn);

        Assert.AreEqual(
            energyBefore + placedEnergy,
            player.Energy.AvailableEnergy);

        Assert.LessOrEqual(
            player.Energy.AvailableEnergy,
            EnergySystem.MaxEnergy);

        Assert.IsTrue(
            controller.CompleteEnergyPhase(playerId).Success);

        Assert.AreEqual(
            MatchPhase.Attack,
            controller.CurrentPhase);

        // ATTACK
        // Pass without executing combat.

        int handBeforeAttack = player.HandCount;
        int energyBeforeAttack = player.Energy.AvailableEnergy;

        Assert.IsTrue(
            controller.CompleteAttackPhase(playerId).Success);

        Assert.AreEqual(
            AttackPhaseCompletionReason.Normal,
            controller.PhaseManager.LastAttackCompletionReason);

        Assert.AreEqual(
            handBeforeAttack,
            player.HandCount);

        Assert.AreEqual(
            energyBeforeAttack,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(
            MatchPhase.Cleanup,
            controller.CurrentPhase);

        // OPTIONAL CLEANUP EXCHANGE

        int handBeforeExchange = player.HandCount;
        int deckBeforeExchange = player.DeckCount;

        bool exchanged = false;

        if (exchangeCard)
        {
            var eligible =
                controller.GetEligibleCleanupExchangeCards(
                    playerId);

            Assert.Greater(eligible.Count, 0);

            Assert.GreaterOrEqual(
                deckBeforeExchange,
                1);

            CardInstance selected = eligible
                .OrderBy(card => card.InstanceId)
                .First();

            CleanupExchangeCommandResult exchange =
                controller.ResolveCleanupExchange(
                    playerId,
                    selected.InstanceId);

            Assert.IsTrue(exchange.Success);

            Assert.AreEqual(
                CleanupExchangePhaseOutcome.Completed,
                exchange.PhaseResult.Outcome);

            Assert.AreEqual(
                CardZone.DiscardPile,
                controller.ZoneManager.GetZone(
                    selected.InstanceId));

            Assert.AreEqual(
                1,
                exchange.PhaseResult.ExchangeResult.DrawnCount);

            Assert.AreEqual(
                deckBeforeExchange - 1,
                player.DeckCount);

            exchanged = true;
        }
        else
        {
            CleanupExchangeCommandResult decline =
                controller.ResolveCleanupExchange(
                    playerId,
                    null);

            Assert.IsTrue(decline.Success);

            Assert.AreEqual(
                CleanupExchangePhaseOutcome.Declined,
                decline.PhaseResult.Outcome);

            Assert.AreEqual(
                deckBeforeExchange,
                player.DeckCount);
        }

        Assert.AreEqual(
            handBeforeExchange,
            player.HandCount);

        // MANDATORY CLEANUP

        int handBeforeCleanup =
            player.HandCount;

        int expectedRequired =
            Math.Max(
                0,
                handBeforeCleanup - player.HandLimit);

        int? required =
            controller.GetRequiredCleanupDiscardCount(
                playerId);

        Assert.AreEqual(
            expectedRequired,
            required);

        int[] selection =
            player.GetCardsInZone(CardZone.Hand)
                .OrderBy(card => card.InstanceId)
                .Take(expectedRequired)
                .Select(card => card.InstanceId)
                .ToArray();

        Assert.IsTrue(
            controller.CanResolveMandatoryCleanup(
                playerId,
                selection));

        MandatoryCleanupCommandResult cleanup =
            controller.ResolveMandatoryCleanup(
                playerId,
                selection);

        Assert.IsTrue(cleanup.Success);
        Assert.IsTrue(cleanup.PhaseAdvanced);

        Assert.AreEqual(
            handBeforeCleanup - expectedRequired,
            player.HandCount);

        Assert.LessOrEqual(
            player.HandCount,
            player.HandLimit);

        foreach (int instanceId in selection)
        {
            Assert.AreEqual(
                CardZone.DiscardPile,
                controller.ZoneManager.GetZone(instanceId));
        }

        Assert.AreEqual(
            MatchPhase.End,
            controller.CurrentPhase);

        // END

        int opponentHandBefore =
            opponent.HandCount;

        int opponentDeckBefore =
            opponent.DeckCount;

        PhaseCompletionCommandResult end =
            controller.CompleteEndPhase(playerId);

        Assert.IsTrue(end.Success);
        Assert.IsTrue(end.TurnAdvanced);

        Assert.AreSame(
            opponent,
            controller.ActivePlayer);

        Assert.AreEqual(
            originalTurn + 1,
            controller.TurnNumber);

        int expectedRound =
            originalRound +
            (originalTurn % 2 == 0 ? 1 : 0);

        Assert.AreEqual(
            expectedRound,
            controller.RoundNumber);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);

        Assert.IsFalse(
            controller.TurnManager.IsCurrentTurnInitialized);

        Assert.AreEqual(
            opponentHandBefore,
            opponent.HandCount);

        Assert.AreEqual(
            opponentDeckBefore,
            opponent.DeckCount);

        // End-of-turn integrity.

        Assert.AreEqual(
            originalDurability,
            player.Durability.CurrentDurability);

        Assert.AreEqual(
            opponentDurability,
            opponent.Durability.CurrentDurability);

        Assert.IsFalse(controller.HasPendingVictory);
        Assert.IsFalse(controller.IsExecutingCommand);
        Assert.IsFalse(controller.IsResolving);

        foreach (PlayerState participant in new[]
        {
            controller.PlayerOne,
            controller.PlayerTwo
        })
        {
            Assert.AreEqual(
                0,
                participant.GetZoneCount(
                    CardZone.CommittedAttack));

            Assert.AreEqual(
                0,
                participant.GetZoneCount(
                    CardZone.Resolving));

            AssertManifestComposition(participant);
        }

        AssertCardRegistryIntegrity(controller);

        return new TurnMetrics
        {
            DrawnCards = expectedDraw,
            PlacedEnergy = placedEnergy,
            MandatoryDiscards = expectedRequired,
            ExchangedCard = exchanged
        };
    }

    private void AssertEquivalentRuntime(
        MatchController first,
        MatchController second)
    {
        Assert.AreEqual(
            first.Status,
            second.Status);

        Assert.AreEqual(
            first.CurrentPhase,
            second.CurrentPhase);

        Assert.AreEqual(
            first.TurnNumber,
            second.TurnNumber);

        Assert.AreEqual(
            first.RoundNumber,
            second.RoundNumber);

        Assert.AreEqual(
            first.ActivePlayer.PlayerId,
            second.ActivePlayer.PlayerId);

        PlayerState[] firstPlayers =
        {
            first.PlayerOne,
            first.PlayerTwo
        };

        PlayerState[] secondPlayers =
        {
            second.PlayerOne,
            second.PlayerTwo
        };

        for (int i = 0; i < firstPlayers.Length; i++)
        {
            PlayerState firstPlayer = firstPlayers[i];
            PlayerState secondPlayer = secondPlayers[i];

            CollectionAssert.AreEqual(
                GetOrderedDeckIds(firstPlayer),
                GetOrderedDeckIds(secondPlayer));

            Assert.AreEqual(
                firstPlayer.Durability.CurrentDurability,
                secondPlayer.Durability.CurrentDurability);

            Assert.AreEqual(
                firstPlayer.Energy.AvailableEnergy,
                secondPlayer.Energy.AvailableEnergy);

            foreach (CardZone zone in
                Enum.GetValues(typeof(CardZone)))
            {
                if (zone == CardZone.None)
                    continue;

                CollectionAssert.AreEqual(
                    firstPlayer.GetCardsInZone(zone)
                        .Select(card => card.InstanceId)
                        .OrderBy(id => id),
                    secondPlayer.GetCardsInZone(zone)
                        .Select(card => card.InstanceId)
                        .OrderBy(id => id));
            }
        }
    }

    #endregion

    #region Fighter Roster Integration

    [TestCaseSource(nameof(RosterCases))]
    public void FighterRoster_CompletesEightConsecutiveTurns(
        MatchMode mode,
        string fighterOne,
        string fighterTwo,
        int seed)
    {
        MatchController controller = StartMatch(
            fighterOne,
            fighterTwo,
            mode,
            seed);

        for (int turn = 1; turn <= 8; turn++)
        {
            ExecuteFullTurn(
                controller,
                placeEnergy: turn % 3 != 0,
                exchangeCard: turn % 2 == 0);
        }

        Assert.AreEqual(9, controller.TurnNumber);
        Assert.AreEqual(5, controller.RoundNumber);

        Assert.IsTrue(controller.IsActive);

        Assert.AreSame(
            controller.OpeningPlayer,
            controller.ActivePlayer);
    }

    [Test]
    public void Abraxas_RetainsSevenCardsAcrossTurns()
    {
        MatchController controller = StartMatch(
            "Abraxas",
            "Bones",
            seed: FindOpeningSeed(true));

        PlayerState abraxas =
            controller.PlayerOne;

        Assert.AreSame(
            abraxas,
            controller.ActivePlayer);

        TurnMetrics firstTurn = ExecuteFullTurn(
            controller,
            placeEnergy: false,
            exchangeCard: false);

        Assert.AreEqual(
            2,
            firstTurn.DrawnCards);

        Assert.AreEqual(
            0,
            firstTurn.MandatoryDiscards);

        Assert.AreEqual(7, abraxas.HandCount);

        ExecuteFullTurn(
            controller,
            placeEnergy: false,
            exchangeCard: false);

        TurnMetrics secondTurn = ExecuteFullTurn(
            controller,
            placeEnergy: false,
            exchangeCard: false);

        Assert.AreEqual(
            2,
            secondTurn.MandatoryDiscards);

        Assert.AreEqual(7, abraxas.HandCount);
    }

    [Test]
    public void Bones_DrawsThreeEveryOwnTurn()
    {
        MatchController controller = StartMatch(
            "Bones",
            "Titan",
            seed: FindOpeningSeed(true));

        Assert.AreEqual(
            5,
            controller.PlayerOne.HandCount);

        for (int turn = 1; turn <= 6; turn++)
        {
            int expectedDraw =
                controller.ActivePlayer ==
                    controller.PlayerOne
                        ? 3
                        : 2;

            TurnMetrics metrics = ExecuteFullTurn(
                controller,
                placeEnergy: false,
                exchangeCard: false);

            Assert.AreEqual(
                expectedDraw,
                metrics.DrawnCards);
        }

        Assert.AreEqual(7, controller.TurnNumber);
        Assert.AreEqual(4, controller.RoundNumber);
    }

    #endregion

    #region Full Deck Stress Testing

    [TestCase(MatchMode.PlayerVsAI, 123)]
    [TestCase(MatchMode.LocalPlayerVsPlayer, 456)]
    public void SixtyTurns_ReachExactDeckExhaustionBoundary(
        MatchMode mode,
        int seed)
    {
        MatchController controller = StartMatch(
            "Bones",
            "Bones",
            mode,
            seed);

        int totalDrawn = 0;
        int totalExchanges = 0;

        for (int turn = 1; turn <= 60; turn++)
        {
            TurnMetrics metrics = ExecuteFullTurn(
                controller,
                placeEnergy: true,
                exchangeCard: true);

            totalDrawn += metrics.DrawnCards;

            if (metrics.ExchangedCard)
                totalExchanges++;
        }

        Assert.AreEqual(180, totalDrawn);
        Assert.AreEqual(60, totalExchanges);

        Assert.AreEqual(
            0,
            controller.PlayerOne.DeckCount);

        Assert.AreEqual(
            0,
            controller.PlayerTwo.DeckCount);

        Assert.AreEqual(
            5,
            controller.PlayerOne.HandCount);

        Assert.AreEqual(
            5,
            controller.PlayerTwo.HandCount);

        Assert.AreEqual(
            60,
            controller.PlayerOne.Durability.CurrentDurability);

        Assert.AreEqual(
            60,
            controller.PlayerTwo.Durability.CurrentDurability);

        Assert.AreEqual(61, controller.TurnNumber);
        Assert.AreEqual(31, controller.RoundNumber);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);

        Assert.IsTrue(controller.IsActive);

        AssertCardRegistryIntegrity(controller);

        AssertManifestComposition(controller.PlayerOne);
        AssertManifestComposition(controller.PlayerTwo);
    }

    #endregion

    #region Deterministic Turn Sequences

    [TestCase(123)]
    [TestCase(456)]
    public void SameSeedAndCommands_ReproduceRuntimeState(
        int seed)
    {
        MatchController first =
            StartMatch("Abraxas", "Bones", seed: seed);

        MatchController second =
            StartMatch("Abraxas", "Bones", seed: seed);

        AssertEquivalentRuntime(first, second);

        for (int turn = 1; turn <= 10; turn++)
        {
            bool placeEnergy = turn % 3 != 0;
            bool exchangeCard = turn % 2 == 0;

            ExecuteFullTurn(
                first,
                placeEnergy,
                exchangeCard);

            ExecuteFullTurn(
                second,
                placeEnergy,
                exchangeCard);

            AssertEquivalentRuntime(first, second);
        }
    }

    #endregion

    #region Rejected Command Recovery

    [Test]
    public void InvalidCommands_DoNotBreakFullTurnLifecycle()
    {
        MatchController controller = StartMatch(
            "Bones",
            "Abraxas",
            seed: FindOpeningSeed(true));

        PlayerState player =
            controller.ActivePlayer;

        PlayerState opponent =
            controller.Match.GetOpponent(player.PlayerId);

        int playerId = player.PlayerId;

        int[] initialDeck =
            GetOrderedDeckIds(player);

        int[] initialHand =
            GetHandIds(player);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            controller.ResolveBeginDraw(
                opponent.PlayerId).Outcome);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            controller.CompleteAttackPhase(
                playerId).Outcome);

        CollectionAssert.AreEqual(
            initialDeck,
            GetOrderedDeckIds(player));

        CollectionAssert.AreEqual(
            initialHand,
            GetHandIds(player));

        Assert.IsTrue(
            controller.ResolveBeginDraw(playerId).Success);

        Assert.AreEqual(8, player.HandCount);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            controller.ResolveBeginDraw(playerId).Outcome);

        Assert.AreEqual(8, player.HandCount);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            controller.ResolveEnergyPlacement(
                playerId,
                9999).Outcome);

        Assert.IsTrue(
            controller.CompleteEnergyPhase(playerId).Success);

        Assert.IsTrue(
            controller.CompleteAttackPhase(playerId).Success);

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            controller.ResolveMandatoryCleanup(
                playerId,
                Array.Empty<int>()).Outcome);

        Assert.IsTrue(
            controller.ResolveCleanupExchange(
                playerId,
                null).Success);

        Assert.AreEqual(
            3,
            controller.GetRequiredCleanupDiscardCount(
                playerId));

        Assert.AreEqual(
            MatchCommandOutcome.PhaseRejected,
            controller.ResolveMandatoryCleanup(
                playerId,
                Array.Empty<int>()).Outcome);

        Assert.AreEqual(8, player.HandCount);

        int[] validSelection =
            player.GetCardsInZone(CardZone.Hand)
                .Take(3)
                .Select(card => card.InstanceId)
                .ToArray();

        Assert.IsTrue(
            controller.ResolveMandatoryCleanup(
                playerId,
                validSelection).Success);

        Assert.AreEqual(5, player.HandCount);

        Assert.IsTrue(
            controller.CompleteEndPhase(playerId).Success);

        Assert.AreSame(
            opponent,
            controller.ActivePlayer);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);

        Assert.AreEqual(2, controller.TurnNumber);

        AssertCardRegistryIntegrity(controller);

        AssertManifestComposition(player);
        AssertManifestComposition(opponent);
    }

    #endregion
}