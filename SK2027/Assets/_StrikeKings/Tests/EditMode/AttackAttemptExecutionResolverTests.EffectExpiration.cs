using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;
using UnityEngine;

public partial class AttackAttemptExecutionResolverTests
{
    private readonly List<EffectData>
        expirationEffectDefinitions =
            new List<EffectData>();

    [TearDown]
    public void DestroyExpirationEffectDefinitions()
    {
        foreach (EffectData definition in
                 expirationEffectDefinitions)
        {
            UnityEngine.Object.DestroyImmediate(
                definition);
        }

        expirationEffectDefinitions.Clear();
    }

    private EffectData CreateExpirationDefinition(
        SpecialType special)
    {
        var definition =
            ScriptableObject.CreateInstance<EffectData>();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        expirationEffectDefinitions.Add(definition);

        Assert.IsTrue(definition.IsValidDefinition);

        return definition;
    }

    private EffectInstance InstallProtectedBiteDown(
        AttackChainResolutionSession session)
    {
        var instance = new EffectInstance(
            500,
            defender.PlayerId,
            defender.PlayerId,
            CreateExpirationDefinition(
                SpecialType.BiteDown),
            match.TurnNumber,
            match.RoundNumber);

        Assert.IsTrue(
            instance.TryBindProtectedChain(
                defender.PlayerId,
                match.TurnNumber,
                match.RoundNumber,
                session.Chain.SequenceId,
                session.Chain.ActiveChainId.Value));

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            defender.Effects.TryApplyEffect(instance));

