using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class AttackResultTests
{
    private AttackCardData definition;
    private AttackContext context;
    private AttackLinkEvaluation link;

    [SetUp]
    public void SetUp()
    {
        definition =
            ScriptableObject.CreateInstance<AttackCardData>();

        var serialized = new SerializedObject(definition);

        serialized.FindProperty("energyCost").intValue = 2;
        serialized.FindProperty("accuracy").intValue = 3;
        serialized.FindProperty("damage").intValue = 10;

        serialized.FindProperty("eligibleTiers").intValue =
            (int)AttackTier.Tier1;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var sequence = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(1, AttackTier.Tier1)
            });

        context = new AttackContext(
            0,
            1,
            1,
            1,
            1,
            sequence,
            0,
            new CardInstance(1, 0, definition),
            1,
            false);

        link = new AttackLinkEvaluation(
            AttackLinkOutcome.FirstAttempt);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(definition);
    }

    private AttackContactEvaluation CreateContact(
        AttackDefenseReaction reaction =
            AttackDefenseReaction.None,
        bool failedAccuracy = false,
        int baseAccuracy = 3,
        AttackLinkEvaluation? selectedLink = null)
    {
        var threshold = AccuracyThresholdEvaluator.Evaluate(
            baseAccuracy,
            link: selectedLink ?? link);

        var accuracy = AccuracyRollEvaluator.Evaluate(
            threshold,
            new DiceRollResult(failedAccuracy ? 1 : 6));

        return AttackContactEvaluator.Evaluate(
            accuracy,
            reaction);
    }

    private static ResourceTransactionResult CreateCost(
        int spent = 2,
        int ownerId = 0,
        bool success = true,
        ResourceTransactionType type =
            ResourceTransactionType.AttackCost)
    {
        return new ResourceTransactionResult(
            success,
            type,
            ownerId,
            3,
            3 - spent,
            55,
            55,
            false,
            false);
    }

    private static AttackDamageResolutionResult CreateDamage(
        AttackContactEvaluation contact,
        int defenderId = 1,
        int baseDamage = 10,
        bool success = true,
        int durabilityBefore = 55)
    {
        var magnitude =
            AttackDamageMagnitudeEvaluator.Evaluate(baseDamage);

        var evaluation = AttackDefensiveDamageEvaluator.Evaluate(
            magnitude,
            contact.ContactType,
            contact.DamageReductionType);

        int submittedDamage = (int)evaluation.FinalDamage;

        int durabilityLost = success
            ? Math.Min(submittedDamage, durabilityBefore)
            : 0;

        int durabilityAfter = durabilityBefore - durabilityLost;

        AttackDamageResolutionOutcome outcome;

        if (!success)
        {
            outcome =
                AttackDamageResolutionOutcome.TransactionRejected;
        }
        else if (!contact.IsContact)
        {
            outcome = AttackDamageResolutionOutcome.NoContact;
        }
        else if (submittedDamage == 0)
        {
            outcome = AttackDamageResolutionOutcome.NoDamage;
        }
        else
        {
            outcome = AttackDamageResolutionOutcome.DamageApplied;
        }

        ResourceTransactionResult? transaction = null;

        if (submittedDamage > 0)
        {
            transaction = new ResourceTransactionResult(
                success,
                ResourceTransactionType.Damage,
                defenderId,
                0,
                0,
                durabilityBefore,
                durabilityAfter,
                false,
                durabilityAfter == 0);
        }

        return new AttackDamageResolutionResult(
            defenderId,
            evaluation,
            outcome,
            submittedDamage,
            durabilityBefore,
            durabilityAfter,
            transaction);
    }

    private static FinisherQualificationEvaluation NoFinisher()
    {
        return new FinisherQualificationEvaluation(
            FinisherQualificationOutcome.NoFinisher,
            FinisherType.None);
    }

    private AttackResult BuildResult(
        AttackContext selectedContext = null,
        AttackLinkEvaluation? selectedLink = null,
        AttackContactEvaluation? selectedContact = null,
        ResourceTransactionResult? selectedCost = null,
        AttackDamageResolutionResult? selectedDamage = null,
        FinisherQualificationEvaluation? selectedFinisher = null,
        int effectiveCost = 2)
    {
        var contact = selectedContact ?? CreateContact();

        return new AttackResult(
            selectedContext ?? context,
            selectedLink ?? link,
            effectiveCost,
            selectedCost ?? CreateCost(),
            contact,
            selectedDamage ?? CreateDamage(contact),
            selectedFinisher ?? NoFinisher());
    }

    [Test]
    public void Constructor_StoresCompleteAttackEvidence()
    {
        var result = BuildResult();

        Assert.That(result.Context, Is.SameAs(context));
        Assert.That(result.AttackerId, Is.EqualTo(0));
        Assert.That(result.DefenderId, Is.EqualTo(1));
        Assert.That(result.CardInstanceId, Is.EqualTo(1));

        Assert.That(result.EffectiveEnergyCost, Is.EqualTo(2));
        Assert.That(result.EnergySpent, Is.EqualTo(2));
        Assert.That(result.CalculatedDamage, Is.EqualTo(10));
        Assert.That(result.DurabilityLost, Is.EqualTo(10));

        Assert.That(result.IsContact, Is.True);
        Assert.That(result.IsMiss, Is.False);
        Assert.That(result.IsLinked, Is.False);
        Assert.That(result.IsFinisherQualified, Is.False);
        Assert.That(result.DefenderDefeated, Is.False);
    }

    [TestCase(
        AttackDefenseReaction.Evade,
        AttackContactType.ForcedMiss,
        0)]
    [TestCase(
        AttackDefenseReaction.SideStep,
        AttackContactType.ForcedMiss,
        0)]
    [TestCase(
        AttackDefenseReaction.Block,
        AttackContactType.Blocked,
        5)]
    [TestCase(
        AttackDefenseReaction.PerfectBlock,
        AttackContactType.Blocked,
        0)]
    public void Constructor_RecordsDefensiveOutcome(
        AttackDefenseReaction reaction,
        AttackContactType expectedContact,
        int expectedDamage)
    {
        var result = BuildResult(
            selectedContact: CreateContact(reaction));

        Assert.That(
            result.ContactType,
            Is.EqualTo(expectedContact));

        Assert.That(
            result.CalculatedDamage,
            Is.EqualTo(expectedDamage));

        Assert.That(
            result.DurabilityLost,
            Is.EqualTo(expectedDamage));
    }

    [Test]
    public void Constructor_FailedAccuracy_RecordsMiss()
    {
        var result = BuildResult(
            selectedContact: CreateContact(
                failedAccuracy: true));

        Assert.That(result.IsMiss, Is.True);
        Assert.That(result.IsContact, Is.False);
        Assert.That(result.CalculatedDamage, Is.Zero);
        Assert.That(result.EnergySpent, Is.EqualTo(2));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Constructor_MissWithoutSpending_RecordsPreservation(
        bool forcedMiss)
    {
        var contact = forcedMiss
            ? CreateContact(AttackDefenseReaction.Evade)
            : CreateContact(failedAccuracy: true);

        var result = BuildResult(
            selectedContact: contact,
            selectedCost: CreateCost(spent: 0));

        Assert.That(result.IsMiss, Is.True);
        Assert.That(result.EnergyPreserved, Is.True);
        Assert.That(result.EnergySpent, Is.Zero);
    }

    [Test]
    public void Constructor_FreeAttack_IsNotEnergyPreservation()
    {
        var result = BuildResult(
            selectedCost: CreateCost(spent: 0),
            effectiveCost: 0);

        Assert.That(result.EnergySpent, Is.Zero);
        Assert.That(result.EnergyPreserved, Is.False);
    }

    [Test]
    public void Constructor_NullContext_Throws()
    {
        var contact = CreateContact();

        Assert.Throws<ArgumentNullException>(
            () => new AttackResult(
                null,
                link,
                2,
                CreateCost(),
                contact,
                CreateDamage(contact),
                NoFinisher()));
    }

    [Test]
    public void Constructor_UnresolvedContact_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => BuildResult(
                selectedContact: default(AttackContactEvaluation),
                selectedDamage: CreateDamage(CreateContact())));
    }

    [Test]
    public void Constructor_MismatchedLink_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => BuildResult(
                selectedLink: new AttackLinkEvaluation(
                    AttackLinkOutcome.StandardLink)));
    }

    [Test]
    public void Constructor_WrongBaseAccuracy_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => BuildResult(
                selectedContact: CreateContact(baseAccuracy: 4)));
    }

    [Test]
    public void Constructor_MismatchedDamageContact_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => BuildResult(
                selectedDamage: CreateDamage(
                    CreateContact(AttackDefenseReaction.Block))));
    }

    [Test]
    public void Constructor_WrongDefender_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => BuildResult(
                selectedDamage: CreateDamage(
                    CreateContact(),
                    defenderId: 2)));
    }

    [Test]
    public void Constructor_WrongBaseDamage_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => BuildResult(
                selectedDamage: CreateDamage(
                    CreateContact(),
                    baseDamage: 11)));
    }

    [Test]
    public void Constructor_RejectedDamage_Throws()
    {
        Assert.Throws<ArgumentException>(
            () => BuildResult(
                selectedDamage: CreateDamage(
                    CreateContact(),
                    success: false)));
    }

    [Test]
    public void Constructor_NegativeEffectiveCost_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => BuildResult(effectiveCost: -1));
    }

    [TestCase(false, 0, ResourceTransactionType.AttackCost, 2)]
    [TestCase(true, 1, ResourceTransactionType.AttackCost, 2)]
    [TestCase(true, 0, ResourceTransactionType.Recovery, 2)]
    [TestCase(true, 0, ResourceTransactionType.AttackCost, 1)]
    [TestCase(true, 0, ResourceTransactionType.AttackCost, 0)]
    public void Constructor_InvalidCostEvidence_Throws(
        bool success,
        int ownerId,
        ResourceTransactionType type,
        int spent)
    {
        Assert.Throws<ArgumentException>(
            () => BuildResult(
                selectedCost: CreateCost(
                    spent,
                    ownerId,
                    success,
                    type)));
    }

    [Test]
    public void Constructor_InvalidFinisherContext_Throws()
    {
        var invalidFinisher =
            new FinisherQualificationEvaluation(
                FinisherQualificationOutcome.InvalidContext,
                FinisherType.None);

        Assert.Throws<ArgumentException>(
            () => BuildResult(
                selectedFinisher: invalidFinisher));
    }

    [Test]
    public void Constructor_QualifiedFinisherWithoutLink_Throws()
    {
        var qualifiedFinisher =
            new FinisherQualificationEvaluation(
                FinisherQualificationOutcome.StandardQualified,
                FinisherType.Staggered);

        Assert.Throws<ArgumentException>(
            () => BuildResult(
                selectedFinisher: qualifiedFinisher));
    }

    [TestCase(55, false)]
    [TestCase(5, true)]
    public void Constructor_QualifiedFinisher_PreservesQualification(
        int defenderDurability,
        bool expectedDefeat)
    {
        var serialized = new SerializedObject(definition);

        serialized.FindProperty("finisherType").intValue =
            (int)FinisherType.Staggered;

        serialized.FindProperty("eligibleTiers").intValue =
            (int)AttackTier.Tier3;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var sequence = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(2, AttackTier.Tier1),
                new AttackSelection(3, AttackTier.Tier2),
                new AttackSelection(1, AttackTier.Tier3)
            });

        var linkedContext = new AttackContext(
            0,
            1,
            1,
            1,
            1,
            sequence,
            2,
            new CardInstance(1, 0, definition),
            1,
            true);

        var linked = new AttackLinkEvaluation(
            AttackLinkOutcome.StandardLink);

        var contact = CreateContact(selectedLink: linked);

        var qualifiedFinisher =
            new FinisherQualificationEvaluation(
                FinisherQualificationOutcome.StandardQualified,
                FinisherType.Staggered);

        var result = BuildResult(
            selectedContext: linkedContext,
            selectedLink: linked,
            selectedContact: contact,
            selectedDamage: CreateDamage(
                contact,
                durabilityBefore: defenderDurability),
            selectedFinisher: qualifiedFinisher);

        Assert.That(result.IsLinked, Is.True);
        Assert.That(result.IsFinisherQualified, Is.True);
        Assert.That(result.DefenderDefeated, Is.EqualTo(expectedDefeat));

        Assert.That(
            result.FinisherQualification.Finisher,
            Is.EqualTo(FinisherType.Staggered));
    }
}