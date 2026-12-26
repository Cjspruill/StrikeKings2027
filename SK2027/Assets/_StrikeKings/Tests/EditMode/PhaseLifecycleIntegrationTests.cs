using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class PhaseLifecycleIntegrationTests
{
    private CardDatabase database;
    private FighterData fighterOne;
    private FighterData fighterTwo;

    private readonly List<CardData> definitions =
        new List<CardData>();

    [SetUp]
    public void SetUp()
    {
        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        fighterOne =
            ScriptableObject.CreateInstance<FighterData>();

        fighterTwo =
            ScriptableObject.CreateInstance<FighterData>();

        CreateCatalog();
    }

    [TearDown]
    public void TearDown()
    {
        foreach (CardData definition in definitions)
        {
            UnityEngine.Object.DestroyImmediate(
                definition);
        }

        definitions.Clear();

        UnityEngine.Object.DestroyImmediate(database);
        UnityEngine.Object.DestroyImmediate(fighterOne);
        UnityEngine.Object.DestroyImmediate(fighterTwo);
    }

    #region Test Infrastructure

    private void CreateCatalog()
    {
        var rules =
            StrikeKingsDeckManifest.CreateRules();

        foreach (DeckCompositionRule rule in rules.Rules)
        {
            CardData definition = rule.CardType switch
            {
                CardType.Attack =>
                    ScriptableObject
                        .CreateInstance<AttackCardData>(),

                CardType.Energy =>
                    ScriptableObject
                        .CreateInstance<EnergyCardData>(),

                CardType.Special =>
                    ScriptableObject
                        .CreateInstance<SpecialCardData>(),

                CardType.NowOrNever =>
                    ScriptableObject
                        .CreateInstance<NowOrNeverCardData>(),

                _ => throw new InvalidOperationException(
                    "Unsupported card type.")
            };

            var serialized =
                new SerializedObject(definition);

            serialized.FindProperty("cardId").stringValue =
                rule.CardId;

            serialized.ApplyModifiedPropertiesWithoutUndo();

            definitions.Add(definition);
        }

        var databaseSerialized =
            new SerializedObject(database);

        var activeCards =
            databaseSerialized.FindProperty("activeCards");

        activeCards.arraySize = definitions.Count;

        for (int i = 0; i < definitions.Count; i++)
        {
            activeCards
                .GetArrayElementAtIndex(i)
                .objectReferenceValue = definitions[i];
        }

        databaseSerialized.FindProperty("excludedCards")
            .arraySize = 0;

        databaseSerialized
            .ApplyModifiedPropertiesWithoutUndo();

        database.Initialize();
    }

    private static void ConfigureAbility(
        FighterData definition,
        FighterAbilityType ability)
    {
        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("abilityType").intValue =
            (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private MatchHarness StartMatch(
        int openingPlayerId = 4,
        int seed = 12345)
    {
        return new MatchHarness(
            database,
            fighterOne,
            fighterTwo,
            openingPlayerId,
            seed);
    }

    private sealed class MatchHarness : IDisposable
    {
        public CardZoneManager Zones { get; }

        public PlayerState PlayerOne { get; }

        public PlayerState PlayerTwo { get; }

        public MatchState Match { get; }

        public TurnManager Turns { get; }

        public PhaseManager Phases { get; }

        public MatchHarness(
            CardDatabase database,
            FighterData fighterOne,
            FighterData fighterTwo,
            int openingPlayerId,
            int seed)
        {
            Zones = new CardZoneManager();

            var allocator =
                new CardInstanceIdAllocator();

            var seedRandom =
                new System.Random(seed);

            PlayerOne = new PlayerState(
                4,
                fighterOne,
                Zones,
                new System.Random(seedRandom.Next()));

            PlayerTwo = new PlayerState(
                9,
                fighterTwo,
                Zones,
                new System.Random(seedRandom.Next()));

            var settings = new MatchSettings(
                MatchMode.PlayerVsAI,
                MatchInputScheme.KeyboardMouse,
                AIDifficulty.Medium,
                seed,
                database,
                fighterOne,
                fighterTwo);

            Match = new MatchState(
                settings,
                PlayerOne,
                PlayerTwo);

            Turns = new TurnManager(Match);

            Phases = new PhaseManager(
                Match,
                Turns);

            Assert.IsTrue(
                Match.TryBeginInitialization());

            var deckInitializer =
                new PlayerDeckInitializer(
                    database,
                    allocator,
                    Zones);

            Assert.IsTrue(
                deckInitializer.Initialize(PlayerOne).Success);

            Assert.IsTrue(
                deckInitializer.Initialize(PlayerTwo).Success);

            var handInitializer =
                new StartingHandInitializer();

            Assert.IsTrue(
                handInitializer.Initialize(PlayerOne).Success);

            Assert.IsTrue(
                handInitializer.Initialize(PlayerTwo).Success);

            Assert.IsTrue(
                Match.TryActivate(openingPlayerId));
        }

        public void Dispose()
        {
            PlayerOne.Dispose();
            PlayerTwo.Dispose();
        }
    }

    private sealed class TurnSummary
    {
        public int PlayerId;
        public int DrawnCount;
        public int EnergyPlaced;
        public int MandatoryDiscards;

        public CleanupExchangePhaseOutcome ExchangeOutcome;
    }

    #endregion

    #region Full Turn Helper

    private static TurnSummary RunTurn(
        MatchHarness harness,
        bool placeEnergy = false,
        bool exchange = false,
        bool failedNowOrNever = false)
    {
        MatchState match = harness.Match;
        PhaseManager phases = harness.Phases;

        PlayerState player = match.ActivePlayer;

        int playerId = player.PlayerId;

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        var draw =
            phases.ResolveBeginDraw(playerId);

        Assert.IsTrue(
            draw.Success,
            $"Draw failed: {draw.Outcome}");

        Assert.AreEqual(
            MatchPhase.EnergyPlacement,
            match.CurrentPhase);

        int placed = 0;

        if (placeEnergy)
        {
            for (int i = 0; i < EnergySystem.MaxEnergy; i++)
            {
                var eligible =
                    phases.GetEligibleEnergyCards(playerId);

                if (eligible.Count == 0)
                    break;

                CardInstance selected = eligible
                    .OrderBy(card => card.InstanceId)
                    .First();

                Assert.IsTrue(
                    phases.ResolveEnergyPlacement(
                        playerId,
                        selected.InstanceId).Success);

                placed++;
            }
        }

        Assert.IsTrue(
            phases.TryCompleteEnergyPhase(playerId));

        Assert.AreEqual(
            MatchPhase.Attack,
            match.CurrentPhase);

        if (failedNowOrNever)
        {
            CardInstance nowOrNever =
                player.GetCardsInZone(CardZone.Hand)
                    .FirstOrDefault(card =>
                        card.CardType == CardType.NowOrNever);

            if (nowOrNever != null)
            {
                // Replace the card that will leave the hand,
                // preserving the test's original hand-count setup.

                CardInstance replacement =
                    player.GetCardsInZone(CardZone.DrawPile)
                        .First();

                Assert.IsTrue(
                    harness.Zones.TryTransferCard(
                        replacement.InstanceId,
                        CardZone.DrawPile,
                        CardZone.Hand));
            }
            else
            {
                nowOrNever =
                    player.GetCardsInZone(CardZone.DrawPile)
                        .First(card =>
                            card.CardType == CardType.NowOrNever);

                Assert.IsTrue(
                    harness.Zones.TryTransferCard(
                        nowOrNever.InstanceId,
                        CardZone.DrawPile,
                        CardZone.Hand));
            }

            while (player.Energy.AvailableEnergy < 2)
            {
                CardInstance energy =
                    player.GetCardsInZone(CardZone.DrawPile)
                        .First(card =>
                            card.CardType == CardType.Energy);

                Assert.IsTrue(
                    harness.Zones.TryTransferCard(
                        energy.InstanceId,
                        CardZone.DrawPile,
                        CardZone.Energy));
            }

            NowOrNeverTestAttempt.CreateFinalized(
                phases,
                player,
                nowOrNever,
                1,
                2);

            Assert.IsTrue(
                phases.TryCompleteAttackPhaseAfterFailedNowOrNever(
                    playerId));
        }
        else
        {
            Assert.IsTrue(
                phases.TryCompleteAttackPhase(
                    playerId));
        }

        Assert.AreEqual(
            MatchPhase.Cleanup,
            match.CurrentPhase);

        int? exchangeSelection = null;

        if (exchange)
        {
            var eligible =
                phases.GetEligibleCleanupExchangeCards(
                    playerId);

            if (eligible.Count > 0)
            {
                exchangeSelection = eligible
                    .OrderBy(card => card.InstanceId)
                    .First()
                    .InstanceId;
            }
        }

        var exchangeResult =
            phases.ResolveCleanupExchange(
                playerId,
                exchangeSelection);

        Assert.IsTrue(
            exchangeResult.Success,
            $"Exchange failed: {exchangeResult.Outcome}");

        int? required =
            phases.GetRequiredCleanupDiscardCount(
                playerId);

        Assert.IsTrue(required.HasValue);

        // Test policy: preserve Energy cards where possible
        // and use stable instance IDs for deterministic choices.
        int[] selection = player
            .GetCardsInZone(CardZone.Hand)
            .OrderBy(card =>
                card.CardType == CardType.Energy ? 1 : 0)
            .ThenBy(card => card.InstanceId)
            .Take(required.Value)
            .Select(card => card.InstanceId)
            .ToArray();

        var cleanup =
            phases.ResolveMandatoryCleanup(
                playerId,
                selection);

        Assert.IsTrue(
            cleanup.Success,
            $"Cleanup failed: {cleanup.Outcome}");

        Assert.AreEqual(
            MatchPhase.End,
            match.CurrentPhase);

        Assert.IsTrue(
            phases.IsCurrentTurnCleanupCompleted);

        Assert.LessOrEqual(
            player.HandCount,
            player.HandLimit);

        Assert.IsTrue(
            phases.TryCompleteEndPhase(playerId));

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            match.CurrentPhase);

        Assert.AreNotEqual(
            playerId,
            match.ActivePlayerId);

        Assert.IsFalse(match.IsResolving);

        AssertCardConservation(harness);

        return new TurnSummary
        {
            PlayerId = playerId,

            DrawnCount =
                draw.DrawResult.DrawnCount,

            EnergyPlaced = placed,

            MandatoryDiscards =
                cleanup.CleanupResult.DiscardedCount,

            ExchangeOutcome =
                exchangeResult.Outcome
        };
    }

    #endregion

    #region Integrity Verification

    private static void AssertCardConservation(
        MatchHarness harness)
    {
        var allIds = new HashSet<int>();

        var players = new[]
        {
            harness.PlayerOne,
            harness.PlayerTwo
        };

        foreach (PlayerState player in players)
        {
            int ownedCount = 0;

            foreach (CardZone zone in
                Enum.GetValues(typeof(CardZone)))
            {
                if (zone == CardZone.None)
                    continue;

                var cards =
                    player.GetCardsInZone(zone);

                foreach (CardInstance card in cards)
                {
                    Assert.AreEqual(
                        player.PlayerId,
                        card.OwnerId);

                    Assert.IsTrue(
                        allIds.Add(card.InstanceId),
                        $"Duplicate card: {card.InstanceId}");

                    Assert.AreEqual(
                        zone,
                        harness.Zones.GetZone(
                            card.InstanceId));

                    ownedCount++;
                }
            }

            Assert.AreEqual(
                StrikeKingsDeckManifest.RequiredDeckSize,
                ownedCount);

            Assert.LessOrEqual(
                player.Energy.AvailableEnergy,
                EnergySystem.MaxEnergy);
        }

        Assert.AreEqual(
            250,
            harness.Zones.RegisteredCardCount);

        Assert.AreEqual(
            250,
            allIds.Count);
    }

    private static int[] CaptureSnapshot(
        MatchHarness harness)
    {
        var snapshot = new List<int>
        {
            harness.Match.TurnNumber,
            harness.Match.RoundNumber,
            harness.Match.ActivePlayerId ?? -1,
            (int)harness.Match.CurrentPhase,
            (int)harness.Match.Status
        };

        foreach (PlayerState player in new[]
        {
            harness.PlayerOne,
            harness.PlayerTwo
        })
        {
            snapshot.Add(player.PlayerId);

            snapshot.Add(
                player.Durability.CurrentDurability);

            snapshot.Add(
                player.Fighter.MatchAbilityUses);

            snapshot.Add(
                player.Energy.AvailableEnergy);

            foreach (CardZone zone in
                Enum.GetValues(typeof(CardZone)))
            {
                if (zone == CardZone.None)
                    continue;

                var ids = player
                    .GetCardsInZone(zone)
                    .Select(card => card.InstanceId)
                    .OrderBy(id => id)
                    .ToArray();

                snapshot.Add((int)zone);
                snapshot.Add(ids.Length);
                snapshot.AddRange(ids);
            }

            // Preserve actual shuffled deck order,
            // rather than sorting draw-pile IDs.
            var orderedDeck = player.Cards.Deck
                .GetOrderedCards();

            snapshot.Add(orderedDeck.Count);

            foreach (CardInstance card in orderedDeck)
            {
                snapshot.Add(card.InstanceId);
            }
        }

        return snapshot.ToArray();
    }

    #endregion

    #region Actual Initialization Tests

    [TestCase(4)]
    [TestCase(9)]
    public void StartMatch_InitializesBothCompleteDecks(
        int openingPlayerId)
    {
        using var harness =
            StartMatch(openingPlayerId);

        Assert.AreEqual(
            5,
            harness.PlayerOne.HandCount);

        Assert.AreEqual(
            5,
            harness.PlayerTwo.HandCount);

        Assert.AreEqual(
            120,
            harness.PlayerOne.DeckCount);

        Assert.AreEqual(
            120,
            harness.PlayerTwo.DeckCount);

        Assert.AreEqual(
            0,
            harness.PlayerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            0,
            harness.PlayerTwo.Energy.AvailableEnergy);

        Assert.AreEqual(
            openingPlayerId,
            harness.Match.ActivePlayerId);

        Assert.AreEqual(
            MatchPhase.BeginDraw,
            harness.Match.CurrentPhase);

        Assert.AreEqual(
            1,
            harness.Match.TurnNumber);

        Assert.AreEqual(
            1,
            harness.Match.RoundNumber);

        AssertCardConservation(harness);
    }

    #endregion

    #region Full Turn Tests

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void FullTurn_PassAndDecline(
        int openingPlayerId,
        int opposingPlayerId)
    {
        using var harness =
            StartMatch(openingPlayerId);

        PlayerState player =
            harness.Match.GetPlayer(openingPlayerId);

        PlayerState opponent =
            harness.Match.GetPlayer(opposingPlayerId);

        var summary = RunTurn(harness);

        Assert.AreEqual(2, summary.DrawnCount);
        Assert.AreEqual(2, summary.MandatoryDiscards);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Declined,
            summary.ExchangeOutcome);

        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(118, player.DeckCount);
        Assert.AreEqual(2, player.DiscardCount);

        Assert.AreEqual(5, opponent.HandCount);
        Assert.AreEqual(120, opponent.DeckCount);

        Assert.AreEqual(
            opposingPlayerId,
            harness.Match.ActivePlayerId);
    }

    [Test]
    public void FullTurn_ExchangeThenMandatoryCleanup()
    {
        using var harness = StartMatch();

        var summary = RunTurn(
            harness,
            exchange: true);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Completed,
            summary.ExchangeOutcome);

        Assert.AreEqual(2, summary.MandatoryDiscards);

        Assert.AreEqual(
            5,
            harness.PlayerOne.HandCount);

        Assert.AreEqual(
            117,
            harness.PlayerOne.DeckCount);

        Assert.AreEqual(
            3,
            harness.PlayerOne.DiscardCount);
    }

    [Test]
    public void FullTurn_AbraxasRetainsSevenCards()
    {
        ConfigureAbility(
            fighterOne,
            FighterAbilityType.IncreasedHandLimit);

        using var harness = StartMatch();

        var summary = RunTurn(harness);

        Assert.AreEqual(2, summary.DrawnCount);
        Assert.AreEqual(0, summary.MandatoryDiscards);

        Assert.AreEqual(
            7,
            harness.PlayerOne.HandCount);

        Assert.AreEqual(
            7,
            harness.PlayerOne.HandLimit);
    }

    [Test]
    public void FullTurn_BonesReceivesAdditionalDrawEachOwnTurn()
    {
        ConfigureAbility(
            fighterOne,
            FighterAbilityType.AdditionalTurnDraw);

        using var harness = StartMatch();

        var first = RunTurn(harness);
        var opponent = RunTurn(harness);
        var second = RunTurn(harness);

        Assert.AreEqual(3, first.DrawnCount);
        Assert.AreEqual(2, opponent.DrawnCount);
        Assert.AreEqual(3, second.DrawnCount);

        Assert.AreEqual(
            2,
            harness.PlayerOne.Fighter.MatchAbilityUses);

        Assert.AreEqual(
            1,
            harness.PlayerOne.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            5,
            harness.PlayerOne.HandCount);
    }

    [Test]
    public void FullTurn_FailedNowOrNeverSkipsOnlyExchange()
    {
        using var harness = StartMatch();

        var first = RunTurn(
            harness,
            exchange: true,
            failedNowOrNever: true);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Skipped,
            first.ExchangeOutcome);

        Assert.AreEqual(
            2,
            first.MandatoryDiscards);

        Assert.AreEqual(
            5,
            harness.PlayerOne.HandCount);

        Assert.AreEqual(
            115,
            harness.PlayerOne.DeckCount);

        var second = RunTurn(
            harness,
            exchange: true);

        Assert.AreEqual(
            CleanupExchangePhaseOutcome.Completed,
            second.ExchangeOutcome);

        Assert.IsFalse(
            harness.Phases.FailedNowOrNeverThisTurn);
    }

    #endregion

    #region Multi-Round Integration Tests

    [TestCase(4, 9)]
    [TestCase(9, 4)]
    public void MultipleRounds_PreserveProgressionAndCardIntegrity(
        int openingPlayerId,
        int opposingPlayerId)
    {
        using var harness =
            StartMatch(openingPlayerId);

        for (int i = 0; i < 12; i++)
        {
            var summary = RunTurn(
                harness,
                placeEnergy: true,
                exchange: i % 2 == 0);

            int expectedActor =
                i % 2 == 0
                    ? openingPlayerId
                    : opposingPlayerId;

            int nextTurn = i + 2;

            int nextRound =
                (nextTurn + 1) / 2;

            Assert.AreEqual(
                expectedActor,
                summary.PlayerId);

            Assert.AreEqual(
                nextTurn,
                harness.Match.TurnNumber);

            Assert.AreEqual(
                nextRound,
                harness.Match.RoundNumber);

            Assert.AreEqual(
                openingPlayerId,
                harness.Match.OpeningPlayerId);
        }

        Assert.AreEqual(
            13,
            harness.Match.TurnNumber);

        Assert.AreEqual(
            7,
            harness.Match.RoundNumber);
    }

    [Test]
    public void EnergyPlacement_ReachesCapacityUsingRealDecks()
    {
        using var harness = StartMatch();

        for (int i = 0; i < 90; i++)
        {
            RunTurn(
                harness,
                placeEnergy: true);

            if (harness.PlayerOne.Energy.IsFull &&
                harness.PlayerTwo.Energy.IsFull)
            {
                break;
            }
        }

        Assert.AreEqual(
            EnergySystem.MaxEnergy,
            harness.PlayerOne.Energy.AvailableEnergy);

        Assert.AreEqual(
            EnergySystem.MaxEnergy,
            harness.PlayerTwo.Energy.AvailableEnergy);

        AssertCardConservation(harness);
    }

    #endregion

    #region Determinism Tests

    [Test]
    public void IdenticalSeedAndDecisions_ProduceIdenticalState()
    {
        using var first =
            StartMatch(seed: 54321);

        using var second =
            StartMatch(seed: 54321);

        CollectionAssert.AreEqual(
            CaptureSnapshot(first),
            CaptureSnapshot(second));

        for (int i = 0; i < 8; i++)
        {
            RunTurn(
                first,
                placeEnergy: true,
                exchange: true);

            RunTurn(
                second,
                placeEnergy: true,
                exchange: true);

            CollectionAssert.AreEqual(
                CaptureSnapshot(first),
                CaptureSnapshot(second),
                $"State diverged after turn {i + 1}.");
        }
    }

    #endregion

    #region Real Deck Exhaustion Tests

    [TestCase(false)]
    [TestCase(true)]
    public void RealDeckExhaustion_RefreshesOrDefeats(
        bool lethal)
    {
        using var harness = StartMatch();

        // With no exchanges or Energy placements,
        // each participant draws their remaining
        // 120 cards over 60 own turns.
        for (int i = 0; i < 120; i++)
        {
            RunTurn(harness);
        }

        Assert.AreEqual(
            0,
            harness.PlayerOne.DeckCount);

        Assert.AreEqual(
            0,
            harness.PlayerTwo.DeckCount);

        Assert.AreEqual(
            5,
            harness.PlayerOne.HandCount);

        Assert.AreEqual(
            120,
            harness.PlayerOne.DiscardCount);

        Assert.AreEqual(
            121,
            harness.Match.TurnNumber);

        if (lethal)
        {
            harness.PlayerOne.Durability.ApplyDamage(
                harness.PlayerOne.Durability
                    .CurrentDurability - 5);
        }

        int durabilityBefore =
            harness.PlayerOne.Durability
                .CurrentDurability;

        var result =
            harness.Phases.ResolveBeginDraw(4);

        if (lethal)
        {
            Assert.IsTrue(result.IsDefeated);

            Assert.IsTrue(
                harness.PlayerOne.IsDefeated);

            Assert.AreEqual(
                MatchPhase.BeginDraw,
                harness.Match.CurrentPhase);

            Assert.IsFalse(
                harness.Phases.TryCompleteEndPhase(4));
        }
        else
        {
            Assert.IsTrue(result.Success);

            Assert.AreEqual(
                2,
                result.DrawResult.DrawnCount);

            Assert.AreEqual(
                durabilityBefore - 5,
                harness.PlayerOne.Durability
                    .CurrentDurability);

            Assert.AreEqual(
                118,
                harness.PlayerOne.DeckCount);

            Assert.AreEqual(
                7,
                harness.PlayerOne.HandCount);

            Assert.AreEqual(
                MatchPhase.EnergyPlacement,
                harness.Match.CurrentPhase);
        }

        Assert.IsFalse(harness.Match.IsResolving);

        AssertCardConservation(harness);
    }

    #endregion
}