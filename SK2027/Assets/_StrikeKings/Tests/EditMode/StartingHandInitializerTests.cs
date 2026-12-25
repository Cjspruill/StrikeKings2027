using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class StartingHandInitializerTests
{
    private CardZoneManager zones;

    private FighterData fighterDefinition;
    private EnergyCardData cardDefinition;

    private PlayerState player;
    private PlayerState opponent;

    private StartingHandInitializer initializer;

    private int nextId;

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        cardDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        initializer =
            new StartingHandInitializer();

        nextId = 1;

        ConfigureFighter(FighterAbilityType.None);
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

    private void ConfigureFighter(
        FighterAbilityType ability)
    {
        var serialized =
            new SerializedObject(fighterDefinition);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private void CreatePlayer(
        FighterAbilityType ability =
            FighterAbilityType.None)
    {
        ConfigureFighter(ability);

        player = new PlayerState(
            0,
            fighterDefinition,
            zones,
            new System.Random(42));
    }

    private void CreateOpponent()
    {
        opponent = new PlayerState(
            1,
            fighterDefinition,
            zones,
            new System.Random(84));
    }

    private CardInstance RegisterCard(
        int ownerId,
        CardZone zone)
    {
        var card = new CardInstance(
            nextId++,
            ownerId,
            cardDefinition);

        zones.RegisterCard(card, zone);

        return card;
    }

    private void PopulateDeck(
        PlayerState target,
        int count = 125)
    {
        var requests =
            new List<CardRegistrationRequest>();

        for (int i = 0; i < count; i++)
        {
            var card = new CardInstance(
                nextId++,
                target.PlayerId,
                cardDefinition);

            requests.Add(
                new CardRegistrationRequest(
                    card,
                    CardZone.DrawPile));
        }

        if (count > 0)
        {
            Assert.IsTrue(
                zones.TryRegisterCards(requests));
        }

        target.Cards.Deck.Shuffle();
    }

    private void InitializePlayer(
        FighterAbilityType ability =
            FighterAbilityType.None)
    {
        CreatePlayer(ability);
        PopulateDeck(player);
    }

    #region Validation Tests

    [Test]
    public void Initialize_NullPlayer_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            initializer.Initialize(null));
    }

    [Test]
    public void Initialize_DisposedPlayer_IsRejected()
    {
        InitializePlayer();

        player.Dispose();

        var result = initializer.Initialize(player);

        Assert.AreEqual(
            StartingHandInitializationOutcome.PlayerDisposed,
            result.Outcome);

        Assert.AreEqual(0, player.HandCount);
    }

    [Test]
    public void Initialize_DisposedCardManager_IsRejected()
    {
        InitializePlayer();

        player.Cards.Dispose();

        var result = initializer.Initialize(player);

        Assert.AreEqual(
            StartingHandInitializationOutcome.PlayerDisposed,
            result.Outcome);
    }

    [Test]
    public void Initialize_DisposedDeckManager_IsRejected()
    {
        InitializePlayer();

        player.Cards.Deck.Dispose();

        var result = initializer.Initialize(player);

        Assert.AreEqual(
            StartingHandInitializationOutcome.PlayerDisposed,
            result.Outcome);
    }

    [Test]
    public void Initialize_DefeatedPlayer_IsRejected()
    {
        InitializePlayer();

        player.ResourceResolver.TryApplyDamage(55);

        var result = initializer.Initialize(player);

        Assert.AreEqual(
            StartingHandInitializationOutcome.PlayerDefeated,
            result.Outcome);

        Assert.AreEqual(125, player.DeckCount);
    }

    [TestCase(0)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(124)]
    [TestCase(126)]
    public void Initialize_InvalidDeckSize_IsRejected(
        int count)
    {
        CreatePlayer();

        PopulateDeck(player, count);

        var result = initializer.Initialize(player);

        Assert.AreEqual(
            StartingHandInitializationOutcome
                .InvalidStartingState,
            result.Outcome);

        Assert.AreEqual(count, player.DeckCount);
        Assert.AreEqual(0, player.HandCount);
    }

    [TestCase(CardZone.Hand)]
    [TestCase(CardZone.Energy)]
    [TestCase(CardZone.CommittedAttack)]
    [TestCase(CardZone.Resolving)]
    [TestCase(CardZone.DiscardPile)]
    public void Initialize_OtherOccupiedZone_IsRejected(
        CardZone zone)
    {
        InitializePlayer();

        RegisterCard(player.PlayerId, zone);

        var result = initializer.Initialize(player);

        Assert.AreEqual(
            StartingHandInitializationOutcome
                .InvalidStartingState,
            result.Outcome);

        Assert.AreEqual(125, player.DeckCount);
    }

    #endregion

    #region Starting Hand Tests

    [Test]
    public void Initialize_ValidPlayer_Succeeds()
    {
        InitializePlayer();

        var result = initializer.Initialize(player);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            StartingHandInitializationOutcome.Initialized,
            result.Outcome);
    }

    [TestCase(FighterAbilityType.None)]
    [TestCase(FighterAbilityType.IncreasedHandLimit)]
    [TestCase(FighterAbilityType.IncreasedDamageAndCost)]
    [TestCase(FighterAbilityType.AdditionalSpecialAllowance)]
    [TestCase(FighterAbilityType.AdditionalTurnDraw)]
    [TestCase(FighterAbilityType.RetrieveDiscardedEnergy)]
    [TestCase(FighterAbilityType.AttackTierSubstitution)]
    [TestCase(FighterAbilityType.IncreasedKickAccuracy)]
    [TestCase(FighterAbilityType.PreserveEnergyOnMiss)]
    public void Initialize_AllFighters_DrawFiveCards(
        FighterAbilityType ability)
    {
        InitializePlayer(ability);

        var result = initializer.Initialize(player);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(5, result.DrawnCount);
        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(120, player.DeckCount);
    }

    [Test]
    public void Initialize_Abraxas_RetainsSevenCardLimit()
    {
        InitializePlayer(
            FighterAbilityType.IncreasedHandLimit);

        initializer.Initialize(player);

        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(7, player.HandLimit);
    }

    [Test]
    public void Initialize_Bones_DoesNotConsumeTurnAbility()
    {
        InitializePlayer(
            FighterAbilityType.AdditionalTurnDraw);

        initializer.Initialize(player);

        Assert.AreEqual(
            0,
            player.Fighter.TurnAbilityUses);

        Assert.IsTrue(
            player.AbilityResolver
                .CanResolveAdditionalTurnDraw());
    }

    [Test]
    public void Initialize_IgnoresCleanupCapacityModifiers()
    {
        InitializePlayer();

        player.Cards.Hand.CapacityModifiers
            .SetModifier("test", -3);

        var result = initializer.Initialize(player);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(2, player.HandLimit);
        Assert.AreEqual(5, player.HandCount);
    }

    [Test]
    public void Initialize_PreservesStartingDurability()
    {
        InitializePlayer();

        initializer.Initialize(player);

        Assert.AreEqual(
            55,
            player.Durability.CurrentDurability);
    }

    [Test]
    public void Initialize_EnergyRemainsZero()
    {
        InitializePlayer();

        initializer.Initialize(player);

        Assert.AreEqual(
            0,
            player.GetZoneCount(CardZone.Energy));
    }

    [Test]
    public void Initialize_DiscardRemainsEmpty()
    {
        InitializePlayer();

        initializer.Initialize(player);

        Assert.AreEqual(0, player.DiscardCount);
    }

    [Test]
    public void Initialize_PreservesRegisteredCardCount()
    {
        InitializePlayer();

        initializer.Initialize(player);

        Assert.AreEqual(
            125,
            zones.RegisteredCardCount);
    }

    [Test]
    public void Initialize_DrawsFromShuffledDeckOrder()
    {
        InitializePlayer();

        var expected =
            player.Cards.Deck.GetOrderedCards()
                .Take(5)
                .Select(card => card.InstanceId)
                .ToArray();

        var result = initializer.Initialize(player);

        var actual =
            result.DrawnCards
                .Select(card => card.InstanceId)
                .ToArray();

        CollectionAssert.AreEqual(expected, actual);
    }

    [Test]
    public void Initialize_DrawnCardsEnterHand()
    {
        InitializePlayer();

        var result = initializer.Initialize(player);

        foreach (CardInstance card in result.DrawnCards)
        {
            Assert.AreEqual(
                CardZone.Hand,
                zones.GetZone(card.InstanceId));
        }
    }

    [Test]
    public void Initialize_ResultReportsCorrectOwner()
    {
        InitializePlayer();

        var result = initializer.Initialize(player);

        Assert.AreEqual(
            player.PlayerId,
            result.OwnerId);
    }

    [Test]
    public void Initialize_ResultCardsAreReadOnly()
    {
        InitializePlayer();

        var result = initializer.Initialize(player);

        var cards =
            (IList<CardInstance>)result.DrawnCards;

        Assert.Throws<NotSupportedException>(() =>
            cards.Clear());
    }

    #endregion

    #region Initialization Marker Tests

    [Test]
    public void NewPlayer_StartingHandIsNotInitialized()
    {
        CreatePlayer();

        Assert.IsFalse(
            player.Cards.IsStartingHandInitialized);
    }

    [Test]
    public void SuccessfulInitialization_SetsMarker()
    {
        InitializePlayer();

        initializer.Initialize(player);

        Assert.IsTrue(
            player.Cards.IsStartingHandInitialized);
    }

    [Test]
    public void FailedInitialization_DoesNotSetMarker()
    {
        CreatePlayer();

        initializer.Initialize(player);

        Assert.IsFalse(
            player.Cards.IsStartingHandInitialized);
    }

    [Test]
    public void RepeatedInitialization_IsRejected()
    {
        InitializePlayer();

        initializer.Initialize(player);

        var result = initializer.Initialize(player);

        Assert.AreEqual(
            StartingHandInitializationOutcome
                .AlreadyInitialized,
            result.Outcome);

        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(120, player.DeckCount);
    }

    [Test]
    public void DifferentInitializer_CannotRepeatDraw()
    {
        InitializePlayer();

        initializer.Initialize(player);

        var other =
            new StartingHandInitializer();

        var result = other.Initialize(player);

        Assert.AreEqual(
            StartingHandInitializationOutcome
                .AlreadyInitialized,
            result.Outcome);
    }

    [Test]
    public void ReturnedStartingCards_CannotEnableRepeatDraw()
    {
        InitializePlayer();

        var first = initializer.Initialize(player);

        var requests =
            first.DrawnCards
                .Select(card =>
                    new CardTransferRequest(
                        card.InstanceId,
                        CardZone.Hand,
                        CardZone.DrawPile))
                .ToArray();

        Assert.IsTrue(
            zones.TryTransferCards(requests));

        Assert.AreEqual(125, player.DeckCount);
        Assert.AreEqual(0, player.HandCount);

        var second = initializer.Initialize(player);

        Assert.AreEqual(
            StartingHandInitializationOutcome
                .AlreadyInitialized,
            second.Outcome);
    }

    [Test]
    public void CorrectedStartingState_AllowsRetry()
    {
        CreatePlayer();

        Assert.IsFalse(
            initializer.Initialize(player).Success);

        PopulateDeck(player);

        Assert.IsTrue(
            initializer.Initialize(player).Success);
    }

    #endregion

    #region Transaction Tests

    [Test]
    public void Initialize_PublishesOneDrawTransaction()
    {
        InitializePlayer();

        int transactions = 0;
        int changesCount = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactions++;
            changesCount = changes.Count;
        };

        initializer.Initialize(player);

        Assert.AreEqual(1, transactions);
        Assert.AreEqual(5, changesCount);
    }

    [Test]
    public void Initialize_FirstNotificationSeesCompleteHand()
    {
        InitializePlayer();

        int observedHandCount = -1;

        zones.OnCardZoneChanged +=
            (card, previous, current) =>
            {
                if (observedHandCount == -1)
                {
                    observedHandCount =
                        player.HandCount;
                }
            };

        initializer.Initialize(player);

        Assert.AreEqual(5, observedHandCount);
    }

    [Test]
    public void Initialize_InvalidState_PublishesNoTransactions()
    {
        CreatePlayer();

        int transactions = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactions++;
        };

        initializer.Initialize(player);

        Assert.AreEqual(0, transactions);
    }

    [Test]
    public void Initialize_DuringNotification_IsRejected()
    {
        InitializePlayer();

        StartingHandInitializationResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested = initializer.Initialize(player);
        };

        RegisterCard(1, CardZone.Hand);

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            StartingHandInitializationOutcome
                .TransactionRejected,
            nested.Outcome);

        Assert.AreEqual(125, player.DeckCount);
        Assert.AreEqual(0, player.HandCount);

        Assert.IsFalse(
            player.Cards.IsStartingHandInitialized);
    }

    [Test]
    public void Initialize_ReentrantCall_IsRejected()
    {
        InitializePlayer();

        StartingHandInitializationResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested = initializer.Initialize(player);
        };

        var result = initializer.Initialize(player);

        Assert.IsTrue(result.Success);
        Assert.IsNotNull(nested);

        Assert.AreEqual(
            StartingHandInitializationOutcome
                .InitializationInProgress,
            nested.Outcome);

        Assert.AreEqual(5, player.HandCount);
    }

    #endregion

    #region Two Player Tests

    [Test]
    public void Initialize_FirstPlayer_DoesNotAffectOpponent()
    {
        InitializePlayer();

        CreateOpponent();
        PopulateDeck(opponent);

        initializer.Initialize(player);

        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(120, player.DeckCount);

        Assert.AreEqual(0, opponent.HandCount);
        Assert.AreEqual(125, opponent.DeckCount);

        Assert.IsFalse(
            opponent.Cards.IsStartingHandInitialized);
    }

    [Test]
    public void Initialize_BothPlayers_HaveFiveCards()
    {
        InitializePlayer();

        CreateOpponent();
        PopulateDeck(opponent);

        Assert.IsTrue(
            initializer.Initialize(player).Success);

        Assert.IsTrue(
            initializer.Initialize(opponent).Success);

        Assert.AreEqual(5, player.HandCount);
        Assert.AreEqual(5, opponent.HandCount);

        Assert.AreEqual(120, player.DeckCount);
        Assert.AreEqual(120, opponent.DeckCount);
    }

    [Test]
    public void Initialize_BothPlayers_Preserve250Cards()
    {
        InitializePlayer();

        CreateOpponent();
        PopulateDeck(opponent);

        initializer.Initialize(player);
        initializer.Initialize(opponent);

        Assert.AreEqual(
            250,
            zones.RegisteredCardCount);
    }

    [Test]
    public void Initialize_BothPlayers_HaveUniqueHandInstances()
    {
        InitializePlayer();

        CreateOpponent();
        PopulateDeck(opponent);

        var first = initializer.Initialize(player);
        var second = initializer.Initialize(opponent);

        var allCards =
            first.DrawnCards.Concat(second.DrawnCards);

        Assert.AreEqual(
            10,
            allCards
                .Select(card => card.InstanceId)
                .Distinct()
                .Count());
    }

    [Test]
    public void Initialize_BothPlayers_HaveIndependentMarkers()
    {
        InitializePlayer();

        CreateOpponent();
        PopulateDeck(opponent);

        initializer.Initialize(player);

        Assert.IsTrue(
            player.Cards.IsStartingHandInitialized);

        Assert.IsFalse(
            opponent.Cards.IsStartingHandInitialized);

        initializer.Initialize(opponent);

        Assert.IsTrue(
            opponent.Cards.IsStartingHandInitialized);
    }

    #endregion
}