using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private static EffectData CreateFinisherValidationDefinition(
        FinisherType finisher)
    {
        var definition =
            ScriptableObject.CreateInstance<EffectData>();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        return definition;
    }

    private AttackResult PrepareStandardFinisherForValidation(
        out AttackController controller,
        out AttackChainResolutionSession session,
        FinisherType finisher = FinisherType.Staggered,
        AttackDefenseReaction reaction =
            AttackDefenseReaction.None,
        int finishingDamage = 1)
    {
        controller = CreateAttackController();

        session = DeclareControllerSequence(
            controller,
            Register(
                1,
                cost: 0,
                accuracy: 0,
                assignedTier: AttackTier.Tier1,
                damage: 1),
            Register(
                2,
                cost: 0,
                accuracy: 0,
                assignedTier: AttackTier.Tier2,
                damage: 1),
            Register(
                3,
                cost: 0,
                accuracy: 0,
                assignedTier: AttackTier.Tier3,
                damage: finishingDamage,
                finisherType: finisher));

        for (int i = 0; i < 2; i++)
        {
            AttackResult attack =
                ResolveControllerAttack(
                    controller,
                    session);

            Assert.That(
                controller.TryFinalizeCurrentAttempt(
                    session,
                    attack).CanContinue,
                Is.True);
        }

        return ResolveControllerAttack(
            controller,
            session,
            reaction: reaction);
    }

    [Test]
    public void FinisherResolver_NullEffectResolver_Throws()
    {
        Assert.Throws<System.ArgumentNullException>(
            () => new FinisherEffectResolver(null));
    }

    [Test]
    public void FinisherResolver_UnboundEffectResolver_Throws()
    {
        Initialize();

        Assert.Throws<System.ArgumentException>(
            () => new FinisherEffectResolver(
                new EffectResolver(match)));
    }

    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Confused)]
    [TestCase(FinisherType.Dazed)]
    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    [TestCase(FinisherType.Rocked)]
    [TestCase(FinisherType.Winded)]
    [TestCase(FinisherType.Stunned)]
    public void QualifiedFinisher_IsEligibleWithoutMutation(
        FinisherType finisher)
    {
        Initialize();

        AttackResult attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session,
                finisher);

        var finisherResolver =
            new FinisherEffectResolver(
                new EffectResolver(
                    match,
                    controller));

        var definition =
            CreateFinisherValidationDefinition(finisher);

        try
        {
            int durabilityBefore =
                defender.Durability.CurrentDurability;

            var result =
                finisherResolver.ValidateFinisherActivation(
                    session,
                    attack,
                    definition);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    FinisherActivationValidationOutcome
                        .EligibleForResolution));

            Assert.That(
                result.Finisher,
                Is.EqualTo(finisher));

            Assert.That(
                result.SourcePlayerId,
                Is.EqualTo(attacker.PlayerId));

            Assert.That(
                result.OwnerId,
                Is.EqualTo(defender.PlayerId));

            Assert.That(
                result.Attack,
                Is.SameAs(attack));

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Null);

            Assert.That(
                attacker.Effects.ActiveFinisher,
                Is.Null);

            Assert.That(
                defender.Durability.CurrentDurability,
                Is.EqualTo(durabilityBefore));

            Assert.That(
                session.State,
                Is.EqualTo(
                    AttackChainResolutionState
                        .AwaitingFinalization));

            Assert.That(
                zones.GetZone(attack.CardInstanceId),
                Is.EqualTo(CardZone.Resolving));

            Assert.That(match.IsResolving, Is.True);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(AttackDefenseReaction.Block)]
    [TestCase(AttackDefenseReaction.PerfectBlock)]
    public void BlockedQualifiedFinisher_RemainsEligible(
        AttackDefenseReaction reaction)
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session,
                reaction: reaction);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            Assert.That(attack.IsContact, Is.True);
            Assert.That(attack.IsFinisherQualified, Is.True);

            var result =
                resolver.ValidateFinisherActivation(
                    session,
                    attack,
                    definition);

            Assert.That(
                result.IsEligibleForResolution,
                Is.True);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(AttackDefenseReaction.Evade)]
    [TestCase(AttackDefenseReaction.SideStep)]
    public void ForcedMissFinisher_IsNotQualified(
        AttackDefenseReaction reaction)
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session,
                reaction: reaction);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            Assert.That(attack.IsMiss, Is.True);

            var result =
                resolver.ValidateFinisherActivation(
                    session,
                    attack,
                    definition);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    FinisherActivationValidationOutcome
                        .NotQualified));
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void OrdinaryAttack_HasNoFinisherActivation()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0, damage: 1));

        var attack = ResolveControllerAttack(
            controller,
            session);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var result =
            resolver.ValidateFinisherActivation(
                session,
                attack,
                null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                FinisherActivationValidationOutcome
                    .NoFinisher));
    }

    [Test]
    public void StandaloneFinisher_IsNotQualified()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(
                1,
                accuracy: 0,
                assignedTier: AttackTier.Tier3,
                damage: 1,
                finisherType: FinisherType.Staggered));

        var attack = ResolveControllerAttack(
            controller,
            session);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            var result =
                resolver.ValidateFinisherActivation(
                    session,
                    attack,
                    definition);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    FinisherActivationValidationOutcome
                        .NotQualified));
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void QualifiedFinisher_DefeatedDefender_IsRejected()
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session,
                finishingDamage: 1000);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            Assert.That(attack.DefenderDefeated, Is.True);
            Assert.That(attack.IsFinisherQualified, Is.True);

            var result =
                resolver.ValidateFinisherActivation(
                    session,
                    attack,
                    definition);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    FinisherActivationValidationOutcome
                        .DefenderDefeated));

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Null);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void QualifiedFinisher_InvalidDefinition_IsRejected(
        bool useNull)
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Confused);

        try
        {
            var result =
                resolver.ValidateFinisherActivation(
                    session,
                    attack,
                    useNull ? null : definition);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    FinisherActivationValidationOutcome
                        .InvalidDefinition));

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Null);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void FinisherValidation_ForeignSession_IsRejected()
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var foreignSession =
            new AttackChainResolutionSession(
                session.Chain);

        var result =
            resolver.ValidateFinisherActivation(
                foreignSession,
                attack,
                null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                FinisherActivationValidationOutcome
                    .InvalidSession));
    }

    [Test]
    public void FinisherValidation_PreviousAttackResult_IsRejected()
    {
        Initialize();

        PrepareStandardFinisherForValidation(
            out AttackController controller,
            out AttackChainResolutionSession session);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        AttackResult previousAttack =
            session.FinalizedAttacks[0];

        var result =
            resolver.ValidateFinisherActivation(
                session,
                previousAttack,
                null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                FinisherActivationValidationOutcome
                    .InvalidAttackEvidence));
    }

    [Test]
    public void FinisherValidation_BeforeContact_IsRejected()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0));

        Assert.That(
            controller.TryBeginNextAttempt(
                session,
                0).Success,
            Is.True);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var result =
            resolver.ValidateFinisherActivation(
                session,
                null,
                null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                FinisherActivationValidationOutcome
                    .InvalidAttackState));
    }

    [Test]
    public void FinisherValidation_AttackNotResolving_IsRejected()
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        Assert.That(
            zones.TryTransferCard(
                attack.CardInstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile),
            Is.True);

        var result =
            resolver.ValidateFinisherActivation(
                session,
                attack,
                null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                FinisherActivationValidationOutcome
                    .InvalidCardZone));
    }

    [Test]
    public void FinisherValidation_OtherResolvingCard_IsRejected()
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var specialDefinition =
            ScriptableObject
                .CreateInstance<SpecialCardData>();

        try
        {
            zones.RegisterCard(
                new CardInstance(
                    1000,
                    defender.PlayerId,
                    specialDefinition),
                CardZone.Resolving);

            var result =
                resolver.ValidateFinisherActivation(
                    session,
                    attack,
                    null);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    FinisherActivationValidationOutcome
                        .OtherResolutionPending));
        }
        finally
        {
            Object.DestroyImmediate(specialDefinition);
        }
    }

    [Test]
    public void BurnOutQualifiedFinisher_IsEligible()
    {
        Initialize();

        var controller = CreateAttackController();

        var declared = controller.TryDeclareSequence(
            attacker.PlayerId,
            defender.PlayerId,
            new AttackSequenceSelection(
                new[]
                {
                    Register(
                        1,
                        cost: 0,
                        accuracy: 0,
                        assignedTier: AttackTier.Tier1,
                        damage: 1),
                    Register(
                        2,
                        cost: 0,
                        accuracy: 0,
                        assignedTier: AttackTier.Tier3,
                        damage: 1,
                        finisherType: FinisherType.Staggered)
                }),
            burnOutActive: true);

        Assert.That(declared.Success, Is.True);

        var session = declared.Session;

        var first = ResolveControllerAttack(
            controller,
            session);

        Assert.That(
            controller.TryFinalizeCurrentAttempt(
                session,
                first).CanContinue,
            Is.True);

        var begun =
            controller.TryBeginNextAttempt(
                session,
                1,
                burnOutActive: true);

        Assert.That(begun.Success, Is.True);

        var contact =
            controller.TryResolveContact(
                session,
                begun.Execution);

        Assert.That(contact.Success, Is.True);

        Assert.That(
            contact.Attack.FinisherQualification.Outcome,
            Is.EqualTo(
                FinisherQualificationOutcome
                    .BurnOutQualified));

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            var result =
                resolver.ValidateFinisherActivation(
                    session,
                    contact.Attack,
                    definition);

            Assert.That(
                result.IsEligibleForResolution,
                Is.True);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void CreatureQualifiedFinisher_IsEligible()
    {
        Initialize(
            FighterAbilityType.AttackTierSubstitution);

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(
                1,
                cost: 0,
                accuracy: 0,
                assignedTier: AttackTier.Tier1,
                damage: 1),
            Register(
                2,
                cost: 0,
                accuracy: 0,
                assignedTier: AttackTier.Tier2,
                eligibleTier: AttackTier.Tier3,
                requestSubstitution: true,
                damage: 1,
                finisherType: FinisherType.Staggered));

        var first = ResolveControllerAttack(
            controller,
            session);

        Assert.That(
            controller.TryFinalizeCurrentAttempt(
                session,
                first).CanContinue,
            Is.True);

        var attack = ResolveControllerAttack(
            controller,
            session);

        Assert.That(
            attack.FinisherQualification.Outcome,
            Is.EqualTo(
                FinisherQualificationOutcome
                    .CreatureQualified));

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            var result =
                resolver.ValidateFinisherActivation(
                    session,
                    attack,
                    definition);

            Assert.That(
                result.IsEligibleForResolution,
                Is.True);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }
}