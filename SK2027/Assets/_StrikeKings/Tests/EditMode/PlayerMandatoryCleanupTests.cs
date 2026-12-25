using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class PlayerMandatoryCleanupTests
{
    private CardZoneManager zones;
    private FighterData fighterDefinition;
    private EnergyCardData cardDefinition;

    private PlayerState player;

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
        player?.Dispose();

        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);

        UnityEngine.Object.DestroyImmediate(
            cardDefinition);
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
        int ownerId = 0)
    {
        var card = new CardInstance(
            nextId++,
            ownerId,
            cardDefinition);

        zones.RegisterCard(card, zone);

        return card;
    }

    private List<int> RegisterHand(int count)
    {
        var ids = new List<int>();

        for (int i = 0; i < count; i++)
        {
            ids.Add(
                RegisterCard(CardZone.Hand).InstanceId);
        }

        return ids;
    }

    private void DeclineExchange(int turnNumber = 1)
    {
        var result =
            player.CardOperations.ResolveCleanupExchange(
                turnNumber,
                null,
                false);

        Assert.IsTrue(result.WasCancelled);
    }

    private PlayerCleanupResult Cleanup(
        IReadOnlyList<int> selection,
        int turnNumber = 1)
    {
        return player.CardOperations
            .ResolveMandatoryCleanup(
                turnNumber,
                selection);
    }

    #region Construction And Prerequisites

    [Test]
    public void NewResolver_HasNoResolvedCleanup()
    {
        CreatePlayer();

        Assert.AreEqual(
            -1,
            player.CardOperations
                .LastResolvedMandatoryCleanupTurn);
    }

    [Test]
    public void NewResolver_CleanupIsIncomplete()
    {
        CreatePlayer();

        Assert.IsFalse(
            player.CardOperations
                .IsCardCleanupComplete(1));
    }

    [Test]
    public void UnresolvedExchange_BlocksCleanup()
    {
        CreatePlayer();

        var result = Cleanup(Array.Empty<int>());

        Assert.AreEqual(
            PlayerCardOperationOutcome.PrerequisiteNotMet,
            result.Outcome);
    }

    [Test]
    public void DeclinedExchange_AllowsCleanup()
    {
        CreatePlayer();

        DeclineExchange();

        Assert.IsTrue(
            Cleanup(Array.Empty<int>()).Success);
    }

    [Test]
    public void SuccessfulExchange_AllowsCleanup()
    {
        CreatePlayer();

        var selected = RegisterCard(CardZone.Hand);

        RegisterCard(CardZone.DrawPile);

        var exchange =
            player.CardOperations.ResolveCleanupExchange(
                1,
                selected.InstanceId,
                false);

        Assert.IsTrue(exchange.Success);

        Assert.IsTrue(
            Cleanup(Array.Empty<int>()).Success);
    }

    [Test]
    public void FailedNowOrNever_AllowsMandatoryCleanup()
    {
        CreatePlayer();

        var ids = RegisterHand(8);

        var exchange =
            player.CardOperations.ResolveCleanupExchange(
                1,
                null,
                true);

        Assert.IsTrue(exchange.WasSkipped);

        var result =
            Cleanup(ids.GetRange(0, 3));

        Assert.IsTrue(result.Success);
        Assert.AreEqual(5, player.HandCount);
    }

    [Test]
    public void PreviousTurnExchange_DoesNotAuthorizeCleanup()
    {
        CreatePlayer();

        DeclineExchange(1);

        var result =
            Cleanup(Array.Empty<int>(), 2);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PrerequisiteNotMet,
            result.Outcome);
    }

    #endregion

    #region Hand Limit Tests

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(4)]
    [TestCase(5)]
    public void HandWithinLimit_RequiresNoDiscard(
        int handCount)
    {
        CreatePlayer();

        RegisterHand(handCount);
        DeclineExchange();

        var result = Cleanup(Array.Empty<int>());

        Assert.IsTrue(result.IsComplete);
        Assert.IsFalse(result.RequiredDiscard);
        Assert.AreEqual(0, result.DiscardedCount);
        Assert.AreEqual(handCount, player.HandCount);
    }

    [TestCase(6)]
    [TestCase(7)]
    [TestCase(8)]
    [TestCase(10)]
    public void StandardFighter_CleansDownToFive(
        int handCount)
    {
        CreatePlayer();

        var ids = RegisterHand(handCount);

        DeclineExchange();

        int required = handCount - 5;

        var result =
            Cleanup(ids.GetRange(0, required));

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(required, player.DiscardCount);
        Assert.AreEqual(required, result.DiscardedCount);
    }

    [TestCase(5)]
    [TestCase(6)]
    [TestCase(7)]
    public void Abraxas_WithinLimit_RequiresNoDiscard(
        int handCount)
    {
        CreatePlayer(
            FighterAbilityType.IncreasedHandLimit);

        RegisterHand(handCount);
        DeclineExchange();

        var result = Cleanup(Array.Empty<int>());

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(7, result.HandLimit);
        Assert.AreEqual(handCount, player.HandCount);
    }

    [TestCase(8)]
    [TestCase(9)]
    [TestCase(12)]
    public void Abraxas_CleansDownToSeven(
        int handCount)
    {
        CreatePlayer(
            FighterAbilityType.IncreasedHandLimit);

        var ids = RegisterHand(handCount);

        DeclineExchange();

        var result =
            Cleanup(ids.GetRange(0, handCount - 7));

        Assert.IsTrue(result.IsComplete);
        Assert.AreEqual(7, player.HandCount);
    }

    [TestCase(-5, 0)]
    [TestCase(-2, 3)]
    [TestCase(2, 7)]
    public void Cleanup_RespectsEffectiveHandLimit(
        int modifier,
        int expectedLimit)
    {
        CreatePlayer();

        player.Cards.Hand.CapacityModifiers
            .SetModifier("test", modifier);

        var ids = RegisterHand(8);

        DeclineExchange();

        var result =
            Cleanup(
                ids.GetRange(0, 8 - expectedLimit));

        Assert.IsTrue(result.IsComplete);

        Assert.AreEqual(
            expectedLimit,
            player.HandCount);
    }

    #endregion

    #region Result Tests

    [Test]
    public void Result_ReportsCorrectOwnerAndTurn()
    {
        CreatePlayer();

        DeclineExchange(4);

        var result =
            Cleanup(Array.Empty<int>(), 4);

        Assert.AreEqual(0, result.OwnerId);
        Assert.AreEqual(4, result.TurnNumber);
    }

    [Test]
    public void Result_ReportsHandCounts()
    {
        CreatePlayer();

        var ids = RegisterHand(8);

        DeclineExchange();

        var result =
            Cleanup(ids.GetRange(0, 3));

        Assert.AreEqual(8, result.HandCountBefore);
        Assert.AreEqual(5, result.HandCountAfter);
        Assert.AreEqual(5, result.HandLimit);
        Assert.AreEqual(3, result.RequiredDiscardCount);
        Assert.AreEqual(0, result.RemainingExcessCount);
    }

    [Test]
    public void Result_ReportsDiscardedCardInstances()
    {
        CreatePlayer();

        var ids = RegisterHand(7);

        DeclineExchange();

        var result =
            Cleanup(ids.GetRange(0, 2));

        CollectionAssert.AreEqual(
            new[]
            {
                zones.GetCard(ids[0]),
                zones.GetCard(ids[1])
            },
            result.DiscardedCards);
    }

    [Test]
    public void Cleanup_PreservesRegisteredCardCount()
    {
        CreatePlayer();

        var ids = RegisterHand(8);

        DeclineExchange();

        Cleanup(ids.GetRange(0, 3));

        Assert.AreEqual(8, zones.RegisteredCardCount);
    }

    [Test]
    public void Cleanup_ConsumesNoResources()
    {
        CreatePlayer();

        var ids = RegisterHand(8);

        RegisterCard(CardZone.Energy);

        DeclineExchange();

        Cleanup(ids.GetRange(0, 3));

        Assert.AreEqual(
            55,
            player.Durability.CurrentDurability);

        Assert.AreEqual(
            1,
            player.GetZoneCount(CardZone.Energy));
    }

    #endregion

    #region Selection Validation

    [Test]
    public void NullSelection_IsRejected()
    {
        CreatePlayer();

        RegisterHand(7);
        DeclineExchange();

        Assert.AreEqual(
            PlayerCardOperationOutcome.InvalidCardSelection,
            Cleanup(null).Outcome);
    }

    [Test]
    public void InsufficientSelection_IsRejected()
    {
        CreatePlayer();

        var ids = RegisterHand(8);

        DeclineExchange();

        var result =
            Cleanup(ids.GetRange(0, 2));

        Assert.AreEqual(
            PlayerCardOperationOutcome.InvalidCardSelection,
            result.Outcome);

        Assert.AreEqual(8, player.HandCount);
    }

    [Test]
    public void ExcessiveSelection_IsRejected()
    {
        CreatePlayer();

        var ids = RegisterHand(7);

        DeclineExchange();

        var result =
            Cleanup(ids.GetRange(0, 3));

        Assert.IsFalse(result.Success);
        Assert.AreEqual(7, player.HandCount);
    }

    [Test]
    public void DuplicateSelection_IsRejected()
    {
        CreatePlayer();

        var ids = RegisterHand(7);

        DeclineExchange();

        var result =
            Cleanup(new[] { ids[0], ids[0] });

        Assert.IsFalse(result.Success);
        Assert.AreEqual(7, player.HandCount);
    }

    [Test]
    public void UnknownCard_IsRejected()
    {
        CreatePlayer();

        RegisterHand(6);
        DeclineExchange();

        Assert.IsFalse(
            Cleanup(new[] { 999 }).Success);
    }

    [Test]
    public void OpponentCard_IsRejected()
    {
        CreatePlayer();

        RegisterHand(6);

        var opponentCard =
            RegisterCard(CardZone.Hand, 1);

        DeclineExchange();

        var result =
            Cleanup(
                new[] { opponentCard.InstanceId });

        Assert.IsFalse(result.Success);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(opponentCard.InstanceId));
    }

    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.DiscardPile)]
    [TestCase(CardZone.Energy)]
    [TestCase(CardZone.Resolving)]
    [TestCase(CardZone.CommittedAttack)]
    public void CardOutsideHand_IsRejected(
        CardZone zone)
    {
        CreatePlayer();

        RegisterHand(6);

        var invalid = RegisterCard(zone);

        DeclineExchange();

        var result =
            Cleanup(new[] { invalid.InstanceId });

        Assert.IsFalse(result.Success);
        Assert.AreEqual(6, player.HandCount);
    }

    [Test]
    public void InvalidSelection_AllowsRetry()
    {
        CreatePlayer();

        var ids = RegisterHand(7);

        DeclineExchange();

        Assert.IsFalse(
            Cleanup(Array.Empty<int>()).Success);

        Assert.IsTrue(
            Cleanup(ids.GetRange(0, 2)).Success);
    }

    #endregion

    #region Eligibility Tests

    [Test]
    public void Eligibility_BlockedBeforeExchange()
    {
        CreatePlayer();

        RegisterHand(8);

        Assert.IsFalse(
            player.CardOperations
                .CanResolveMandatoryCleanup(1));
    }

    [Test]
    public void Eligibility_AllowsValidSelection()
    {
        CreatePlayer();

        var ids = RegisterHand(8);

        DeclineExchange();

        Assert.IsTrue(
            player.CardOperations
                .CanResolveMandatoryCleanup(
                    1,
                    ids.GetRange(0, 3)));
    }

    [Test]
    public void Eligibility_RejectsInvalidSelection()
    {
        CreatePlayer();

        RegisterHand(8);
        DeclineExchange();

        Assert.IsFalse(
            player.CardOperations
                .CanResolveMandatoryCleanup(
                    1,
                    Array.Empty<int>()));
    }

    [Test]
    public void EligibleCards_ReturnOnlyOwnedHandCards()
    {
        CreatePlayer();

        var ids = RegisterHand(7);

        RegisterCard(CardZone.DrawPile);
        RegisterCard(CardZone.DiscardPile);
        RegisterCard(CardZone.Hand, 1);

        DeclineExchange();

        var eligible =
            player.CardOperations
                .GetEligibleMandatoryCleanupCards(1);

        Assert.AreEqual(7, eligible.Count);

        foreach (var card in eligible)
        {
            CollectionAssert.Contains(
                ids,
                card.InstanceId);
        }
    }

    [Test]
    public void NoExcess_ReturnsNoEligibleCards()
    {
        CreatePlayer();

        RegisterHand(5);
        DeclineExchange();

        Assert.AreEqual(
            0,
            player.CardOperations
                .GetEligibleMandatoryCleanupCards(1)
                .Count);
    }

    #endregion

    #region Completion And Turn Tracking

    [Test]
    public void ExchangeCompletion_AloneIsInsufficient()
    {
        CreatePlayer();

        DeclineExchange();

        Assert.IsTrue(
            player.CardOperations
                .IsCleanupExchangeResolved(1));

        Assert.IsFalse(
            player.CardOperations
                .IsCardCleanupComplete(1));
    }

    [Test]
    public void MandatoryCleanup_RecordsTurn()
    {
        CreatePlayer();

        DeclineExchange(5);

        Cleanup(Array.Empty<int>(), 5);

        Assert.AreEqual(
            5,
            player.CardOperations
                .LastResolvedMandatoryCleanupTurn);
    }

    [Test]
    public void BothOperationsResolved_CleanupIsComplete()
    {
        CreatePlayer();

        var ids = RegisterHand(8);

        DeclineExchange();

        Cleanup(ids.GetRange(0, 3));

        Assert.IsTrue(
            player.CardOperations
                .IsCardCleanupComplete(1));
    }

    [Test]
    public void DuplicateCleanup_IsRejected()
    {
        CreatePlayer();

        DeclineExchange();

        Cleanup(Array.Empty<int>());

        var result = Cleanup(Array.Empty<int>());

        Assert.AreEqual(
            PlayerCardOperationOutcome.AlreadyResolved,
            result.Outcome);
    }

    [Test]
    public void EarlierTurnCleanup_IsRejected()
    {
        CreatePlayer();

        DeclineExchange(5);

        Cleanup(Array.Empty<int>(), 5);

        var result =
            Cleanup(Array.Empty<int>(), 4);

        Assert.AreEqual(
            PlayerCardOperationOutcome.AlreadyResolved,
            result.Outcome);
    }

    [Test]
    public void NewTurn_RequiresNewCleanup()
    {
        CreatePlayer();

        DeclineExchange(1);

        Cleanup(Array.Empty<int>(), 1);

        Assert.IsFalse(
            player.CardOperations
                .IsCardCleanupComplete(2));

        DeclineExchange(2);

        Assert.IsTrue(
            Cleanup(Array.Empty<int>(), 2).Success);

        Assert.IsTrue(
            player.CardOperations
                .IsCardCleanupComplete(2));
    }

    [Test]
    public void NewHandOverage_InvalidatesCompletion()
    {
        CreatePlayer();

        RegisterHand(5);
        DeclineExchange();

        Cleanup(Array.Empty<int>());

        Assert.IsTrue(
            player.CardOperations
                .IsCardCleanupComplete(1));

        RegisterCard(CardZone.Hand);

        Assert.IsFalse(
            player.CardOperations
                .IsCardCleanupComplete(1));
    }

    #endregion

    #region Lifecycle Validation

    [Test]
    public void NegativeTurnNumber_Throws()
    {
        CreatePlayer();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Cleanup(Array.Empty<int>(), -1));
    }

    [Test]
    public void UninitializedPlayer_IsRejected()
    {
        CreatePlayer(initialized: false);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerNotInitialized,
            Cleanup(Array.Empty<int>()).Outcome);
    }

    [Test]
    public void DisposedPlayer_IsRejected()
    {
        CreatePlayer();

        DeclineExchange();

        player.Dispose();

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerDisposed,
            Cleanup(Array.Empty<int>()).Outcome);
    }

    [Test]
    public void DefeatedPlayer_IsRejected()
    {
        CreatePlayer();

        DeclineExchange();

        player.ResourceResolver.TryApplyDamage(55);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerDefeated,
            Cleanup(Array.Empty<int>()).Outcome);
    }

    [Test]
    public void DisposedPlayer_CannotReportCleanupComplete()
    {
        CreatePlayer();

        DeclineExchange();

        Cleanup(Array.Empty<int>());

        player.Dispose();

        Assert.IsFalse(
            player.CardOperations
                .IsCardCleanupComplete(1));
    }

    #endregion

    #region Transaction Tests

    [Test]
    public void MultipleDiscards_UseOneTransaction()
    {
        CreatePlayer();

        var ids = RegisterHand(8);

        DeclineExchange();

        int transactions = 0;
        int changedCards = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactions++;
            changedCards += changes.Count;
        };

        Cleanup(ids.GetRange(0, 3));

        Assert.AreEqual(1, transactions);
        Assert.AreEqual(3, changedCards);
    }

    [Test]
    public void NoDiscardRequired_PublishesNoTransaction()
    {
        CreatePlayer();

        DeclineExchange();

        int transactions = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactions++;
        };

        Cleanup(Array.Empty<int>());

        Assert.AreEqual(0, transactions);
    }

    [Test]
    public void ReentrantCleanup_IsRejected()
    {
        CreatePlayer();

        var ids = RegisterHand(7);

        DeclineExchange();

        PlayerCleanupResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                Cleanup(Array.Empty<int>());
        };

        var result =
            Cleanup(ids.GetRange(0, 2));

        Assert.IsTrue(result.Success);
        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome.OperationInProgress,
            nested.Outcome);
    }

    [Test]
    public void RejectedTransaction_AllowsRetry()
    {
        CreatePlayer();

        var ids = RegisterHand(7);

        DeclineExchange();

        PlayerCleanupResult nested = null;

        Action<IReadOnlyList<CardZoneChange>> callback =
            changes =>
            {
                nested =
                    Cleanup(ids.GetRange(0, 2));
            };

        zones.OnTransactionCommitted += callback;

        RegisterCard(CardZone.Hand, 1);

        zones.OnTransactionCommitted -= callback;

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome.TransactionRejected,
            nested.Outcome);

        Assert.AreEqual(7, player.HandCount);

        Assert.AreEqual(
            -1,
            player.CardOperations
                .LastResolvedMandatoryCleanupTurn);

        Assert.IsTrue(
            Cleanup(ids.GetRange(0, 2)).Success);
    }

    [Test]
    public void Cleanup_BlocksReentrantTurnDraw()
    {
        CreatePlayer();

        var ids = RegisterHand(7);

        RegisterCard(CardZone.DrawPile);
        RegisterCard(CardZone.DrawPile);

        DeclineExchange();

        TurnDrawResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                player.CardOperations.ResolveTurnDraw(1);
        };

        Cleanup(ids.GetRange(0, 2));

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome.OperationInProgress,
            nested.Outcome);

        Assert.AreEqual(2, player.DeckCount);
    }

    #endregion
}