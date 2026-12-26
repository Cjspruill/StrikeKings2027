using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class DamageResolverTests
{
    private FighterData fighterDefinition;
    private DurabilitySystem durability;
    private ResourceTransactionResolver resources;

    [SetUp]
    public void SetUp()
    {
        fighterDefinition =
            ScriptableObject.CreateInstance<FighterData>();

        var serialized = new SerializedObject(fighterDefinition);

        serialized.FindProperty("startingDurability")
            .intValue = 55;

        serialized.FindProperty("abilityType")
            .intValue = (int)FighterAbilityType.None;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var fighter = new FighterInstance(
            0,
            fighterDefinition);

        var zones = new CardZoneManager();

        var energy = new EnergySystem(0, zones);

        durability = new DurabilitySystem(fighter);

        var abilityResolver = new FighterAbilityResolver(
            new FighterAbilityController(fighter));

        resources = new ResourceTransactionResolver(
            abilityResolver,
            energy,
            durability);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(fighterDefinition);
    }

    [Test]
    public void Resolve_NullResources_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => DamageResolver.Resolve(
                null,
                10,
                AttackContactType.Contact));
    }

    [Test]
    public void Resolve_Contact_CommitsDamage()
    {
        int eventCount = 0;

        resources.OnResourceTransactionCommitted += _ =>
            eventCount++;

        var result = DamageResolver.Resolve(
            resources,
            10,
            AttackContactType.Contact);

        Assert.That(result.Success, Is.True);
        Assert.That(result.DefenderId, Is.EqualTo(0));

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackDamageResolutionOutcome.DamageApplied));

        Assert.That(result.WasDamageCommitted, Is.True);
        Assert.That(result.SubmittedDamage, Is.EqualTo(10));
        Assert.That(result.DurabilityBefore, Is.EqualTo(55));
        Assert.That(result.DurabilityAfter, Is.EqualTo(45));
        Assert.That(result.DurabilityLost, Is.EqualTo(10));

        Assert.That(
            result.Transaction.Value.Type,
            Is.EqualTo(ResourceTransactionType.Damage));

        Assert.That(durability.CurrentDurability, Is.EqualTo(45));
        Assert.That(eventCount, Is.EqualTo(1));
    }

    [Test]
    public void Resolve_CombinedModifiers_UsesCorrectOrder()
    {
        var result = DamageResolver.Resolve(
            resources,
            baseDamage: 10,
            contactType: AttackContactType.Blocked,
            flatDamageModifier: 5,
            halveDamage: true,
            reductionType: AttackDamageReductionType.Block);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Evaluation.Magnitude.DamageAfterFlatModifiers,
            Is.EqualTo(15));

        Assert.That(
            result.Evaluation.DamageBeforeDefense,
            Is.EqualTo(7));

        Assert.That(
            result.Evaluation.FinalDamage,
            Is.EqualTo(2));

        Assert.That(result.DurabilityLost, Is.EqualTo(2));
        Assert.That(durability.CurrentDurability, Is.EqualTo(53));
    }

    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    public void Resolve_Miss_DoesNotCommitTransaction(
        AttackContactType contactType)
    {
        int eventCount = 0;

        resources.OnResourceTransactionCommitted += _ =>
            eventCount++;

        var result = DamageResolver.Resolve(
            resources,
            20,
            contactType);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackDamageResolutionOutcome.NoContact));

        Assert.That(result.WasDamageCommitted, Is.False);
        Assert.That(result.Transaction.HasValue, Is.False);
        Assert.That(result.SubmittedDamage, Is.Zero);
        Assert.That(result.DurabilityLost, Is.Zero);
        Assert.That(durability.CurrentDurability, Is.EqualTo(55));
        Assert.That(eventCount, Is.Zero);
    }

    [TestCase(
        0,
        AttackContactType.Contact,
        AttackDamageReductionType.None)]
    [TestCase(
        5,
        AttackContactType.Blocked,
        AttackDamageReductionType.Block)]
    [TestCase(
        10,
        AttackContactType.Blocked,
        AttackDamageReductionType.PerfectBlock)]
    public void Resolve_ZeroDamage_PreservesContactWithoutTransaction(
        int baseDamage,
        AttackContactType contactType,
        AttackDamageReductionType reductionType)
    {
        int eventCount = 0;

        resources.OnResourceTransactionCommitted += _ =>
            eventCount++;

        var result = DamageResolver.Resolve(
            resources,
            baseDamage,
            contactType,
            reductionType: reductionType);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Evaluation.IsContact, Is.True);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackDamageResolutionOutcome.NoDamage));

        Assert.That(result.WasDamageCommitted, Is.False);
        Assert.That(result.Transaction.HasValue, Is.False);
        Assert.That(durability.CurrentDurability, Is.EqualTo(55));
        Assert.That(eventCount, Is.Zero);
    }

    [TestCase(55)]
    [TestCase(100)]
    public void Resolve_LethalDamage_FinalizesDefeat(int damage)
    {
        var result = DamageResolver.Resolve(
            resources,
            damage,
            AttackContactType.Contact);

        Assert.That(result.Success, Is.True);
        Assert.That(result.DefeatFinalized, Is.True);
        Assert.That(result.DefeatPrevented, Is.False);
        Assert.That(result.DurabilityLost, Is.EqualTo(55));
        Assert.That(result.DurabilityAfter, Is.Zero);
        Assert.That(durability.IsDefeated, Is.True);
    }

    [TestCase(55)]
    [TestCase(100)]
    public void Resolve_AuthorizedBiteDown_PreventsDefeat(int damage)
    {
        var result = DamageResolver.Resolve(
            resources,
            damage,
            AttackContactType.Contact,
            authorizedBiteDown: true);

        Assert.That(result.Success, Is.True);
        Assert.That(result.DefeatPrevented, Is.True);
        Assert.That(result.DefeatFinalized, Is.False);
        Assert.That(result.DurabilityAfter, Is.EqualTo(5));
        Assert.That(result.DurabilityLost, Is.EqualTo(50));
        Assert.That(durability.IsActive, Is.True);
    }

    [Test]
    public void Resolve_NonlethalDamage_DoesNotTriggerBiteDown()
    {
        var result = DamageResolver.Resolve(
            resources,
            10,
            AttackContactType.Contact,
            authorizedBiteDown: true);

        Assert.That(result.Success, Is.True);
        Assert.That(result.DefeatPrevented, Is.False);
        Assert.That(result.DurabilityAfter, Is.EqualTo(45));
    }

    [Test]
    public void Resolve_RepeatedAuthorization_AllowsRepeatedPrevention()
    {
        var first = DamageResolver.Resolve(
            resources,
            100,
            AttackContactType.Contact,
            authorizedBiteDown: true);

        var second = DamageResolver.Resolve(
            resources,
            10,
            AttackContactType.Contact,
            authorizedBiteDown: true);

        Assert.That(first.DefeatPrevented, Is.True);
        Assert.That(second.DefeatPrevented, Is.True);
        Assert.That(second.DefeatFinalized, Is.False);
        Assert.That(second.DurabilityAfter, Is.EqualTo(5));
        Assert.That(durability.IsActive, Is.True);
    }

    [TestCase(
        10,
        AttackContactType.Contact,
        AttackDamageReductionType.None)]
    [TestCase(
        0,
        AttackContactType.Contact,
        AttackDamageReductionType.None)]
    [TestCase(
        10,
        AttackContactType.Miss,
        AttackDamageReductionType.None)]
    [TestCase(
        5,
        AttackContactType.Blocked,
        AttackDamageReductionType.Block)]
    public void Resolve_InactiveDefender_IsRejected(
        int damage,
        AttackContactType contactType,
        AttackDamageReductionType reductionType)
    {
        resources.TryApplyDamage(100);

        int eventCount = 0;

        resources.OnResourceTransactionCommitted += _ =>
            eventCount++;

        var result = DamageResolver.Resolve(
            resources,
            damage,
            contactType,
            reductionType: reductionType);

        Assert.That(result.Success, Is.False);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackDamageResolutionOutcome.DefenderInactive));

        Assert.That(result.WasDamageCommitted, Is.False);
        Assert.That(result.Transaction.HasValue, Is.False);
        Assert.That(durability.IsDefeated, Is.True);
        Assert.That(eventCount, Is.Zero);
    }

    [Test]
    public void Resolve_LargeDamage_PreservesEvaluationWithoutOverflow()
    {
        var result = DamageResolver.Resolve(
            resources,
            int.MaxValue,
            AttackContactType.Contact,
            flatDamageModifier: int.MaxValue);

        Assert.That(
            result.Evaluation.FinalDamage,
            Is.EqualTo(4294967294L));

        Assert.That(
            result.SubmittedDamage,
            Is.EqualTo(int.MaxValue));

        Assert.That(result.Success, Is.True);
        Assert.That(result.DefeatFinalized, Is.True);
        Assert.That(result.DurabilityLost, Is.EqualTo(55));
    }

    [Test]
    public void Resolve_InvalidDefense_DoesNotMutateDurability()
    {
        Assert.Throws<ArgumentException>(
            () => DamageResolver.Resolve(
                resources,
                10,
                AttackContactType.Contact,
                reductionType: AttackDamageReductionType.Block));

        Assert.That(durability.CurrentDurability, Is.EqualTo(55));
    }

    [Test]
    public void Resolve_InvalidBaseDamage_DoesNotMutateDurability()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => DamageResolver.Resolve(
                resources,
                -1,
                AttackContactType.Contact));

        Assert.That(durability.CurrentDurability, Is.EqualTo(55));
    }

    [Test]
    public void Resolve_ReentrantTransaction_IsRejected()
    {
        AttackDamageResolutionResult nested = default;

        resources.OnResourceTransactionCommitted += _ =>
        {
            nested = DamageResolver.Resolve(
                resources,
                10,
                AttackContactType.Contact);
        };

        resources.TryApplyDamage(5);

        Assert.That(nested.Success, Is.False);
        Assert.That(nested.WasDamageCommitted, Is.False);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(
                AttackDamageResolutionOutcome.TransactionRejected));

        Assert.That(durability.CurrentDurability, Is.EqualTo(50));
    }

    [Test]
    public void Resolve_IsNotPublic()
    {
        Assert.That(
            typeof(DamageResolver).GetMethod("Resolve"),
            Is.Null);
    }
}