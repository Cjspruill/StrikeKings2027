using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class PlayerStateCardIntegrationTests
{
    private CardZoneManager zones;

    private FighterData fighterDefinition;
    private EnergyCardData cardDefinition;

    private PlayerState player;
    private PlayerState opponent;

    private int nextId;

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        cardDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        var serialized =
            new SerializedObject(fighterDefinition);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)FighterAbilityType.None;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        player?.Dispose();
        opponent?.Dispose();

        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);

        UnityEngine.Object.DestroyImmediate(
            cardDefinition);
    }

    private void Initialize()
    {
        player = new PlayerState(
            0,
            fighterDefinition,
            zones,
            new System.Random(42));
    }

    private void InitializeBothPlayers()
    {
        Initialize();

        opponent = new PlayerState(
            1,
            fighterDefinition,
            zones,
            new System.Random(84));
    }

    private CardInstance RegisterCard(
        CardZone zone,
        int ownerId = 0)
    {
        var card = new CardInstance(
            nextId++,
            ownerId,
            cardDefinition);

        zones.RegisterCard(card, zone);

        return card;
    }

    private void RegisterCards(
        int count,
        CardZone zone,
        int ownerId = 0)
    {
        for (int i = 0; i < count; i++)
        {
            RegisterCard(zone, ownerId);
        }
    }

    #region Constructor Tests

    [Test]
    public void LegacyConstructor_CreatesCardManager()
    {
        player = new PlayerState(
            0,
            fighterDefinition,
            zones);

        Assert.IsNotNull(player.Cards);
    }

    [Test]
    public void SeededConstructor_CreatesCardManager()
    {
        Initialize();

        Assert.IsNotNull(player.Cards);
    }

    [Test]
    public void Constructor_NullRandom_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerState(
                0,
                fighterDefinition,
                zones,
                null));
    }

    [Test]
    public void Constructor_CardsSharePlayerIdentity()
    {
        Initialize();

        Assert.AreEqual(
            player.PlayerId,
            player.Cards.OwnerId);
    }

    [Test]
    public void Constructor_CardsShareRegistry()
    {
        Initialize();

        Assert.AreSame(
            player.ZoneManager,
            player.Cards.ZoneManager);
    }

    [Test]
    public void Constructor_DoesNotRegisterCards()
    {
        Initialize();

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    [Test]
    public void Constructor_PreservesExistingSubsystems()
    {
        Initialize();

        Assert.IsNotNull(player.Fighter);
        Assert.IsNotNull(player.AbilityController);
        Assert.IsNotNull(player.AbilityResolver);
        Assert.IsNotNull(player.Energy);
        Assert.IsNotNull(player.Durability);
        Assert.IsNotNull(player.ResourceResolver);
    }

    #endregion

    #region Card Count Tests

    [Test]
    public void EmptyPlayer_CardCountsAreZero()
    {
        Initialize();

        Assert.AreEqual(0, player.HandCount);
        Assert.AreEqual(0, player.DeckCount);
        Assert.AreEqual(0, player.DiscardCount);
    }

    [Test]
    public void ExistingCards_AreRecognized()
    {
        RegisterCards(5, CardZone.Hand);
        RegisterCards(10, CardZone.DrawPile);
        RegisterCards(3, CardZone.DiscardPile);

        Initialize();

        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(10, player.DeckCount);
        Assert.AreEqual(3, player.DiscardCount);
    }

    [Test]
    public void NewCards_UpdatePlayerCounts()
    {
        Initialize();

        RegisterCards(5, CardZone.Hand);
        RegisterCards(10, CardZone.DrawPile);
        RegisterCards(3, CardZone.DiscardPile);

        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(10, player.DeckCount);
        Assert.AreEqual(3, player.DiscardCount);
    }

    [Test]
    public void Counts_MatchCardManager()
    {
        Initialize();

        RegisterCards(5, CardZone.Hand);
        RegisterCards(10, CardZone.DrawPile);
        RegisterCards(3, CardZone.DiscardPile);

        Assert.AreEqual(
            player.Cards.HandCount,
            player.HandCount);

        Assert.AreEqual(
            player.Cards.DeckCount,
            player.DeckCount);

        Assert.AreEqual(
            player.Cards.DiscardCount,
            player.DiscardCount);
    }

    [Test]
    public void Counts_MatchRegistry()
    {
        Initialize();

        RegisterCards(5, CardZone.Hand);
        RegisterCards(10, CardZone.DrawPile);
        RegisterCards(3, CardZone.DiscardPile);

        Assert.AreEqual(
            player.GetZoneCount(CardZone.Hand),
            player.HandCount);

        Assert.AreEqual(
            player.GetZoneCount(CardZone.DrawPile),
            player.DeckCount);

        Assert.AreEqual(
            player.GetZoneCount(CardZone.DiscardPile),
            player.DiscardCount);
    }

    [Test]
    public void ExistingZoneQueries_RemainFunctional()
    {
        Initialize();

        var card = RegisterCard(CardZone.Hand);

        var cards =
            player.GetCardsInZone(CardZone.Hand);

        Assert.AreEqual(1, cards.Count);
        Assert.AreSame(card, cards[0]);
    }

    #endregion

    #region Hand Limit Tests

    [Test]
    public void StandardFighter_HandLimitIsFive()
    {
        Initialize();

        Assert.AreEqual(5, player.HandLimit);
    }

    [Test]
    public void Abraxas_HandLimitIsSeven()
    {
        var serialized =
            new SerializedObject(fighterDefinition);

        serialized.FindProperty("abilityType")
            .intValue =
                (int)FighterAbilityType.IncreasedHandLimit;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        Initialize();

        Assert.AreEqual(7, player.HandLimit);
    }

    [Test]
    public void HandLimit_ReflectsActiveModifier()
    {
        Initialize();

        player.Cards.Hand.CapacityModifiers
            .SetModifier("test", -2);

        Assert.AreEqual(3, player.HandLimit);
    }

    [TestCase(0, 0)]
    [TestCase(5, 0)]
    [TestCase(7, 2)]
    [TestCase(10, 5)]
    public void CleanupRequirement_ReflectsHandState(
        int handCount,
        int expected)
    {
        Initialize();

        RegisterCards(
            handCount,
            CardZone.Hand);

        Assert.AreEqual(
            expected,
            player.RequiredCleanupDiscardCount);

        Assert.AreEqual(
            expected > 0,
            player.RequiresHandCleanup);
    }

    #endregion

    #region Player Isolation Tests

    [Test]
    public void Players_OwnDifferentCardManagers()
    {
        InitializeBothPlayers();

        Assert.AreNotSame(
            player.Cards,
            opponent.Cards);
    }

    [Test]
    public void Players_ShareAuthoritativeRegistry()
    {
        InitializeBothPlayers();

        Assert.AreSame(
            player.Cards.ZoneManager,
            opponent.Cards.ZoneManager);
    }

    [Test]
    public void Players_HaveIndependentCardCounts()
    {
        InitializeBothPlayers();

        RegisterCards(5, CardZone.Hand, 0);
        RegisterCards(3, CardZone.Hand, 1);

        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(3, opponent.HandCount);
    }

    [Test]
    public void Players_HaveIndependentHandModifiers()
    {
        InitializeBothPlayers();

        player.Cards.Hand.CapacityModifiers
            .SetModifier("test", -2);

        Assert.AreEqual(3, player.HandLimit);
        Assert.AreEqual(5, opponent.HandLimit);
    }

    [Test]
    public void Players_HaveIndependentDeckManagers()
    {
        InitializeBothPlayers();

        Assert.AreNotSame(
            player.Cards.Deck,
            opponent.Cards.Deck);
    }

    [Test]
    public void PlayerDraw_DoesNotAffectOpponent()
    {
        InitializeBothPlayers();

        RegisterCards(5, CardZone.DrawPile, 0);
        RegisterCards(5, CardZone.DrawPile, 1);

        var result =
            player.Cards.DrawSequence.DrawCards(
                2,
                DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);

        Assert.AreEqual(2, player.HandCount);
        Assert.AreEqual(3, player.DeckCount);

        Assert.AreEqual(0, opponent.HandCount);
        Assert.AreEqual(5, opponent.DeckCount);
    }

    #endregion

    #region Deterministic Random Tests

    [Test]
    public void SameSeed_ProducesSameRelativeDeckOrder()
    {
        Initialize();

        opponent = new PlayerState(
            1,
            fighterDefinition,
            zones,
            new System.Random(42));

        RegisterCards(10, CardZone.DrawPile, 0);
        RegisterCards(10, CardZone.DrawPile, 1);

        player.Cards.Deck.Shuffle();
        opponent.Cards.Deck.Shuffle();

        var firstOrder =
            player.Cards.Deck.GetOrderedCards()
                .Select(card => card.InstanceId)
                .ToArray();

        var secondOrder =
            opponent.Cards.Deck.GetOrderedCards()
                .Select(card => card.InstanceId - 10)
                .ToArray();

        CollectionAssert.AreEqual(
            firstOrder,
            secondOrder);
    }

    #endregion

    #region Integrated Operation Tests

    [Test]
    public void Draw_UpdatesPlayerState()
    {
        Initialize();

        RegisterCards(5, CardZone.Hand);
        RegisterCards(5, CardZone.DrawPile);

        var result =
            player.Cards.DrawSequence.DrawCards(
                2,
                DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(7, player.HandCount);
        Assert.AreEqual(3, player.DeckCount);
        Assert.IsTrue(player.RequiresHandCleanup);
    }

    [Test]
    public void Refresh_UsesPlayerResourceResolver()
    {
        Initialize();

        RegisterCards(3, CardZone.DiscardPile);

        var result =
            player.Cards.DrawSequence.DrawCards(
                2,
                DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(5, result.DurabilityLost);
        Assert.AreEqual(
            50,
            player.Durability.CurrentDurability);
    }

    [Test]
    public void Cleanup_UpdatesPlayerState()
    {
        Initialize();

        RegisterCards(5, CardZone.Hand);

        var first = RegisterCard(CardZone.Hand);
        var second = RegisterCard(CardZone.Hand);

        var result =
            player.Cards.HandCleanup.ResolveCleanup(
                new[]
                {
                    first.InstanceId,
                    second.InstanceId
                });

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(2, player.DiscardCount);
        Assert.IsFalse(player.RequiresHandCleanup);
    }

    [Test]
    public void LethalRefresh_UpdatesPlayerDefeatState()
    {
        Initialize();

        RegisterCards(3, CardZone.DiscardPile);

        player.ResourceResolver.TryApplyDamage(50);

        var result =
            player.Cards.DrawSequence.DrawCards(
                2,
                DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsDefeated);
        Assert.IsTrue(player.IsDefeated);
        Assert.IsFalse(player.IsActive);
    }

    #endregion

    #region Lifecycle Tests

    [Test]
    public void NewPlayer_IsNotDisposed()
    {
        Initialize();

        Assert.IsFalse(player.IsDisposed);
        Assert.IsFalse(player.Cards.IsDisposed);
    }

    [Test]
    public void Dispose_DisposesCardManager()
    {
        Initialize();

        player.Dispose();

        Assert.IsTrue(player.IsDisposed);
        Assert.IsTrue(player.Cards.IsDisposed);
    }

    [Test]
    public void Dispose_DisposesDeckManager()
    {
        Initialize();

        player.Dispose();

        Assert.IsTrue(player.Cards.Deck.IsDisposed);
    }

    [Test]
    public void Dispose_MultipleCalls_AreSafe()
    {
        Initialize();

        player.Dispose();

        Assert.DoesNotThrow(() =>
            player.Dispose());
    }

    [Test]
    public void Dispose_DoesNotRemoveCards()
    {
        Initialize();

        RegisterCards(5, CardZone.Hand);
        RegisterCards(5, CardZone.DrawPile);

        player.Dispose();

        Assert.AreEqual(
            10,
            zones.RegisteredCardCount);
    }

    [Test]
    public void Dispose_DoesNotDisposeOpponent()
    {
        InitializeBothPlayers();

        player.Dispose();

        Assert.IsTrue(player.IsDisposed);
        Assert.IsFalse(opponent.IsDisposed);
        Assert.IsFalse(opponent.Cards.IsDisposed);
        Assert.IsFalse(opponent.Cards.Deck.IsDisposed);
    }

    [Test]
    public void DisposedPlayer_DrawSequenceIsRejected()
    {
        Initialize();

        RegisterCards(5, CardZone.DrawPile);

        player.Dispose();

        var result =
            player.Cards.DrawSequence.DrawCards(
                2,
                DrawPolicy.Unrestricted);

        Assert.IsTrue(result.TransactionRejected);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(5, player.DeckCount);
    }

    [Test]
    public void DisposedOpponent_DoesNotPreventDrawing()
    {
        InitializeBothPlayers();

        RegisterCards(5, CardZone.DrawPile, 0);

        opponent.Dispose();

        var result =
            player.Cards.DrawSequence.DrawCards(
                2,
                DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(2, player.HandCount);
    }

    [Test]
    public void Dispose_DoesNotChangeGameplayDefeatState()
    {
        Initialize();

        player.Dispose();

        Assert.IsTrue(player.IsDisposed);
        Assert.IsFalse(player.IsDefeated);
        Assert.IsTrue(player.IsActive);
    }

    #endregion
}