using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectExpirationEvaluatorTests
{
    private readonly List<EffectData> definitions =
        new List<EffectData>();

    [TearDown]
    public void TearDown()
    {
        foreach (EffectData definition in definitions)
        {
            if (definition != null)
                Object.DestroyImmediate(definition);
        }

        definitions.Clear();
    }

    private EffectData CreateDefinition(
        SpecialType special = SpecialType.None,
        FinisherType finisher = FinisherType.None)
    {
        EffectData definition =
            ScriptableObject.CreateInstance<EffectData>();

        definitions.Add(definition);

        SetField(definition, "specialType", special);
        SetField(definition, "finisherType", finisher);

        return definition;
    }

    private static void SetField(
        EffectData definition,
        string name,
        object value)
    {
        FieldInfo field = typeof(EffectData).GetField(
            name,
            BindingFlags.Instance |
            BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(definition, value);
    }

    private EffectInstance CreateSpecial(
        SpecialType special)
    {
        return new EffectInstance(
            1, 0, 0,
            CreateDefinition(special: special),
            3, 2);
    }

    private EffectInstance CreateFinisher(
        FinisherType finisher)
    {
        return new EffectInstance(
            1, 0, 1,
            CreateDefinition(finisher: finisher),
            3, 2);
    }

    private static EffectExpirationContext Context(
        EffectExpirationBoundary boundary,
        int turn = 3,
        int round = 2,
        int? player = 0,
        int? sequence = null,
        int? attempt = null,
        int? chain = null)
    {
        return new EffectExpirationContext(
            boundary,
            turn,
            round,
            player,
            sequence,
            attempt,
            chain);
    }

    [TestCase(SpecialType.DeepBreath,
        EffectExpirationBoundary.TurnEnd, true)]
    [TestCase(SpecialType.DeepBreath,
        EffectExpirationBoundary.AttackPhaseEnd, false)]
    [TestCase(SpecialType.Flow,
        EffectExpirationBoundary.AttackPhaseEnd, true)]
    [TestCase(SpecialType.Flow,
        EffectExpirationBoundary.TurnEnd, false)]
    [TestCase(SpecialType.BurnOut,
        EffectExpirationBoundary.AttackPhaseEnd, true)]
    [TestCase(SpecialType.BurnOut,
        EffectExpirationBoundary.TurnEnd, false)]
    public void CurrentLifetime_MatchesApprovedBoundary(
        SpecialType special,
        EffectExpirationBoundary boundary,
        bool expected)
    {
        EffectInstance effect = CreateSpecial(special);

        Assert.AreEqual(
            expected,
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(boundary)));

        Assert.IsTrue(effect.IsActive);
    }

    [TestCase(4, 2, 0)]
    [TestCase(3, 3, 0)]
    [TestCase(3, 2, 1)]
    public void CurrentLifetime_RejectsIncorrectContext(
        int turn,
        int round,
        int player)
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.Flow);

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.AttackPhaseEnd,
                    turn,
                    round,
                    player)));
    }

    [Test]
    public void UnboundNextPhase_DoesNotExpire()
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.Calculate);

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.AttackPhaseEnd)));
    }

    [TestCase(3, 2)]
    [TestCase(5, 3)]
    public void BoundNextPhase_ExpiresAtMatchingTurn(
        int turn,
        int round)
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.Calculate);

        Assert.IsTrue(
            effect.TryBindLifetimeTurn(0, turn));

        Assert.IsTrue(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.AttackPhaseEnd,
                    turn,
                    round)));
    }

    [TestCase(4, 3, 0,
        EffectExpirationBoundary.AttackPhaseEnd)]
    [TestCase(5, 3, 1,
        EffectExpirationBoundary.AttackPhaseEnd)]
    [TestCase(5, 3, 0,
        EffectExpirationBoundary.TurnEnd)]
    public void BoundNextPhase_RejectsOtherBoundaries(
        int turn,
        int round,
        int player,
        EffectExpirationBoundary boundary)
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.Calculate);

        effect.TryBindLifetimeTurn(0, 5);

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    boundary,
                    turn,
                    round,
                    player)));
    }

    [TestCase(FinisherType.Staggered,
        EffectExpirationBoundary.AttackPhaseEnd)]
    [TestCase(FinisherType.Rocked,
        EffectExpirationBoundary.AttackPhaseEnd)]
    [TestCase(FinisherType.Stunned,
        EffectExpirationBoundary.AttackPhaseEnd)]
    [TestCase(FinisherType.Confused,
        EffectExpirationBoundary.TurnEnd)]
    [TestCase(FinisherType.Drained,
        EffectExpirationBoundary.TurnEnd)]
    [TestCase(FinisherType.Paralyzed,
        EffectExpirationBoundary.TurnEnd)]
    public void Finisher_ExpiresAtAffectedBoundary(
        FinisherType finisher,
        EffectExpirationBoundary boundary)
    {
        EffectInstance effect =
            CreateFinisher(finisher);

        Assert.IsTrue(
            effect.TryBindLifetimeTurn(1, 4));

        Assert.IsTrue(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    boundary,
                    turn: 4,
                    player: 1)));

        EffectExpirationBoundary otherBoundary =
            boundary == EffectExpirationBoundary.TurnEnd
                ? EffectExpirationBoundary.AttackPhaseEnd
                : EffectExpirationBoundary.TurnEnd;

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    otherBoundary,
                    turn: 4,
                    player: 1)));

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    boundary,
                    turn: 4,
                    player: 0)));
    }

    [TestCase(SpecialType.Evade)]
    [TestCase(SpecialType.Block)]
    [TestCase(SpecialType.PerfectBlock)]
    public void Defense_ExpiresOnlyAtMatchingAttack(
        SpecialType special)
    {
        EffectInstance effect =
            CreateSpecial(special);

        effect.TryBindCurrentAttack(0, 3, 10, 1);

        Assert.IsTrue(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.AttackEnd,
                    player: 1,
                    sequence: 10,
                    attempt: 1)));

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.AttackEnd,
                    player: 1,
                    sequence: 10,
                    attempt: 0)));

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.AttackEnd,
                    player: 1,
                    sequence: 11,
                    attempt: 1)));

        Assert.IsTrue(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.AttackPhaseEnd,
                    player: 1)));
    }

    [Test]
    public void Intimidate_ExpiresAtActivationRoundEnd()
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.Intimidate);

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(EffectExpirationBoundary.TurnEnd)));

        Assert.IsTrue(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.RoundEnd,
                    turn: 4,
                    player: null)));
    }

    [Test]
    public void UnboundBiteDown_ExpiresAtRoundEnd()
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.BiteDown);

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.ChainEnd,
                    player: 1,
                    sequence: 10,
                    chain: 20)));

        Assert.IsTrue(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.RoundEnd,
                    turn: 4,
                    player: null)));
    }

    [Test]
    public void BoundBiteDown_ExpiresAtMatchingChainEnd()
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.BiteDown);

        effect.TryBindProtectedChain(
            0, 4, 2, 10, 20);

        Assert.IsTrue(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.ChainEnd,
                    turn: 4,
                    player: 1,
                    sequence: 10,
                    chain: 20)));

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.ChainEnd,
                    turn: 4,
                    player: 1,
                    sequence: 10,
                    chain: 21)));

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.AttackEnd,
                    turn: 4,
                    player: 1,
                    sequence: 10,
                    attempt: 0,
                    chain: 20)));
    }

    [Test]
    public void BoundBiteDown_ExpiresAtAttackPhaseEnd()
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.BiteDown);

        effect.TryBindProtectedChain(
            0, 4, 2, 10, 20);

        Assert.IsTrue(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.AttackPhaseEnd,
                    turn: 4,
                    player: 1)));
    }

    [TestCase(SpecialType.Flow)]
    [TestCase(SpecialType.Calculate)]
    [TestCase(SpecialType.BiteDown)]
    public void MatchEnd_ExpiresActiveEffect(
        SpecialType special)
    {
        EffectInstance effect = CreateSpecial(special);

        Assert.IsTrue(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.MatchEnd,
                    player: null)));
    }

    [Test]
    public void ConsumedEffect_RemainsEligibleForExpiration()
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.Calculate);

        effect.TryBindLifetimeTurn(0, 3);
        effect.TryConsumeSingleUse();

        Assert.IsTrue(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.AttackPhaseEnd)));
    }

    [Test]
    public void ExpiredEffect_IsNotEvaluatedAgain()
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.Flow);

        effect.TryExpire();

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                Context(
                    EffectExpirationBoundary.MatchEnd)));
    }

    [Test]
    public void NullEffect_IsRejected()
    {
        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                null,
                Context(
                    EffectExpirationBoundary.MatchEnd)));
    }

    [Test]
    public void DefaultContext_IsInvalid()
    {
        EffectInstance effect =
            CreateSpecial(SpecialType.Flow);

        Assert.IsFalse(
            default(EffectExpirationContext).IsValid);

        Assert.IsFalse(
            EffectExpirationEvaluator.ShouldExpire(
                effect,
                default));
    }

    [TestCase(EffectExpirationBoundary.None)]
    [TestCase((EffectExpirationBoundary)999)]
    public void UnsupportedBoundary_IsInvalid(
        EffectExpirationBoundary boundary)
    {
        Assert.IsFalse(Context(boundary).IsValid);
    }

    [Test]
    public void AttackEnd_RequiresAttackIdentity()
    {
        Assert.IsFalse(
            Context(
                EffectExpirationBoundary.AttackEnd).IsValid);
    }

    [Test]
    public void ChainEnd_RequiresChainIdentity()
    {
        Assert.IsFalse(
            Context(
                EffectExpirationBoundary.ChainEnd,
                sequence: 10).IsValid);
    }
}