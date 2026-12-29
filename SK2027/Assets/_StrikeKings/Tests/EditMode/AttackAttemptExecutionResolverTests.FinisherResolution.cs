using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Confused)]
    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    [TestCase(FinisherType.Rocked)]
    [TestCase(FinisherType.Stunned)]
    public void QualifiedFinisher_ResolvesOnDefender(
        FinisherType finisher)
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session,
                finisher);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var definition =
            CreateFinisherValidationDefinition(finisher);

        try
        {
            var result =
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    definition);

            Assert.That(result.Success, Is.True);

            Assert.That(result.WasClaimed, Is.True);

            Assert.That(
                result.HasCommittedActivation,
                Is.True);

            Assert.That(
                result.EffectResolution.Value.SlotOutcome,
                Is.EqualTo(
                    EffectSlotChangeOutcome.Applied));

            var instance =
                result.EffectResolution.Value.Instance;

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.SameAs(instance));

            Assert.That(
                instance.Finisher,
                Is.EqualTo(finisher));

            Assert.That(
                instance.SourcePlayerId,
                Is.EqualTo(attacker.PlayerId));

            Assert.That(
                instance.OwnerId,
                Is.EqualTo(defender.PlayerId));

            Assert.That(
                attacker.Effects.ActiveFinisher,
                Is.Null);

            Assert.That(
                session.HasClaimedFinisherActivation(2),
                Is.True);

            Assert.That(
                session.TryGetFinisherEffectResolution(
                    2,
                    out FinisherEffectResolutionResult recorded),
                Is.True);

            Assert.That(recorded.Success, Is.True);

            Assert.That(
                recorded.EffectResolution.Value.Instance,
                Is.SameAs(instance));

            Assert.That(
                session.IsCurrentFinisherActivationInProgress,
                Is.False);

            Assert.That(
                resolver.IsResolvingFinisher,
                Is.False);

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
    public void BlockedFinisher_ResolvesNormally(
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
            var result =
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    definition);

            Assert.That(result.Success, Is.True);

            Assert.That(
                defender.Effects.ActiveFinisher.Finisher,
                Is.EqualTo(FinisherType.Staggered));
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Finisher_DuplicateActivation_IsRejected(
        bool useDifferentResolver)
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session);

        var effects =
            new EffectResolver(match, controller);

        var original =
            new FinisherEffectResolver(effects);

        var duplicateResolver =
            useDifferentResolver
                ? new FinisherEffectResolver(effects)
                : original;

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            var first =
                original.TryResolveFinisherEffect(
                    session,
                    attack,
                    definition);

            Assert.That(first.Success, Is.True);

            var instance =
                defender.Effects.ActiveFinisher;

            var duplicate =
                duplicateResolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    definition);

            Assert.That(
                duplicate.Outcome,
                Is.EqualTo(
                    FinisherEffectResolutionOutcome
                        .AlreadyClaimed));

            Assert.That(
                duplicate.WasClaimed,
                Is.False);

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.SameAs(instance));
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Finisher_InvalidDefinition_DoesNotConsumeClaim(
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

        var incorrect =
            CreateFinisherValidationDefinition(
                FinisherType.Confused);

        var correct =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            var rejected =
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    useNull ? null : incorrect);

            Assert.That(
                rejected.Outcome,
                Is.EqualTo(
                    FinisherEffectResolutionOutcome
                        .ValidationRejected));

            Assert.That(
                session.HasClaimedFinisherActivation(2),
                Is.False);

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Null);

            Assert.That(
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    correct).Success,
                Is.True);
        }
        finally
        {
            Object.DestroyImmediate(incorrect);
            Object.DestroyImmediate(correct);
        }
    }

    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Confused)]
    public void Finisher_ExistingFinisher_RefreshesOrReplaces(
        FinisherType existingFinisher)
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session);

        var effects =
            new EffectResolver(match, controller);

        var resolver =
            new FinisherEffectResolver(effects);

        var existing =
            CreateFinisherValidationDefinition(
                existingFinisher);

        var incoming =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            var applied =
                effects.TryResolvePersistentEffect(
                    attacker.PlayerId,
                    defender.PlayerId,
                    existing,
                    match.TurnNumber,
                    match.RoundNumber);

            Assert.That(applied.Success, Is.True);

            var result =
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    incoming);

            Assert.That(result.Success, Is.True);

            EffectSlotChangeOutcome expected =
                existingFinisher == FinisherType.Staggered

                    ? EffectSlotChangeOutcome.Refreshed

                    : EffectSlotChangeOutcome.Replaced;

            Assert.That(
                result.EffectResolution.Value.SlotOutcome,
                Is.EqualTo(expected));

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.SameAs(
                    result.EffectResolution.Value.Instance));

            Assert.That(
                defender.Effects.ActiveFinisher.Finisher,
                Is.EqualTo(FinisherType.Staggered));
        }
        finally
        {
            Object.DestroyImmediate(existing);
            Object.DestroyImmediate(incoming);
        }
    }

    [Test]
    public void Finisher_ActiveSpecial_RemainsUnaffected()
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session);

        var effects =
            new EffectResolver(match, controller);

        var resolver =
            new FinisherEffectResolver(effects);

        var specialDefinition =
            ScriptableObject.CreateInstance<EffectData>();

        var finisherDefinition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            var serialized =
                new SerializedObject(specialDefinition);

            serialized.FindProperty("specialType")
                .intValue = (int)SpecialType.BiteDown;

            serialized.ApplyModifiedPropertiesWithoutUndo();

            var special =
                effects.TryResolvePersistentEffect(
                    defender.PlayerId,
                    defender.PlayerId,
                    specialDefinition,
                    match.TurnNumber,
                    match.RoundNumber);

            Assert.That(special.Success, Is.True);

            var result =
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    finisherDefinition);

            Assert.That(result.Success, Is.True);

            Assert.That(
                defender.Effects.ActiveSpecial,
                Is.SameAs(special.Instance));

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.SameAs(
                    result.EffectResolution.Value.Instance));
        }
        finally
        {
            Object.DestroyImmediate(specialDefinition);
            Object.DestroyImmediate(finisherDefinition);
        }
    }

    [Test]
    public void Finisher_MissedAttack_DoesNotConsumeClaim()
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session,
                reaction: AttackDefenseReaction.Evade);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            var result =
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    definition);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    FinisherEffectResolutionOutcome
                        .ValidationRejected));

            Assert.That(
                result.Validation.Outcome,
                Is.EqualTo(
                    FinisherActivationValidationOutcome
                        .NotQualified));

            Assert.That(
                session.HasClaimedFinisherActivation(2),
                Is.False);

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
    public void Finisher_DefeatedDefender_DoesNotConsumeClaim()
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
            var result =
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    definition);

            Assert.That(
                result.Validation.Outcome,
                Is.EqualTo(
                    FinisherActivationValidationOutcome
                        .DefenderDefeated));

            Assert.That(
                session.HasClaimedFinisherActivation(2),
                Is.False);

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
    public void Finisher_OutstandingClaim_BlocksAttackFinalization()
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
                FinisherType.Staggered);

        try
        {
            var validation =
                resolver.ValidateFinisherActivation(
                    session,
                    attack,
                    definition);

            Assert.That(
                validation.IsEligibleForResolution,
                Is.True);

            Assert.That(
                session.TryClaimFinisherActivation(attack),
                Is.True);

            Assert.That(
                session.IsCurrentFinisherActivationInProgress,
                Is.True);

            var pending =
                controller.TryFinalizeCurrentAttempt(
                    session,
                    attack);

            Assert.That(
                pending.Outcome,
                Is.EqualTo(
                    AttackChainFinalizationOutcome
                        .FinalizationPending));

            Assert.That(
                zones.GetZone(attack.CardInstanceId),
                Is.EqualTo(CardZone.Resolving));

            Assert.That(match.IsResolving, Is.True);

            // Simulate completion of a failed effect
            // after its activation claim was acquired.

            session.RecordFinisherEffectResolution(
                attack,
                new FinisherEffectResolutionResult(
                    FinisherEffectResolutionOutcome
                        .EffectRejected,
                    validation,
                    new EffectResolutionResult(
                        EffectResolutionOutcome
                            .SlotRejected)));

            Assert.That(
                session.IsCurrentFinisherActivationInProgress,
                Is.False);

            var repeated =
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    definition);

            Assert.That(
                repeated.Outcome,
                Is.EqualTo(
                    FinisherEffectResolutionOutcome
                        .AlreadyClaimed));

            Assert.That(
                controller.TryFinalizeCurrentAttempt(
                    session,
                    attack).Success,
                Is.True);

            Assert.That(match.IsResolving, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void BurnOut_MultipleQualifiedAttempts_ResolveIndependently()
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
                        finisherType: FinisherType.Staggered),
                    Register(
                        3,
                        cost: 0,
                        accuracy: 0,
                        assignedTier: AttackTier.Tier3,
                        damage: 1,
                        finisherType: FinisherType.Rocked)
                }),
            burnOutActive: true);

        Assert.That(declared.Success, Is.True);

        var session = declared.Session;

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(match, controller));

        var staggered =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        var rocked =
            CreateFinisherValidationDefinition(
                FinisherType.Rocked);

        try
        {
            var first = ResolveControllerAttack(
                controller,
                session);

            Assert.That(
                controller.TryFinalizeCurrentAttempt(
                    session,
                    first).CanContinue,
                Is.True);

            for (int i = 1; i < 3; i++)
            {
                var begun =
                    controller.TryBeginNextAttempt(
                        session,
                        i,
                        burnOutActive: true);

                Assert.That(begun.Success, Is.True);

                var contact =
                    controller.TryResolveContact(
                        session,
                        begun.Execution);

                Assert.That(contact.Success, Is.True);

                Assert.That(
                    contact.Attack
                        .FinisherQualification.Outcome,
                    Is.EqualTo(
                        FinisherQualificationOutcome
                            .BurnOutQualified));

                var result =
                    resolver.TryResolveFinisherEffect(
                        session,
                        contact.Attack,
                        i == 1 ? staggered : rocked);

                Assert.That(result.Success, Is.True);

                Assert.That(
                    session.HasClaimedFinisherActivation(i),
                    Is.True);

                Assert.That(
                    controller.TryFinalizeCurrentAttempt(
                        session,
                        contact.Attack).Success,
                    Is.True);
            }

            Assert.That(
                session.TryGetFinisherEffectResolution(
                    1,
                    out FinisherEffectResolutionResult previous),
                Is.True);

            Assert.That(
                session.TryGetFinisherEffectResolution(
                    2,
                    out FinisherEffectResolutionResult latest),
                Is.True);

            Assert.That(
                previous.Finisher,
                Is.EqualTo(FinisherType.Staggered));

            Assert.That(
                latest.Finisher,
                Is.EqualTo(FinisherType.Rocked));

            Assert.That(
                defender.Effects.ActiveFinisher.Finisher,
                Is.EqualTo(FinisherType.Rocked));

            Assert.That(match.IsResolving, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(staggered);
            Object.DestroyImmediate(rocked);
        }


    }

    [TestCase(FinisherType.Dazed)]
    [TestCase(FinisherType.Winded)]
    public void QualifiedImmediateFinisher_ResolvesOnDefender(
    FinisherType finisher)
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session,
                finisher);

        var resolver =
            new FinisherEffectResolver(
                new EffectResolver(
                    match,
                    controller,
                    gameplayRandomness));

        var definition =
            CreateFinisherValidationDefinition(finisher);

        try
        {
            for (int i = 0; i < 3; i++)
            {
                zones.RegisterCard(
                    new CardInstance(
                        300 + i,
                        defender.PlayerId,
                        energyDefinition),
                    CardZone.Hand);

                zones.RegisterCard(
                    new CardInstance(
                        400 + i,
                        defender.PlayerId,
                        energyDefinition),
                    CardZone.Energy);
            }

            int handBefore = defender.HandCount;

            int energyBefore =
                defender.Energy.AvailableEnergy;

            int discardBefore = defender.DiscardCount;

            var result =
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    definition);

            Assert.That(
                result.Success,
                Is.True,
                result.Outcome.ToString());

            Assert.That(result.WasClaimed, Is.True);

            Assert.That(
                result.HasCommittedActivation,
                Is.True);

            int expectedHand =
                finisher == FinisherType.Dazed
                    ? handBefore - 2
                    : handBefore;

            int expectedEnergy =
                finisher == FinisherType.Winded
                    ? energyBefore - 2
                    : energyBefore;

            Assert.That(
                defender.HandCount,
                Is.EqualTo(expectedHand));

            Assert.That(
                defender.Energy.AvailableEnergy,
                Is.EqualTo(expectedEnergy));

            Assert.That(
                defender.DiscardCount,
                Is.EqualTo(discardBefore + 2));

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.Null);

            Assert.That(
                session.HasClaimedFinisherActivation(2),
                Is.True);

            Assert.That(
                session.TryGetFinisherEffectResolution(
                    2,
                    out FinisherEffectResolutionResult recorded),
                Is.True);

            Assert.That(recorded.Success, Is.True);

            Assert.That(
                session.IsCurrentFinisherActivationInProgress,
                Is.False);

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
}