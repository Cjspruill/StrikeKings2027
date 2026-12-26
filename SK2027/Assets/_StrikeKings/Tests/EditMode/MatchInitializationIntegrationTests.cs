using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;

public class MatchInitializationIntegrationTests
    : MatchFoundationIntegrationFixture
{
    public static IEnumerable<TestCaseData> OrderedMatchups()
    {
        MatchMode[] modes =
        {
            MatchMode.PlayerVsAI,
            MatchMode.LocalPlayerVsPlayer
        };

        foreach (MatchMode mode in modes)
        {
            for (int first = 0; first < FighterNames.Length; first++)
            {
                for (int second = 0; second < FighterNames.Length; second++)
                {
                    string fighterOne = FighterNames[first];
                    string fighterTwo = FighterNames[second];

                    int seed = 100 +
                        (first * FighterNames.Length) +
                        second;

                    yield return new TestCaseData(
                        mode,
                        fighterOne,
                        fighterTwo,
                        seed)
                        .SetName(
                            $"Startup_{mode}_" +
                            $"{fighterOne}_vs_{fighterTwo}");
                }
            }
        }
    }

    private void AssertInitializedPlayer(
        PlayerState player,
        FighterData expectedFighter,
        PlayerDeckInitializationResult deckResult,
        StartingHandInitializationResult handResult)
    {
        Assert.AreSame(
            expectedFighter,
            player.Fighter.Definition);

        Assert.IsTrue(player.IsActive);
        Assert.IsFalse(player.IsDisposed);

        Assert.IsTrue(deckResult.Success);
        Assert.IsTrue(handResult.Success);

        Assert.AreEqual(
            player.PlayerId,
            deckResult.OwnerId);

        Assert.AreEqual(
            player.PlayerId,
            handResult.OwnerId);

        Assert.AreEqual(
            125,
            deckResult.RegisteredCardCount);

        Assert.AreEqual(5, handResult.DrawnCount);

        Assert.AreEqual(120, player.DeckCount);
        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(0, player.DiscardCount);

        Assert.AreEqual(
            expectedFighter.StartingDurability,
            player.Durability.CurrentDurability);

        Assert.AreEqual(
            expectedFighter.StartingDurability,
            player.Durability.MaxDurability);

        Assert.AreEqual(
            0,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(
            0,
            player.Energy.EnergyPlacedThisTurn);

        int expectedHandLimit =
            expectedFighter.AbilityType ==
                FighterAbilityType.IncreasedHandLimit
                ? 7
                : 5;

        Assert.AreEqual(
            expectedHandLimit,
            player.HandLimit);

        Assert.IsTrue(
            player.Cards.IsStartingHandInitialized);

        Assert.AreEqual(
            -1,
            player.CardOperations.LastResolvedTurnNumber);

        Assert.AreEqual(
            0,
            player.Fighter.AttackAbilityUses);

        Assert.AreEqual(
            0,
            player.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            0,
            player.Fighter.RoundAbilityUses);

        Assert.AreEqual(
            0,
            player.Fighter.MatchAbilityUses);

        foreach (CardZone zone in
            Enum.GetValues(typeof(CardZone)))
        {
            if (zone == CardZone.None ||
                zone == CardZone.DrawPile ||
                zone == CardZone.Hand)
            {
                continue;
            }

            Assert.AreEqual(
                0,
                player.GetZoneCount(zone),
                $"Unexpected cards in {zone}");
        }

        CollectionAssert.AreEquivalent(
            handResult.DrawnCards
                .Select(card => card.InstanceId),
            GetHandIds(player));

        CollectionAssert.AreEquivalent(
            player.GetCardsInZone(CardZone.DrawPile)
                .Select(card => card.InstanceId),
            GetOrderedDeckIds(player));

        AssertManifestComposition(player);
    }

    private void AssertInitializedMatch(
        MatchController controller,
        MatchInitializationResult result)
    {
        Assert.IsTrue(
            result.Success,
            result.ErrorMessage);

        Assert.AreEqual(
            MatchInitializationOutcome.Initialized,
            result.Outcome);

        Assert.AreEqual(
            MatchStatus.Active,
            controller.Status);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            controller.CurrentPhase);

        Assert.AreEqual(1, controller.TurnNumber);
        Assert.AreEqual(1, controller.RoundNumber);

        Assert.IsNotNull(controller.ActivePlayer);

        Assert.AreSame(
            controller.OpeningPlayer,
            controller.ActivePlayer);

        Assert.AreEqual(
            controller.ActivePlayer.PlayerId,
            result.OpeningPlayerId);

        Assert.AreEqual(
            VictoryReason.None,
            controller.VictoryReason);

        Assert.IsNull(controller.Winner);

        Assert.IsTrue(controller.IsActive);
        Assert.IsTrue(controller.OwnsParticipants);

        Assert.IsFalse(controller.IsTerminal);
        Assert.IsFalse(controller.IsDisposed);
        Assert.IsFalse(controller.IsResolving);
        Assert.IsFalse(controller.IsExecutingCommand);
        Assert.IsFalse(controller.IsInitializingMatch);
        Assert.IsFalse(controller.HasPendingVictory);

        Assert.IsFalse(
            controller.TurnManager.IsCurrentTurnInitialized);

        Assert.IsTrue(
            controller.CanResolveBeginDraw(
                controller.ActivePlayer.PlayerId));

        PlayerState opponent =
            controller.Match.GetOpponent(
                controller.ActivePlayer.PlayerId);

        Assert.IsFalse(
            controller.CanResolveBeginDraw(
                opponent.PlayerId));

        AssertCardRegistryIntegrity(controller);
    }

    #region Complete Fighter Matchup Coverage

    [TestCaseSource(nameof(OrderedMatchups))]
    public void AllFighterMatchups_InitializeCorrectly(
        MatchMode mode,
        string fighterOne,
        string fighterTwo,
        int seed)
    {
        MatchController controller = CreateMatch(
            fighterOne,
            fighterTwo,
            mode,
            seed);

        MatchInitializationResult result =
            controller.InitializeMatch();

        AssertInitializedMatch(
            controller,
            result);

        Assert.AreEqual(
            mode,
            controller.Mode);

        AssertInitializedPlayer(
            controller.PlayerOne,
            LoadFighter(fighterOne),
            result.PlayerOneDeckResult,
            result.PlayerOneHandResult);

        AssertInitializedPlayer(
            controller.PlayerTwo,
            LoadFighter(fighterTwo),
            result.PlayerTwoDeckResult,
            result.PlayerTwoHandResult);

        Assert.AreNotSame(
            controller.PlayerOne,
            controller.PlayerTwo);

        Assert.AreNotSame(
            controller.PlayerOne.Fighter,
            controller.PlayerTwo.Fighter);

        Assert.AreNotSame(
            controller.PlayerOne.Durability,
            controller.PlayerTwo.Durability);

        Assert.AreNotSame(
            controller.PlayerOne.Energy,
            controller.PlayerTwo.Energy);

        Assert.AreSame(
            controller.ZoneManager,
            controller.PlayerOne.ZoneManager);

        Assert.AreSame(
            controller.ZoneManager,
            controller.PlayerTwo.ZoneManager);

        int expectedOpeningPlayerId =
            new System.Random(seed).Next(0, 2) == 0
                ? controller.PlayerOne.PlayerId
                : controller.PlayerTwo.PlayerId;

        Assert.AreEqual(
            expectedOpeningPlayerId,
            result.OpeningPlayerId);

        Assert.IsTrue(Database.IsInitialized);
    }

    #endregion

    #region Deterministic Startup

    [TestCase(0)]
    [TestCase(123)]
    [TestCase(456)]
    public void SameSeed_ReproducesCompleteStartup(int seed)
    {
        MatchController first =
            CreateMatch(seed: seed);

        MatchController second =
            CreateMatch(seed: seed);

        MatchInitializationResult firstResult =
            first.InitializeMatch();

        MatchInitializationResult secondResult =
            second.InitializeMatch();

        AssertInitializedMatch(first, firstResult);
        AssertInitializedMatch(second, secondResult);

        Assert.AreEqual(
            firstResult.OpeningPlayerId,
            secondResult.OpeningPlayerId);

        CollectionAssert.AreEqual(
            GetOrderedDeckIds(first.PlayerOne),
            GetOrderedDeckIds(second.PlayerOne));

        CollectionAssert.AreEqual(
            GetOrderedDeckIds(first.PlayerTwo),
            GetOrderedDeckIds(second.PlayerTwo));

        CollectionAssert.AreEqual(
            firstResult.PlayerOneHandResult.DrawnCards
                .Select(card => card.InstanceId),
            secondResult.PlayerOneHandResult.DrawnCards
                .Select(card => card.InstanceId));

        CollectionAssert.AreEqual(
            firstResult.PlayerTwoHandResult.DrawnCards
                .Select(card => card.InstanceId),
            secondResult.PlayerTwoHandResult.DrawnCards
                .Select(card => card.InstanceId));

        for (int id = 1; id <= 250; id++)
        {
            CardInstance firstCard =
                first.ZoneManager.GetCard(id);

            CardInstance secondCard =
                second.ZoneManager.GetCard(id);

            Assert.AreNotSame(firstCard, secondCard);

            Assert.AreSame(
                firstCard.Definition,
                secondCard.Definition);
        }
    }

    [Test]
    public void IndependentMatches_DoNotShareRuntimeState()
    {
        MatchController first =
            StartMatch(seed: 123);

        MatchController second =
            StartMatch(seed: 123);

        PlayerState firstActive =
            first.ActivePlayer;

        PlayerState secondActive =
            second.ActivePlayer;

        int[] secondDeckBefore =
            GetOrderedDeckIds(secondActive);

        int[] secondHandBefore =
            GetHandIds(secondActive);

        Assert.IsTrue(
            first.ResolveBeginDraw(
                firstActive.PlayerId).Success);

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            first.CurrentPhase);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            second.CurrentPhase);

        CollectionAssert.AreEqual(
            secondDeckBefore,
            GetOrderedDeckIds(secondActive));

        CollectionAssert.AreEqual(
            secondHandBefore,
            GetHandIds(secondActive));

        Assert.IsFalse(
            second.TurnManager.IsCurrentTurnInitialized);

        Assert.AreNotSame(
            first.ZoneManager,
            second.ZoneManager);
    }

    #endregion

    #region Initialization Failure Recovery

    [Test]
    public void MissingCatalogDefinition_CanRepairAndRetry()
    {
        ApplyCatalog(
            CatalogDefinitions.Skip(1).ToArray());

        MatchController controller =
            CreateMatch();

        MatchInitializationResult rejected =
            controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidCatalog,
            rejected.Outcome);

        Assert.AreEqual(
            MatchStatus.NotStarted,
            controller.Status);

        Assert.AreEqual(
            0,
            controller.ZoneManager.RegisteredCardCount);

        Assert.IsNull(controller.ActivePlayer);

        Assert.IsFalse(
            controller.PlayerOne.Cards.IsStartingHandInitialized);

        Assert.IsFalse(
            controller.PlayerTwo.Cards.IsStartingHandInitialized);

        ApplyCatalog(CatalogDefinitions);

        MatchInitializationResult retry =
            controller.InitializeMatch();

        AssertInitializedMatch(controller, retry);

        AssertManifestComposition(controller.PlayerOne);
        AssertManifestComposition(controller.PlayerTwo);
    }

    [Test]
    public void IncorrectCatalogCardType_CanRepairAndRetry()
    {
        CardData original =
            CatalogDefinitions[0];

        CardType incorrectType =
            original.CardType == CardType.Energy
                ? CardType.Attack
                : CardType.Energy;

        CardData replacement = CreateDefinition(
            incorrectType,
            original.CardId);

        CardData[] invalidCatalog =
            CatalogDefinitions.ToArray();

        invalidCatalog[0] = replacement;

        ApplyCatalog(invalidCatalog);

        MatchController controller =
            CreateMatch();

        MatchInitializationResult rejected =
            controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidCatalog,
            rejected.Outcome);

        Assert.AreEqual(
            0,
            controller.ZoneManager.RegisteredCardCount);

        Assert.AreEqual(
            MatchStatus.NotStarted,
            controller.Status);

        ApplyCatalog(CatalogDefinitions);

        MatchInitializationResult retry =
            controller.InitializeMatch();

        AssertInitializedMatch(controller, retry);

        AssertManifestComposition(controller.PlayerOne);
        AssertManifestComposition(controller.PlayerTwo);
    }

    [Test]
    public void DuplicateStartup_PreservesExactCardOrdering()
    {
        MatchController controller =
            StartMatch();

        int[] firstDeck =
            GetOrderedDeckIds(controller.PlayerOne);

        int[] secondDeck =
            GetOrderedDeckIds(controller.PlayerTwo);

        int[] firstHand =
            GetHandIds(controller.PlayerOne);

        int[] secondHand =
            GetHandIds(controller.PlayerTwo);

        PlayerState openingPlayer =
            controller.OpeningPlayer;

        MatchInitializationResult duplicate =
            controller.InitializeMatch();

        Assert.AreEqual(
            MatchInitializationOutcome.InvalidContext,
            duplicate.Outcome);

        CollectionAssert.AreEqual(
            firstDeck,
            GetOrderedDeckIds(controller.PlayerOne));

        CollectionAssert.AreEqual(
            secondDeck,
            GetOrderedDeckIds(controller.PlayerTwo));

        CollectionAssert.AreEqual(
            firstHand,
            GetHandIds(controller.PlayerOne));

        CollectionAssert.AreEqual(
            secondHand,
            GetHandIds(controller.PlayerTwo));

        Assert.AreSame(
            openingPlayer,
            controller.OpeningPlayer);

        AssertCardRegistryIntegrity(controller);
    }

    [Test]
    public void AbortedSession_DoesNotPreventFreshMatchCreation()
    {
        MatchController first =
            StartMatch(seed: 123);

        Assert.IsTrue(first.AbortMatch().Success);

        MatchController second =
            CreateMatch(seed: 123);

        Assert.AreEqual(
            MatchStatus.NotStarted,
            second.Status);

        Assert.AreEqual(
            0,
            second.ZoneManager.RegisteredCardCount);

        MatchInitializationResult result =
            second.InitializeMatch();

        AssertInitializedMatch(second, result);

        Assert.AreEqual(
            MatchStatus.Aborted,
            first.Status);

        Assert.AreNotSame(
            first.ZoneManager,
            second.ZoneManager);

        Assert.AreNotSame(
            first.PlayerOne,
            second.PlayerOne);

        Assert.AreNotSame(
            first.PlayerTwo,
            second.PlayerTwo);
    }

    #endregion
}