using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class PlayerCleanupExchangeTests
{
    private CardZoneManager zones;

    private FighterData fighterDefinition;
    private EnergyCardData energyDefinition;
    private AttackCardData attackDefinition;
    private SpecialCardData specialDefinition;
    private NowOrNeverCardData nowOrNeverDefinition;

    private PlayerState player;

    private int nextId;

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        attackDefinition =
            ScriptableObject.CreateInstance<AttackCardData>();

        specialDefinition =
            ScriptableObject.CreateInstance<SpecialCardData>();

        nowOrNeverDefinition =
            ScriptableObject.CreateInstance<NowOrNeverCardData>();

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        player?.Dispose();

        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);

        UnityEngine.Object.DestroyImmediate(
            energyDefinition);

        UnityEngine.Object.DestroyImmediate(
            attackDefinition);

        UnityEngine.Object.DestroyImmediate(
            specialDefinition);

        UnityEngine.Object.DestroyImmediate(
            nowOrNeverDefinition);
    }

    private void CreatePlayer(
        FighterAbilityType ability =
            FighterAbilityType.None,
        bool initialized = true)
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
            zones,
            new System.Random(42));

        if (initialized)
        {
            player.Cards.MarkStartingHandInitialized();
        }
    }

    private CardInstance RegisterCard(
        CardZone zone,
        CardData definition = null,
        int ownerId = 0)
    {
        var card = new CardInstance(
            nextId++,
            ownerId,
            definition ?? energyDefinition);

        zones.RegisterCard(card, zone);

        return card;
    }

    private void RegisterCards(
        int count,
        CardZone zone)
    {
        for (int i = 0; i < count; i++)
        {
            RegisterCard(zone);
        }
    }

    private CleanupExchangeResult Exchange(
        CardInstance card,
        int turnNumber = 1,
        bool failedNowOrNever = false)
    {
        return player.CardOperations
            .ResolveCleanupExchange(
                turnNumber,
                card?.InstanceId,
                failedNowOrNever);
    }

    #region Eligibility Tests

    [Test]
    public void NewResolver_HasNoResolvedExchange()
    {
        CreatePlayer();

        Assert.AreEqual(
            -1,
            player.CardOperations
                .LastResolvedCleanupExchangeTurn);
    }

    [Test]
    public void EmptyHand_HasNoExchangeOpportunity()
    {
        CreatePlayer();

        Assert.IsFalse(
            player.CardOperations
                .CanResolveCleanupExchange(1, false));
    }

    [Test]
    public void NonEmptyHand_HasExchangeOpportunity()
    {
        CreatePlayer();

        RegisterCard(CardZone.Hand);

        Assert.IsTrue(
            player.CardOperations
                .CanResolveCleanupExchange(1, false));
    }

    [Test]
    public void Eligibility_ReturnsOnlyOwnedHandCards()
    {
        CreatePlayer();

        var first =
            RegisterCard(CardZone.Hand);

        var second =
            RegisterCard(
                CardZone.Hand,
                attackDefinition);

        RegisterCard(CardZone.DrawPile);
        RegisterCard(CardZone.DiscardPile);
        RegisterCard(CardZone.Energy);

        RegisterCard(
            CardZone.Hand,
            energyDefinition,
            1);

        var eligible =
            player.CardOperations
                .GetEligibleCleanupExchangeCards(
                    1,
                    false);

        CollectionAssert.AreEquivalent(
            new[] { first, second },
            eligible);
    }

    [Test]
    public void Eligibility_ReturnsReadOnlyCollection()
    {
        CreatePlayer();

        RegisterCard(CardZone.Hand);

        var eligible =
            player.CardOperations
                .GetEligibleCleanupExchangeCards(
                    1,
                    false);

        Assert.Throws<NotSupportedException>(() =>
            ((IList<CardInstance>)eligible).Clear());
    }

    [Test]
    public void Eligibility_DoesNotModifyState()
    {
        CreatePlayer();

        RegisterCard(CardZone.Hand);

        player.CardOperations
            .GetEligibleCleanupExchangeCards(
                1,
                false);

        Assert.AreEqual(1, player.HandCount);
        Assert.AreEqual(0, player.DiscardCount);

        Assert.AreEqual(
            -1,
            player.CardOperations
                .LastResolvedCleanupExchangeTurn);
    }

    [Test]
    public void FailedNowOrNever_HasNoEligibleCards()
    {
        CreatePlayer();

        RegisterCard(CardZone.Hand);

        Assert.IsFalse(
            player.CardOperations
                .CanResolveCleanupExchange(1, true));
    }

    #endregion

    #region Successful Exchange Tests

    [Test]
    public void Exchange_ValidSelection_Succeeds()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        var result = Exchange(card);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.WasDiscarded);
        Assert.AreEqual(1, result.DrawnCount);
    }

    [Test]
    public void Exchange_ReportsCorrectOwnerAndTurn()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        var result = Exchange(card, 5);

        Assert.AreEqual(0, result.OwnerId);
        Assert.AreEqual(5, result.TurnNumber);
    }

    [Test]
    public void Exchange_ReportsBothCardInstances()
    {
        CreatePlayer();

        var discarded =
            RegisterCard(CardZone.Hand);

        var replacement =
            RegisterCard(CardZone.DrawPile);

        var result = Exchange(discarded);

        Assert.AreSame(
            discarded,
            result.DiscardedCard);

        Assert.AreSame(
            replacement,
            result.ReplacementCard);
    }

    [Test]
    public void Exchange_MovesCardsToCorrectZones()
    {
        CreatePlayer();

        var discarded =
            RegisterCard(CardZone.Hand);

        var replacement =
            RegisterCard(CardZone.DrawPile);

        Exchange(discarded);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zones.GetZone(discarded.InstanceId));

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(replacement.InstanceId));
    }

    [TestCase(1)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(7)]
    [TestCase(10)]
    public void Exchange_PreservesHandCount(
        int handCount)
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCards(
            handCount - 1,
            CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        var result = Exchange(selected);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            handCount,
            player.HandCount);
    }

    [TestCase(CardType.Energy)]
    [TestCase(CardType.Attack)]
    [TestCase(CardType.Special)]
    [TestCase(CardType.NowOrNever)]
    public void Exchange_AllowsEveryHandCardType(
        CardType type)
    {
        CreatePlayer();

        CardData definition;

        switch (type)
        {
            case CardType.Energy:
                definition = energyDefinition;
                break;

            case CardType.Attack:
                definition = attackDefinition;
                break;

            case CardType.Special:
                definition = specialDefinition;
                break;

            case CardType.NowOrNever:
                definition = nowOrNeverDefinition;
                break;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(type));
        }

        var selected =
            RegisterCard(
                CardZone.Hand,
                definition);

        RegisterCard(CardZone.DrawPile);

        Assert.IsTrue(
            Exchange(selected).Success);
    }

    [Test]
    public void Exchange_IgnoresTemporaryHandLimit()
    {
        CreatePlayer();

        player.Cards.Hand.CapacityModifiers
            .SetModifier("test", -5);

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        Assert.IsTrue(
            Exchange(selected).Success);

        Assert.AreEqual(0, player.HandLimit);
        Assert.AreEqual(1, player.HandCount);
    }

    [Test]
    public void Exchange_DoesNotPerformMandatoryCleanup()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCards(7, CardZone.Hand);
        RegisterCard(CardZone.DrawPile);

        Exchange(selected);

        Assert.AreEqual(8, player.HandCount);

        Assert.AreEqual(
            3,
            player.RequiredCleanupDiscardCount);
    }

    [Test]
    public void Abraxas_ExchangePreservesSevenCardLimit()
    {
        CreatePlayer(
            FighterAbilityType.IncreasedHandLimit);

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCards(7, CardZone.Hand);
        RegisterCard(CardZone.DrawPile);

        Exchange(selected);

        Assert.AreEqual(8, player.HandCount);
        Assert.AreEqual(7, player.HandLimit);

        Assert.AreEqual(
            1,
            player.RequiredCleanupDiscardCount);
    }

    [Test]
    public void Exchange_PreservesRegisteredCardCount()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        Exchange(selected);

        Assert.AreEqual(
            2,
            zones.RegisteredCardCount);
    }

    #endregion

    #region Invalid Selection Tests

    [Test]
    public void UnknownCard_IsRejected()
    {
        CreatePlayer();

        var result =
            player.CardOperations
                .ResolveCleanupExchange(
                    1,
                    999,
                    false);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .InvalidCardSelection,
            result.Outcome);
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.DiscardPile)]
    [TestCase(CardZone.Energy)]
    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    public void CardOutsideHand_IsRejected(
        CardZone zone)
    {
        CreatePlayer();

        var selected =
            RegisterCard(zone);

        var result = Exchange(selected);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .InvalidCardSelection,
            result.Outcome);

        Assert.AreEqual(
            zone,
            zones.GetZone(selected.InstanceId));
    }

    [Test]
    public void OpponentHandCard_IsRejected()
    {
        CreatePlayer();

        var selected =
            RegisterCard(
                CardZone.Hand,
                energyDefinition,
                1);

        var result = Exchange(selected);

        Assert.IsFalse(result.Success);
        Assert.IsFalse(result.WasDiscarded);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(selected.InstanceId));
    }

    [Test]
    public void InvalidSelection_AllowsRetry()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        player.CardOperations
            .ResolveCleanupExchange(
                1,
                999,
                false);

        Assert.IsTrue(
            Exchange(selected).Success);
    }

    #endregion

    #region Turn Tracking Tests

    [Test]
    public void SuccessfulExchange_RecordsTurn()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        Exchange(selected, 4);

        Assert.AreEqual(
            4,
            player.CardOperations
                .LastResolvedCleanupExchangeTurn);
    }

    [Test]
    public void SecondExchange_SameTurn_IsRejected()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        var replacement =
            RegisterCard(CardZone.DrawPile);

        RegisterCard(CardZone.DrawPile);

        Exchange(selected);

        var result =
            Exchange(replacement);

        Assert.AreEqual(
            PlayerCardOperationOutcome.AlreadyResolved,
            result.Outcome);
    }

    [Test]
    public void EarlierTurn_IsRejected()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        var replacement =
            RegisterCard(CardZone.DrawPile);

        RegisterCard(CardZone.DrawPile);

        Exchange(selected, 5);

        var result =
            Exchange(replacement, 4);

        Assert.AreEqual(
            PlayerCardOperationOutcome.AlreadyResolved,
            result.Outcome);
    }

    [Test]
    public void LaterTurn_AllowsNewExchange()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        var replacement =
            RegisterCard(CardZone.DrawPile);

        RegisterCard(CardZone.DrawPile);

        Assert.IsTrue(
            Exchange(selected, 1).Success);

        Assert.IsTrue(
            Exchange(replacement, 2).Success);
    }

    [Test]
    public void TurnDraw_DoesNotConsumeCleanupExchange()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCards(3, CardZone.DrawPile);

        Assert.IsTrue(
            player.CardOperations
                .ResolveTurnDraw(1).Success);

        Assert.IsTrue(
            Exchange(selected, 1).Success);
    }

    [Test]
    public void ResolvedExchange_HasNoEligibleCards()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        Exchange(selected);

        Assert.IsFalse(
            player.CardOperations
                .CanResolveCleanupExchange(1, false));
    }

    #endregion

    #region Decline And Skip Tests

    [Test]
    public void Decline_ChangesNoCardsOrResources()
    {
        CreatePlayer();

        RegisterCard(CardZone.Hand);
        RegisterCard(CardZone.DrawPile);

        var result = Exchange(null);

        Assert.IsTrue(result.WasCancelled);
        Assert.IsFalse(result.WasDiscarded);

        Assert.AreEqual(1, player.HandCount);
        Assert.AreEqual(1, player.DeckCount);
        Assert.AreEqual(0, player.DiscardCount);

        Assert.AreEqual(
            55,
            player.Durability.CurrentDurability);
    }

    [Test]
    public void Decline_ClosesExchangeOpportunity()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        Exchange(null);

        var result = Exchange(selected);

        Assert.AreEqual(
            PlayerCardOperationOutcome.AlreadyResolved,
            result.Outcome);
    }

    [Test]
    public void FailedNowOrNever_SkipsExchange()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        var result =
            Exchange(selected, 1, true);

        Assert.IsTrue(result.WasSkipped);
        Assert.IsFalse(result.WasDiscarded);

        Assert.AreEqual(1, player.HandCount);
        Assert.AreEqual(1, player.DeckCount);
    }

    [Test]
    public void FailedNowOrNever_CannotRetryExchange()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        Exchange(selected, 1, true);

        var result =
            Exchange(selected, 1, false);

        Assert.AreEqual(
            PlayerCardOperationOutcome.AlreadyResolved,
            result.Outcome);
    }

    [Test]
    public void FailedNowOrNever_PreservesMandatoryCleanup()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCards(7, CardZone.Hand);

        Exchange(selected, 1, true);

        Assert.AreEqual(
            3,
            player.RequiredCleanupDiscardCount);
    }

    #endregion

    #region Deck Exhaustion Tests

    [Test]
    public void EmptyDeck_RefreshesUsingEnergy()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.Energy);

        var result = Exchange(selected);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(1, result.EnergySpent);
        Assert.AreEqual(0, result.DurabilityLost);
        Assert.AreEqual(1, player.HandCount);
    }

    [Test]
    public void EmptyDeck_RefreshesUsingDurability()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        var result = Exchange(selected);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(5, result.DurabilityLost);

        Assert.AreEqual(
            50,
            player.Durability.CurrentDurability);
    }

    [Test]
    public void EmptyDeck_CanRedrawDiscardedCard()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        var result = Exchange(selected);

        Assert.IsTrue(result.Success);

        Assert.AreSame(
            selected,
            result.ReplacementCard);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(selected.InstanceId));
    }

    [Test]
    public void LethalRefresh_PreservesCommittedDiscard()
    {
        CreatePlayer();

        player.ResourceResolver.TryApplyDamage(50);

        var selected =
            RegisterCard(CardZone.Hand);

        var result = Exchange(selected);

        Assert.IsTrue(result.IsDefeated);
        Assert.IsTrue(result.WasDiscarded);
        Assert.AreEqual(0, result.DrawnCount);

        Assert.IsTrue(player.IsDefeated);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zones.GetZone(selected.InstanceId));
    }

    [Test]
    public void LethalRefresh_RecordsExchangeTurn()
    {
        CreatePlayer();

        player.ResourceResolver.TryApplyDamage(50);

        var selected =
            RegisterCard(CardZone.Hand);

        Exchange(selected);

        Assert.AreEqual(
            1,
            player.CardOperations
                .LastResolvedCleanupExchangeTurn);
    }

    [Test]
    public void NormalExchange_ConsumesNoResources()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);
        RegisterCard(CardZone.Energy);

        var result = Exchange(selected);

        Assert.AreEqual(0, result.EnergySpent);
        Assert.AreEqual(0, result.DurabilityLost);

        Assert.AreEqual(
            1,
            player.GetZoneCount(CardZone.Energy));
    }

    #endregion

    #region Lifecycle Tests

    [Test]
    public void NegativeTurnNumber_Throws()
    {
        CreatePlayer();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Exchange(null, -1));
    }

    [Test]
    public void UninitializedPlayer_IsRejected()
    {
        CreatePlayer(initialized: false);

        var selected =
            RegisterCard(CardZone.Hand);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerNotInitialized,
            Exchange(selected).Outcome);
    }

    [Test]
    public void DisposedPlayer_IsRejected()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        player.Dispose();

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerDisposed,
            Exchange(selected).Outcome);
    }

    [Test]
    public void DefeatedPlayer_IsRejected()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        player.ResourceResolver.TryApplyDamage(55);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerDefeated,
            Exchange(selected).Outcome);
    }

    #endregion

    #region Transaction Tests

    [Test]
    public void Exchange_PublishesDiscardBeforeDraw()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        var destinations =
            new List<CardZone>();

        zones.OnTransactionCommitted += changes =>
        {
            foreach (var change in changes)
            {
                destinations.Add(
                    change.CurrentZone);
            }
        };

        Exchange(selected);

        CollectionAssert.AreEqual(
            new[]
            {
                CardZone.DiscardPile,
                CardZone.Hand
            },
            destinations);
    }

    [Test]
    public void ReentrantExchange_IsRejected()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        CleanupExchangeResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested = Exchange(selected);
        };

        var result = Exchange(selected);

        Assert.IsTrue(result.Success);
        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome.OperationInProgress,
            nested.Outcome);
    }

    [Test]
    public void RejectedDiscard_AllowsRetry()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        CleanupExchangeResult nested = null;

        Action<IReadOnlyList<CardZoneChange>> callback =
            changes =>
            {
                nested = Exchange(selected);
            };

        zones.OnTransactionCommitted += callback;

        RegisterCard(
            CardZone.Hand,
            energyDefinition,
            1);

        zones.OnTransactionCommitted -= callback;

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome.TransactionRejected,
            nested.Outcome);

        Assert.AreEqual(
            -1,
            player.CardOperations
                .LastResolvedCleanupExchangeTurn);

        Assert.IsTrue(
            Exchange(selected).Success);
    }

    [Test]
    public void Exchange_BlocksReentrantTurnDraw()
    {
        CreatePlayer();

        var selected =
            RegisterCard(CardZone.Hand);

        RegisterCards(3, CardZone.DrawPile);

        TurnDrawResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                player.CardOperations
                    .ResolveTurnDraw(1);
        };

        Exchange(selected);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome.OperationInProgress,
            nested.Outcome);
    }

    #endregion
}