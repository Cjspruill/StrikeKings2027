using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectInstanceLifecycleTests
{
    private EffectData definition;

    [SetUp]
    public void SetUp()
    {
        definition =
            ScriptableObject.CreateInstance<EffectData>();
    }

    [TearDown]
    public void TearDown()
    {
        if (definition != null)
            Object.DestroyImmediate(definition);
    }

    private void SetField(string name, object value)
    {
        FieldInfo field = typeof(EffectData).GetField(
            name,
            BindingFlags.Instance |
            BindingFlags.NonPublic);

        Assert.IsNotNull(field);

        field.SetValue(definition, value);
    }

    private EffectInstance CreateSpecial(
        SpecialType special,
        FightOrFlightChoice choice =
            FightOrFlightChoice.None)
    {
        SetField("specialType", special);
        SetField("finisherType", FinisherType.None);
        SetField("fightOrFlightChoice", choice);

        return new EffectInstance(
            1, 0, 0, definition, 3, 2);
    }

    private EffectInstance CreateFinisher(
        FinisherType finisher)
    {
        SetField("specialType", SpecialType.None);
        SetField("finisherType", finisher);

        SetField(
            "fightOrFlightChoice",
            FightOrFlightChoice.None);

        return new EffectInstance(
            1, 0, 1, definition, 3, 2);
    }

    [Test]
    public void NewInstance_IsActiveAndUnconsumed()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Calculate);

        Assert.IsTrue(instance.IsActive);
        Assert.IsFalse(instance.IsExpired);
        Assert.IsFalse(instance.HasConsumedSingleUse);
        Assert.IsFalse(instance.HasProtectedChain);
        Assert.IsNull(instance.BoundTurnNumber);
        Assert.IsNull(instance.BoundSequenceId);
        Assert.IsNull(instance.BoundAttemptIndex);
    }

    [TestCase(SpecialType.Evade)]
    [TestCase(SpecialType.Block)]
    [TestCase(SpecialType.PerfectBlock)]
    [TestCase(SpecialType.Calculate)]
    [TestCase(SpecialType.SideStep)]
    [TestCase(SpecialType.AdrenalineRush)]
    public void SingleUseSpecial_IsRecognized(
        SpecialType special)
    {
        EffectInstance instance = CreateSpecial(special);

        Assert.IsTrue(instance.IsSingleUseEffect);
        Assert.IsTrue(instance.HasRemainingSingleUse);
    }

    [TestCase(SpecialType.BiteDown)]
    [TestCase(SpecialType.Flow)]
    [TestCase(SpecialType.BurnOut)]
    [TestCase(SpecialType.DeepBreath)]
    [TestCase(SpecialType.Intimidate)]
    public void ContinuousSpecial_IsNotSingleUse(
        SpecialType special)
    {
        EffectInstance instance = CreateSpecial(special);

        Assert.IsFalse(instance.IsSingleUseEffect);
        Assert.IsFalse(instance.HasRemainingSingleUse);
        Assert.IsFalse(instance.TryConsumeSingleUse());
    }

    [Test]
    public void Fight_IsRecognizedAsSingleUse()
    {
        EffectInstance instance = CreateSpecial(
            SpecialType.FightOrFlight,
            FightOrFlightChoice.Fight);

        Assert.IsTrue(instance.IsSingleUseEffect);
    }

    [Test]
    public void Staggered_IsRecognizedAsSingleUse()
    {
        EffectInstance instance =
            CreateFinisher(FinisherType.Staggered);

        Assert.IsTrue(instance.IsSingleUseEffect);
    }

    [Test]
    public void Rocked_IsNotSingleUse()
    {
        EffectInstance instance =
            CreateFinisher(FinisherType.Rocked);

        Assert.IsFalse(instance.IsSingleUseEffect);
    }

    [TestCase(SpecialType.Flow)]
    [TestCase(SpecialType.BurnOut)]
    [TestCase(SpecialType.DeepBreath)]
    [TestCase(SpecialType.Block)]
    public void CurrentLifetime_BindsActivationTurn(
        SpecialType special)
    {
        EffectInstance instance = CreateSpecial(special);

        Assert.AreEqual(3, instance.BoundTurnNumber);
    }

    [Test]
    public void NextEligiblePhase_AllowsCurrentTurn()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Calculate);

        Assert.IsTrue(
            instance.TryBindLifetimeTurn(0, 3));

        Assert.AreEqual(3, instance.BoundTurnNumber);
    }

    [Test]
    public void NextEligiblePhase_AllowsFutureTurn()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.SideStep);

        Assert.IsTrue(
            instance.TryBindLifetimeTurn(0, 5));

        Assert.AreEqual(5, instance.BoundTurnNumber);
    }

    [Test]
    public void LifetimeTurn_RejectsEarlierTurn()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Calculate);

        Assert.IsFalse(
            instance.TryBindLifetimeTurn(0, 2));

        Assert.IsNull(instance.BoundTurnNumber);
    }

    [Test]
    public void LifetimeTurn_RejectsIncorrectOwner()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Calculate);

        Assert.IsFalse(
            instance.TryBindLifetimeTurn(1, 3));
    }

    [Test]
    public void LifetimeTurn_CannotBeRebound()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Calculate);

        Assert.IsTrue(
            instance.TryBindLifetimeTurn(0, 3));

        Assert.IsFalse(
            instance.TryBindLifetimeTurn(0, 5));

        Assert.AreEqual(3, instance.BoundTurnNumber);
    }

    [TestCase(FinisherType.Staggered)]
    [TestCase(FinisherType.Confused)]
    [TestCase(FinisherType.Drained)]
    [TestCase(FinisherType.Paralyzed)]
    [TestCase(FinisherType.Rocked)]
    [TestCase(FinisherType.Stunned)]
    public void FinisherLifetime_RequiresFutureTurn(
        FinisherType finisher)
    {
        EffectInstance instance =
            CreateFinisher(finisher);

        Assert.IsFalse(
            instance.TryBindLifetimeTurn(1, 3));

        Assert.IsTrue(
            instance.TryBindLifetimeTurn(1, 4));

        Assert.AreEqual(4, instance.BoundTurnNumber);
    }

    [Test]
    public void CurrentAttack_BindsSequenceAndAttempt()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Block);

        Assert.IsTrue(
            instance.TryBindCurrentAttack(
                0, 3, 10, 1));

        Assert.AreEqual(10, instance.BoundSequenceId);
        Assert.AreEqual(1, instance.BoundAttemptIndex);
    }

    [TestCase(1, 3, 10, 0)]
    [TestCase(0, 4, 10, 0)]
    [TestCase(0, 3, 0, 0)]
    [TestCase(0, 3, 10, -1)]
    [TestCase(0, 3, 10, 3)]
    public void CurrentAttack_RejectsInvalidContext(
        int defender,
        int turn,
        int sequence,
        int attempt)
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Block);

        Assert.IsFalse(
            instance.TryBindCurrentAttack(
                defender,
                turn,
                sequence,
                attempt));

        Assert.IsNull(instance.BoundSequenceId);
        Assert.IsNull(instance.BoundAttemptIndex);
    }

    [Test]
    public void CurrentAttack_CannotBeRebound()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Block);

        Assert.IsTrue(
            instance.TryBindCurrentAttack(
                0, 3, 10, 0));

        Assert.IsFalse(
            instance.TryBindCurrentAttack(
                0, 3, 10, 1));

        Assert.AreEqual(0, instance.BoundAttemptIndex);
    }

    [Test]
    public void BiteDown_BindsProtectedChain()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.BiteDown);

        Assert.IsTrue(
            instance.TryBindProtectedChain(
                0, 4, 2, 10, 20));

        Assert.IsTrue(instance.HasProtectedChain);
        Assert.AreEqual(20, instance.ProtectedChainId);
        Assert.AreEqual(10, instance.BoundSequenceId);
        Assert.AreEqual(4, instance.BoundTurnNumber);

        Assert.IsTrue(
            instance.MatchesProtectedChain(
                0, 4, 2, 10, 20));
    }

    [TestCase(1, 4, 2, 10, 20)]
    [TestCase(0, 2, 2, 10, 20)]
    [TestCase(0, 4, 3, 10, 20)]
    [TestCase(0, 4, 2, 0, 20)]
    [TestCase(0, 4, 2, 10, 0)]
    public void BiteDown_RejectsInvalidChain(
        int defender,
        int turn,
        int round,
        int sequence,
        int chain)
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.BiteDown);

        Assert.IsFalse(
            instance.TryBindProtectedChain(
                defender,
                turn,
                round,
                sequence,
                chain));

        Assert.IsFalse(instance.HasProtectedChain);
    }

    [Test]
    public void BiteDown_CannotProtectSecondChain()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.BiteDown);

        Assert.IsTrue(
            instance.TryBindProtectedChain(
                0, 4, 2, 10, 20));

        Assert.IsFalse(
            instance.TryBindProtectedChain(
                0, 4, 2, 10, 21));

        Assert.IsFalse(
            instance.MatchesProtectedChain(
                0, 4, 2, 10, 21));

        Assert.AreEqual(20, instance.ProtectedChainId);
    }

    [Test]
    public void SingleUse_RequiresLifetimeBinding()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Calculate);

        Assert.IsFalse(
            instance.TryConsumeSingleUse());

        Assert.IsTrue(
            instance.TryBindLifetimeTurn(0, 3));

        Assert.IsTrue(
            instance.TryConsumeSingleUse());
    }

    [Test]
    public void DefenseUse_RequiresAttackBinding()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Block);

        Assert.IsFalse(
            instance.TryConsumeSingleUse());

        Assert.IsTrue(
            instance.TryBindCurrentAttack(
                0, 3, 10, 0));

        Assert.IsTrue(
            instance.TryConsumeSingleUse());
    }

    [Test]
    public void SingleUse_CannotBeConsumedTwice()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Calculate);

        instance.TryBindLifetimeTurn(0, 3);

        Assert.IsTrue(
            instance.TryConsumeSingleUse());

        Assert.IsTrue(instance.HasConsumedSingleUse);

        Assert.IsFalse(
            instance.HasRemainingSingleUse);

        Assert.IsFalse(
            instance.TryConsumeSingleUse());

        Assert.IsTrue(instance.IsActive);
    }

    [Test]
    public void Expiration_CannotOccurTwice()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Flow);

        Assert.IsTrue(instance.TryExpire());
        Assert.IsTrue(instance.IsExpired);
        Assert.IsFalse(instance.IsActive);
        Assert.IsFalse(instance.TryExpire());
    }

    [Test]
    public void ExpiredEffect_RejectsBindingAndConsumption()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.Calculate);

        instance.TryExpire();

        Assert.IsFalse(
            instance.TryBindLifetimeTurn(0, 3));

        Assert.IsFalse(
            instance.TryConsumeSingleUse());

        Assert.IsFalse(
            instance.HasRemainingSingleUse);
    }

    [Test]
    public void ExpiredBiteDown_NoLongerMatchesChain()
    {
        EffectInstance instance =
            CreateSpecial(SpecialType.BiteDown);

        instance.TryBindProtectedChain(
            0, 4, 2, 10, 20);

        instance.TryExpire();

        Assert.IsFalse(
            instance.MatchesProtectedChain(
                0, 4, 2, 10, 20));
    }
}