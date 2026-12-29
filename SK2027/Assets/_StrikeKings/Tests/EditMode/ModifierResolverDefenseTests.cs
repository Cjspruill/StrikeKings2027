using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class ModifierResolverDefenseTests
{
    private EffectController effects;

    private readonly List<EffectData> definitions =
        new List<EffectData>();

    [SetUp]
    public void SetUp()
    {
        effects = new EffectController(0);
    }

    [TearDown]
    public void TearDown()
    {
        effects.Dispose();

        foreach (EffectData definition in definitions)
        {
            if (definition != null)
                UnityEngine.Object.DestroyImmediate(
                    definition);
        }

        definitions.Clear();
    }

    private EffectInstance CreateSpecial(
        int id,
        SpecialType special)
    {
        EffectData definition =
            ScriptableObject.CreateInstance<EffectData>();

        definitions.Add(definition);

        FieldInfo field = typeof(EffectData).GetField(
            "specialType",
            BindingFlags.Instance |
            BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(definition, special);

        return new EffectInstance(
            id,
            0,
            0,
            definition,
            3,
            2);
    }

    private EffectInstance ApplySpecial(
        SpecialType special,
        bool bindAttack = false)
    {
        EffectInstance instance =
            CreateSpecial(1, special);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            effects.TryApplyEffect(instance));

        if (bindAttack)
        {
            Assert.IsTrue(
                effects.TryBindCurrentAttack(
                    instance, 0, 3, 10, 1));
        }

        return instance;
    }

    private DefenseEffectModifiers Evaluate(
        int turn = 3,
        int round = 2,
        int sequence = 10,
        int attempt = 1,
        bool success = true,
        int? chain = 20)
    {
        return ModifierResolver.EvaluateDefenseModifiers(
            effects,
            turn,
            round,
            sequence,
            attempt,
            success,
            chain);
    }

    private static void AssertNeutral(
        DefenseEffectModifiers result)
    {
        Assert.AreEqual(
            AttackDefenseReaction.None,
            result.Reaction);

        Assert.IsFalse(result.HasDefenseReaction);
        Assert.IsFalse(result.BiteDownAuthorized);

        Assert.IsNull(result.DefenseEffect);
        Assert.IsNull(result.BiteDownEffect);
    }

    [Test]
    public void Intimidate_PreventsTargetingDuringActivationRound()
    {
        ApplySpecial(SpecialType.Intimidate);

        Assert.IsTrue(
            ModifierResolver.PreventsNewAttackTargeting(
                effects, 3, 2));

        Assert.IsTrue(
            ModifierResolver.PreventsNewAttackTargeting(
                effects, 4, 2));
    }

    [TestCase(2, 2)]
    [TestCase(3, 1)]
    [TestCase(5, 3)]
    public void Intimidate_OutsideLifetime_DoesNotPreventTargeting(
        int turn,
        int round)
    {
        ApplySpecial(SpecialType.Intimidate);

        Assert.IsFalse(
            ModifierResolver.PreventsNewAttackTargeting(
                effects, turn, round));
    }

    [Test]
    public void NoEffects_AllowsTargeting()
    {
        Assert.IsFalse(
            ModifierResolver.PreventsNewAttackTargeting(
                effects, 3, 2));
    }

    [Test]
    public void OtherSpecial_DoesNotPreventTargeting()
    {
        ApplySpecial(SpecialType.Flow);

        Assert.IsFalse(
            ModifierResolver.PreventsNewAttackTargeting(
                effects, 3, 2));
    }

    [Test]
    public void ExpiredIntimidate_AllowsTargeting()
    {
        EffectInstance instance =
            ApplySpecial(SpecialType.Intimidate);

        effects.TryRemoveEffect(instance);

        Assert.IsFalse(
            ModifierResolver.PreventsNewAttackTargeting(
                effects, 3, 2));
    }

    [TestCase(SpecialType.Evade,
        AttackDefenseReaction.Evade)]
    [TestCase(SpecialType.Block,
        AttackDefenseReaction.Block)]
    [TestCase(SpecialType.PerfectBlock,
        AttackDefenseReaction.PerfectBlock)]
    [TestCase(SpecialType.SideStep,
        AttackDefenseReaction.SideStep)]
    public void BoundDefense_ReturnsCorrectReaction(
        SpecialType special,
        AttackDefenseReaction reaction)
    {
        EffectInstance instance =
            ApplySpecial(special, bindAttack: true);

        DefenseEffectModifiers result = Evaluate();

        Assert.AreEqual(reaction, result.Reaction);

        Assert.AreSame(
            instance, result.DefenseEffect);

        Assert.IsTrue(result.HasDefenseReaction);
        Assert.IsFalse(result.BiteDownAuthorized);

        Assert.IsFalse(instance.HasConsumedDefenseUse);
    }

    [Test]
    public void FailedAccuracy_ProvidesNoDefenseReaction()
    {
        ApplySpecial(
            SpecialType.Block,
            bindAttack: true);

        AssertNeutral(Evaluate(success: false));
    }

    [TestCase(SpecialType.Block)]
    [TestCase(SpecialType.SideStep)]
    public void UnboundDefense_ProvidesNoReaction(
        SpecialType special)
    {
        ApplySpecial(special);

        AssertNeutral(Evaluate());
    }

    [TestCase(4, 2, 10, 1)]
    [TestCase(3, 3, 10, 1)]
    [TestCase(3, 2, 11, 1)]
    [TestCase(3, 2, 10, 2)]
    public void Defense_RejectsDifferentAttackContext(
        int turn,
        int round,
        int sequence,
        int attempt)
    {
        ApplySpecial(
            SpecialType.Block,
            bindAttack: true);

        AssertNeutral(
            Evaluate(
                turn,
                round,
                sequence,
                attempt));
    }

    [Test]
    public void ConsumedDefense_ProvidesNoReaction()
    {
        EffectInstance instance =
            ApplySpecial(
                SpecialType.Block,
                bindAttack: true);

        Assert.IsTrue(
            effects.TryConsumeDefenseUse(instance));

        Assert.IsTrue(instance.HasConsumedSingleUse);

        Assert.IsFalse(
            effects.TryConsumeDefenseUse(instance));

        AssertNeutral(Evaluate());
    }

    [Test]
    public void SideStep_DefenseAndAccuracyConsumeIndependently()
    {
        EffectInstance instance =
            ApplySpecial(
                SpecialType.SideStep,
                bindAttack: true);

        Assert.IsTrue(
            effects.TryConsumeDefenseUse(instance));

        Assert.IsTrue(instance.HasConsumedDefenseUse);

        Assert.IsFalse(instance.HasConsumedSingleUse);

        Assert.IsFalse(
            effects.TryConsumeDefenseUse(instance));

        AssertNeutral(Evaluate());

        Assert.IsTrue(
            effects.TryBindLifetimeTurn(
                instance, 0, 4));

        AttackEffectModifiers attackModifiers =
            ModifierResolver.EvaluateAttackModifiers(
                effects, 4, 2);

        Assert.AreEqual(
            1, attackModifiers.AccuracyRollModifier);

        Assert.AreSame(
            instance,
            attackModifiers.AccuracyRollBonusEffect);

        Assert.IsTrue(
            effects.TryConsumeSingleUse(instance));

        Assert.IsTrue(instance.HasConsumedSingleUse);
    }

    [Test]
    public void LatestDefense_ReplacesPreviousDefense()
    {
        EffectInstance first =
            ApplySpecial(
                SpecialType.Block,
                bindAttack: true);

        EffectInstance replacement =
            CreateSpecial(
                2, SpecialType.PerfectBlock);

        Assert.AreEqual(
            EffectSlotChangeOutcome.Replaced,
            effects.TryApplyEffect(replacement));

        Assert.IsTrue(
            effects.TryBindCurrentAttack(
                replacement, 0, 3, 10, 1));

        DefenseEffectModifiers result = Evaluate();

        Assert.IsTrue(first.IsExpired);

        Assert.AreEqual(
            AttackDefenseReaction.PerfectBlock,
            result.Reaction);

        Assert.AreSame(
            replacement, result.DefenseEffect);

        Assert.IsFalse(
            effects.TryConsumeDefenseUse(first));
    }

    [Test]
    public void BoundBiteDown_AuthorizesMatchingChain()
    {
        EffectInstance instance =
            ApplySpecial(SpecialType.BiteDown);

        Assert.IsTrue(
            effects.TryBindProtectedChain(
                instance, 0, 3, 2, 10, 20));

        DefenseEffectModifiers first = Evaluate();

        DefenseEffectModifiers second =
            Evaluate(attempt: 2);

        Assert.IsTrue(first.BiteDownAuthorized);
        Assert.IsTrue(second.BiteDownAuthorized);

        Assert.AreSame(
            instance, first.BiteDownEffect);

        Assert.IsFalse(first.HasDefenseReaction);

        Assert.IsFalse(instance.HasConsumedSingleUse);
    }

    [TestCase(11, 20)]
    [TestCase(10, 21)]
    public void BiteDown_RejectsDifferentChain(
        int sequence,
        int chain)
    {
        EffectInstance instance =
            ApplySpecial(SpecialType.BiteDown);

        effects.TryBindProtectedChain(
            instance, 0, 3, 2, 10, 20);

        AssertNeutral(
            Evaluate(sequence: sequence, chain: chain));
    }

    [Test]
    public void BiteDown_RejectsMissingChainIdentity()
    {
        EffectInstance instance =
            ApplySpecial(SpecialType.BiteDown);

        effects.TryBindProtectedChain(
            instance, 0, 3, 2, 10, 20);

        AssertNeutral(Evaluate(chain: null));
    }

    [Test]
    public void UnboundBiteDown_IsNotAuthorized()
    {
        ApplySpecial(SpecialType.BiteDown);

        AssertNeutral(Evaluate());
    }

    [Test]
    public void BiteDown_OnFailedAccuracy_IsNotAuthorized()
    {
        EffectInstance instance =
            ApplySpecial(SpecialType.BiteDown);

        effects.TryBindProtectedChain(
            instance, 0, 3, 2, 10, 20);

        AssertNeutral(Evaluate(success: false));
    }

    [TestCase(0, 0, 20)]
    [TestCase(10, -1, 20)]
    [TestCase(10, 3, 20)]
    [TestCase(10, 0, 0)]
    public void InvalidDefenseContext_IsRejected(
        int sequence,
        int attempt,
        int chain)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Evaluate(
                sequence: sequence,
                attempt: attempt,
                chain: chain));
    }
}