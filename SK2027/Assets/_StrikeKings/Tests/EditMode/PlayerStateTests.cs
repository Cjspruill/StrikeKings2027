using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class PlayerStateTests
{
    private FighterData fighterDefinition;
    private EnergyCardData energyDefinition;
    private CardZoneManager zoneManager;

    [SetUp]
    public void SetUp()
    {
        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        zoneManager = new CardZoneManager();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);

        UnityEngine.Object.DestroyImmediate(
            energyDefinition);
    }

    private PlayerState CreatePlayer(int playerId = 0)
    {
        return new PlayerState(
            playerId,
            fighterDefinition,
            zoneManager);
    }

    private void ConfigureAbility(
        FighterAbilityType ability)
    {
        var serialized =
            new SerializedObject(fighterDefinition);

        serialized.FindProperty("abilityType").intValue =
            (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private CardInstance RegisterEnergyCard(
        int instanceId,
        int ownerId,
        CardZone zone)
    {
        var card = new CardInstance(
            instanceId,
            ownerId,
            energyDefinition);

        zoneManager.RegisterCard(card, zone);

        return card;
    }

    #region Constructor Tests

    [Test]
    public void Constructor_RejectsNegativePlayerId()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PlayerState(
                -1,
                fighterDefinition,
                zoneManager));
    }

    [Test]
    public void Constructor_RejectsNullFighterDefinition()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerState(
                0,
                null,
                zoneManager));
    }

    [Test]
    public void Constructor_RejectsNullZoneManager()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new PlayerState(
                0,
                fighterDefinition,
                null));
    }

    [Test]
    public void Constructor_InitializesAllSystems()
    {
        var player = CreatePlayer();

        Assert.IsNotNull(player.Fighter);
        Assert.IsNotNull(player.AbilityController);
        Assert.IsNotNull(player.AbilityResolver);
        Assert.IsNotNull(player.Energy);
        Assert.IsNotNull(player.Durability);
        Assert.IsNotNull(player.ResourceResolver);
        Assert.IsNotNull(player.ZoneManager);
    }

    [Test]
    public void Constructor_AssignsConsistentOwnership()
    {
        var player = CreatePlayer(3);

        Assert.AreEqual(3, player.PlayerId);
        Assert.AreEqual(3, player.Fighter.OwnerId);
        Assert.AreEqual(3, player.Energy.OwnerId);
        Assert.AreEqual(3, player.Durability.OwnerId);
        Assert.AreEqual(3, player.AbilityResolver.OwnerId);
        Assert.AreEqual(3, player.ResourceResolver.OwnerId);
    }

    [Test]
    public void Constructor_SharesCorrectFighterInstance()
    {
        var player = CreatePlayer();

        Assert.AreSame(
            player.Fighter,
            player.AbilityController.Fighter);

        Assert.AreSame(
            player.Fighter,
            player.AbilityResolver.Fighter);

        Assert.AreSame(
            fighterDefinition,
            player.Fighter.Definition);
    }

    [Test]
    public void Constructor_UsesProvidedZoneManager()
    {
        var player = CreatePlayer();

        Assert.AreSame(
            zoneManager,
            player.ZoneManager);

        Assert.AreSame(
            zoneManager,
            player.Energy.ZoneManager);
    }

    #endregion

    #region Initial State Tests

    [Test]
    public void InitialState_IsActive()
    {
        var player = CreatePlayer();

        Assert.IsTrue(player.IsActive);
        Assert.IsFalse(player.IsDefeated);
    }

    [Test]
    public void InitialDurability_MatchesFighterDefinition()
    {
        var player = CreatePlayer();

        Assert.AreEqual(
            fighterDefinition.StartingDurability,
            player.Durability.CurrentDurability);

        Assert.AreEqual(
            fighterDefinition.MaxDurability,
            player.Durability.MaxDurability);
    }

    [Test]
    public void InitialCardZones_AreEmpty()
    {
        var player = CreatePlayer();

        Assert.AreEqual(0, player.HandCount);
        Assert.AreEqual(0, player.DeckCount);
        Assert.AreEqual(0, player.DiscardCount);
        Assert.AreEqual(0, player.Energy.AvailableEnergy);
    }

    [Test]
    public void InitialAbilityUsage_IsZero()
    {
        var player = CreatePlayer();

        Assert.AreEqual(0, player.Fighter.AttackAbilityUses);
        Assert.AreEqual(0, player.Fighter.TurnAbilityUses);
        Assert.AreEqual(0, player.Fighter.RoundAbilityUses);
        Assert.AreEqual(0, player.Fighter.MatchAbilityUses);
    }

    #endregion

    #region Card Zone Tests

    [Test]
    public void ZoneCounts_ReflectRegisteredCards()
    {
        var player = CreatePlayer();

        RegisterEnergyCard(1, 0, CardZone.Hand);
        RegisterEnergyCard(2, 0, CardZone.Hand);
        RegisterEnergyCard(3, 0, CardZone.DrawPile);
        RegisterEnergyCard(4, 0, CardZone.DiscardPile);
        RegisterEnergyCard(5, 0, CardZone.Energy);

        Assert.AreEqual(2, player.HandCount);
        Assert.AreEqual(1, player.DeckCount);
        Assert.AreEqual(1, player.DiscardCount);
        Assert.AreEqual(1, player.Energy.AvailableEnergy);
    }

    [Test]
    public void ZoneCounts_UpdateAfterCardTransfer()
    {
        var player = CreatePlayer();

        RegisterEnergyCard(1, 0, CardZone.DrawPile);

        Assert.AreEqual(1, player.DeckCount);
        Assert.AreEqual(0, player.HandCount);

        Assert.IsTrue(
            zoneManager.TryTransferCard(
                1,
                CardZone.DrawPile,
                CardZone.Hand));

        Assert.AreEqual(0, player.DeckCount);
        Assert.AreEqual(1, player.HandCount);
    }

    [Test]
    public void GetCardsInZone_ReturnsOwnedCardsOnly()
    {
        var player = CreatePlayer(0);

        var ownedCard =
            RegisterEnergyCard(1, 0, CardZone.Hand);

        RegisterEnergyCard(2, 1, CardZone.Hand);

        var cards = player.GetCardsInZone(CardZone.Hand);

        Assert.AreEqual(1, cards.Count);
        Assert.AreSame(ownedCard, cards[0]);
    }

    [Test]
    public void GetZoneCount_RejectsInvalidZone()
    {
        var player = CreatePlayer();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            player.GetZoneCount(CardZone.None));
    }

    [Test]
    public void GetCardsInZone_RejectsInvalidZone()
    {
        var player = CreatePlayer();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            player.GetCardsInZone(CardZone.None));
    }

    #endregion

    #region Participant Isolation Tests

    [Test]
    public void Players_ShareCardRegistry()
    {
        var first = CreatePlayer(0);
        var second = CreatePlayer(1);

        Assert.AreSame(
            first.ZoneManager,
            second.ZoneManager);
    }

    [Test]
    public void Players_HaveIndependentRuntimeSystems()
    {
        var first = CreatePlayer(0);
        var second = CreatePlayer(1);

        Assert.AreNotSame(first.Fighter, second.Fighter);

        Assert.AreNotSame(
            first.AbilityController,
            second.AbilityController);

        Assert.AreNotSame(
            first.AbilityResolver,
            second.AbilityResolver);

        Assert.AreNotSame(first.Energy, second.Energy);

        Assert.AreNotSame(
            first.Durability,
            second.Durability);

        Assert.AreNotSame(
            first.ResourceResolver,
            second.ResourceResolver);
    }

    [Test]
    public void Players_HaveIndependentCardZones()
    {
        var first = CreatePlayer(0);
        var second = CreatePlayer(1);

        RegisterEnergyCard(1, 0, CardZone.Hand);
        RegisterEnergyCard(2, 0, CardZone.Hand);
        RegisterEnergyCard(3, 1, CardZone.Hand);

        RegisterEnergyCard(4, 0, CardZone.Energy);

        Assert.AreEqual(2, first.HandCount);
        Assert.AreEqual(1, second.HandCount);

        Assert.AreEqual(1, first.Energy.AvailableEnergy);
        Assert.AreEqual(0, second.Energy.AvailableEnergy);
    }

    [Test]
    public void Players_HaveIndependentDurability()
    {
        var first = CreatePlayer(0);
        var second = CreatePlayer(1);

        int startingDurability =
            second.Durability.CurrentDurability;

        first.ResourceResolver.TryApplyDamage(5);

        Assert.AreEqual(
            startingDurability - 5,
            first.Durability.CurrentDurability);

        Assert.AreEqual(
            startingDurability,
            second.Durability.CurrentDurability);
    }

    [Test]
    public void Players_HaveIndependentAbilityUsage()
    {
        ConfigureAbility(
            FighterAbilityType.AdditionalTurnDraw);

        var first = CreatePlayer(0);
        var second = CreatePlayer(1);

        Assert.IsTrue(
            first.AbilityResolver
                .TryResolveAdditionalTurnDraw(
                    () => true));

        Assert.AreEqual(
            1,
            first.Fighter.TurnAbilityUses);

        Assert.AreEqual(
            0,
            second.Fighter.TurnAbilityUses);

        Assert.IsFalse(
            first.AbilityResolver
                .CanResolveAdditionalTurnDraw());

        Assert.IsTrue(
            second.AbilityResolver
                .CanResolveAdditionalTurnDraw());
    }

    #endregion

    #region Resource Integration Tests

    [Test]
    public void EnergyPlacement_UpdatesPlayerState()
    {
        var player = CreatePlayer();

        RegisterEnergyCard(1, 0, CardZone.Hand);

        player.ResourceResolver.TryPlaceEnergy(1);

        Assert.AreEqual(0, player.HandCount);

        Assert.AreEqual(
            1,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(
            1,
            player.Energy.EnergyPlacedThisTurn);
    }

    [Test]
    public void EnergyExpenditure_UpdatesPlayerState()
    {
        var player = CreatePlayer();

        RegisterEnergyCard(1, 0, CardZone.Energy);

        player.ResourceResolver.TrySpendEnergy(1);

        Assert.AreEqual(
            0,
            player.Energy.AvailableEnergy);

        Assert.AreEqual(1, player.DiscardCount);
    }

    [Test]
    public void Defeat_UpdatesPlayerState()
    {
        var player = CreatePlayer();

        player.ResourceResolver.TryApplyDamage(
            player.Durability.CurrentDurability);

        Assert.AreEqual(
            0,
            player.Durability.CurrentDurability);

        Assert.IsFalse(player.IsActive);
        Assert.IsTrue(player.IsDefeated);
    }

    #endregion
}