using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private EffectInstance ArmBiteDown(
        EffectResolver effects)
    {
        EffectResolutionResult result =
            effects.TryResolvePersistentEffect(
                defender.PlayerId,
                defender.PlayerId,
                CreateExpirationDefinition(
                    SpecialType.BiteDown),
                match.TurnNumber,
                match.RoundNumber);

        Assert.IsTrue(result.Success);

        Assert.IsNotNull(result.Instance);

        Assert.IsFalse(
            result.Instance.HasProtectedChain);

        return result.Instance;
    }

    private static DefenseEffectModifiers PrepareDefense(
        EffectResolver effects,
        AttackChainResolutionSession session,
        AttackAttemptExecution execution)
    {
        Assert.IsTrue(
            effects.TryPrepareDefenseEffectModifiers(
                session,
                execution,
                out DefenseEffectModifiers modifiers));

        return modifiers;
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
    [TestCase(
        SpecialType.SideStep,
        AttackDefenseReaction.SideStep)]
    public void DefenseConsumption_ConsumesResolvedReaction(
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
            controller.TryBeginNextAttempt(session, 0);

        Assert.IsTrue(begun.Success);

        EffectResolutionResult applied =
            effects.TryResolveDefenseEffect(
                defender.PlayerId,
                CreateExpirationDefinition(special),
                session,
                begun.Execution);

        Assert.IsTrue(applied.Success);

        DefenseEffectModifiers modifiers =
            PrepareDefense(
                effects,
                session,
                begun.Execution);

        Assert.AreEqual(
            reaction,
            modifiers.Reaction);

        Assert.AreSame(
            applied.Instance,
            modifiers.DefenseEffect);

        Assert.IsFalse(
            applied.Instance.HasConsumedDefenseUse);

        var resolved =
            controller.TryResolveContact(
                session,
                begun.Execution,
                defenseReaction: modifiers.Reaction);

        Assert.IsTrue(resolved.Success);

        Assert.IsTrue(
            effects.TryConsumeResolvedDefenseEffect(
                session,
                resolved.Attack,
                applied.Instance));

        Assert.IsTrue(
            applied.Instance.HasConsumedDefenseUse);

        Assert.IsFalse(
            effects.TryConsumeResolvedDefenseEffect(
                session,
                resolved.Attack,
                applied.Instance));

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                resolved.Attack).Success);

        Assert.IsTrue(
            effects.TryExpireFinalizedAttackEffects(
                session,
                resolved.Attack,
                out _,
                out _));

        if (special == SpecialType.SideStep)
        {
            Assert.IsTrue(applied.Instance.IsActive);

            Assert.IsFalse(
                applied.Instance.HasConsumedSingleUse);
        }
        else
        {
            Assert.IsTrue(applied.Instance.IsExpired);
        }
    }

    [TestCase(SpecialType.Block)]
    [TestCase(SpecialType.SideStep)]
    public void DefenseConsumption_UnappliedReaction_IsRejected(
        SpecialType special)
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
            controller.TryBeginNextAttempt(session, 0);

        Assert.IsTrue(begun.Success);

        EffectResolutionResult applied =
            effects.TryResolveDefenseEffect(
                defender.PlayerId,
                CreateExpirationDefinition(special),
                session,
                begun.Execution);

        Assert.IsTrue(applied.Success);

        // Deliberately omit the prepared defense reaction.
        var resolved =
            controller.TryResolveContact(
                session,
                begun.Execution,
                defenseReaction:
                    AttackDefenseReaction.None);

        Assert.IsTrue(resolved.Success);

        Assert.IsFalse(
            effects.TryConsumeResolvedDefenseEffect(
                session,
                resolved.Attack,
                applied.Instance));

        Assert.IsFalse(
            applied.Instance.HasConsumedDefenseUse);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                resolved.Attack).Success);
    }

    [Test]
    public void DefensePreparation_NoEffect_ReturnsNeutralModifiers()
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
            controller.TryBeginNextAttempt(session, 0);

        Assert.IsTrue(begun.Success);

        DefenseEffectModifiers modifiers =
            PrepareDefense(
                effects,
                session,
                begun.Execution);

        Assert.IsFalse(modifiers.HasDefenseReaction);

        Assert.IsFalse(modifiers.BiteDownAuthorized);

        Assert.AreEqual(
            AttackDefenseReaction.None,
            modifiers.Reaction);
    }

    [Test]
    public void BiteDown_RepeatedDefeatPrevention_WithinSameChain()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        EffectInstance biteDown =
            ArmBiteDown(effects);

        var session =
            DeclareControllerSequence(
                controller,
                Register(
                    1,
                    accuracy: 0,
                    damage: 10000),
                Register(
                    2,
                    accuracy: 0,
                    damage: 10000,
                    assignedTier: AttackTier.Tier2));

        int protectedChainId =
            session.Chain.ActiveChainId.Value;

        for (int i = 0; i < 2; i++)
        {
            var begun =
                controller.TryBeginNextAttempt(
                    session,
                    i);

            Assert.IsTrue(begun.Success);

            DefenseEffectModifiers modifiers =
                PrepareDefense(
                    effects,
                    session,
                    begun.Execution);

            Assert.IsTrue(
                modifiers.BiteDownAuthorized);

            Assert.AreSame(
                biteDown,
                modifiers.BiteDownEffect);

            Assert.AreEqual(
                protectedChainId,
                biteDown.ProtectedChainId);

            var resolved =
                controller.TryResolveContact(
                    session,
                    begun.Execution,
                    defenseReaction: modifiers.Reaction,
                    authorizedBiteDown:
                        modifiers.BiteDownAuthorized);

            Assert.IsTrue(resolved.Success);

            Assert.IsTrue(
                resolved.Attack.DefeatPrevented);

            Assert.IsFalse(
                resolved.Attack.DefenderDefeated);

            Assert.AreEqual(
                5,
                defender.Durability.CurrentDurability);

            Assert.IsTrue(
                controller.TryFinalizeCurrentAttempt(
                    session,
                    resolved.Attack).Success);

            Assert.IsTrue(
                effects.TryExpireFinalizedAttackEffects(
                    session,
                    resolved.Attack,
                    out _,
                    out _));

            if (i == 0)
            {
                Assert.IsTrue(biteDown.IsActive);
            }
        }

        Assert.IsTrue(biteDown.IsExpired);

        Assert.IsNull(
            defender.Effects.ActiveSpecial);
    }

    [Test]
    public void BiteDown_FirstMiss_BindsThenExpires()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        EffectInstance biteDown =
            ArmBiteDown(effects);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 3),
                Register(
                    2,
                    accuracy: 0,
                    assignedTier: AttackTier.Tier2));

        var begun =
            controller.TryBeginNextAttempt(
                session,
                0,
                effectRollModifier: -100);

        Assert.IsTrue(begun.Success);

        Assert.IsFalse(
            begun.Execution.Accuracy.IsSuccessful);

        DefenseEffectModifiers modifiers =
            PrepareDefense(
                effects,
                session,
                begun.Execution);

        Assert.IsTrue(biteDown.HasProtectedChain);

        Assert.IsFalse(
            modifiers.BiteDownAuthorized);

        var resolved =
            controller.TryResolveContact(
                session,
                begun.Execution);

        Assert.IsTrue(resolved.Success);
        Assert.IsTrue(resolved.Attack.IsMiss);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                resolved.Attack).CanContinue);

        Assert.IsTrue(
            effects.TryExpireFinalizedAttackEffects(
                session,
                resolved.Attack,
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
    public void BiteDown_IndependentAttack_IsNotProtected()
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
                Register(
                    2,
                    accuracy: 0,
                    assignedTier: AttackTier.Tier2));

        AttackResult first =
            ResolveControllerAttack(
                controller,
                session,
                effectRollModifier: -100);

        Assert.IsTrue(first.IsMiss);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                first).CanContinue);

        Assert.IsFalse(session.Chain.HasActiveChain);

        EffectInstance biteDown =
            ArmBiteDown(effects);

        var begun =
            controller.TryBeginNextAttempt(
                session,
                1);

        Assert.IsTrue(begun.Success);

        Assert.IsNull(
            begun.Execution.Context.ChainId);

        DefenseEffectModifiers modifiers =
            PrepareDefense(
                effects,
                session,
                begun.Execution);

        Assert.IsFalse(
            modifiers.BiteDownAuthorized);

        Assert.IsFalse(
            biteDown.HasProtectedChain);

        var resolved =
            controller.TryResolveContact(
                session,
                begun.Execution);

        Assert.IsTrue(resolved.Success);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                resolved.Attack).Success);
    }

    [Test]
    public void BiteDown_NonlethalDamage_DoesNotRecoverDurability()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        var effects =
            new EffectResolver(match, controller);

        ArmBiteDown(effects);

        var session =
            DeclareControllerSequence(
                controller,
                Register(
                    1,
                    accuracy: 0,
                    damage: 1));

        var begun =
            controller.TryBeginNextAttempt(session, 0);

        Assert.IsTrue(begun.Success);

        DefenseEffectModifiers modifiers =
            PrepareDefense(
                effects,
                session,
                begun.Execution);

        Assert.IsTrue(
            modifiers.BiteDownAuthorized);

        int previousDurability =
            defender.Durability.CurrentDurability;

        var resolved =
            controller.TryResolveContact(
                session,
                begun.Execution,
                authorizedBiteDown:
                    modifiers.BiteDownAuthorized);

        Assert.IsTrue(resolved.Success);

        Assert.IsFalse(
            resolved.Attack.DefeatPrevented);

        Assert.AreEqual(
            previousDurability - 1,
            defender.Durability.CurrentDurability);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                resolved.Attack).Success);
    }

    [Test]
    public void DefensePreparation_StaleExecution_IsRejected()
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

        var first =
            controller.TryBeginNextAttempt(
                session,
                0);

        Assert.IsTrue(first.Success);

        var resolved =
            controller.TryResolveContact(
                session,
                first.Execution);

        Assert.IsTrue(resolved.Success);

        Assert.IsTrue(
            controller.TryFinalizeCurrentAttempt(
                session,
                resolved.Attack).CanContinue);

        var second =
            controller.TryBeginNextAttempt(
                session,
                1);

        Assert.IsTrue(second.Success);

        Assert.IsFalse(
            effects.TryPrepareDefenseEffectModifiers(
                session,
                first.Execution,
                out _));

        Assert.IsTrue(
            effects.TryPrepareDefenseEffectModifiers(
                session,
                second.Execution,
                out _));
    }

    [Test]
    public void DefensePreparation_ForeignSession_IsRejected()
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

        var begun =
            original.TryBeginNextAttempt(
                session,
                0);

        Assert.IsTrue(begun.Success);

        Assert.IsFalse(
            effects.TryPrepareDefenseEffectModifiers(
                session,
                begun.Execution,
                out _));
    }
}