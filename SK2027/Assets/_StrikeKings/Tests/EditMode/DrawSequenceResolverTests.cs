using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class DrawSequenceResolverTests
{
    private CardZoneManager zones;

    private FighterData fighterDefinition;
    private EnergyCardData cardDefinition;

    private PlayerState player;

    private DeckManager deck;
    private HandManager hand;
    private DiscardManager discard;

    private HandDrawResolver drawResolver;
    private DeckRefreshResolver refreshResolver;
    private DrawSequenceResolver resolver;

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

        deck = new DeckManager(
            0,
            zones,
            new System.Random(42));

        hand = new HandManager(
            zones,
            player.AbilityResolver);

        discard = new DiscardManager(
            0,
            zones);

        drawResolver = new HandDrawResolver(
            deck,
            hand);

        refreshResolver = new DeckRefreshResolver(
            deck,
            discard,
            player.ResourceResolver);

        resolver = new DrawSequenceResolver(
            drawResolver,
            refreshResolver);

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        deck?.Dispose();

        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);

        UnityEngine.Object.DestroyImmediate(
            cardDefinition);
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

    private void AddCards(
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
    public void Constructor_RejectsNullDrawResolver()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DrawSequenceResolver(
                null,
                refreshResolver));
    }

    [Test]
    public void Constructor_RejectsNullRefreshResolver()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new DrawSequenceResolver(
                drawResolver,
                null));
    }

    [Test]
    public void OwnerId_MatchesPlayer()
    {
        Assert.AreEqual(0, resolver.OwnerId);
    }

    #endregion

    #region Basic Draw Tests

    [Test]
    public void Draw_NegativeRequest_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            resolver.DrawCards(-1));
    }

    [Test]
    public void Draw_ZeroRequest_Completes()
    {
        var result = resolver.DrawCards(0);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(0, result.RefreshCount);
    }

    [Test]
    public void Draw_SufficientDeck_Completes()
    {
        AddCards(5, CardZone.DrawPile);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(2, hand.Count);
        Assert.AreEqual(3, deck.Count);
        Assert.AreEqual(0, result.RefreshCount);
    }

    [Test]
    public void Draw_ExactDeck_DoesNotRefresh()
    {
        AddCards(2, CardZone.DrawPile);
        AddCards(5, CardZone.DiscardPile);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(0, result.RefreshCount);
        Assert.AreEqual(5, discard.Count);
    }

    [Test]
    public void Draw_PreservesOriginalDeckOrder()
    {
        var first = RegisterCard(CardZone.DrawPile);
        var second = RegisterCard(CardZone.DrawPile);

        var result = resolver.DrawCards(2);

        CollectionAssert.AreEqual(
            new[]
            {
                first.InstanceId,
                second.InstanceId
            },
            result.DrawnCards
                .Select(card => card.InstanceId)
                .ToArray());
    }

    #endregion

    #region Capacity Tests

    [Test]
    public void Draw_FullHand_DoesNotRefresh()
    {
        AddCards(5, CardZone.Hand);
        AddCards(5, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(
            DrawSequenceOutcome.HandCapacityReached,
            result.Outcome);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(0, result.RefreshCount);
        Assert.AreEqual(1, player.Energy.AvailableEnergy);
    }

    [Test]
    public void Draw_OverCapacityHand_Stops()
    {
        AddCards(7, CardZone.Hand);
        AddCards(5, CardZone.DrawPile);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(
            DrawSequenceOutcome.HandCapacityReached,
            result.Outcome);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(5, deck.Count);
    }

    [Test]
    public void Draw_RequestExceedsCapacity_DrawsPartial()
    {
        AddCards(4, CardZone.Hand);
        AddCards(5, CardZone.DrawPile);

        var result = resolver.DrawCards(3);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(2, result.RemainingCount);
        Assert.IsTrue(result.IsPartial);

        Assert.AreEqual(
            DrawSequenceOutcome.HandCapacityReached,
            result.Outcome);
    }

    [Test]
    public void Draw_CapacityReachedBeforeRefresh_ChargesNothing()
    {
        AddCards(4, CardZone.Hand);
        AddCards(1, CardZone.DrawPile);
        AddCards(5, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(0, result.RefreshCount);
        Assert.AreEqual(0, result.EnergySpent);
        Assert.AreEqual(5, discard.Count);
    }

    [Test]
    public void Draw_ReducedCapacity_IsRespected()
    {
        AddCards(3, CardZone.Hand);
        AddCards(5, CardZone.DrawPile);

        hand.CapacityModifiers.SetModifier(
            "test_effect",
            -2);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(
            DrawSequenceOutcome.HandCapacityReached,
            result.Outcome);

        Assert.AreEqual(0, result.DrawnCount);
    }

    [Test]
    public void Draw_IncreasedCapacity_IsRespected()
    {
        AddCards(5, CardZone.Hand);
        AddCards(3, CardZone.DrawPile);

        hand.CapacityModifiers.SetModifier(
            "test_effect",
            2);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(7, hand.Count);
    }

    #endregion

    #region Energy Refresh Tests

    [Test]
    public void Draw_EmptyDeck_RefreshesWithEnergy()
    {
        AddCards(5, CardZone.DiscardPile);
        AddCards(2, CardZone.Energy);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(1, result.RefreshCount);
        Assert.AreEqual(1, result.EnergySpent);
        Assert.AreEqual(1, player.Energy.AvailableEnergy);
        Assert.AreEqual(4, deck.Count);
    }

    [Test]
    public void Draw_PartialDeck_RefreshesAndResumes()
    {
        var original = RegisterCard(CardZone.DrawPile);

        AddCards(5, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);

        var result = resolver.DrawCards(3);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(3, result.DrawnCount);
        Assert.AreEqual(1, result.RefreshCount);

        Assert.AreSame(
            original,
            result.DrawnCards[0]);
    }

    [Test]
    public void Draw_SpentEnergyCanBeDrawn()
    {
        RegisterCard(CardZone.DiscardPile);

        var energyCard =
            RegisterCard(CardZone.Energy);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);

        Assert.IsTrue(
            result.DrawnCards.Any(card =>
                card.InstanceId ==
                energyCard.InstanceId));

        Assert.AreEqual(0, deck.Count);
        Assert.AreEqual(0, discard.Count);
        Assert.AreEqual(0, player.Energy.AvailableEnergy);
    }

    [Test]
    public void Draw_RefreshOnlyChargesOnce()
    {
        AddCards(5, CardZone.DiscardPile);
        AddCards(3, CardZone.Energy);

        var result = resolver.DrawCards(5);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(1, result.RefreshCount);
        Assert.AreEqual(1, result.EnergySpent);
        Assert.AreEqual(2, player.Energy.AvailableEnergy);
    }

    #endregion

    #region Durability Refresh Tests

    [Test]
    public void Draw_NoEnergy_RefreshesWithDurability()
    {
        AddCards(5, CardZone.DiscardPile);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(1, result.RefreshCount);
        Assert.AreEqual(5, result.DurabilityLost);

        Assert.AreEqual(
            50,
            player.Durability.CurrentDurability);
    }

    [Test]
    public void Draw_ExhaustionAtSixDurability_Survives()
    {
        AddCards(5, CardZone.DiscardPile);

        player.ResourceResolver.TryApplyDamage(49);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);

        Assert.AreEqual(
            1,
            player.Durability.CurrentDurability);
    }

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(5)]
    public void Draw_LethalExhaustion_StopsImmediately(
        int remainingDurability)
    {
        AddCards(5, CardZone.DiscardPile);

        player.ResourceResolver.TryApplyDamage(
            55 - remainingDurability);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsDefeated);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(0, result.RefreshCount);
        Assert.AreEqual(remainingDurability,
            result.DurabilityLost);

        Assert.AreEqual(5, discard.Count);
        Assert.AreEqual(0, deck.Count);
    }

    [Test]
    public void Draw_DefeatAfterPartialDraw_PreservesCards()
    {
        RegisterCard(CardZone.DrawPile);

        AddCards(5, CardZone.DiscardPile);

        player.ResourceResolver.TryApplyDamage(50);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsDefeated);
        Assert.IsTrue(result.IsPartial);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(1, hand.Count);
        Assert.AreEqual(5, discard.Count);
    }

    [Test]
    public void Draw_AlreadyDefeated_DoesNotDraw()
    {
        AddCards(5, CardZone.DrawPile);

        player.ResourceResolver.TryApplyDamage(55);

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsDefeated);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(5, deck.Count);
    }

    #endregion

    #region Impossible Draw Tests

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(int.MaxValue)]
    public void Draw_NoCardsAvailable_ChargesDurabilityOnce(
      int requestedCount)
    {
        var result = resolver.DrawCards(requestedCount);

        Assert.AreEqual(
            DrawSequenceOutcome.CardsUnavailable,
            result.Outcome);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(requestedCount, result.RemainingCount);

        Assert.AreEqual(5, result.DurabilityLost);
        Assert.AreEqual(1, result.RefreshCount);
        Assert.AreEqual(1, result.RefreshResults.Count);

        Assert.AreEqual(
            50,
            player.Durability.CurrentDurability);
    }

    [TestCase(1)]
    [TestCase(2)]
    public void Draw_EmptyDiscard_DrawsSpentEnergyCard(
      int energyCount)
    {
        AddCards(energyCount, CardZone.Energy);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(
            DrawSequenceOutcome.CardsUnavailable,
            result.Outcome);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(1, result.RemainingCount);
        Assert.AreEqual(1, result.RefreshCount);
        Assert.AreEqual(1, result.EnergySpent);
        Assert.AreEqual(0, result.DurabilityLost);

        Assert.AreEqual(
            energyCount - 1,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(1, hand.Count);
        Assert.AreEqual(0, deck.Count);
    }

    [Test]
    public void Draw_InsufficientTotalCards_ReturnsPartial()
    {
        AddCards(1, CardZone.DrawPile);
        AddCards(1, CardZone.DiscardPile);

        var result = resolver.DrawCards(5);

        Assert.AreEqual(
            DrawSequenceOutcome.CardsUnavailable,
            result.Outcome);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(3, result.RemainingCount);
        Assert.AreEqual(1, result.RefreshCount);
        Assert.AreEqual(5, result.DurabilityLost);
    }

    [Test]
    public void Draw_ImpossibleRequest_DoesNotChargeRepeatedly()
    {
        AddCards(1, CardZone.DiscardPile);

        var result = resolver.DrawCards(5);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(1, result.RefreshCount);
        Assert.AreEqual(5, result.DurabilityLost);

        Assert.AreEqual(
            50,
            player.Durability.CurrentDurability);
    }

    [Test]
    public void Draw_MaximumIntegerRequest_Terminates()
    {
        AddCards(2, CardZone.DrawPile);

        var result = resolver.DrawCards(int.MaxValue);

        Assert.AreEqual(2, result.DrawnCount);

        Assert.AreEqual(
            int.MaxValue - 2,
            result.RemainingCount);

        Assert.AreEqual(
            DrawSequenceOutcome.CardsUnavailable,
            result.Outcome);
    }

    #endregion

    #region Transaction Tests

    [Test]
    public void Draw_ReentrantSequence_IsRejected()
    {
        AddCards(5, CardZone.DrawPile);

        DrawSequenceResult nestedResult = null;

        zones.OnTransactionCommitted += changes =>
        {
            nestedResult = resolver.DrawCards(1);
        };

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.IsComplete);
        Assert.IsNotNull(nestedResult);
        Assert.IsTrue(nestedResult.TransactionRejected);

        Assert.AreEqual(2, hand.Count);
    }

    [Test]
    public void Draw_RejectedTransfer_DoesNotRefresh()
    {
        AddCards(2, CardZone.DrawPile);
        AddCards(5, CardZone.DiscardPile);

        DrawSequenceResult result = null;

        zones.OnTransactionCommitted += changes =>
        {
            result = resolver.DrawCards(2);
        };

        RegisterCard(CardZone.Hand, 1);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.TransactionRejected);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(0, result.RefreshCount);
        Assert.AreEqual(2, deck.Count);
    }

    [Test]
    public void Draw_RejectedRefresh_ChargesNothing()
    {
        AddCards(5, CardZone.DiscardPile);
        AddCards(1, CardZone.Energy);

        DrawSequenceResult result = null;

        zones.OnTransactionCommitted += changes =>
        {
            result = resolver.DrawCards(2);
        };

        RegisterCard(CardZone.Hand, 1);

        Assert.IsNotNull(result);
        Assert.IsTrue(result.TransactionRejected);
        Assert.AreEqual(0, result.EnergySpent);
        Assert.AreEqual(5, discard.Count);
    }

    [Test]
    public void Draw_DisposedDeck_IsRejected()
    {
        AddCards(5, CardZone.DrawPile);

        deck.Dispose();

        var result = resolver.DrawCards(2);

        Assert.IsTrue(result.TransactionRejected);
        Assert.AreEqual(0, result.DrawnCount);
    }

    [Test]
    public void Draw_DoesNotAffectOpponent()
    {
        AddCards(3, CardZone.DiscardPile);
        AddCards(5, CardZone.DrawPile, 1);
        AddCards(5, CardZone.DiscardPile, 1);
        AddCards(2, CardZone.Energy, 1);

        resolver.DrawCards(2);

        Assert.AreEqual(
            5,
            zones.GetZoneCount(
                1, CardZone.DrawPile));

        Assert.AreEqual(
            5,
            zones.GetZoneCount(
                1, CardZone.DiscardPile));

        Assert.AreEqual(
            2,
            zones.GetZoneCount(
                1, CardZone.Energy));
    }

    [Test]
    public void Draw_PreservesRegisteredCardCount()
    {
        AddCards(1, CardZone.DrawPile);
        AddCards(5, CardZone.DiscardPile);
        AddCards(2, CardZone.Energy);

        int originalCount =
            zones.RegisteredCardCount;

        resolver.DrawCards(3);

        Assert.AreEqual(
            originalCount,
            zones.RegisteredCardCount);
    }

    [Test]
    public void Draw_ResultRemainsIndependentSnapshot()
    {
        AddCards(5, CardZone.DrawPile);

        var first = resolver.DrawCards(2);

        resolver.DrawCards(2);

        Assert.AreEqual(2, first.DrawnCount);
        Assert.AreEqual(4, hand.Count);
    }

    [Test]
    public void Draw_SequentialRequests_RespectCapacity()
    {
        AddCards(10, CardZone.DrawPile);

        var first = resolver.DrawCards(3);
        var second = resolver.DrawCards(3);

        Assert.IsTrue(first.IsComplete);
        Assert.AreEqual(2, second.DrawnCount);

        Assert.AreEqual(
            DrawSequenceOutcome.HandCapacityReached,
            second.Outcome);

        Assert.AreEqual(5, hand.Count);
    }

    #endregion
}