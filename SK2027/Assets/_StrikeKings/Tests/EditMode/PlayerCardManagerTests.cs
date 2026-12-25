using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class PlayerCardManagerTests
{
    private CardZoneManager zones;

    private FighterData fighterDefinition;
    private EnergyCardData cardDefinition;

    private PlayerState player;
    private PlayerCardManager manager;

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

        player = new PlayerState(
            0,
            fighterDefinition,
            zones);

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        manager?.Dispose();

        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);

        UnityEngine.Object.DestroyImmediate(
            cardDefinition);
    }

    private void Initialize()
    {
        manager = new PlayerCardManager(
            0,
            zones,
            player.AbilityResolver,
            player.ResourceResolver,
            new System.Random(42));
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

    #region Constructor Validation

    [Test]
    public void Constructor_NegativeOwner_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PlayerCardManager(
                -1,
                zones,
                player.AbilityResolver,
                player.ResourceResolver,
                new System.Random(42)));
    }

    [Test]
    public void Constructor_NullRegistry_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerCardManager(
                0,
                null,
                player.AbilityResolver,
                player.ResourceResolver,
                new System.Random(42)));
    }

    [Test]
    public void Constructor_NullAbilityResolver_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerCardManager(
                0,
                zones,
                null,
                player.ResourceResolver,
                new System.Random(42)));
    }

    [Test]
    public void Constructor_NullResourceResolver_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerCardManager(
                0,
                zones,
                player.AbilityResolver,
                null,
                new System.Random(42)));
    }

    [Test]
    public void Constructor_NullRandom_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerCardManager(
                0,
                zones,
                player.AbilityResolver,
                player.ResourceResolver,
                null));
    }

    [Test]
    public void Constructor_DifferentAbilityOwner_Throws()
    {
        var opponent = new PlayerState(
            1,
            fighterDefinition,
            zones);

        Assert.Throws<ArgumentException>(() =>
            new PlayerCardManager(
                0,
                zones,
                opponent.AbilityResolver,
                player.ResourceResolver,
                new System.Random(42)));
    }

    [Test]
    public void Constructor_DifferentResourceOwner_Throws()
    {
        var opponent = new PlayerState(
            1,
            fighterDefinition,
            zones);

        Assert.Throws<ArgumentException>(() =>
            new PlayerCardManager(
                0,
                zones,
                player.AbilityResolver,
                opponent.ResourceResolver,
                new System.Random(42)));
    }

    [Test]
    public void Constructor_DifferentRegistry_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new PlayerCardManager(
                0,
                new CardZoneManager(),
                player.AbilityResolver,
                player.ResourceResolver,
                new System.Random(42)));
    }

    #endregion

    #region Composition Tests

    [Test]
    public void Constructor_CreatesAllManagers()
    {
        Initialize();

        Assert.IsNotNull(manager.Deck);
        Assert.IsNotNull(manager.Hand);
        Assert.IsNotNull(manager.Discard);
    }

    [Test]
    public void Constructor_CreatesAllResolvers()
    {
        Initialize();

        Assert.IsNotNull(manager.HandDraw);
        Assert.IsNotNull(manager.DeckRefresh);
        Assert.IsNotNull(manager.DrawSequence);
        Assert.IsNotNull(manager.DiscardRetrieval);
        Assert.IsNotNull(manager.HandCleanup);
    }

    [Test]
    public void Constructor_AllManagersShareOwner()
    {
        Initialize();

        Assert.AreEqual(0, manager.OwnerId);

        Assert.AreEqual(
            manager.OwnerId,
            manager.Deck.OwnerId);

        Assert.AreEqual(
            manager.OwnerId,
            manager.Hand.OwnerId);

        Assert.AreEqual(
            manager.OwnerId,
            manager.Discard.OwnerId);
    }

    [Test]
    public void Constructor_AllManagersShareRegistry()
    {
        Initialize();

        Assert.AreSame(
            zones,
            manager.ZoneManager);

        Assert.AreSame(
            zones,
            manager.Deck.ZoneManager);

        Assert.AreSame(
            zones,
            manager.Hand.ZoneManager);

        Assert.AreSame(
            zones,
            manager.Discard.ZoneManager);
    }

    [Test]
    public void Constructor_DrawResolverUsesOwnedManagers()
    {
        Initialize();

        Assert.AreSame(
            manager.Deck,
            manager.HandDraw.DeckManager);

        Assert.AreSame(
            manager.Hand,
            manager.HandDraw.HandManager);
    }

    [Test]
    public void Constructor_DoesNotCreateCards()
    {
        Initialize();

        Assert.AreEqual(
            0,
            zones.RegisteredCardCount);
    }

    #endregion

    #region State Query Tests

    [Test]
    public void EmptyPlayer_AllCountsAreZero()
    {
        Initialize();

        Assert.AreEqual(0, manager.DeckCount);
        Assert.AreEqual(0, manager.HandCount);
        Assert.AreEqual(0, manager.DiscardCount);
    }

    [Test]
    public void ExistingCards_AreRecognized()
    {
        RegisterCards(10, CardZone.DrawPile);
        RegisterCards(5, CardZone.Hand);
        RegisterCards(3, CardZone.DiscardPile);

        Initialize();

        Assert.AreEqual(10, manager.DeckCount);
        Assert.AreEqual(5, manager.HandCount);
        Assert.AreEqual(3, manager.DiscardCount);
    }

    [Test]
    public void NewCards_UpdateCounts()
    {
        Initialize();

        RegisterCards(10, CardZone.DrawPile);
        RegisterCards(5, CardZone.Hand);
        RegisterCards(3, CardZone.DiscardPile);

        Assert.AreEqual(10, manager.DeckCount);
        Assert.AreEqual(5, manager.HandCount);
        Assert.AreEqual(3, manager.DiscardCount);
    }

    [Test]
    public void OpponentCards_AreExcluded()
    {
        Initialize();

        RegisterCards(10, CardZone.DrawPile, 1);
        RegisterCards(5, CardZone.Hand, 1);
        RegisterCards(3, CardZone.DiscardPile, 1);

        Assert.AreEqual(0, manager.DeckCount);
        Assert.AreEqual(0, manager.HandCount);
        Assert.AreEqual(0, manager.DiscardCount);
    }

    [Test]
    public void ZoneTransfer_UpdatesCounts()
    {
        Initialize();

        var card = RegisterCard(
            CardZone.DrawPile);

        zones.TryTransferCard(
            card.InstanceId,
            CardZone.DrawPile,
            CardZone.Hand);

        Assert.AreEqual(0, manager.DeckCount);
        Assert.AreEqual(1, manager.HandCount);
    }

    [Test]
    public void StandardHandLimit_IsFive()
    {
        Initialize();

        Assert.AreEqual(5, manager.HandLimit);
    }

    [Test]
    public void ModifiedHandLimit_IsReflected()
    {
        Initialize();

        manager.Hand.CapacityModifiers.SetModifier(
            "test",
            -2);

        Assert.AreEqual(3, manager.HandLimit);
    }

    [TestCase(0, 0)]
    [TestCase(5, 0)]
    [TestCase(6, 1)]
    [TestCase(9, 4)]
    public void CleanupRequirement_ReflectsHandCount(
        int handCount,
        int expected)
    {
        Initialize();

        RegisterCards(
            handCount,
            CardZone.Hand);

        Assert.AreEqual(
            expected,
            manager.RequiredCleanupDiscardCount);

        Assert.AreEqual(
            expected > 0,
            manager.RequiresHandCleanup);
    }

    #endregion

    #region Integrated Resolver Tests

    [Test]
    public void DrawSequence_UpdatesManagerCounts()
    {
        Initialize();

        RegisterCards(5, CardZone.Hand);
        RegisterCards(5, CardZone.DrawPile);

        var result = manager.DrawSequence.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(7, manager.HandCount);
        Assert.AreEqual(3, manager.DeckCount);
        Assert.AreEqual(
            2,
            manager.RequiredCleanupDiscardCount);
    }

    [Test]
    public void DrawSequence_RefreshUsesSharedDiscard()
    {
        Initialize();

        RegisterCards(3, CardZone.DiscardPile);

        var result = manager.DrawSequence.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(1, result.RefreshCount);
        Assert.AreEqual(5, result.DurabilityLost);

        Assert.AreEqual(2, manager.HandCount);
        Assert.AreEqual(1, manager.DeckCount);
        Assert.AreEqual(0, manager.DiscardCount);
    }

    [Test]
    public void Cleanup_UpdatesManagerCounts()
    {
        Initialize();

        RegisterCards(5, CardZone.Hand);

        var first = RegisterCard(CardZone.Hand);
        var second = RegisterCard(CardZone.Hand);

        var result = manager.HandCleanup.ResolveCleanup(
            new[]
            {
                first.InstanceId,
                second.InstanceId
            });

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(5, manager.HandCount);
        Assert.AreEqual(2, manager.DiscardCount);
        Assert.IsFalse(manager.RequiresHandCleanup);
    }

    [Test]
    public void DrawThenCleanup_UsesSharedState()
    {
        Initialize();

        RegisterCards(5, CardZone.Hand);
        RegisterCards(2, CardZone.DrawPile);

        var drawResult =
            manager.DrawSequence.DrawCards(
                2,
                DrawPolicy.Unrestricted);

        var cleanupResult =
            manager.HandCleanup.ResolveCleanup(
                new[]
                {
                    drawResult.DrawnCards[0].InstanceId,
                    drawResult.DrawnCards[1].InstanceId
                });

        Assert.IsTrue(drawResult.IsComplete);
        Assert.IsTrue(cleanupResult.IsComplete);

        Assert.AreEqual(5, manager.HandCount);
        Assert.AreEqual(0, manager.DeckCount);
        Assert.AreEqual(2, manager.DiscardCount);
    }

    #endregion

    #region Lifecycle Tests

    [Test]
    public void NewManager_IsNotDisposed()
    {
        Initialize();

        Assert.IsFalse(manager.IsDisposed);
        Assert.IsFalse(manager.Deck.IsDisposed);
    }

    [Test]
    public void Dispose_DisposesOwnedDeck()
    {
        Initialize();

        manager.Dispose();

        Assert.IsTrue(manager.IsDisposed);
        Assert.IsTrue(manager.Deck.IsDisposed);
    }

    [Test]
    public void Dispose_MultipleCalls_AreSafe()
    {
        Initialize();

        manager.Dispose();

        Assert.DoesNotThrow(() =>
            manager.Dispose());
    }

    [Test]
    public void Dispose_DoesNotRemoveRegisteredCards()
    {
        Initialize();

        RegisterCards(5, CardZone.Hand);
        RegisterCards(5, CardZone.DrawPile);

        manager.Dispose();

        Assert.AreEqual(
            10,
            zones.RegisteredCardCount);
    }

    [Test]
    public void DisposedManager_DrawSequenceIsRejected()
    {
        Initialize();

        RegisterCards(5, CardZone.DrawPile);

        manager.Dispose();

        var result = manager.DrawSequence.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.TransactionRejected);
        Assert.AreEqual(0, result.DrawnCount);
    }

    #endregion
}