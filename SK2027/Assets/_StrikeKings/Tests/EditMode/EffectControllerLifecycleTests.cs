using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public class EffectControllerLifecycleTests
{
    private EffectController controller;

    private readonly List<EffectData> definitions =
        new List<EffectData>();

    [SetUp]
    public void SetUp()
    {
        controller = new EffectController(0);
    }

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
        int id,
        SpecialType special,
        int ownerId = 0)
    {
        return new EffectInstance(
            id,
            ownerId,
            ownerId,
            CreateDefinition(special: special),
            3,
            2);
    }

    private EffectInstance CreateFinisher(
        int id,
        FinisherType finisher)
    {
        return new EffectInstance(
            id,
            1,
            0,
            CreateDefinition(finisher: finisher),
            3,
            2);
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

    [Test]
    public void BindLifetimeTurn_BindsOwnedEffect()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.Calculate);

        controller.TryApplyEffect(effect);

        Assert.IsTrue(
            controller.TryBindLifetimeTurn(
                effect, 0, 3));

        Assert.AreEqual(3, effect.BoundTurnNumber);
    }

    [Test]
    public void BindLifetimeTurn_RejectsUninstalledEffect()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.Calculate);

        Assert.IsFalse(
            controller.TryBindLifetimeTurn(
                effect, 0, 3));

        Assert.IsNull(effect.BoundTurnNumber);
    }

    [Test]
    public void BindLifetimeTurn_RejectsWrongParticipant()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.Calculate);

        controller.TryApplyEffect(effect);

        Assert.IsFalse(
            controller.TryBindLifetimeTurn(
                effect, 1, 3));

        Assert.IsNull(effect.BoundTurnNumber);
    }

    [Test]
    public void BindLifetimeTurn_RejectsStaleInstance()
    {
        EffectInstance previous =
            CreateSpecial(1, SpecialType.Calculate);

        EffectInstance replacement =
            CreateSpecial(2, SpecialType.Calculate);

        controller.TryApplyEffect(previous);
        controller.TryApplyEffect(replacement);

        Assert.IsFalse(
            controller.TryBindLifetimeTurn(
                previous, 0, 3));

        Assert.IsNull(replacement.BoundTurnNumber);
    }

    [Test]
    public void BindCurrentAttack_BindsOwnedDefense()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.Block);

        controller.TryApplyEffect(effect);

        Assert.IsTrue(
            controller.TryBindCurrentAttack(
                effect, 0, 3, 10, 1));

        Assert.AreEqual(10, effect.BoundSequenceId);
        Assert.AreEqual(1, effect.BoundAttemptIndex);
    }

    [Test]
    public void BindCurrentAttack_RejectsUninstalledDefense()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.Block);

        Assert.IsFalse(
            controller.TryBindCurrentAttack(
                effect, 0, 3, 10, 1));

        Assert.IsNull(effect.BoundSequenceId);
    }

    [Test]
    public void BindProtectedChain_BindsOwnedBiteDown()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.BiteDown);

        controller.TryApplyEffect(effect);

        Assert.IsTrue(
            controller.TryBindProtectedChain(
                effect, 0, 4, 2, 10, 20));

        Assert.AreEqual(20, effect.ProtectedChainId);

        Assert.IsTrue(
            effect.MatchesProtectedChain(
                0, 4, 2, 10, 20));
    }

    [Test]
    public void BindProtectedChain_RejectsStaleBiteDown()
    {
        EffectInstance previous =
            CreateSpecial(1, SpecialType.BiteDown);

        EffectInstance replacement =
            CreateSpecial(2, SpecialType.BiteDown);

        controller.TryApplyEffect(previous);
        controller.TryApplyEffect(replacement);

        Assert.IsFalse(
            controller.TryBindProtectedChain(
                previous, 0, 4, 2, 10, 20));

        Assert.IsFalse(replacement.HasProtectedChain);
    }

    [Test]
    public void ConsumeSingleUse_ConsumesOwnedEffectOnce()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.Calculate);

        controller.TryApplyEffect(effect);

        controller.TryBindLifetimeTurn(
            effect, 0, 3);

        Assert.IsTrue(
            controller.TryConsumeSingleUse(effect));

        Assert.IsFalse(
            controller.TryConsumeSingleUse(effect));

        Assert.IsTrue(effect.HasConsumedSingleUse);
        Assert.IsTrue(effect.IsActive);

        Assert.AreSame(
            effect, controller.ActiveSpecial);
    }

    [Test]
    public void ConsumeSingleUse_RejectsStaleInstance()
    {
        EffectInstance previous =
            CreateSpecial(1, SpecialType.Calculate);

        EffectInstance replacement =
            CreateSpecial(2, SpecialType.Calculate);

        controller.TryApplyEffect(previous);

        controller.TryBindLifetimeTurn(
            previous, 0, 3);

        controller.TryApplyEffect(replacement);

        Assert.IsFalse(
            controller.TryConsumeSingleUse(previous));

        Assert.IsFalse(
            replacement.HasConsumedSingleUse);
    }

    [Test]
    public void LifecycleOperations_RejectNullInstances()
    {
        Assert.IsFalse(
            controller.TryBindLifetimeTurn(
                null, 0, 3));

        Assert.IsFalse(
            controller.TryBindCurrentAttack(
                null, 0, 3, 10, 0));

        Assert.IsFalse(
            controller.TryBindProtectedChain(
                null, 0, 3, 2, 10, 20));

        Assert.IsFalse(
            controller.TryConsumeSingleUse(null));
    }

    [Test]
    public void Expiration_RemovesMatchingSpecialOnly()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Flow);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Confused);

        controller.TryApplyEffect(special);
        controller.TryApplyEffect(finisher);

        controller.TryBindLifetimeTurn(
            finisher, 0, 4);

        EffectExpirationResult result =
            controller.ExpireAtBoundary(
                Context(
                    EffectExpirationBoundary.AttackPhaseEnd));

        Assert.IsTrue(result.IsValidContext);
        Assert.IsTrue(result.HasExpiredEffects);
        Assert.AreEqual(1, result.ExpiredCount);

        Assert.AreSame(
            special, result.ExpiredSpecial);

        Assert.IsNull(result.ExpiredFinisher);
        Assert.IsNull(controller.ActiveSpecial);

        Assert.AreSame(
            finisher, controller.ActiveFinisher);

        Assert.IsTrue(special.IsExpired);
        Assert.IsTrue(finisher.IsActive);
    }

    [Test]
    public void Expiration_RemovesMatchingFinisherOnly()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Intimidate);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Rocked);

        controller.TryApplyEffect(special);
        controller.TryApplyEffect(finisher);

        controller.TryBindLifetimeTurn(
            finisher, 0, 4);

        EffectExpirationResult result =
            controller.ExpireAtBoundary(
                Context(
                    EffectExpirationBoundary.AttackPhaseEnd,
                    turn: 4));

        Assert.AreEqual(1, result.ExpiredCount);
        Assert.IsNull(result.ExpiredSpecial);

        Assert.AreSame(
            finisher, result.ExpiredFinisher);

        Assert.AreSame(
            special, controller.ActiveSpecial);

        Assert.IsNull(controller.ActiveFinisher);
    }

    [Test]
    public void Expiration_CanRemoveBothGroups()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.Calculate);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Staggered);

        controller.TryApplyEffect(special);
        controller.TryApplyEffect(finisher);

        controller.TryBindLifetimeTurn(
            special, 0, 4);

        controller.TryBindLifetimeTurn(
            finisher, 0, 4);

        EffectExpirationResult result =
            controller.ExpireAtBoundary(
                Context(
                    EffectExpirationBoundary.AttackPhaseEnd,
                    turn: 4));

        Assert.AreEqual(2, result.ExpiredCount);

        Assert.AreSame(
            special, result.ExpiredSpecial);

        Assert.AreSame(
            finisher, result.ExpiredFinisher);

        Assert.IsTrue(special.IsExpired);
        Assert.IsTrue(finisher.IsExpired);

        Assert.AreEqual(
            0, controller.ActiveEffectCount);
    }

    [Test]
    public void ChainExpiration_RemovesProtectedBiteDown()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.BiteDown);

        controller.TryApplyEffect(effect);

        controller.TryBindProtectedChain(
            effect, 0, 4, 2, 10, 20);

        EffectExpirationResult result =
            controller.ExpireAtBoundary(
                Context(
                    EffectExpirationBoundary.ChainEnd,
                    turn: 4,
                    player: 1,
                    sequence: 10,
                    chain: 20));

        Assert.AreEqual(1, result.ExpiredCount);

        Assert.AreSame(
            effect, result.ExpiredSpecial);

        Assert.IsTrue(effect.IsExpired);
        Assert.IsNull(controller.ActiveSpecial);
    }

    [Test]
    public void WrongChain_DoesNotRemoveBiteDown()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.BiteDown);

        controller.TryApplyEffect(effect);

        controller.TryBindProtectedChain(
            effect, 0, 4, 2, 10, 20);

        EffectExpirationResult result =
            controller.ExpireAtBoundary(
                Context(
                    EffectExpirationBoundary.ChainEnd,
                    turn: 4,
                    player: 1,
                    sequence: 10,
                    chain: 21));

        Assert.IsTrue(result.IsValidContext);
        Assert.IsFalse(result.HasExpiredEffects);

        Assert.AreSame(
            effect, controller.ActiveSpecial);
    }

    [Test]
    public void AttackExpiration_RemovesMatchingDefense()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.Block);

        controller.TryApplyEffect(effect);

        controller.TryBindCurrentAttack(
            effect, 0, 3, 10, 1);

        EffectExpirationResult result =
            controller.ExpireAtBoundary(
                Context(
                    EffectExpirationBoundary.AttackEnd,
                    player: 1,
                    sequence: 10,
                    attempt: 1));

        Assert.AreEqual(1, result.ExpiredCount);
        Assert.IsTrue(effect.IsExpired);
        Assert.IsNull(controller.ActiveSpecial);
    }

    [Test]
    public void MatchEnd_ExpiresAllOwnedEffects()
    {
        EffectInstance special =
            CreateSpecial(1, SpecialType.BiteDown);

        EffectInstance finisher =
            CreateFinisher(2, FinisherType.Rocked);

        controller.TryApplyEffect(special);
        controller.TryApplyEffect(finisher);

        EffectExpirationResult result =
            controller.ExpireAtBoundary(
                Context(
                    EffectExpirationBoundary.MatchEnd,
                    player: null));

        Assert.AreEqual(2, result.ExpiredCount);
        Assert.AreEqual(0, controller.ActiveEffectCount);
    }

    [Test]
    public void InvalidContext_DoesNotRemoveEffects()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.Flow);

        controller.TryApplyEffect(effect);

        EffectExpirationResult result =
            controller.ExpireAtBoundary(default);

        Assert.IsFalse(result.IsValidContext);
        Assert.AreEqual(0, result.ExpiredCount);

        Assert.AreSame(
            effect, controller.ActiveSpecial);
    }

    [Test]
    public void RepeatedExpiration_DoesNotReportDuplicateOutcome()
    {
        EffectInstance effect =
            CreateSpecial(1, SpecialType.Flow);

        controller.TryApplyEffect(effect);

        EffectExpirationContext context =
            Context(
                EffectExpirationBoundary.AttackPhaseEnd);

        EffectExpirationResult first =
            controller.ExpireAtBoundary(context);

        EffectExpirationResult second =
            controller.ExpireAtBoundary(context);

        Assert.AreEqual(1, first.ExpiredCount);
        Assert.AreEqual(0, second.ExpiredCount);
    }

    [Test]
    public void EmptyController_ReturnsValidEmptyResult()
    {
        EffectExpirationResult result =
            controller.ExpireAtBoundary(
                Context(
                    EffectExpirationBoundary.MatchEnd));

        Assert.IsTrue(result.IsValidContext);
        Assert.IsFalse(result.HasExpiredEffects);
        Assert.AreEqual(0, result.ExpiredCount);
    }
}