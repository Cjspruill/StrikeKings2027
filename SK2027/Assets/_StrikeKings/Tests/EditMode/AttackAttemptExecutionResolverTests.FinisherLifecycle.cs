using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private FinisherEffectResolver CreateFinisherLifecycleResolver(
        AttackController controller)
    {
        return new FinisherEffectResolver(
            new EffectResolver(
                match,
                controller,
                gameplayRandomness));
    }

    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Rocked)]
    [TestCase(FinisherType.Dazed)]
    [TestCase(FinisherType.Winded)]
    public void FinisherLifecycle_QualifiedAttack_ResolvesAndFinalizes(
        FinisherType finisher)
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session,
                finisher);

        var resolver =
            CreateFinisherLifecycleResolver(controller);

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

            var result =
                resolver.TryResolveFinisherAndFinalizeAttack(
                    session,
                    attack,
                    definition);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    FinisherAttackFinalizationOutcome
                        .Finalized));

            Assert.That(result.Success, Is.True);

            Assert.That(result.WasFinalized, Is.True);

            Assert.That(
                result.WasFinisherResolved,
                Is.True);

            Assert.That(result.SequenceEnded, Is.True);

            Assert.That(
                zones.GetZone(attack.CardInstanceId),
                Is.EqualTo(CardZone.DiscardPile));

            Assert.That(
                session.TryGetFinisherEffectResolution(
                    2,
                    out FinisherEffectResolutionResult recorded),
                Is.True);

            Assert.That(recorded.Success, Is.True);

            if (definition.IsImmediate)
            {
                Assert.That(
                    defender.Effects.ActiveFinisher,
                    Is.Null);
            }
            else
            {
                Assert.That(
                    defender.Effects.ActiveFinisher.Finisher,
                    Is.EqualTo(finisher));
            }

            Assert.That(
                defender.HandCount,
                Is.EqualTo(
                    handBefore -
                    (finisher == FinisherType.Dazed ? 2 : 0)));

            Assert.That(
                defender.Energy.AvailableEnergy,
                Is.EqualTo(
                    energyBefore -
                    (finisher == FinisherType.Winded ? 2 : 0)));

            Assert.That(match.IsResolving, Is.False);

            Assert.That(
                resolver.IsFinalizingFinisherAttack,
                Is.False);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(AttackDefenseReaction.Evade)]
    [TestCase(AttackDefenseReaction.SideStep)]
    public void FinisherLifecycle_MissedAttack_FinalizesWithoutEffect(
        AttackDefenseReaction reaction)
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session,
                reaction: reaction);

        var resolver =
            CreateFinisherLifecycleResolver(controller);

        var result =
            resolver.TryResolveFinisherAndFinalizeAttack(
                session,
                attack);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                FinisherAttackFinalizationOutcome
                    .FinalizedWithoutFinisher));

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(
                FinisherActivationValidationOutcome
                    .NotQualified));

        Assert.That(
            result.WasFinisherResolved,
            Is.False);

        Assert.That(
            session.HasClaimedFinisherActivation(2),
            Is.False);

        Assert.That(
            defender.Effects.ActiveFinisher,
            Is.Null);

        Assert.That(
            zones.GetZone(attack.CardInstanceId),
            Is.EqualTo(CardZone.DiscardPile));

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void FinisherLifecycle_OrdinaryAttack_FinalizesNormally()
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
            CreateFinisherLifecycleResolver(controller);

        var result =
            resolver.TryResolveFinisherAndFinalizeAttack(
                session,
                attack);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                FinisherAttackFinalizationOutcome
                    .FinalizedWithoutFinisher));

        Assert.That(
            result.Validation.Outcome,
            Is.EqualTo(
                FinisherActivationValidationOutcome
                    .NoFinisher));

        Assert.That(
            session.HasClaimedFinisherActivation(0),
            Is.False);

        Assert.That(
            zones.GetZone(attack.CardInstanceId),
            Is.EqualTo(CardZone.DiscardPile));

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void FinisherLifecycle_DefeatedDefender_FinalizesWithoutEffect()
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session,
                finishingDamage: 1000);

        var resolver =
            CreateFinisherLifecycleResolver(controller);

        Assert.That(attack.DefenderDefeated, Is.True);

        var result =
            resolver.TryResolveFinisherAndFinalizeAttack(
                session,
                attack);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                FinisherAttackFinalizationOutcome
                    .FinalizedWithoutFinisher));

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

        Assert.That(result.SequenceEnded, Is.True);

        Assert.That(match.IsResolving, Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void FinisherLifecycle_InvalidDefinition_BlocksFinalization(
        bool useNull)
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session);

        var resolver =
            CreateFinisherLifecycleResolver(controller);

        var incorrect =
            CreateFinisherValidationDefinition(
                FinisherType.Confused);

        var correct =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            var rejected =
                resolver.TryResolveFinisherAndFinalizeAttack(
                    session,
                    attack,
                    useNull ? null : incorrect);

            Assert.That(
                rejected.Outcome,
                Is.EqualTo(
                    FinisherAttackFinalizationOutcome
                        .ValidationRejected));

            Assert.That(
                rejected.Validation.Outcome,
                Is.EqualTo(
                    FinisherActivationValidationOutcome
                        .InvalidDefinition));

            Assert.That(
                rejected.WasFinalized,
                Is.False);

            Assert.That(
                session.HasClaimedFinisherActivation(2),
                Is.False);

            Assert.That(
                zones.GetZone(attack.CardInstanceId),
                Is.EqualTo(CardZone.Resolving));

            Assert.That(match.IsResolving, Is.True);

            var corrected =
                resolver.TryResolveFinisherAndFinalizeAttack(
                    session,
                    attack,
                    correct);

            Assert.That(corrected.Success, Is.True);

            Assert.That(
                corrected.WasFinisherResolved,
                Is.True);

            Assert.That(match.IsResolving, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(incorrect);
            Object.DestroyImmediate(correct);
        }
    }

    [Test]
    public void FinisherLifecycle_DelayedFinalization_DoesNotRepeatEffect()
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session);

        var resolver =
            CreateFinisherLifecycleResolver(controller);

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        var specialDefinition =
            ScriptableObject
                .CreateInstance<SpecialCardData>();

        try
        {
            var first =
                resolver.TryResolveFinisherEffect(
                    session,
                    attack,
                    definition);

            Assert.That(first.Success, Is.True);

            var instance =
                defender.Effects.ActiveFinisher;

            var extra = new CardInstance(
                1000,
                defender.PlayerId,
                specialDefinition);

            zones.RegisterCard(
                extra,
                CardZone.Resolving);

            var delayed =
                resolver.TryResolveFinisherAndFinalizeAttack(
                    session,
                    attack,
                    definition);

            Assert.That(
                delayed.Outcome,
                Is.EqualTo(
                    FinisherAttackFinalizationOutcome
                        .ValidationRejected));

            Assert.That(
                delayed.Validation.Outcome,
                Is.EqualTo(
                    FinisherActivationValidationOutcome
                        .OtherResolutionPending));

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.SameAs(instance));

            Assert.That(
                zones.TryTransferCard(
                    extra.InstanceId,
                    CardZone.Resolving,
                    CardZone.DiscardPile),
                Is.True);

            // The recorded effect is sufficient.
            // A second effect definition is unnecessary.

            var retried =
                resolver.TryResolveFinisherAndFinalizeAttack(
                    session,
                    attack);

            Assert.That(retried.Success, Is.True);

            Assert.That(
                retried.WasFinisherResolved,
                Is.True);

            Assert.That(
                defender.Effects.ActiveFinisher,
                Is.SameAs(instance));

            Assert.That(
                retried.FinisherResolution.Value
                    .EffectResolution.Value.Instance,
                Is.SameAs(instance));

            Assert.That(match.IsResolving, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(definition);
            Object.DestroyImmediate(specialDefinition);
        }
    }

    [Test]
    public void FinisherLifecycle_PendingClaim_WaitsForResolution()
    {
        Initialize();

        var attack =
            PrepareStandardFinisherForValidation(
                out AttackController controller,
                out AttackChainResolutionSession session);

        var resolver =
            CreateFinisherLifecycleResolver(controller);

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

            var pending =
                resolver.TryResolveFinisherAndFinalizeAttack(
                    session,
                    attack,
                    definition);

            Assert.That(
                pending.Outcome,
                Is.EqualTo(
                    FinisherAttackFinalizationOutcome
                        .FinisherResolutionPending));

            Assert.That(
                pending.WasFinalized,
                Is.False);

            Assert.That(match.IsResolving, Is.True);

            session.RecordFinisherEffectResolution(
                attack,
                new FinisherEffectResolutionResult(
                    FinisherEffectResolutionOutcome
                        .EffectRejected,
                    validation,
                    new EffectResolutionResult(
                        EffectResolutionOutcome.SlotRejected)));

            var failed =
                resolver.TryResolveFinisherAndFinalizeAttack(
                    session,
                    attack,
                    definition);

            Assert.That(
                failed.Outcome,
                Is.EqualTo(
                    FinisherAttackFinalizationOutcome
                        .FinalizedWithUnsuccessfulFinisher));

            Assert.That(failed.Success, Is.False);

            Assert.That(
                failed.WasFinalized,
                Is.True);

            Assert.That(
                failed.WasFinisherResolved,
                Is.False);

            Assert.That(
                zones.GetZone(attack.CardInstanceId),
                Is.EqualTo(CardZone.DiscardPile));

            Assert.That(match.IsResolving, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void FinisherLifecycle_BurnOutFinisher_ContinuesSequence()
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
                        damage: 1)
                }),
            burnOutActive: true);

        Assert.That(declared.Success, Is.True);

        var session = declared.Session;

        var resolver =
            CreateFinisherLifecycleResolver(controller);

        var definition =
            CreateFinisherValidationDefinition(
                FinisherType.Staggered);

        try
        {
            var first =
                ResolveControllerAttack(
                    controller,
                    session);

            var firstFinalized =
                resolver.TryResolveFinisherAndFinalizeAttack(
                    session,
                    first);

            Assert.That(firstFinalized.Success, Is.True);

            Assert.That(firstFinalized.CanContinue, Is.True);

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

            var secondFinalized =
                resolver.TryResolveFinisherAndFinalizeAttack(
                    session,
                    contact.Attack,
                    definition);

            Assert.That(
                secondFinalized.Success,
                Is.True);

            Assert.That(
                secondFinalized.WasFinisherResolved,
                Is.True);

            Assert.That(
                secondFinalized.CanContinue,
                Is.True);

            Assert.That(
                session.State,
                Is.EqualTo(
                    AttackChainResolutionState.Ready));

            Assert.That(
                zones.GetZone(2),
                Is.EqualTo(CardZone.DiscardPile));

            Assert.That(
                zones.GetZone(3),
                Is.EqualTo(CardZone.CommittedAttack));

            Assert.That(
                defender.Effects.ActiveFinisher.Finisher,
                Is.EqualTo(FinisherType.Staggered));

            Assert.That(match.IsResolving, Is.True);

            var third =
                controller.TryBeginNextAttempt(
                    session,
                    2,
                    burnOutActive: true);

            Assert.That(third.Success, Is.True);

            var thirdContact =
                controller.TryResolveContact(
                    session,
                    third.Execution);

            Assert.That(thirdContact.Success, Is.True);

            var completed =
                resolver.TryResolveFinisherAndFinalizeAttack(
                    session,
                    thirdContact.Attack);

            Assert.That(completed.Success, Is.True);

            Assert.That(completed.SequenceEnded, Is.True);

            Assert.That(match.IsResolving, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }
}