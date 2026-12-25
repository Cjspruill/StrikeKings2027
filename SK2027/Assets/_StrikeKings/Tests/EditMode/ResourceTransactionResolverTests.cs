using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class ResourceTransactionResolverTests
{
    private CardZoneManager zones;
    private FighterData fighterDefinition;
    private EnergyCardData energyDefinition;

    private FighterInstance fighter;
    private EnergySystem energy;
    private DurabilitySystem durability;
    private ResourceTransactionResolver resolver;
    private FighterAbilityResolver abilityResolver;
    private int nextId;

    [SetUp]
    public void SetUp()
    {
        zones = new CardZoneManager();

        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();

        ConfigureFighter(
            FighterAbilityType.None);

        fighter = new FighterInstance(
            0,
            fighterDefinition);

        energy = new EnergySystem(0, zones);

        durability = new DurabilitySystem(fighter);

        abilityResolver = new FighterAbilityResolver(
      new FighterAbilityController(fighter));

        resolver = new ResourceTransactionResolver(
            abilityResolver,
            energy,
            durability);

        nextId = 1;
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(
            fighterDefinition);

        UnityEngine.Object.DestroyImmediate(
            energyDefinition);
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

    private void AddEnergy(int amount)
    {
        for (int i = 0; i < amount; i++)
        {
            zones.RegisterCard(
                new CardInstance(
                    nextId++,
                    0,
                    energyDefinition),
                CardZone.Energy);
        }
    }

    [Test]
    public void Constructor_RejectsNullAbilityResolver()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new ResourceTransactionResolver(
                null,
                energy,
                durability));
    }

    [Test]
    public void Constructor_RejectsMismatchedOwnership()
    {
        var opponentEnergy =
            new EnergySystem(1, zones);

        Assert.Throws<ArgumentException>(() =>
            new ResourceTransactionResolver(
                abilityResolver,
                opponentEnergy,
                durability));
    }

    [Test]
    public void Placement_ReturnsFinalizedResult()
    {
        var card = new CardInstance(
            nextId++,
            0,
            energyDefinition);

        zones.RegisterCard(card, CardZone.Hand);

        var result =
            resolver.TryPlaceEnergy(card.InstanceId);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(1, result.EnergyGained);
        Assert.AreEqual(1, energy.AvailableEnergy);
    }

    [Test]
    public void Spending_DiscardsRequiredCards()
    {
        AddEnergy(4);

        var result = resolver.TrySpendEnergy(3);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(3, result.EnergySpent);
        Assert.AreEqual(1, energy.AvailableEnergy);

        Assert.AreEqual(
            3,
            zones.GetZoneCount(
                0,
                CardZone.DiscardPile));
    }

    [Test]
    public void InsufficientEnergy_ChangesNothing()
    {
        AddEnergy(2);

        var result = resolver.TrySpendEnergy(3);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(2, energy.AvailableEnergy);
        Assert.AreEqual(0, result.EnergySpent);
    }

    [Test]
    public void NegativeCost_IsRejected()
    {
        AddEnergy(2);

        Assert.IsFalse(
            resolver.TrySpendEnergy(-1).Success);

        Assert.AreEqual(2, energy.AvailableEnergy);
    }

    [Test]
    public void ZeroCost_IsSuccessful()
    {
        var result = resolver.TrySpendEnergy(0);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(0, result.EnergySpent);
    }

    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Blocked)]
    public void StandardAttack_SpendsEffectiveCost(
        AttackContactType contact)
    {
        AddEnergy(3);

        var result =
            resolver.TryResolveAttackCost(2, contact);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(2, result.EnergySpent);
    }

    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    public void Neteru_PreservesEnergyOnMiss(
        AttackContactType contact)
    {
        ConfigureFighter(
            FighterAbilityType.PreserveEnergyOnMiss);

        AddEnergy(3);

        var result =
            resolver.TryResolveAttackCost(2, contact);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(0, result.EnergySpent);
        Assert.AreEqual(3, energy.AvailableEnergy);
    }

    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Blocked)]
    public void Neteru_SpendsEnergyOnContact(
        AttackContactType contact)
    {
        ConfigureFighter(
            FighterAbilityType.PreserveEnergyOnMiss);

        AddEnergy(3);

        var result =
            resolver.TryResolveAttackCost(2, contact);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(2, result.EnergySpent);
    }

    [Test]
    public void Neteru_MustStillAffordMissedAttack()
    {
        ConfigureFighter(
            FighterAbilityType.PreserveEnergyOnMiss);

        AddEnergy(1);

        var result = resolver.TryResolveAttackCost(
            2,
            AttackContactType.Miss);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(1, energy.AvailableEnergy);
    }

    [Test]
    public void Neteru_MissPublishesNoCardTransfers()
    {
        ConfigureFighter(
            FighterAbilityType.PreserveEnergyOnMiss);

        AddEnergy(3);

        int transferEvents = 0;

        zones.OnTransactionCommitted += _ =>
            transferEvents++;

        resolver.TryResolveAttackCost(
            2,
            AttackContactType.Miss);

        Assert.AreEqual(0, transferEvents);
    }

    [Test]
    public void InvalidContactType_IsRejected()
    {
        AddEnergy(3);

        var result = resolver.TryResolveAttackCost(
            2,
            AttackContactType.None);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(3, energy.AvailableEnergy);
    }

    [TestCase(0)]
    [TestCase(1)]
    public void NowOrNever_RequiresTwoEnergy(
        int available)
    {
        AddEnergy(available);

        var result =
            resolver.TrySpendNowOrNeverCost();

        Assert.IsFalse(result.Success);

        Assert.AreEqual(
            available,
            energy.AvailableEnergy);
    }

    [TestCase(2)]
    [TestCase(4)]
    [TestCase(6)]
    public void NowOrNever_ConsumesAllEnergy(
        int available)
    {
        AddEnergy(available);

        var result =
            resolver.TrySpendNowOrNeverCost();

        Assert.IsTrue(result.Success);
        Assert.AreEqual(available, result.EnergySpent);
        Assert.AreEqual(0, energy.AvailableEnergy);
    }

    [Test]
    public void Damage_ReturnsFinalizedDurability()
    {
        var result = resolver.TryApplyDamage(10);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(55, result.DurabilityBefore);
        Assert.AreEqual(45, result.DurabilityAfter);
        Assert.AreEqual(10, result.DurabilityLost);
    }

    [Test]
    public void LethalDamage_FinalizesDefeat()
    {
        var result = resolver.TryApplyDamage(100);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.IsDefeated);
        Assert.IsTrue(durability.IsDefeated);
        Assert.AreEqual(0, result.DurabilityAfter);
    }

    [Test]
    public void BiteDown_PreventsAuthorizedDefeat()
    {
        var result =
            resolver.TryApplyDamage(100, true);

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.DefeatPrevented);
        Assert.IsFalse(result.IsDefeated);
        Assert.AreEqual(5, result.DurabilityAfter);
    }

    [Test]
    public void BiteDown_DoesNotRestoreNonlethalDamage()
    {
        var result =
            resolver.TryApplyDamage(10, true);

        Assert.IsFalse(result.DefeatPrevented);
        Assert.AreEqual(45, result.DurabilityAfter);
    }

    [Test]
    public void BiteDown_SupportsRepeatedAuthorization()
    {
        resolver.TryApplyDamage(100, true);

        var result =
            resolver.TryApplyDamage(10, true);

        Assert.IsTrue(result.DefeatPrevented);
        Assert.AreEqual(5, result.DurabilityAfter);
    }

    [Test]
    public void Recovery_IsCappedAtMaximum()
    {
        resolver.TryApplyDamage(5);

        var result =
            resolver.TryRestoreDurability(15);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(5, result.DurabilityRecovered);
        Assert.AreEqual(55, result.DurabilityAfter);
    }

    [Test]
    public void DefeatedFighter_CannotRecover()
    {
        resolver.TryApplyDamage(100);

        var result =
            resolver.TryRestoreDurability(20);

        Assert.IsFalse(result.Success);
        Assert.AreEqual(0, result.DurabilityAfter);
    }

    [Test]
    public void DeckExhaustion_PrefersEnergy()
    {
        AddEnergy(2);

        var result =
            resolver.TryApplyDeckExhaustion();

        Assert.IsTrue(result.Success);
        Assert.AreEqual(1, result.EnergySpent);
        Assert.AreEqual(0, result.DurabilityLost);
    }

    [Test]
    public void DeckExhaustion_WithoutEnergyCostsFive()
    {
        var result =
            resolver.TryApplyDeckExhaustion();

        Assert.IsTrue(result.Success);
        Assert.AreEqual(5, result.DurabilityLost);
        Assert.AreEqual(50, result.DurabilityAfter);
    }

    [Test]
    public void DeckExhaustion_CanFinalizeDefeat()
    {
        resolver.TryApplyDamage(50);

        var result =
            resolver.TryApplyDeckExhaustion();

        Assert.IsTrue(result.IsDefeated);
        Assert.IsFalse(result.DefeatPrevented);
        Assert.AreEqual(0, result.DurabilityAfter);
    }

    [Test]
    public void FailedTransaction_PublishesNothing()
    {
        int eventCount = 0;

        resolver.OnResourceTransactionCommitted += _ =>
            eventCount++;

        resolver.TrySpendEnergy(5);

        Assert.AreEqual(0, eventCount);
    }

    [Test]
    public void SuccessfulTransaction_PublishesOnce()
    {
        int eventCount = 0;

        resolver.OnResourceTransactionCommitted += _ =>
            eventCount++;

        resolver.TryApplyDamage(10);

        Assert.AreEqual(1, eventCount);
    }

    [Test]
    public void PreventionEvent_ExposesFinalStateOnly()
    {
        int observedDurability = -1;

        resolver.OnResourceTransactionCommitted += result =>
            observedDurability = result.DurabilityAfter;

        resolver.TryApplyDamage(100, true);

        Assert.AreEqual(5, observedDurability);
        Assert.IsTrue(durability.IsActive);
    }

    [Test]
    public void ReentrantTransaction_IsRejected()
    {
        bool nestedSuccess = true;

        resolver.OnResourceTransactionCommitted += _ =>
        {
            nestedSuccess =
                resolver.TryApplyDamage(10).Success;
        };

        resolver.TryApplyDamage(5);

        Assert.IsFalse(nestedSuccess);
        Assert.AreEqual(50, durability.CurrentDurability);
    }
}