        return instance;
    }

    [TestCase(
        SpecialType.Evade,
        AttackDefenseReaction.Evade)]
    [TestCase(
        SpecialType.Block,
        AttackDefenseReaction.Block)]
    [TestCase(
        SpecialType.PerfectBlock,
        AttackDefenseReaction.PerfectBlock)]
    public void AttackExpiration_ExpiresDefensiveSpecial(
        SpecialType special,
        AttackDefenseReaction reaction)
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0));

        var begun =
            controller.TryBeginNextAttempt(
                session,
                0);

        Assert.IsTrue(begun.Success);

        EffectResolutionResult applied =
            effects.TryResolveDefenseEffect(
                defender.PlayerId,
                CreateExpirationDefinition(special),
                session,
                begun.Execution);

        Assert.IsTrue(applied.Success);

        var contact =
            controller.TryResolveContact(
                session,
                begun.Execution,
                defenseReaction: reaction);

        Assert.IsTrue(contact.Success);

        // Contact resolution alone cannot expire the effect.
        Assert.IsFalse(
            effects.TryExpireFinalizedAttackEffects(
                session,
                contact.Attack,
                out _,
                out _));

        Assert.IsTrue(applied.Instance.IsActive);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                contact.Attack).Success);

        Assert.IsTrue(
            effects.TryExpireFinalizedAttackEffects(
                session,
                contact.Attack,
                out EffectExpirationResult expiration,
                out _));

        Assert.AreSame(
            applied.Instance,
            expiration.ExpiredSpecial);

        Assert.IsTrue(applied.Instance.IsExpired);

        Assert.IsNull(defender.Effects.ActiveSpecial);

        // Duplicate expiration does not remove another effect.
        Assert.IsTrue(
            effects.TryExpireFinalizedAttackEffects(
                session,
                contact.Attack,
                out EffectExpirationResult duplicate,
                out _));

        Assert.AreEqual(0, duplicate.ExpiredCount);
    }

    [Test]
    public void AttackExpiration_SideStep_RemainsActive()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0));

        var begun =
            controller.TryBeginNextAttempt(
                session,
                0);

        Assert.IsTrue(begun.Success);

        EffectResolutionResult applied =
            effects.TryResolveDefenseEffect(
                defender.PlayerId,
                CreateExpirationDefinition(
                    SpecialType.SideStep),
                session,
                begun.Execution);

        Assert.IsTrue(applied.Success);

        var contact =
            controller.TryResolveContact(
                session,
                begun.Execution,
                defenseReaction:
                    AttackDefenseReaction.SideStep);

        Assert.IsTrue(contact.Success);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                contact.Attack).Success);

        Assert.IsTrue(
            effects.TryExpireFinalizedAttackEffects(
                session,
                contact.Attack,
                out EffectExpirationResult attackExpiration,
                out EffectExpirationResult chainExpiration));

        Assert.AreEqual(
            0,
            attackExpiration.ExpiredCount);

        Assert.AreEqual(
            0,
            chainExpiration.ExpiredCount);

        Assert.IsTrue(applied.Instance.IsActive);

        Assert.AreSame(
            applied.Instance,
            defender.Effects.ActiveSpecial);
    }

    [Test]
    public void ChainExpiration_OpenChain_PreservesBiteDown()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        var session =
            DeclareControllerSequence(
                controller,
                Register(
                    1,
                    accuracy: 0,
                    damage: 1),
                Register(
                    2,
                    accuracy: 0,
                    damage: 1,
                    assignedTier: AttackTier.Tier2));

        EffectInstance biteDown =
            InstallProtectedBiteDown(session);

        AttackResult first =
            ResolveControllerAttack(
                controller,
                session);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                first).CanContinue);

        Assert.IsTrue(
            effects.TryExpireFinalizedAttackEffects(
                session,
                first,
                out _,
                out EffectExpirationResult firstExpiration));

        Assert.AreEqual(
            0,
            firstExpiration.ExpiredCount);

        Assert.IsTrue(biteDown.IsActive);

        AttackResult second =
            ResolveControllerAttack(
                controller,
                session);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                second).SequenceCompleted);

        Assert.IsTrue(
            effects.TryExpireFinalizedAttackEffects(
                session,
                second,
                out _,
                out EffectExpirationResult secondExpiration));

        Assert.AreSame(
            biteDown,
            secondExpiration.ExpiredSpecial);

        Assert.IsTrue(biteDown.IsExpired);
    }

    [Test]
    public void ChainExpiration_Miss_ExpiresBiteDown()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 3),
                Register(2, accuracy: 0));

        EffectInstance biteDown =
            InstallProtectedBiteDown(session);

        AttackResult attack =
            ResolveControllerAttack(
                controller,
                session,
                effectRollModifier: -100);

        Assert.IsTrue(attack.IsMiss);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                attack).CanContinue);

        Assert.IsFalse(session.Chain.HasActiveChain);

        Assert.IsTrue(
            effects.TryExpireFinalizedAttackEffects(
                session,
                attack,
                out _,
                out EffectExpirationResult expiration));

        Assert.AreSame(
            biteDown,
            expiration.ExpiredSpecial);

        Assert.IsTrue(biteDown.IsExpired);

        Assert.IsTrue(
            controller.TryInterruptSequence(
                session,
                1).Success);
    }

    [Test]
    public void CleanupExpiration_Interruption_ExpiresBiteDown()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0),
                Register(
                    2,
                    accuracy: 0,
                    assignedTier: AttackTier.Tier2));

        EffectInstance biteDown =
            InstallProtectedBiteDown(session);

        AttackResult first =
            ResolveControllerAttack(
                controller,
                session);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                first).CanContinue);

        Assert.IsTrue(
            effects.TryExpireFinalizedAttackEffects(
                session,
                first,
                out _,
                out _));

        Assert.IsTrue(biteDown.IsActive);

        var interrupted =
            controller.TryInterruptSequence(
                session,
                1);

        Assert.IsTrue(interrupted.Success);

        Assert.IsTrue(
            effects.TryExpireSequenceCleanupEffects(
                session,
                interrupted.SequenceResult,
                out EffectExpirationResult expiration));

        Assert.AreSame(
            biteDown,
            expiration.ExpiredSpecial);

        Assert.IsTrue(biteDown.IsExpired);

        Assert.IsTrue(
            effects.TryExpireSequenceCleanupEffects(
                session,
                interrupted.SequenceResult,
                out EffectExpirationResult duplicate));

        Assert.AreEqual(0, duplicate.ExpiredCount);
    }

    [Test]
    public void CleanupExpiration_InsufficientEnergy_ExpiresBiteDown()
    {
        Initialize(availableEnergy: 2);

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, cost: 1, accuracy: 0),
                Register(2, cost: 1, accuracy: 0));

        // Simulate energy becoming unavailable after a valid commitment.
        Assert.That(attacker.ResourceResolver.TrySpendEnergy(1).Success, Is.True);

        EffectInstance biteDown =
            InstallProtectedBiteDown(session);

        AttackResult first =
            ResolveControllerAttack(
                controller,
                session);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                first).CanContinue);

        Assert.IsTrue(biteDown.IsActive);

        var next =
            controller.TryBeginNextAttempt(
                session,
                1);

        Assert.IsFalse(next.Success);

        Assert.IsTrue(
            effects.TryExpireSequenceCleanupEffects(
                session,
                session.SequenceResult,
                out EffectExpirationResult expiration));

        Assert.AreSame(
            biteDown,
            expiration.ExpiredSpecial);

        Assert.IsTrue(biteDown.IsExpired);
    }

    [Test]
    public void AttackExpiration_PreviousAttempt_IsRejected()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0),
                Register(
                    2,
                    accuracy: 0,
                    assignedTier: AttackTier.Tier2));

        AttackResult first =
            ResolveControllerAttack(
                controller,
                session);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                first).CanContinue);

        AttackResult second =
            ResolveControllerAttack(
                controller,
                session);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                second).SequenceCompleted);

        Assert.IsFalse(
            effects.TryExpireFinalizedAttackEffects(
                session,
                first,
                out _,
                out _));
    }

    [Test]
    public void AttackExpiration_ForeignSession_IsRejected()
    {
        Initialize();

        AttackController original =
            CreateAttackController();

        AttackController foreign =
            CreateAttackController();

        var effects =
            new EffectResolver(match, foreign);

        var session =
            DeclareControllerSequence(
                original,
                Register(1, accuracy: 0));

        AttackResult attack =
            ResolveControllerAttack(
                original,
                session);

        Assert.IsTrue(
            original.TryFinalizeCurrentAttempt(
                session,
                attack).Success);

        Assert.IsFalse(
            effects.TryExpireFinalizedAttackEffects(
                session,
                attack,
                out _,
                out _));
    }

    [Test]
    public void CleanupExpiration_AlreadyClosedChain_IsNoOp()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0));

        AttackResult attack =
            ResolveControllerAttack(
                controller,
                session);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                attack).SequenceCompleted);

        Assert.IsTrue(
            effects.TryExpireSequenceCleanupEffects(
                session,
                session.SequenceResult,
                out EffectExpirationResult expiration));

        Assert.AreEqual(0, expiration.ExpiredCount);
    }

    [Test]
    public void AttackExpiration_DefeatedDefender_AllowsExpiration()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        var session =
            DeclareControllerSequence(
                controller,
                Register(
                    1,
                    accuracy: 0,
                    damage: 10000));

        var begun =
            controller.TryBeginNextAttempt(
                session,
                0);

        Assert.IsTrue(begun.Success);

        EffectResolutionResult applied =
            effects.TryResolveDefenseEffect(
                defender.PlayerId,
                CreateExpirationDefinition(
                    SpecialType.Block),
                session,
                begun.Execution);

        Assert.IsTrue(applied.Success);

        var contact =
            controller.TryResolveContact(
                session,
                begun.Execution,
                defenseReaction:
                    AttackDefenseReaction.Block);

        Assert.IsTrue(contact.Success);
        Assert.IsTrue(contact.Attack.DefenderDefeated);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                contact.Attack).Success);

        Assert.IsTrue(
            effects.TryExpireFinalizedAttackEffects(
                session,
                contact.Attack,
                out EffectExpirationResult expiration,
                out _));

        Assert.AreSame(
            applied.Instance,
            expiration.ExpiredSpecial);

        Assert.IsTrue(applied.Instance.IsExpired);
    }
}
