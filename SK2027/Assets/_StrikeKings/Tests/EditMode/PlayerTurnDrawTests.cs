using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class PlayerTurnDrawTests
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

    private void CreatePlayer(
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
            zones,
            new System.Random(42));
    }

    private void InitializePlayer(
        FighterAbilityType ability =
            FighterAbilityType.None)
    {
        CreatePlayer(ability);

        player.Cards.MarkStartingHandInitialized();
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

    #region Construction Tests

    [Test]
    public void Constructor_NullPlayer_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerCardOperationResolver(null));
    }

    [Test]
    public void PlayerState_CreatesOperationResolver()
    {
        CreatePlayer();

        Assert.IsNotNull(player.CardOperations);
    }

    [Test]
    public void OperationResolver_SharesPlayerIdentity()
    {
        CreatePlayer();

        Assert.AreEqual(
            player.PlayerId,
            player.CardOperations.OwnerId);
    }

    [Test]
    public void NewResolver_HasNoResolvedTurn()
    {
        CreatePlayer();

        Assert.AreEqual(
            -1,
            player.CardOperations.LastResolvedTurnNumber);
    }

    #endregion

    #region Lifecycle Tests

    [Test]
    public void Resolve_NegativeTurnNumber_Throws()
    {
        InitializePlayer();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            player.CardOperations.ResolveTurnDraw(-1));
    }

    [Test]
    public void Resolve_UninitializedPlayer_IsRejected()
    {
        CreatePlayer();

        RegisterCards(10, CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerNotInitialized,
            result.Outcome);

        Assert.AreEqual(10, player.DeckCount);
    }

    [Test]
    public void Resolve_DisposedPlayer_IsRejected()
    {
        InitializePlayer();

        player.Dispose();

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerDisposed,
            result.Outcome);
    }

    [Test]
    public void Resolve_DisposedCardManager_IsRejected()
    {
        InitializePlayer();

        player.Cards.Dispose();

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerDisposed,
            result.Outcome);
    }

    [Test]
    public void Resolve_DisposedDeckManager_IsRejected()
    {
        InitializePlayer();

        player.Cards.Deck.Dispose();

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(
            PlayerCardOperationOutcome.PlayerDisposed,
            result.Outcome);
    }

    [Test]
    public void Resolve_DefeatedPlayer_IsRejected()
    {
        InitializePlayer();

        player.ResourceResolver.TryApplyDamage(55);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.IsDefeated);
        Assert.AreEqual(0, result.DrawnCount);
    }

    #endregion

    #region Standard Draw Tests

    [Test]
    public void StandardFighter_DrawsTwoCards()
    {
        InitializePlayer();

        RegisterCards(10, CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(2, result.RequestedCount);
        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(2, player.HandCount);
        Assert.AreEqual(8, player.DeckCount);
    }

    [Test]
    public void FirstTurn_IncludesNormalDraw()
    {
        InitializePlayer();

        RegisterCards(5, CardZone.Hand);
        RegisterCards(120, CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(7, player.HandCount);
        Assert.AreEqual(118, player.DeckCount);
    }

    [TestCase(0)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(7)]
    [TestCase(10)]
    public void NormalDraw_IgnoresCleanupLimit(
        int startingHand)
    {
        InitializePlayer();

        RegisterCards(startingHand, CardZone.Hand);
        RegisterCards(10, CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.Success);

        Assert.AreEqual(
            startingHand + 2,
            player.HandCount);
    }

    [Test]
    public void NormalDraw_IgnoresTemporaryCapacityReduction()
    {
        InitializePlayer();

        player.Cards.Hand.CapacityModifiers
            .SetModifier("test", -5);

        RegisterCards(10, CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(0, player.HandLimit);
        Assert.AreEqual(2, player.HandCount);
    }

    [Test]
    public void Abraxas_DrawsTwoCards()
    {
        InitializePlayer(
            FighterAbilityType.IncreasedHandLimit);

        RegisterCards(10, CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.AreEqual(7, player.HandLimit);
    }

    #endregion

    #region Bones Ability Tests

    [Test]
    public void Bones_DrawsThreeCards()
    {
        InitializePlayer(
            FighterAbilityType.AdditionalTurnDraw);

        RegisterCards(10, CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(3, result.RequestedCount);
        Assert.AreEqual(3, result.DrawnCount);
        Assert.AreEqual(3, player.HandCount);
    }

    [Test]
    public void Bones_RecordsSuccessfulAdditionalDraw()
    {
        InitializePlayer(
            FighterAbilityType.AdditionalTurnDraw);

        RegisterCards(10, CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.AdditionalDrawRequested);
        Assert.IsTrue(result.AdditionalDrawResolved);

        Assert.AreEqual(
            1,
            player.Fighter.TurnAbilityUses);
    }

    [Test]
    public void Bones_CannotDrawThirdCard_DoesNotConsumeAbility()
    {
        InitializePlayer(
            FighterAbilityType.AdditionalTurnDraw);

        RegisterCards(2, CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(3, result.RequestedCount);
        Assert.AreEqual(2, result.DrawnCount);

        Assert.IsTrue(result.AdditionalDrawRequested);
        Assert.IsFalse(result.AdditionalDrawResolved);

        Assert.AreEqual(
            0,
            player.Fighter.TurnAbilityUses);
    }

    [Test]
    public void Bones_AbilityAlreadyUsed_DrawsTwoCards()
    {
        InitializePlayer(
            FighterAbilityType.AdditionalTurnDraw);

        player.AbilityResolver
            .TryResolveAdditionalTurnDraw(() => true);

        RegisterCards(10, CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(2, result.DrawnCount);
        Assert.IsFalse(result.AdditionalDrawRequested);
    }

    [Test]
    public void Bones_NewTurnReset_AllowsAdditionalDraw()
    {
        InitializePlayer(
            FighterAbilityType.AdditionalTurnDraw);

        RegisterCards(10, CardZone.DrawPile);

        var first =
            player.CardOperations.ResolveTurnDraw(1);

        player.AbilityController.OnOwnerTurnStarted();

        var second =
            player.CardOperations.ResolveTurnDraw(2);

        Assert.AreEqual(3, first.DrawnCount);
        Assert.AreEqual(3, second.DrawnCount);
        Assert.AreEqual(6, player.HandCount);
    }

    [Test]
    public void Bones_DrawUsesSingleCardTransfer()
    {
        InitializePlayer(
            FighterAbilityType.AdditionalTurnDraw);

        RegisterCards(10, CardZone.DrawPile);

        int transactionCount = 0;

        zones.OnTransactionCommitted += changes =>
        {
            transactionCount++;
        };

        player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(1, transactionCount);
    }

    #endregion

    #region Duplicate Turn Protection

    [Test]
    public void SameTurn_CannotDrawTwice()
    {
        InitializePlayer();

        RegisterCards(10, CardZone.DrawPile);

        var first =
            player.CardOperations.ResolveTurnDraw(1);

        var second =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(first.Success);

        Assert.AreEqual(
            PlayerCardOperationOutcome.AlreadyResolved,
            second.Outcome);

        Assert.AreEqual(2, player.HandCount);
    }

    [Test]
    public void EarlierTurn_CannotBeResolved()
    {
        InitializePlayer();

        RegisterCards(10, CardZone.DrawPile);

        player.CardOperations.ResolveTurnDraw(5);

        var result =
            player.CardOperations.ResolveTurnDraw(4);

        Assert.AreEqual(
            PlayerCardOperationOutcome.AlreadyResolved,
            result.Outcome);
    }

    [Test]
    public void LaterTurn_CanResolve()
    {
        InitializePlayer();

        RegisterCards(10, CardZone.DrawPile);

        player.CardOperations.ResolveTurnDraw(1);

        var result =
            player.CardOperations.ResolveTurnDraw(2);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(4, player.HandCount);
    }

    [Test]
    public void SuccessfulDraw_RecordsTurnNumber()
    {
        InitializePlayer();

        RegisterCards(10, CardZone.DrawPile);

        player.CardOperations.ResolveTurnDraw(5);

        Assert.AreEqual(
            5,
            player.CardOperations.LastResolvedTurnNumber);
    }

    [Test]
    public void UnavailableCards_StillConsumeTurnDraw()
    {
        InitializePlayer();

        var first =
            player.CardOperations.ResolveTurnDraw(1);

        RegisterCards(10, CardZone.DrawPile);

        var second =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(
            PlayerCardOperationOutcome.CardsUnavailable,
            first.Outcome);

        Assert.AreEqual(
            PlayerCardOperationOutcome.AlreadyResolved,
            second.Outcome);

        Assert.AreEqual(0, player.HandCount);
    }

    #endregion

    #region Deck Refresh Tests

    [Test]
    public void EmptyDeck_RefreshesUsingEnergy()
    {
        InitializePlayer();

        RegisterCards(5, CardZone.DiscardPile);
        RegisterCard(CardZone.Energy);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(1, result.EnergySpent);
        Assert.AreEqual(0, result.DurabilityLost);
        Assert.AreEqual(2, result.DrawnCount);
    }

    [Test]
    public void EmptyDeck_RefreshesUsingDurability()
    {
        InitializePlayer();

        RegisterCards(5, CardZone.DiscardPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(5, result.DurabilityLost);

        Assert.AreEqual(
            50,
            player.Durability.CurrentDurability);
    }

    [Test]
    public void LethalRefresh_EndsTurnDraw()
    {
        InitializePlayer();

        player.ResourceResolver.TryApplyDamage(50);

        RegisterCards(5, CardZone.DiscardPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.IsDefeated);
        Assert.IsTrue(player.IsDefeated);
        Assert.AreEqual(0, result.DrawnCount);
    }

    [Test]
    public void PartialDraw_PreservesCommittedCards()
    {
        InitializePlayer();

        RegisterCard(CardZone.DrawPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(
            PlayerCardOperationOutcome.CardsUnavailable,
            result.Outcome);

        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(1, player.HandCount);
    }

    [Test]
    public void Bones_ImpossibleDraw_DoesNotRepeatRefresh()
    {
        InitializePlayer(
            FighterAbilityType.AdditionalTurnDraw);

        RegisterCard(CardZone.DiscardPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(3, result.RequestedCount);
        Assert.AreEqual(1, result.DrawnCount);
        Assert.AreEqual(5, result.DurabilityLost);

        Assert.AreEqual(
            1,
            result.DrawResult.RefreshCount);

        Assert.AreEqual(
            50,
            player.Durability.CurrentDurability);

        Assert.IsFalse(result.AdditionalDrawResolved);
    }

    [Test]
    public void Bones_LethalRefresh_DoesNotConsumeAbility()
    {
        InitializePlayer(
            FighterAbilityType.AdditionalTurnDraw);

        player.ResourceResolver.TryApplyDamage(50);

        RegisterCards(5, CardZone.DiscardPile);

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.IsDefeated);
        Assert.IsFalse(result.AdditionalDrawResolved);

        Assert.AreEqual(
            0,
            player.Fighter.TurnAbilityUses);
    }

    #endregion

    #region Transaction Tests

    [Test]
    public void ReentrantDraw_IsRejected()
    {
        InitializePlayer();

        RegisterCards(10, CardZone.DrawPile);

        TurnDrawResult nested = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested =
                player.CardOperations.ResolveTurnDraw(1);
        };

        var result =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(result.Success);
        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome.OperationInProgress,
            nested.Outcome);

        Assert.AreEqual(2, player.HandCount);
    }

    [Test]
    public void RejectedTransaction_CanBeRetried()
    {
        InitializePlayer();

        RegisterCards(10, CardZone.DrawPile);

        TurnDrawResult nested = null;

        Action<IReadOnlyList<CardZoneChange>> callback =
            changes =>
            {
                nested =
                    player.CardOperations.ResolveTurnDraw(1);
            };

        zones.OnTransactionCommitted += callback;

        RegisterCard(CardZone.Hand, 1);

        zones.OnTransactionCommitted -= callback;

        Assert.IsNotNull(nested);

        Assert.AreEqual(
            PlayerCardOperationOutcome.TransactionRejected,
            nested.Outcome);

        Assert.AreEqual(
            -1,
            player.CardOperations.LastResolvedTurnNumber);

        var retry =
            player.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(retry.Success);
    }

    #endregion

    #region Player Isolation Tests

    [Test]
    public void TurnDraw_DoesNotAffectOpponent()
    {
        InitializePlayer();

        opponent = new PlayerState(
            1,
            fighterDefinition,
            zones,
            new System.Random(84));

        opponent.Cards.MarkStartingHandInitialized();

        RegisterCards(10, CardZone.DrawPile, 0);
        RegisterCards(10, CardZone.DrawPile, 1);

        player.CardOperations.ResolveTurnDraw(1);

        Assert.AreEqual(2, player.HandCount);
        Assert.AreEqual(0, opponent.HandCount);
        Assert.AreEqual(10, opponent.DeckCount);
    }

    [Test]
    public void Players_HaveIndependentTurnTracking()
    {
        InitializePlayer();

        opponent = new PlayerState(
            1,
            fighterDefinition,
            zones,
            new System.Random(84));

        opponent.Cards.MarkStartingHandInitialized();

        RegisterCards(10, CardZone.DrawPile, 0);
        RegisterCards(10, CardZone.DrawPile, 1);

        var first =
            player.CardOperations.ResolveTurnDraw(1);

        var second =
            opponent.CardOperations.ResolveTurnDraw(1);

        Assert.IsTrue(first.Success);
        Assert.IsTrue(second.Success);

        Assert.AreEqual(2, player.HandCount);
        Assert.AreEqual(2, opponent.HandCount);
    }

    #endregion
}