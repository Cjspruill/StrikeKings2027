using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class PlayerCyrusRetrievalTests
{
    private CardZoneManager zones;

    private FighterData fighterDefinition;
    private EnergyCardData energyDefinition;
    private AttackCardData attackDefinition;
    private SpecialCardData specialDefinition;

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
    }

    private void CreatePlayer(
        FighterAbilityType ability =
            FighterAbilityType.RetrieveDiscardedEnergy,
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

    #region Retrieval Policy Tests

    [Test]
    public void DefaultRetrieval_RespectsHandLimit()
    {
        CreatePlayer();

        RegisterCards(5, CardZone.Hand);

        var card =
            RegisterCard(CardZone.DiscardPile);

        Assert.IsFalse(
            player.Cards.DiscardRetrieval
                .CanRetrieveCard(card.InstanceId));
    }

    [Test]
    public void UnrestrictedRetrieval_IgnoresHandLimit()
    {
        CreatePlayer();

        RegisterCards(5, CardZone.Hand);

        var card =
            RegisterCard(CardZone.DiscardPile);

        Assert.IsTrue(
            player.Cards.DiscardRetrieval
                .CanRetrieveCard(
                    card.InstanceId,
                    DrawPolicy.Unrestricted));
    }

    [Test]
    public void UnrestrictedRetrieval_MovesCardIntoHand()
    {
        CreatePlayer();

        RegisterCards(5, CardZone.Hand);

        var card =
            RegisterCard(CardZone.DiscardPile);

        bool retrieved =
            player.Cards.DiscardRetrieval
                .TryRetrieveCard(
                    card.InstanceId,
                    DrawPolicy.Unrestricted,
                    out CardInstance result);

        Assert.IsTrue(retrieved);
        Assert.AreSame(card, result);
        Assert.AreEqual(6, player.HandCount);
    }

    [Test]
    public void UnrestrictedRetrieval_RejectsOpponentCard()
    {
        CreatePlayer();

        var card =
            RegisterCard(
                CardZone.DiscardPile,
                energyDefinition,
                1);

        Assert.IsFalse(
            player.Cards.DiscardRetrieval
                .CanRetrieveCard(
                    card.InstanceId,
                    DrawPolicy.Unrestricted));
    }

    [Test]
    public void InvalidRetrievalPolicy_Throws()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            player.Cards.DiscardRetrieval
                .CanRetrieveCard(
                    card.InstanceId,
                    (DrawPolicy)999));
    }

    #endregion

    #region Eligibility Tests

    [Test]
    public void Cyrus_WithDiscardedEnergy_IsEligible()
    {
        CreatePlayer();

        RegisterCard(CardZone.DiscardPile);

        Assert.IsTrue(
            player.CardOperations
                .CanResolveCyrusRetrieval());
    }

    [Test]
    public void Cyrus_WithoutDiscardedEnergy_IsIneligible()
    {
        CreatePlayer();

        Assert.IsFalse(
            player.CardOperations
                .CanResolveCyrusRetrieval());
    }

    [Test]
    public void Eligibility_ReturnsOnlyOwnedEnergy()
    {
        CreatePlayer();

        var first =
            RegisterCard(CardZone.DiscardPile);

        var second =
            RegisterCard(CardZone.DiscardPile);

        RegisterCard(
            CardZone.DiscardPile,
            attackDefinition);

        RegisterCard(
            CardZone.DiscardPile,
            specialDefinition);

        RegisterCard(
            CardZone.DiscardPile,
            energyDefinition,
            1);

        RegisterCard(CardZone.Hand);
        RegisterCard(CardZone.DrawPile);

        var eligible =
            player.CardOperations
                .GetEligibleCyrusRetrievalCards();

        CollectionAssert.AreEquivalent(
            new[] { first, second },
            eligible);
    }

    [Test]
    public void Eligibility_ReturnsReadOnlyCollection()
    {
        CreatePlayer();

        RegisterCard(CardZone.DiscardPile);

        var eligible =
            player.CardOperations
                .GetEligibleCyrusRetrievalCards();

        var collection =
            (IList<CardInstance>)eligible;

        Assert.Throws<NotSupportedException>(() =>
            collection.Clear());
    }

    [Test]
    public void Eligibility_DoesNotConsumeAbility()
    {
        CreatePlayer();

        RegisterCard(CardZone.DiscardPile);

        player.CardOperations
            .GetEligibleCyrusRetrievalCards();

        Assert.AreEqual(
            0,
            player.Fighter.TurnAbilityUses);
    }

    [Test]
    public void Eligibility_DoesNotMoveCards()
    {
        CreatePlayer();

        RegisterCard(CardZone.DiscardPile);

        player.CardOperations
            .GetEligibleCyrusRetrievalCards();

        Assert.AreEqual(1, player.DiscardCount);
        Assert.AreEqual(0, player.HandCount);
    }

    [Test]
    public void NonCyrusFighter_IsIneligible()
    {
        CreatePlayer(FighterAbilityType.None);

        RegisterCard(CardZone.DiscardPile);

        Assert.IsFalse(
            player.CardOperations
                .CanResolveCyrusRetrieval());
    }

    [Test]
    public void SpecificEligibleCard_CanBeRetrieved()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        Assert.IsTrue(
            player.CardOperations
                .CanResolveCyrusRetrieval(
                    card.InstanceId));
    }

    [Test]
    public void UnknownCard_IsIneligible()
    {
        CreatePlayer();

        Assert.IsFalse(
            player.CardOperations
                .CanResolveCyrusRetrieval(999));
    }

    #endregion

    #region Successful Retrieval Tests

    [Test]
    public void Retrieval_ValidEnergy_Succeeds()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.IsTrue(result.Success);
        Assert.AreSame(card, result.RetrievedCard);
        Assert.AreEqual(1, result.RetrievedCount);
    }

    [Test]
    public void Retrieval_MovesCardFromDiscardToHand()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        player.CardOperations
            .ResolveCyrusRetrieval(
                card.InstanceId);

        Assert.AreEqual(0, player.DiscardCount);
        Assert.AreEqual(1, player.HandCount);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(card.InstanceId));
    }

    [Test]
    public void Retrieval_ConsumesOneAbilityUse()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.IsTrue(result.AbilityConsumed);

        Assert.AreEqual(
            1,
            player.Fighter.TurnAbilityUses);
    }

    [TestCase(0)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(8)]
    public void Retrieval_IgnoresCleanupHandLimit(
        int handCount)
    {
        CreatePlayer();

        RegisterCards(handCount, CardZone.Hand);

        var card =
            RegisterCard(CardZone.DiscardPile);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            handCount + 1,
            player.HandCount);
    }

    [Test]
    public void Retrieval_IgnoresTemporaryHandReduction()
    {
        CreatePlayer();

        player.Cards.Hand.CapacityModifiers
            .SetModifier("test", -5);

        var card =
            RegisterCard(CardZone.DiscardPile);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(0, player.HandLimit);
        Assert.AreEqual(1, player.HandCount);
    }

    [Test]
    public void Retrieval_DoesNotRequireAvailableEnergy()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            0,
            player.GetZoneCount(CardZone.Energy));
    }

    [Test]
    public void Retrieval_AllowedAtMaximumEnergyCapacity()
    {
        CreatePlayer();

        RegisterCards(
            CardZoneManager.EnergyZoneCapacity,
            CardZone.Energy);

        var card =
            RegisterCard(CardZone.DiscardPile);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            CardZoneManager.EnergyZoneCapacity,
            player.GetZoneCount(CardZone.Energy));
    }

    [Test]
    public void Retrieval_DoesNotChangeDurability()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        player.CardOperations
            .ResolveCyrusRetrieval(
                card.InstanceId);

        Assert.AreEqual(
            55,
            player.Durability.CurrentDurability);
    }

    [Test]
    public void Retrieval_PreservesTotalCardCount()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        player.CardOperations
            .ResolveCyrusRetrieval(
                card.InstanceId);

        Assert.AreEqual(
            1,
            zones.RegisteredCardCount);
    }

    [Test]
    public void Retrieval_AllowsSameTurnDiscardedEnergy()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.Energy);

        Assert.IsTrue(
            zones.TryTransferCard(
                card.InstanceId,
                CardZone.Energy,
                CardZone.DiscardPile));

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(card.InstanceId));
    }

    #endregion

    #region Invalid Selection Tests

    [Test]
    public void CancelledSelection_DoesNotConsumeAbility()
    {
        CreatePlayer();

        RegisterCard(CardZone.DiscardPile);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(null);

        Assert.AreEqual(
            PlayerCardOperationOutcome.Cancelled,
            result.Outcome);

        Assert.IsFalse(result.AbilityConsumed);

        Assert.AreEqual(
            0,
            player.Fighter.TurnAbilityUses);
    }

    [Test]
    public void UnknownCard_IsRejected()
    {
        CreatePlayer();

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(999);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .InvalidCardSelection,
            result.Outcome);

        Assert.IsFalse(result.AbilityConsumed);
    }

    [Test]
    public void DiscardedAttack_IsRejected()
    {
        CreatePlayer();

        var card =
            RegisterCard(
                CardZone.DiscardPile,
                attackDefinition);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .InvalidCardSelection,
            result.Outcome);

        Assert.AreEqual(1, player.DiscardCount);
    }

    [Test]
    public void DiscardedSpecial_IsRejected()
    {
        CreatePlayer();

        var card =
            RegisterCard(
                CardZone.DiscardPile,
                specialDefinition);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.IsFalse(result.Success);
        Assert.IsFalse(result.AbilityConsumed);
    }

    [Test]
    public void OpponentDiscardedEnergy_IsRejected()
    {
        CreatePlayer();

        var card =
            RegisterCard(
                CardZone.DiscardPile,
                energyDefinition,
                1);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .InvalidCardSelection,
            result.Outcome);

        Assert.AreEqual(
            CardZone.DiscardPile,
            zones.GetZone(card.InstanceId));
    }

    [TestCase(CardZone.Hand)]
    [TestCase(CardZone.DrawPile)]
    [TestCase(CardZone.Energy)]
    [TestCase(CardZone.Resolving)]
    [TestCase(CardZone.CommittedAttack)]
    public void EnergyOutsideDiscard_IsRejected(
        CardZone zone)
    {
        CreatePlayer();

        var card = RegisterCard(zone);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.IsFalse(result.Success);
        Assert.IsFalse(result.AbilityConsumed);

        Assert.AreEqual(
            zone,
            zones.GetZone(card.InstanceId));
    }

    [Test]
    public void InvalidSelection_AllowsValidRetry()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        Assert.IsFalse(
            player.CardOperations
                .ResolveCyrusRetrieval(999)
                .Success);

        Assert.IsTrue(
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId)
                .Success);
    }

    #endregion

    #region Ability Usage Tests

    [Test]
    public void NonCyrusFighter_CannotRetrieveEnergy()
    {
        CreatePlayer(FighterAbilityType.None);

        var card =
            RegisterCard(CardZone.DiscardPile);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .AbilityUnavailable,
            result.Outcome);
    }

    [Test]
    public void SecondRetrieval_SameTurn_IsRejected()
    {
        CreatePlayer();

        var first =
            RegisterCard(CardZone.DiscardPile);

        var second =
            RegisterCard(CardZone.DiscardPile);

        player.CardOperations
            .ResolveCyrusRetrieval(
                first.InstanceId);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    second.InstanceId);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .AbilityUnavailable,
            result.Outcome);

        Assert.AreEqual(1, player.HandCount);
        Assert.AreEqual(1, player.DiscardCount);
    }

    [Test]
    public void UsedAbility_HasNoEligibleSelections()
    {
        CreatePlayer();

        var first =
            RegisterCard(CardZone.DiscardPile);

        RegisterCard(CardZone.DiscardPile);

        player.CardOperations
            .ResolveCyrusRetrieval(
                first.InstanceId);

        Assert.AreEqual(
            0,
            player.CardOperations
                .GetEligibleCyrusRetrievalCards()
                .Count);
    }

    [Test]
    public void NewOwnerTurn_RestoresAbility()
    {
        CreatePlayer();

        var first =
            RegisterCard(CardZone.DiscardPile);

        var second =
            RegisterCard(CardZone.DiscardPile);

        player.CardOperations
            .ResolveCyrusRetrieval(
                first.InstanceId);

        player.AbilityController
            .OnOwnerTurnStarted();

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    second.InstanceId);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(2, player.HandCount);
    }

    #endregion

    #region Lifecycle Tests

    [Test]
    public void UninitializedPlayer_IsRejected()
    {
        CreatePlayer(initialized: false);

        var card =
            RegisterCard(CardZone.DiscardPile);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .PlayerNotInitialized,
            result.Outcome);
    }

    [Test]
    public void DisposedPlayer_IsRejected()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        player.Dispose();

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerDisposed,
            result.Outcome);
    }

    [Test]
    public void DefeatedPlayer_IsRejected()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        player.ResourceResolver.TryApplyDamage(55);

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerDefeated,
            result.Outcome);
    }

    #endregion

    #region Transaction Tests

    [Test]
    public void Retrieval_PublishesOneTransaction()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        int transactions = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactions++;
        };

        player.CardOperations
            .ResolveCyrusRetrieval(
                card.InstanceId);

        Assert.AreEqual(1, transactions);
    }

    [Test]
    public void ReentrantRetrieval_IsRejected()
    {
        CreatePlayer();

        var first =
            RegisterCard(CardZone.DiscardPile);

        var second =
            RegisterCard(CardZone.DiscardPile);

        DiscardRetrievalResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                player.CardOperations
                    .ResolveCyrusRetrieval(
                        second.InstanceId);
        };

        var result =
            player.CardOperations
                .ResolveCyrusRetrieval(
                    first.InstanceId);

        Assert.IsTrue(result.Success);
        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .OperationInProgress,
            nested.Outcome);

        Assert.AreEqual(1, player.HandCount);
    }

    [Test]
    public void RejectedTransaction_DoesNotConsumeAbility()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        DiscardRetrievalResult nested = null;

        Action<IReadOnlyList<CardZoneChange>> callback =
            changes =>
            {
                nested =
                    player.CardOperations
                        .ResolveCyrusRetrieval(
                            card.InstanceId);
            };

        zones.OnTransactionCommitted += callback;

        RegisterCard(CardZone.Hand, energyDefinition, 1);

        zones.OnTransactionCommitted -= callback;

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .TransactionRejected,
            nested.Outcome);

        Assert.AreEqual(
            0,
            player.Fighter.TurnAbilityUses);

        Assert.IsTrue(
            player.CardOperations
                .ResolveCyrusRetrieval(
                    card.InstanceId)
                .Success);
    }

    [Test]
    public void Retrieval_BlocksReentrantTurnDraw()
    {
        CreatePlayer();

        var card =
            RegisterCard(CardZone.DiscardPile);

        RegisterCards(10, CardZone.DrawPile);

        TurnDrawResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                player.CardOperations
                    .ResolveTurnDraw(1);
        };

        player.CardOperations
            .ResolveCyrusRetrieval(
                card.InstanceId);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome
                .OperationInProgress,
            nested.Outcome);

        Assert.AreEqual(10, player.DeckCount);
        Assert.AreEqual(1, player.HandCount);
    }

    #endregion
}