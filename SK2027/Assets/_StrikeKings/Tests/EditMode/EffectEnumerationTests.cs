using System;
using NUnit.Framework;
using StrikeKings.Core;

public class EffectEnumerationTests
{
    [Test]
    public void EffectGroup_ContainsApprovedGroups()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                EffectGroup.None,
                EffectGroup.Special,
                EffectGroup.Finisher
            },
            Enum.GetValues(typeof(EffectGroup)));
    }

    [Test]
    public void EffectLifetime_ContainsSupportedBoundaries()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                EffectLifetime.None,
                EffectLifetime.Immediate,
                EffectLifetime.CurrentAttackEnd,
                EffectLifetime.CurrentTurnEnd,
                EffectLifetime.CurrentAttackPhaseEnd,
                EffectLifetime.NextEligibleOwnerAttackPhaseEnd,
                EffectLifetime.NextAffectedTurnEnd,
                EffectLifetime.NextAffectedAttackPhaseEnd,
                EffectLifetime.RoundEnd,
                EffectLifetime.ProtectedChainOrRoundEnd
            },
            Enum.GetValues(typeof(EffectLifetime)));
    }

    [Test]
    public void DefaultValues_DoNotRepresentActiveEffects()
    {
        Assert.AreEqual(
            EffectGroup.None,
            default(EffectGroup));

        Assert.AreEqual(
            EffectLifetime.None,
            default(EffectLifetime));
    }
}