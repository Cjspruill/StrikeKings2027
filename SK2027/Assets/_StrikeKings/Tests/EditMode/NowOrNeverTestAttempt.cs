using NUnit.Framework;
using StrikeKings.Core;

internal static class NowOrNeverTestAttempt
{
    internal static bool CanCreateFinalized(
        MatchState match,
        PlayerState player,
        CardInstance card,
        int firstDie,
        int secondDie,
        bool discardCard)
    {
        return discardCard &&
            match.IsActive &&
            !match.IsResolving &&
            match.CurrentPhase == MatchPhase.Attack &&
            match.ActivePlayerId == player.PlayerId &&
            !match.HasCommittedAttackThisTurn &&
            card.CardType == CardType.NowOrNever &&
            player.Energy.AvailableEnergy >= 2 &&
            firstDie >= 1 &&
            firstDie <= 6 &&
            secondDie >= 1 &&
            secondDie <= 6 &&
            CountUnresolvedCards(match.PlayerOne) == 0 &&
            CountUnresolvedCards(match.PlayerTwo) == 0;
    }

    internal static NowOrNeverVictoryEvidence
        CreateFinalized(
            MatchController controller,
            PlayerState player,
            CardInstance card,
            int firstDie,
            int secondDie)
    {
        return CreateFinalized(
            controller.NowOrNeverCommitments,
            controller.NowOrNeverFinalizations,
            player,
            card,
            firstDie,
            secondDie);
    }

    internal static NowOrNeverVictoryEvidence
        CreateFinalized(
            PhaseManager phases,
            PlayerState player,
            CardInstance card,
            int firstDie,
            int secondDie)
    {
        var validator =
            new NowOrNeverValidator(phases);

        var commitments =
            new NowOrNeverCommitmentResolver(
                validator);

        var finalizations =
            new NowOrNeverFinalizationResolver(
                commitments);

        return CreateFinalized(
            commitments,
            finalizations,
            player,
            card,
            firstDie,
            secondDie);
    }

    private static NowOrNeverVictoryEvidence
        CreateFinalized(
            NowOrNeverCommitmentResolver commitments,
            NowOrNeverFinalizationResolver finalizations,
            PlayerState player,
            CardInstance card,
            int firstDie,
            int secondDie)
    {
        DiceService dice =
            CreateDiceService(firstDie, secondDie);

        NowOrNeverCommitment commitment = null;

        try
        {
            var committed =
                commitments.TryCommit(
                    player.PlayerId,
                    card.InstanceId);

            commitment = committed.Commitment;

            Assert.IsTrue(
                committed.Success,
                committed.Outcome.ToString());

            var executionResolver =
                new NowOrNeverExecutionResolver(
                    commitments,
                    dice);

            var executed =
                executionResolver.TryExecute(
                    commitment);

            Assert.IsTrue(
                executed.Success,
                executed.Outcome.ToString());

            Assert.AreEqual(
                firstDie,
                executed.Execution.FirstDie);

            Assert.AreEqual(
                secondDie,
                executed.Execution.SecondDie);

            var finalized =
                finalizations.TryFinalize(
                    commitment);

            Assert.IsTrue(
                finalized.Success,
                finalized.Outcome.ToString());

            Assert.IsTrue(
                finalized.HasVictoryEvidence);

            return finalized.Finalization
                .VictoryEvidence;
        }
        finally
        {
            // Test-only recovery if an assertion fails
            // before the resolution lock is released.

            if (commitment != null &&
                commitments.OwnsCurrentCommitment(
                    commitment))
            {
                MatchState match =
                    commitments.Match;

                CardZone zone =
                    match.ZoneManager.GetZone(
                        commitment.CardInstanceId);

                if (zone == CardZone.CommittedAttack ||
                    zone == CardZone.Resolving)
                {
                    match.ZoneManager.TryTransferCard(
                        commitment.CardInstanceId,
                        zone,
                        CardZone.DiscardPile);
                }

                match.TryEndResolution();
            }
        }
    }

    private static DiceService CreateDiceService(
        int firstDie,
        int secondDie)
    {
        for (int seed = 1; seed <= 4096; seed++)
        {
            var candidate =
                new DiceService(
                    new RandomService(seed));

            DiceRollResult roll =
                candidate.RollTwoD6();

            if (roll.FirstDie == firstDie &&
                roll.SecondDie == secondDie)
            {
                return new DiceService(
                    new RandomService(seed));
            }
        }

        throw new System.InvalidOperationException(
            "Unable to locate the requested dice pair.");
    }

    private static int CountUnresolvedCards(
        PlayerState player)
    {
        return player.GetZoneCount(
                CardZone.CommittedAttack) +
            player.GetZoneCount(
                CardZone.Resolving);
    }

    internal static NowOrNeverVictoryEvidence
    CreateSyntheticFinalized(
        PhaseManager phases,
        ref int nextInstanceId,
        System.Collections.Generic.IList<CardData>
            createdDefinitions,
        int firstDie = 1,
        int secondDie = 2)
    {
        PlayerState player =
            phases.Match.ActivePlayer;

        var energyDefinition =
            UnityEngine.ScriptableObject
                .CreateInstance<EnergyCardData>();

        var nowOrNeverDefinition =
            UnityEngine.ScriptableObject
                .CreateInstance<NowOrNeverCardData>();

        createdDefinitions.Add(energyDefinition);
        createdDefinitions.Add(nowOrNeverDefinition);

        CardZoneManager zones =
            phases.Match.ZoneManager;

        while (player.Energy.AvailableEnergy < 2)
        {
            zones.RegisterCard(
                new CardInstance(
                    nextInstanceId++,
                    player.PlayerId,
                    energyDefinition),
                CardZone.Energy);
        }

        var card =
            new CardInstance(
                nextInstanceId++,
                player.PlayerId,
                nowOrNeverDefinition);

        zones.RegisterCard(card, CardZone.Hand);

        return CreateFinalized(
            phases,
            player,
            card,
            firstDie,
            secondDie);
    }

    internal static void DestroyDefinitions(
        System.Collections.Generic.IList<CardData> definitions)
    {
        foreach (CardData definition in definitions)
        {
            UnityEngine.Object.DestroyImmediate(
                definition);
        }

        definitions.Clear();
    }
}