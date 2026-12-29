using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectDataTests
{
    private EffectData effect;

    [SetUp]
    public void SetUp()
    {
        effect =
            ScriptableObject.CreateInstance<EffectData>();
    }

    [TearDown]
    public void TearDown()
    {
        if (effect != null)
            Object.DestroyImmediate(effect);
    }

    private void Configure(
        SpecialType special = SpecialType.None,
        FinisherType finisher = FinisherType.None,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        SetField("specialType", special);
        SetField("finisherType", finisher);
        SetField("fightOrFlightChoice", choice);
    }

    private void SetField(string fieldName, object value)
    {
        FieldInfo field = typeof(EffectData).GetField(
            fieldName,
            BindingFlags.Instance |
            BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(effect, value);
    }

    [TestCase(SpecialType.BiteDown,
        EffectLifetime.ProtectedChainOrRoundEnd)]
    [TestCase(SpecialType.Evade,
        EffectLifetime.CurrentAttackEnd)]
    [TestCase(SpecialType.Block,
        EffectLifetime.CurrentAttackEnd)]
    [TestCase(SpecialType.DigDeep,
        EffectLifetime.Immediate)]
    [TestCase(SpecialType.DeepBreath,
        EffectLifetime.CurrentTurnEnd)]
    [TestCase(SpecialType.PerfectBlock,
        EffectLifetime.CurrentAttackEnd)]
    [TestCase(SpecialType.Intimidate,
        EffectLifetime.RoundEnd)]
    [TestCase(SpecialType.SideStep,
        EffectLifetime.NextEligibleOwnerAttackPhaseEnd)]
    [TestCase(SpecialType.Flow,
        EffectLifetime.CurrentAttackPhaseEnd)]
    [TestCase(SpecialType.Calculate,
        EffectLifetime.NextEligibleOwnerAttackPhaseEnd)]
    [TestCase(SpecialType.AdrenalineRush,
        EffectLifetime.NextEligibleOwnerAttackPhaseEnd)]
    [TestCase(SpecialType.BurnOut,
        EffectLifetime.CurrentAttackPhaseEnd)]
    [TestCase(SpecialType.SecondWind,
        EffectLifetime.Immediate)]
    public void Special_DefinesApprovedLifetime(
        SpecialType special,
        EffectLifetime expectedLifetime)
    {
        Configure(special: special);

        Assert.IsTrue(effect.IsValidDefinition);

        Assert.AreEqual(
            EffectGroup.Special, effect.Group);

        Assert.AreEqual(special, effect.Special);

        Assert.AreEqual(
            FinisherType.None, effect.Finisher);

        Assert.AreEqual(
            expectedLifetime, effect.Lifetime);

        Assert.AreEqual(
            expectedLifetime == EffectLifetime.Immediate,
            effect.IsImmediate);
    }

    [TestCase(FightOrFlightChoice.Fight,
        EffectLifetime.NextEligibleOwnerAttackPhaseEnd)]
    [TestCase(FightOrFlightChoice.Flight,
        EffectLifetime.Immediate)]
    public void FightOrFlight_DefinesSelectedLifetime(
        FightOrFlightChoice choice,
        EffectLifetime expectedLifetime)
    {
        Configure(
            special: SpecialType.FightOrFlight,
            choice: choice);

        Assert.IsTrue(effect.IsValidDefinition);

        Assert.AreEqual(
            EffectGroup.Special, effect.Group);

        Assert.AreEqual(choice, effect.Choice);

        Assert.AreEqual(
            expectedLifetime, effect.Lifetime);

        Assert.AreEqual(
            expectedLifetime == EffectLifetime.Immediate,
            effect.IsImmediate);
    }

    [TestCase(FinisherType.Staggered,
        EffectLifetime.NextAffectedAttackPhaseEnd)]
    [TestCase(FinisherType.Confused,
        EffectLifetime.NextAffectedTurnEnd)]
    [TestCase(FinisherType.Dazed,
        EffectLifetime.Immediate)]
    [TestCase(FinisherType.Drained,
        EffectLifetime.NextAffectedTurnEnd)]
    [TestCase(FinisherType.Paralyzed,
        EffectLifetime.NextAffectedTurnEnd)]
    [TestCase(FinisherType.Rocked,
        EffectLifetime.NextAffectedAttackPhaseEnd)]
    [TestCase(FinisherType.Winded,
        EffectLifetime.Immediate)]
    [TestCase(FinisherType.Stunned,
        EffectLifetime.NextAffectedAttackPhaseEnd)]
    public void Finisher_DefinesApprovedLifetime(
        FinisherType finisher,
        EffectLifetime expectedLifetime)
    {
        Configure(finisher: finisher);

        Assert.IsTrue(effect.IsValidDefinition);

        Assert.AreEqual(
            EffectGroup.Finisher, effect.Group);

        Assert.AreEqual(
            finisher, effect.Finisher);

        Assert.AreEqual(
            SpecialType.None, effect.Special);

        Assert.AreEqual(
            expectedLifetime, effect.Lifetime);

        Assert.AreEqual(
            expectedLifetime == EffectLifetime.Immediate,
            effect.IsImmediate);
    }

    [TestCase(SpecialType.None,
        FinisherType.None,
        FightOrFlightChoice.None)]
    [TestCase(SpecialType.Taunt,
        FinisherType.None,
        FightOrFlightChoice.None)]
    [TestCase(SpecialType.Flow,
        FinisherType.Stunned,
        FightOrFlightChoice.None)]
    [TestCase(SpecialType.FightOrFlight,
        FinisherType.None,
        FightOrFlightChoice.None)]
    [TestCase(SpecialType.Block,
        FinisherType.None,
        FightOrFlightChoice.Fight)]
    [TestCase(SpecialType.None,
        FinisherType.Dazed,
        FightOrFlightChoice.Flight)]
    [TestCase((SpecialType)999,
        FinisherType.None,
        FightOrFlightChoice.None)]
    [TestCase(SpecialType.None,
        (FinisherType)999,
        FightOrFlightChoice.None)]
    [TestCase(SpecialType.FightOrFlight,
        FinisherType.None,
        (FightOrFlightChoice)999)]
    public void InvalidDefinition_IsRejected(
        SpecialType special,
        FinisherType finisher,
        FightOrFlightChoice choice)
    {
        Configure(special, finisher, choice);

        Assert.IsFalse(effect.IsValidDefinition);

        Assert.AreEqual(
            EffectGroup.None, effect.Group);

        Assert.AreEqual(
            EffectLifetime.None, effect.Lifetime);

        Assert.IsFalse(effect.IsImmediate);
    }
}