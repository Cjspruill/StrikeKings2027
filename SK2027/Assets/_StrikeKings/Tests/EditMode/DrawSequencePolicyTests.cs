using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class DrawSequencePolicyTests
{
    private CardZoneManager zones;

    private FighterData fighterDefinition;
    private EnergyCardData cardDefinition;

    private PlayerState player;

    private DeckManager deck;
    private HandManager hand;
    private DiscardManager discard;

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

    private void Initialize(
        int handCount = 0,
        int deckCount = 0,
        int discardCount = 0,
        int energyCount = 0,
        FighterAbilityType ability =
            FighterAbilityType.None)
    {
        var serialized =
            new SerializedObject(fighterDefinition);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        player = new PlayerState(
            0,
            fighterDefinition,
            zones);

        AddCards(handCount, CardZone.Hand);
        AddCards(deckCount, CardZone.DrawPile);
        AddCards(discardCount, CardZone.DiscardPile);
        AddCards(energyCount, CardZone.Energy);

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

        var drawResolver =
            new HandDrawResolver(deck, hand);

        var refreshResolver =
            new DeckRefreshResolver(
                deck,
                discard,
                player.ResourceResolver);

        resolver = new DrawSequenceResolver(
            drawResolver,
            refreshResolver);
    }

    private void AddCards(
        int count,
        CardZone zone,
        int ownerId = 0)
    {
        for (int i = 0; i < count; i++)
        {
            zones.RegisterCard(
                new CardInstance(
                    nextId++,
                    ownerId,
                    cardDefinition),
                zone);
        }
    }

    #region Policy Validation

    [Test]
    public void InvalidPolicy_Throws()
    {
        Initialize(deckCount: 5);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            resolver.DrawCards(
                2,
                (DrawPolicy)999));

        Assert.AreEqual(5, deck.Count);
    }

    [TestCase(DrawPolicy.Unrestricted)]
    [TestCase(DrawPolicy.RespectHandLimit)]
    public void NegativeRequest_Throws(
        DrawPolicy policy)
    {
        Initialize(deckCount: 5);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            resolver.DrawCards(-1, policy));
    }

    [TestCase(DrawPolicy.Unrestricted)]
    [TestCase(DrawPolicy.RespectHandLimit)]
    public void ZeroRequest_Completes(
        DrawPolicy policy)
    {
        Initialize(handCount: 5);

        var result = resolver.DrawCards(
            0,
            policy);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(0, result.RefreshResults.Count);
    }

    #endregion

    #region Unrestricted Draw Tests

    [Test]
    public void Unrestricted_FullHand_DrawsTwo()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(7, hand.Count);
    }

    [Test]
    public void Unrestricted_OverCapacity_DrawsTwo()
    {
        Initialize(
            handCount: 7,
            deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(9, hand.Count);
    }

    [Test]
    public void Unrestricted_Abraxas_ExceedsSeven()
    {
        Initialize(
            handCount: 7,
            deckCount: 5,
            ability:
                FighterAbilityType.IncreasedHandLimit);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(9, hand.Count);
        Assert.AreEqual(7, hand.HandLimit);
    }

    [Test]
    public void Unrestricted_ZeroHandLimit_DrawsNormally()
    {
        Initialize(deckCount: 5);

        hand.CapacityModifiers.SetModifier(
            "test",
            -5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(2, hand.Count);
        Assert.AreEqual(0, hand.HandLimit);
    }

    [Test]
    public void Unrestricted_DoesNotAutomaticallyDiscard()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(7, hand.Count);
        Assert.AreEqual(0, discard.Count);
    }

    #endregion

    #region Restricted Policy Tests

    [Test]
    public void Restricted_FullHand_BlocksDraw()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.RespectHandLimit);

        Assert.AreEqual(
            DrawSequenceOutcome.HandCapacityReached,
            result.Outcome);

        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(5, deck.Count);
    }

    [Test]
    public void Restricted_PartialCapacity_ClampsDraw()
    {
        Initialize(
            handCount: 4,
            deckCount: 5);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.RespectHandLimit);

        Assert.AreEqual(
            DrawSequenceOutcome.HandCapacityReached,
            result.Outcome);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(5, hand.Count);
    }

    [Test]
    public void LegacyOverload_RemainsRestricted()
    {
        Initialize(
            handCount: 5,
            deckCount: 5);

        var result = resolver.DrawCards(2);

        Assert.AreEqual(
            DrawSequenceOutcome.HandCapacityReached,
            result.Outcome);
    }

    #endregion

    #region Refresh Policy Tests

    [Test]
    public void Unrestricted_FullHand_RefreshesAndDraws()
    {
        Initialize(
            handCount: 5,
            discardCount: 3,
            energyCount: 1);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(7, hand.Count);
        Assert.AreEqual(1, result.RefreshCount);
        Assert.AreEqual(1, result.EnergySpent);
    }

    [Test]
    public void Unrestricted_PartialDeck_ResumesAfterRefresh()
    {
        Initialize(
            handCount: 5,
            deckCount: 1,
            discardCount: 3,
            energyCount: 1);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(7, hand.Count);
        Assert.AreEqual(1, result.RefreshCount);
    }

    [Test]
    public void Unrestricted_RefreshWithoutEnergy_CostsDurability()
    {
        Initialize(
            handCount: 5,
            discardCount: 3);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(7, hand.Count);
        Assert.AreEqual(5, result.DurabilityLost);
        Assert.AreEqual(0, result.EnergySpent);
    }

    [Test]
    public void Restricted_FullHand_DoesNotRefresh()
    {
        Initialize(
            handCount: 5,
            discardCount: 3,
            energyCount: 1);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.RespectHandLimit);

        Assert.AreEqual(0, result.RefreshResults.Count);
        Assert.AreEqual(0, result.EnergySpent);
        Assert.AreEqual(3, discard.Count);
    }

    [Test]
    public void Restricted_Refresh_StillRespectsCapacity()
    {
        Initialize(
            handCount: 4,
            discardCount: 3,
            energyCount: 1);

        var result = resolver.DrawCards(
            3,
            DrawPolicy.RespectHandLimit);

        Assert.AreEqual(
            DrawSequenceOutcome.HandCapacityReached,
            result.Outcome);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(5, hand.Count);
        Assert.AreEqual(1, result.RefreshCount);
    }

    #endregion

    #region Single Refresh Tests

    [TestCase(DrawPolicy.Unrestricted)]
    [TestCase(DrawPolicy.RespectHandLimit)]
    public void InsufficientCards_AttemptsRefreshOnlyOnce(
        DrawPolicy policy)
    {
        Initialize(discardCount: 1);

        var result = resolver.DrawCards(
            3,
            policy);

        Assert.AreEqual(
            DrawSequenceOutcome.CardsUnavailable,
            result.Outcome);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(1, result.RefreshResults.Count);
        Assert.AreEqual(1, result.RefreshCount);
        Assert.AreEqual(5, result.DurabilityLost);
    }

    [Test]
    public void SingleRefresh_NewDiscard_DoesNotPermitSecondRefresh()
    {
        Initialize(discardCount: 1);

        bool addedDiscard = false;

        zones.OnTransactionCommitted += changes =>
        {
            if (addedDiscard)
                return;

            foreach (var change in changes)
            {
                if (change.CurrentZone != CardZone.Hand)
                    continue;

                addedDiscard = true;
                break;
            }
        };

        // The transaction callback above only observes.
        // Registry mutation during publication is prohibited.

        var result = resolver.DrawCards(
            3,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(addedDiscard);
        Assert.AreEqual(1, result.RefreshResults.Count);
        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(5, result.DurabilityLost);
    }

    [Test]
    public void IndependentRequests_EachPermitOneRefresh()
    {
        Initialize(discardCount: 1);

        var first = resolver.DrawCards(
            1,
            DrawPolicy.Unrestricted);

        AddCards(1, CardZone.DiscardPile);

        var second = resolver.DrawCards(
            1,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(first.IsComplete);
        Assert.IsTrue(second.IsComplete);

        Assert.AreEqual(1, first.RefreshCount);
        Assert.AreEqual(1, second.RefreshCount);

        Assert.AreEqual(
            10,
            first.DurabilityLost +
            second.DurabilityLost);
    }

    [Test]
    public void EmptyDeckAndDiscard_RecyclesEnergyBeyondHandLimit()
    {
        Initialize(
            handCount: 5,
            energyCount: 1);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(
            DrawSequenceOutcome.CardsUnavailable,
            result.Outcome);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(1, result.EnergySpent);
        Assert.AreEqual(0, result.DurabilityLost);

        Assert.AreEqual(1, result.RefreshResults.Count);
        Assert.AreEqual(1, result.RefreshCount);

        Assert.AreEqual(6, hand.Count);
        Assert.AreEqual(0, player.Energy.AvailableEnergy);
    }

    #endregion

    #region Defeat And Transaction Tests

    [Test]
    public void Unrestricted_LethalRefresh_Terminates()
    {
        Initialize(
            handCount: 5,
            discardCount: 3);

        player.ResourceResolver.TryApplyDamage(50);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsDefeated);
        Assert.AreEqual(0, result.DrawnCount);
        Assert.AreEqual(5, result.DurabilityLost);
        Assert.AreEqual(3, discard.Count);
    }

    [Test]
    public void Unrestricted_PartialDrawBeforeDefeat_IsPreserved()
    {
        Initialize(
            handCount: 5,
            deckCount: 1,
            discardCount: 3);

        player.ResourceResolver.TryApplyDamage(50);

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.IsDefeated);
        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(6, hand.Count);
    }

    [Test]
    public void Unrestricted_DisposedDeck_IsRejected()
    {
        Initialize(deckCount: 5);

        deck.Dispose();

        var result = resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.IsTrue(result.TransactionRejected);
        Assert.AreEqual(0, result.DrawnCount);
    }

    [Test]
    public void Unrestricted_OpponentCards_AreUnaffected()
    {
        Initialize(
            handCount: 5,
            discardCount: 3);

        AddCards(5, CardZone.Hand, 1);
        AddCards(5, CardZone.DrawPile, 1);
        AddCards(5, CardZone.DiscardPile, 1);

        resolver.DrawCards(
            2,
            DrawPolicy.Unrestricted);

        Assert.AreEqual(
            5,
            zones.GetZoneCount(1, CardZone.Hand));

        Assert.AreEqual(
            5,
            zones.GetZoneCount(1, CardZone.DrawPile));

        Assert.AreEqual(
            5,
            zones.GetZoneCount(1, CardZone.DiscardPile));
    }

    #endregion
}