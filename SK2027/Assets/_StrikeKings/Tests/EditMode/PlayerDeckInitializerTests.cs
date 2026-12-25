using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class PlayerDeckInitializerTests
{
    private CardZoneManager zones;
    private CardInstanceIdAllocator allocator;

    private CardDatabase database;
    private FighterData fighterDefinition;

    private PlayerState player;
    private PlayerState opponent;

    private PlayerDeckInitializer initializer;

    private readonly List<CardData> definitions =
        new List<CardData>();

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        allocator =
            new CardInstanceIdAllocator();

        database =
            ScriptableObject.CreateInstance<CardDatabase>();

        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        var fighterSerialized =
            new SerializedObject(fighterDefinition);

        fighterSerialized
            .FindProperty("startingDurability")
            .intValue = 55;

        fighterSerialized
            .FindProperty("abilityType")
            .intValue = (int)FighterAbilityType.None;

        fighterSerialized
            .ApplyModifiedPropertiesWithoutUndo();

        CreateOfficialCatalog();

        player = new PlayerState(
            0,
            fighterDefinition,
            zones,
            new System.Random(42));

        initializer = new PlayerDeckInitializer(
            database,
            allocator,
            zones);
    }

    [TearDown]
    public void TearDown()
    {
        player?.Dispose();
        opponent?.Dispose();

        foreach (CardData definition in definitions)
        {
            UnityEngine.Object.DestroyImmediate(
                definition);
        }

        definitions.Clear();

        UnityEngine.Object.DestroyImmediate(database);

        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);
    }

    private void CreateOfficialCatalog()
    {
        var rules =
            StrikeKingsDeckManifest.CreateRules();

        foreach (DeckCompositionRule rule in rules.Rules)
        {
            CardData definition;

            switch (rule.CardType)
            {
                case CardType.Attack:
                    definition =
                        ScriptableObject
                            .CreateInstance<AttackCardData>();
                    break;

                case CardType.Energy:
                    definition =
                        ScriptableObject
                            .CreateInstance<EnergyCardData>();
                    break;

                case CardType.Special:
                    definition =
                        ScriptableObject
                            .CreateInstance<SpecialCardData>();
                    break;

                case CardType.NowOrNever:
                    definition =
                        ScriptableObject
                            .CreateInstance<NowOrNeverCardData>();
                    break;

                default:
                    throw new InvalidOperationException(
                        "Unsupported card type.");
            }

            var serialized =
                new SerializedObject(definition);

            serialized.FindProperty("cardId")
                .stringValue = rule.CardId;

            serialized
                .ApplyModifiedPropertiesWithoutUndo();

            definitions.Add(definition);
        }

        ApplyCatalog(definitions);
    }

    private void ApplyCatalog(
        IReadOnlyList<CardData> cards)
    {
        var serialized =
            new SerializedObject(database);

        var activeCards =
            serialized.FindProperty("activeCards");

        activeCards.arraySize = cards.Count;

        for (int i = 0; i < cards.Count; i++)
        {
            activeCards
                .GetArrayElementAtIndex(i)
                .objectReferenceValue = cards[i];
        }

        serialized.FindProperty("excludedCards")
            .arraySize = 0;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        database.Initialize();
    }

    private void CreateOpponent(int seed = 84)
    {
        opponent = new PlayerState(
            1,
            fighterDefinition,
            zones,
            new System.Random(seed));
    }

    #region Constructor Tests

    [Test]
    public void Constructor_NullDatabase_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerDeckInitializer(
                null,
                allocator,
                zones));
    }

    [Test]
    public void Constructor_NullAllocator_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerDeckInitializer(
                database,
                null,
                zones));
    }

    [Test]
    public void Constructor_NullRegistry_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerDeckInitializer(
                database,
                allocator,
                null));
    }

    [Test]
    public void Initialize_NullPlayer_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            initializer.Initialize(null));
    }

    [Test]
    public void Initialize_DifferentRegistry_Throws()
    {
        using var other = new PlayerState(
            0,
            fighterDefinition,
            new CardZoneManager());

        Assert.Throws<ArgumentException>(() =>
            initializer.Initialize(other));
    }

    #endregion

    #region Successful Initialization

    [Test]
    public void Initialize_ValidPlayer_Succeeds()
    {
        var result =
            initializer.Initialize(player);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome.Initialized,
            result.Outcome);
    }

    [Test]
    public void Initialize_Registers125Cards()
    {
        var result =
            initializer.Initialize(player);

        Assert.AreEqual(
            125,
            result.RegisteredCardCount);

        Assert.AreEqual(
            125,
            zones.RegisteredCardCount);
    }

    [Test]
    public void Initialize_PopulatesPlayerDeck()
    {
        initializer.Initialize(player);

        Assert.AreEqual(125, player.DeckCount);
    }

    [Test]
    public void Initialize_DoesNotDrawStartingHand()
    {
        initializer.Initialize(player);

        Assert.AreEqual(0, player.HandCount);
    }

    [Test]
    public void Initialize_DoesNotPopulateDiscard()
    {
        initializer.Initialize(player);

        Assert.AreEqual(0, player.DiscardCount);
    }

    [Test]
    public void Initialize_DoesNotPopulateEnergy()
    {
        initializer.Initialize(player);

        Assert.AreEqual(
            0,
            player.GetZoneCount(CardZone.Energy));
    }

    [Test]
    public void Initialize_Allocates125InstanceIds()
    {
        initializer.Initialize(player);

        Assert.AreEqual(
            125L,
            allocator.AllocatedCount);
    }

    [Test]
    public void Initialize_ResultReportsCorrectOwner()
    {
        var result =
            initializer.Initialize(player);

        Assert.AreEqual(
            player.PlayerId,
            result.OwnerId);
    }

    [Test]
    public void Initialize_AllCardsBelongToPlayer()
    {
        initializer.Initialize(player);

        var cards =
            player.GetCardsInZone(CardZone.DrawPile);

        Assert.IsTrue(
            cards.All(card =>
                card.OwnerId == player.PlayerId));
    }

    [Test]
    public void Initialize_AllInstanceIdsAreUnique()
    {
        initializer.Initialize(player);

        var cards =
            player.GetCardsInZone(CardZone.DrawPile);

        Assert.AreEqual(
            125,
            cards.Select(card => card.InstanceId)
                .Distinct()
                .Count());
    }

    #endregion

    #region Composition Tests

    [TestCase(CardType.Attack, 66)]
    [TestCase(CardType.Energy, 40)]
    [TestCase(CardType.Special, 14)]
    [TestCase(CardType.NowOrNever, 5)]
    public void Initialize_ContainsCorrectCardTypeCount(
        CardType cardType,
        int expected)
    {
        initializer.Initialize(player);

        var cards =
            player.GetCardsInZone(CardZone.DrawPile);

        Assert.AreEqual(
            expected,
            cards.Count(card =>
                card.CardType == cardType));
    }

    [Test]
    public void Initialize_Contains46UniqueDefinitions()
    {
        initializer.Initialize(player);

        var cards =
            player.GetCardsInZone(CardZone.DrawPile);

        Assert.AreEqual(
            46,
            cards.Select(card => card.CardId)
                .Distinct()
                .Count());
    }

    [Test]
    public void Initialize_MatchesEveryManifestQuantity()
    {
        initializer.Initialize(player);

        var cards =
            player.GetCardsInZone(CardZone.DrawPile);

        var rules =
            StrikeKingsDeckManifest.CreateRules();

        foreach (DeckCompositionRule rule in rules.Rules)
        {
            Assert.AreEqual(
                rule.RequiredCount,
                cards.Count(card =>
                    card.CardId == rule.CardId),
                rule.CardId);
        }
    }

    [Test]
    public void Initialize_UsesAuthoritativeDefinitions()
    {
        initializer.Initialize(player);

        foreach (CardInstance card in
            player.GetCardsInZone(CardZone.DrawPile))
        {
            Assert.AreSame(
                database.GetCard(card.CardId),
                card.Definition);
        }
    }

    #endregion

    #region Invalid Initialization Tests

    [Test]
    public void Initialize_DisposedPlayer_IsRejected()
    {
        player.Dispose();

        var result =
            initializer.Initialize(player);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome.PlayerDisposed,
            result.Outcome);

        Assert.AreEqual(0, zones.RegisteredCardCount);
        Assert.AreEqual(0L, allocator.AllocatedCount);
    }

    [Test]
    public void Initialize_DisposedCardManager_IsRejected()
    {
        player.Cards.Dispose();

        var result =
            initializer.Initialize(player);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome.PlayerDisposed,
            result.Outcome);
    }

    [Test]
    public void Initialize_DisposedDeckManager_IsRejected()
    {
        player.Cards.Deck.Dispose();

        var result =
            initializer.Initialize(player);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome.PlayerDisposed,
            result.Outcome);
    }

    [Test]
    public void Initialize_DefeatedPlayer_IsRejected()
    {
        player.ResourceResolver.TryApplyDamage(55);

        Assert.IsTrue(player.IsDefeated);

        var result =
            initializer.Initialize(player);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome.PlayerDefeated,
            result.Outcome);

        Assert.AreEqual(0, zones.RegisteredCardCount);
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.Hand)]
    [TestCase(CardZone.Energy)]
    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    [TestCase(CardZone.DiscardPile)]
    public void Initialize_PlayerAlreadyOwnsCards_IsRejected(
        CardZone zone)
    {
        CardData energy = definitions.First(
            definition =>
                definition.CardType == CardType.Energy);

        var card = new CardInstance(
            1000,
            player.PlayerId,
            energy);

        zones.RegisterCard(card, zone);

        var result =
            initializer.Initialize(player);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome
                .PlayerAlreadyHasCards,
            result.Outcome);

        Assert.AreEqual(1, zones.RegisteredCardCount);
        Assert.AreEqual(0L, allocator.AllocatedCount);
    }

    [Test]
    public void Initialize_InsufficientIds_IsRejected()
    {
        allocator = new CardInstanceIdAllocator(
            int.MaxValue - 123);

        initializer = new PlayerDeckInitializer(
            database,
            allocator,
            zones);

        var result =
            initializer.Initialize(player);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome
                .InsufficientInstanceIds,
            result.Outcome);

        Assert.AreEqual(0, zones.RegisteredCardCount);
        Assert.AreEqual(0L, allocator.AllocatedCount);
    }

    [Test]
    public void Initialize_MissingCatalogDefinition_Throws()
    {
        ApplyCatalog(
            definitions.Skip(1).ToArray());

        Assert.Throws<InvalidOperationException>(() =>
            initializer.Initialize(player));

        Assert.AreEqual(0, zones.RegisteredCardCount);
        Assert.AreEqual(0L, allocator.AllocatedCount);
    }

    [Test]
    public void Initialize_InstanceIdConflict_IsAtomic()
    {
        var existing = new CardInstance(
            125,
            1,
            definitions[0]);

        zones.RegisterCard(
            existing,
            CardZone.DrawPile);

        var result =
            initializer.Initialize(player);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome
                .RegistrationRejected,
            result.Outcome);

        Assert.AreEqual(0, player.DeckCount);
        Assert.AreEqual(1, zones.RegisteredCardCount);
        Assert.AreEqual(125L, allocator.AllocatedCount);
    }

    [Test]
    public void Initialize_RepeatedRequest_IsRejected()
    {
        var first =
            initializer.Initialize(player);

        var second =
            initializer.Initialize(player);

        Assert.IsTrue(first.Success);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome
                .PlayerAlreadyHasCards,
            second.Outcome);

        Assert.AreEqual(125, player.DeckCount);
        Assert.AreEqual(125L, allocator.AllocatedCount);
    }

    #endregion

    #region Two Player Integration Tests

    [Test]
    public void Initialize_BothPlayers_Registers250Cards()
    {
        CreateOpponent();

        Assert.IsTrue(
            initializer.Initialize(player).Success);

        Assert.IsTrue(
            initializer.Initialize(opponent).Success);

        Assert.AreEqual(250, zones.RegisteredCardCount);
        Assert.AreEqual(250L, allocator.AllocatedCount);
    }

    [Test]
    public void Initialize_BothPlayers_Have125CardsEach()
    {
        CreateOpponent();

        initializer.Initialize(player);
        initializer.Initialize(opponent);

        Assert.AreEqual(125, player.DeckCount);
        Assert.AreEqual(125, opponent.DeckCount);
    }

    [Test]
    public void Initialize_BothPlayers_HaveUniqueIds()
    {
        CreateOpponent();

        initializer.Initialize(player);
        initializer.Initialize(opponent);

        var allCards =
            player.GetCardsInZone(CardZone.DrawPile)
                .Concat(
                    opponent.GetCardsInZone(
                        CardZone.DrawPile));

        Assert.AreEqual(
            250,
            allCards.Select(card => card.InstanceId)
                .Distinct()
                .Count());
    }

    [Test]
    public void Initialize_BothPlayers_HaveIdenticalComposition()
    {
        CreateOpponent();

        initializer.Initialize(player);
        initializer.Initialize(opponent);

        var first =
            player.GetCardsInZone(CardZone.DrawPile)
                .Select(card => card.CardId)
                .OrderBy(id => id)
                .ToArray();

        var second =
            opponent.GetCardsInZone(CardZone.DrawPile)
                .Select(card => card.CardId)
                .OrderBy(id => id)
                .ToArray();

        CollectionAssert.AreEqual(first, second);
    }

    [Test]
    public void Initialize_OpponentDoesNotChangeFirstDeck()
    {
        CreateOpponent();

        initializer.Initialize(player);

        var firstOrder =
            player.Cards.Deck.GetOrderedCards()
                .Select(card => card.InstanceId)
                .ToArray();

        initializer.Initialize(opponent);

        var currentOrder =
            player.Cards.Deck.GetOrderedCards()
                .Select(card => card.InstanceId)
                .ToArray();

        CollectionAssert.AreEqual(
            firstOrder,
            currentOrder);
    }

    #endregion

    #region Deterministic Shuffle Tests

    [Test]
    public void Initialize_DeckIsShuffled()
    {
        initializer.Initialize(player);

        var orderedIds =
            player.Cards.Deck.GetOrderedCards()
                .Select(card => card.InstanceId)
                .ToArray();

        var sequentialIds =
            Enumerable.Range(1, 125).ToArray();

        Assert.IsFalse(
            orderedIds.SequenceEqual(sequentialIds));
    }

    [Test]
    public void Initialize_SameSeeds_ProduceSameRelativeOrder()
    {
        CreateOpponent(42);

        initializer.Initialize(player);
        initializer.Initialize(opponent);

        var first =
            player.Cards.Deck.GetOrderedCards()
                .Select(card => card.InstanceId)
                .ToArray();

        var second =
            opponent.Cards.Deck.GetOrderedCards()
                .Select(card => card.InstanceId - 125)
                .ToArray();

        CollectionAssert.AreEqual(first, second);
    }

    [Test]
    public void Initialize_DifferentSeeds_ProduceDifferentOrder()
    {
        CreateOpponent(84);

        initializer.Initialize(player);
        initializer.Initialize(opponent);

        var first =
            player.Cards.Deck.GetOrderedCards()
                .Select(card => card.InstanceId)
                .ToArray();

        var second =
            opponent.Cards.Deck.GetOrderedCards()
                .Select(card => card.InstanceId - 125)
                .ToArray();

        Assert.IsFalse(first.SequenceEqual(second));
    }

    [Test]
    public void Initialize_ShufflePreservesAllInstances()
    {
        initializer.Initialize(player);

        var orderedIds =
            player.Cards.Deck.GetOrderedCards()
                .Select(card => card.InstanceId)
                .OrderBy(id => id)
                .ToArray();

        CollectionAssert.AreEqual(
            Enumerable.Range(1, 125).ToArray(),
            orderedIds);
    }

    #endregion

    #region Notification Tests

    [Test]
    public void Initialize_PublishesSingleRegistrationTransaction()
    {
        int transactionCount = 0;
        int registeredCount = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactionCount++;
            registeredCount = changes.Count;
        };

        initializer.Initialize(player);

        Assert.AreEqual(1, transactionCount);
        Assert.AreEqual(125, registeredCount);
    }

    [Test]
    public void Initialize_ReentrantRequest_IsRejected()
    {
        CreateOpponent();

        PlayerDeckInitializationResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                initializer.Initialize(opponent);
        };

        var result =
            initializer.Initialize(player);

        Assert.IsTrue(result.Success);
        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerDeckInitializationOutcome
                .InitializationInProgress,
            nested.Outcome);

        Assert.AreEqual(125, player.DeckCount);
        Assert.AreEqual(0, opponent.DeckCount);
        Assert.AreEqual(125L, allocator.AllocatedCount);
    }

    #endregion

    #region Gameplay Readiness Tests

    [Test]
    public void InitializedDeck_CanDrawCards()
    {
        initializer.Initialize(player);

        var result =
            player.Cards.DrawSequence.DrawCards(
                5,
                DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(120, player.DeckCount);
        Assert.AreEqual(125, zones.RegisteredCardCount);
    }

    [Test]
    public void InitializedDeck_DrawsFromShuffledOrder()
    {
        initializer.Initialize(player);

        var expected =
            player.Cards.Deck.GetOrderedCards()
                .Take(5)
                .Select(card => card.InstanceId)
                .ToArray();

        var result =
            player.Cards.DrawSequence.DrawCards(
                5,
                DrawPolicy.Unrestricted);

        var actual =
            result.DrawnCards
                .Select(card => card.InstanceId)
                .ToArray();

        CollectionAssert.AreEqual(expected, actual);
    }

    #endregion
}