using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class AttackCostTransactionResolverTests
{
    private FighterData fighterDefinition;
    private EnergyCardData energyDefinition;

    private CardZoneManager zones;
    private EnergySystem energy;
    private ResourceTransactionResolver resources;

    [SetUp]
    public void SetUp()
    {
        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        energyDefinition =
            ScriptableObject.CreateInstance<EnergyCardData>();
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(fighterDefinition);
        UnityEngine.Object.DestroyImmediate(energyDefinition);
    }

    private AttackCostTransactionResolver CreateResolver(
        FighterAbilityType ability = FighterAbilityType.None,
        int availableEnergy = 3,
        int baseCost = 2,
        int effectCostModifier = 0)
    {
        var serialized = new SerializedObject(fighterDefinition);

        serialized.FindProperty("startingDurability").intValue = 55;

        serialized.FindProperty("abilityType").intValue =
            (int)ability;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var fighter = new FighterInstance(
            0,
            fighterDefinition);

        zones = new CardZoneManager();

        energy = new EnergySystem(0, zones);

        var durability = new DurabilitySystem(fighter);

        var abilityResolver = new FighterAbilityResolver(
            new FighterAbilityController(fighter));

        resources = new ResourceTransactionResolver(
            abilityResolver,
            energy,
            durability);

        for (int i = 0; i < availableEnergy; i++)
        {
            zones.RegisterCard(
                new CardInstance(
                    i + 1,
                    0,
                    energyDefinition),
                CardZone.Energy);
        }

        return new AttackCostTransactionResolver(
            resources,
            baseCost,
            effectCostModifier);
    }

    [Test]
    public void Constructor_NullResources_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AttackCostTransactionResolver(null, 2));
    }

    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Constructor_NegativeBaseCost_Throws(int baseCost)
    {
        CreateResolver();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new AttackCostTransactionResolver(
                resources,
                baseCost));
    }

    [TestCase(0, 0)]
    [TestCase(2, 2)]
    [TestCase(2, 3)]
    public void TryBegin_StandardAttack_CommitsImmediatePayment(
        int baseCost,
        int availableEnergy)
    {
        var resolver = CreateResolver(
            availableEnergy: availableEnergy,
            baseCost: baseCost);

        Assert.That(resolver.TryBegin(), Is.True);
        Assert.That(resolver.IsPaymentFinalized, Is.True);

        Assert.That(
            resolver.State,
            Is.EqualTo(AttackCostTransactionState.Completed));

        Assert.That(
            resolver.Transaction.Value.Type,
            Is.EqualTo(ResourceTransactionType.AttackCost));

        Assert.That(
            resolver.Transaction.Value.EnergySpent,
            Is.EqualTo(baseCost));

        Assert.That(
            energy.AvailableEnergy,
            Is.EqualTo(availableEnergy - baseCost));

        Assert.That(
            zones.GetZoneCount(0, CardZone.DiscardPile),
            Is.EqualTo(baseCost));
    }

    [TestCase(2, 2, false)]
    [TestCase(2, 3, true)]
    [TestCase(0, 1, true)]
    public void TryBegin_Titan_AppliesAdditionalCost(
        int baseCost,
        int availableEnergy,
        bool expectedSuccess)
    {
        var resolver = CreateResolver(
            FighterAbilityType.IncreasedDamageAndCost,
            availableEnergy,
            baseCost);

        Assert.That(
            resolver.TryBegin(),
            Is.EqualTo(expectedSuccess));

        Assert.That(
            resolver.Authorization.Cost.EffectiveCost,
            Is.EqualTo(baseCost + 1));

        Assert.That(
            energy.AvailableEnergy,
            Is.EqualTo(expectedSuccess
                ? availableEnergy - baseCost - 1
                : availableEnergy));
    }

    [Test]
    public void TryBegin_EffectModifier_ChangesPayment()
    {
        var resolver = CreateResolver(
            availableEnergy: 5,
            effectCostModifier: 2);

        Assert.That(resolver.TryBegin(), Is.True);

        Assert.That(
            resolver.Transaction.Value.EnergySpent,
            Is.EqualTo(4));

        Assert.That(energy.AvailableEnergy, Is.EqualTo(1));
    }

    [TestCase(FighterAbilityType.None)]
    [TestCase(FighterAbilityType.PreserveEnergyOnMiss)]
    public void TryBegin_InsufficientEnergy_DoesNotMutateResources(
        FighterAbilityType ability)
    {
        var resolver = CreateResolver(
            ability,
            availableEnergy: 1);

        Assert.That(resolver.TryBegin(), Is.False);

        Assert.That(
            resolver.State,
            Is.EqualTo(AttackCostTransactionState.Rejected));

        Assert.That(resolver.Transaction.HasValue, Is.False);
        Assert.That(energy.AvailableEnergy, Is.EqualTo(1));
    }

    [TestCase(FighterAbilityType.None)]
    [TestCase(FighterAbilityType.PreserveEnergyOnMiss)]
    public void TryBegin_InactiveAttacker_IsRejected(
        FighterAbilityType ability)
    {
        var resolver = CreateResolver(ability);

        resources.TryApplyDamage(100);

        Assert.That(resolver.TryBegin(), Is.False);

        Assert.That(
            resolver.Authorization.Outcome,
            Is.EqualTo(
                AttackCostAuthorizationOutcome.AttackerInactive));

        Assert.That(energy.AvailableEnergy, Is.EqualTo(3));
    }

    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Blocked)]
    public void DeferredPayment_Contact_CommitsCost(
        AttackContactType contactType)
    {
        var resolver = CreateResolver(
            FighterAbilityType.PreserveEnergyOnMiss);

        int events = 0;

        resources.OnResourceTransactionCommitted += _ => events++;

        Assert.That(resolver.TryBegin(), Is.True);

        Assert.That(
            resolver.State,
            Is.EqualTo(AttackCostTransactionState.AwaitingContact));

        Assert.That(resolver.Transaction.HasValue, Is.False);
        Assert.That(energy.AvailableEnergy, Is.EqualTo(3));
        Assert.That(events, Is.Zero);

        Assert.That(
            resolver.TryCompleteDeferredPayment(contactType),
            Is.True);

        Assert.That(resolver.IsPaymentFinalized, Is.True);

        Assert.That(
            resolver.Transaction.Value.EnergySpent,
            Is.EqualTo(2));

        Assert.That(energy.AvailableEnergy, Is.EqualTo(1));
        Assert.That(events, Is.EqualTo(1));
    }

    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    public void DeferredPayment_Miss_PreservesEnergy(
        AttackContactType contactType)
    {
        var resolver = CreateResolver(
            FighterAbilityType.PreserveEnergyOnMiss);

        int transferEvents = 0;

        zones.OnTransactionCommitted += _ => transferEvents++;

        Assert.That(resolver.TryBegin(), Is.True);

        Assert.That(
            resolver.TryCompleteDeferredPayment(contactType),
            Is.True);

        Assert.That(resolver.IsPaymentFinalized, Is.True);
        Assert.That(resolver.Transaction.Value.EnergySpent, Is.Zero);
        Assert.That(energy.AvailableEnergy, Is.EqualTo(3));
        Assert.That(transferEvents, Is.Zero);
    }

    [Test]
    public void TryBegin_RepeatedStandardPayment_IsRejected()
    {
        var resolver = CreateResolver();

        Assert.That(resolver.TryBegin(), Is.True);
        Assert.That(resolver.TryBegin(), Is.False);

        Assert.That(energy.AvailableEnergy, Is.EqualTo(1));
    }

    [Test]
    public void TryBegin_RepeatedDeferredAuthorization_IsRejected()
    {
        var resolver = CreateResolver(
            FighterAbilityType.PreserveEnergyOnMiss);

        Assert.That(resolver.TryBegin(), Is.True);
        Assert.That(resolver.TryBegin(), Is.False);

        Assert.That(
            resolver.State,
            Is.EqualTo(AttackCostTransactionState.AwaitingContact));

        Assert.That(energy.AvailableEnergy, Is.EqualTo(3));
    }

    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Miss)]
    public void DeferredPayment_DuplicateCompletion_IsRejected(
        AttackContactType contactType)
    {
        var resolver = CreateResolver(
            FighterAbilityType.PreserveEnergyOnMiss);

        Assert.That(resolver.TryBegin(), Is.True);

        Assert.That(
            resolver.TryCompleteDeferredPayment(contactType),
            Is.True);

        int remainingEnergy = energy.AvailableEnergy;

        Assert.That(
            resolver.TryCompleteDeferredPayment(contactType),
            Is.False);

        Assert.That(
            energy.AvailableEnergy,
            Is.EqualTo(remainingEnergy));
    }

    [Test]
    public void DeferredPayment_InvalidContact_PreservesPendingState()
    {
        var resolver = CreateResolver(
            FighterAbilityType.PreserveEnergyOnMiss);

        Assert.That(resolver.TryBegin(), Is.True);

        Assert.That(
            resolver.TryCompleteDeferredPayment(
                AttackContactType.None),
            Is.False);

        Assert.That(
            resolver.State,
            Is.EqualTo(AttackCostTransactionState.AwaitingContact));

        Assert.That(resolver.Transaction.HasValue, Is.False);
        Assert.That(energy.AvailableEnergy, Is.EqualTo(3));
    }

    [Test]
    public void DeferredPayment_BeforeAuthorization_IsRejected()
    {
        var resolver = CreateResolver(
            FighterAbilityType.PreserveEnergyOnMiss);

        Assert.That(
            resolver.TryCompleteDeferredPayment(
                AttackContactType.Contact),
            Is.False);

        Assert.That(energy.AvailableEnergy, Is.EqualTo(3));
    }

    [Test]
    public void DeferredPayment_StandardAttack_IsRejected()
    {
        var resolver = CreateResolver();

        Assert.That(resolver.TryBegin(), Is.True);

        Assert.That(
            resolver.TryCompleteDeferredPayment(
                AttackContactType.Contact),
            Is.False);

        Assert.That(energy.AvailableEnergy, Is.EqualTo(1));
    }

    [Test]
    public void DeferredPayment_MissAfterEnergyLoss_PreservesCost()
    {
        var resolver = CreateResolver(
            FighterAbilityType.PreserveEnergyOnMiss);

        Assert.That(resolver.TryBegin(), Is.True);

        Assert.That(resources.TrySpendEnergy(2).Success, Is.True);

        Assert.That(
            resolver.TryCompleteDeferredPayment(
                AttackContactType.Miss),
            Is.True);

        Assert.That(resolver.Transaction.Value.EnergySpent, Is.Zero);
        Assert.That(energy.AvailableEnergy, Is.EqualTo(1));
    }

    [Test]
    public void DeferredPayment_InsufficientEnergyOnContact_Fails()
    {
        var resolver = CreateResolver(
            FighterAbilityType.PreserveEnergyOnMiss);

        Assert.That(resolver.TryBegin(), Is.True);

        Assert.That(resources.TrySpendEnergy(2).Success, Is.True);

        Assert.That(
            resolver.TryCompleteDeferredPayment(
                AttackContactType.Contact),
            Is.False);

        Assert.That(
            resolver.State,
            Is.EqualTo(AttackCostTransactionState.Failed));

        Assert.That(resolver.Transaction.Value.Success, Is.False);
        Assert.That(energy.AvailableEnergy, Is.EqualTo(1));
    }

    [Test]
    public void TryBegin_ReentrantPayment_IsRejected()
    {
        var resolver = CreateResolver();

        bool nestedResult = true;

        resources.OnResourceTransactionCommitted += _ =>
        {
            nestedResult = resolver.TryBegin();
        };

        Assert.That(resolver.TryBegin(), Is.True);
        Assert.That(nestedResult, Is.False);
        Assert.That(energy.AvailableEnergy, Is.EqualTo(1));
    }

    [Test]
    public void DeferredPayment_ReentrantCompletion_IsRejected()
    {
        var resolver = CreateResolver(
            FighterAbilityType.PreserveEnergyOnMiss);

        Assert.That(resolver.TryBegin(), Is.True);

        bool nestedResult = true;

        resources.OnResourceTransactionCommitted += _ =>
        {
            nestedResult = resolver.TryCompleteDeferredPayment(
                AttackContactType.Contact);
        };

        Assert.That(
            resolver.TryCompleteDeferredPayment(
                AttackContactType.Contact),
            Is.True);

        Assert.That(nestedResult, Is.False);
        Assert.That(energy.AvailableEnergy, Is.EqualTo(1));
    }

    [Test]
    public void DeferredPayment_AttackerDefeated_Fails()
    {
        var resolver = CreateResolver(
            FighterAbilityType.PreserveEnergyOnMiss);

        Assert.That(resolver.TryBegin(), Is.True);

        resources.TryApplyDamage(100);

        Assert.That(
            resolver.TryCompleteDeferredPayment(
                AttackContactType.Contact),
            Is.False);

        Assert.That(
            resolver.State,
            Is.EqualTo(AttackCostTransactionState.Failed));

        Assert.That(energy.AvailableEnergy, Is.EqualTo(3));
    }
}