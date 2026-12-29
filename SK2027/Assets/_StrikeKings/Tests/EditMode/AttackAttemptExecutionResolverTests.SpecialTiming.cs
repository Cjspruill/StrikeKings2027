using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;
using UnityEngine;

public partial class AttackAttemptExecutionResolverTests
{
    private readonly List<SpecialCardData>
        specialTimingDefinitions =
            new List<SpecialCardData>();

    private int nextSpecialTimingCardId = 10000;

    [TearDown]
    public void DestroySpecialTimingDefinitions()
    {
        foreach (SpecialCardData definition in
                 specialTimingDefinitions)
        {
            UnityEngine.Object.DestroyImmediate(
                definition);
        }

        specialTimingDefinitions.Clear();
    }

    private CardInstance RegisterSpecialTimingCard(
        PlayerState owner,
        SpecialType special)
    {
        var definition =
            ScriptableObject.CreateInstance<SpecialCardData>();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        specialTimingDefinitions.Add(definition);

        var card = new CardInstance(
            nextSpecialTimingCardId++,
            owner.PlayerId,
            definition);

        zones.RegisterCard(
            card,
            CardZone.Hand);

        return card;
    }

    private SpecialCardResolver CreateSpecialTimingResolver(
        AttackController controller)
    {
        return new SpecialCardResolver(
            new EffectResolver(match, controller));
    }

    private static SpecialActivationValidationResult
        ValidateLiveSpecial(
            SpecialCardResolver resolver,
            CardInstance card,
            SpecialActivationTiming timing,
            AttackChainResolutionSession session,
            int attemptIndex,
            AttackAttemptExecution execution = null,
            AttackResult attack = null,
            FightOrFlightChoice choice =
                FightOrFlightChoice.None)
    {
        return resolver.ValidateLiveAttackActivation(
            card.OwnerId,
            card.InstanceId,
            resolver.Match.TurnNumber,
            resolver.Match.RoundNumber,
            timing,
            session,
            attemptIndex,
            execution,
            attack,
            choice);
    }

    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.Fight,
        true)]
    [TestCase(
        SpecialType.FightOrFlight,
        FightOrFlightChoice.Flight,
        false)]
    [TestCase(
        SpecialType.Flow,
        FightOrFlightChoice.None,
        true)]
    [TestCase(
        SpecialType.BurnOut,
        FightOrFlightChoice.None,
        true)]
    [TestCase(
        SpecialType.Calculate,
        FightOrFlightChoice.None,
        true)]
    [TestCase(
        SpecialType.AdrenalineRush,
        FightOrFlightChoice.None,
        true)]
    [TestCase(
        SpecialType.SecondWind,
        FightOrFlightChoice.None,
        true)]
    [TestCase(
        SpecialType.DigDeep,
        FightOrFlightChoice.None,
        false)]
    [TestCase(
        SpecialType.Intimidate,
        FightOrFlightChoice.None,
        false)]
    [TestCase(
        SpecialType.Block,
        FightOrFlightChoice.None,
        false)]
    public void BeforeOwnAttempt_ValidatesSpecialTiming(
        SpecialType special,
        FightOrFlightChoice choice,
        bool expectedEligibility)
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                attacker,
                special);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0));

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming.BeforeOwnAttackAttempt,
                session,
                0,
                choice: choice);

        Assert.AreEqual(
            expectedEligibility,
            result.IsEligibleForPrerequisiteValidation);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(card.InstanceId));

        Assert.IsTrue(
            resolver.Allowances.TryGetAllowance(
                attacker.PlayerId,
                out _,
                out int uses));

        Assert.AreEqual(0, uses);
    }

    [TestCase(SpecialType.Evade, true)]
    [TestCase(SpecialType.Block, true)]
    [TestCase(SpecialType.PerfectBlock, true)]
    [TestCase(SpecialType.SideStep, true)]
    [TestCase(SpecialType.BiteDown, true)]
    [TestCase(SpecialType.AdrenalineRush, true)]
    [TestCase(SpecialType.SecondWind, true)]
    [TestCase(SpecialType.Flow, false)]
    [TestCase(SpecialType.Intimidate, false)]
    [TestCase(SpecialType.Calculate, false)]
    [TestCase(SpecialType.DigDeep, false)]
    public void IncomingBeforeDamage_ValidatesSpecialTiming(
        SpecialType special,
        bool expectedEligibility)
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                defender,
                special);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0));

        var begun =
            controller.TryBeginNextAttempt(
                session,
                0);

        Assert.IsTrue(begun.Success);

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                session,
                0,
                begun.Execution);

        Assert.AreEqual(
            expectedEligibility,
            result.IsEligibleForPrerequisiteValidation);

        Assert.AreEqual(
            CardZone.Hand,
            zones.GetZone(card.InstanceId));
    }

    [TestCase(SpecialType.AdrenalineRush, true)]
    [TestCase(SpecialType.SecondWind, true)]
    [TestCase(SpecialType.Evade, false)]
    [TestCase(SpecialType.Block, false)]
    [TestCase(SpecialType.BiteDown, false)]
    [TestCase(SpecialType.Intimidate, false)]
    public void AfterIncomingDamage_ValidatesSpecialTiming(
        SpecialType special,
        bool expectedEligibility)
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                defender,
                special);

        var session =
            DeclareControllerSequence(
                controller,
                Register(
                    1,
                    accuracy: 0,
                    damage: 1));

        AttackResult attack =
            ResolveControllerAttack(
                controller,
                session);

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming
                    .AfterIncomingAttackDamage,
                session,
                0,
                session.CurrentExecution,
                attack);

        Assert.AreEqual(
            expectedEligibility,
            result.IsEligibleForPrerequisiteValidation);
    }

    [TestCase(
        SpecialActivationTiming.BeforeOwnAttackAttempt)]
    [TestCase(
        SpecialActivationTiming.IncomingAttackBeforeDamage)]
    [TestCase(
        SpecialActivationTiming.AfterIncomingAttackDamage)]
    public void LiveTiming_WrongPlayer_IsRejected(
        SpecialActivationTiming timing)
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        PlayerState owner =
            timing == SpecialActivationTiming.BeforeOwnAttackAttempt
                ? defender
                : attacker;

        CardInstance card =
            RegisterSpecialTimingCard(
                owner,
                SpecialType.SecondWind);

        var session =
            DeclareControllerSequence(
                controller,
                Register(
                    1,
                    accuracy: 0,
                    damage: 1));

        AttackAttemptExecution execution = null;
        AttackResult attack = null;

        if (timing !=
            SpecialActivationTiming.BeforeOwnAttackAttempt)
        {
            var begun =
                controller.TryBeginNextAttempt(
                    session,
                    0);

            Assert.IsTrue(begun.Success);

            execution = begun.Execution;

            if (timing ==
                SpecialActivationTiming.AfterIncomingAttackDamage)
            {
                var resolved =
                    controller.TryResolveContact(
                        session,
                        execution);

                Assert.IsTrue(resolved.Success);

                attack = resolved.Attack;
            }
        }

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                timing,
                session,
                0,
                execution,
                attack);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationContext,
            result.Outcome);
    }

    [Test]
    public void IncomingBeforeDamage_AccuracyMiss_IsRejected()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                defender,
                SpecialType.Evade);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 3));

        var begun =
            controller.TryBeginNextAttempt(
                session,
                0,
                effectRollModifier: -100);

        Assert.IsTrue(begun.Success);

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                session,
                0,
                begun.Execution);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationContext,
            result.Outcome);
    }

    [Test]
    public void LiveTiming_ForeignSession_IsRejected()
    {
        Initialize();

        AttackController original =
            CreateAttackController();

        AttackController foreign =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(foreign);

        CardInstance card =
            RegisterSpecialTimingCard(
                attacker,
                SpecialType.Calculate);

        var session =
            DeclareControllerSequence(
                original,
                Register(1, accuracy: 0));

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming.BeforeOwnAttackAttempt,
                session,
                0);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationContext,
            result.Outcome);
    }

    [Test]
    public void LiveTiming_StaleAttemptIndex_IsRejected()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                attacker,
                SpecialType.Calculate);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0));

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming.BeforeOwnAttackAttempt,
                session,
                1);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationContext,
            result.Outcome);
    }

    [Test]
    public void LiveTiming_PreviousExecution_IsRejected()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                defender,
                SpecialType.Block);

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

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                session,
                1,
                first.Execution);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationContext,
            result.Outcome);
    }

    [Test]
    public void BiteDown_IndependentAttack_IsRejected()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                defender,
                SpecialType.BiteDown);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 3),
                Register(2, accuracy: 0));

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

        var second =
            controller.TryBeginNextAttempt(
                session,
                1);

        Assert.IsTrue(second.Success);

        Assert.IsNull(
            second.Execution.Context.ChainId);

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                session,
                1,
                second.Execution);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationTiming,
            result.Outcome);
    }

    [Test]
    public void AfterIncomingDamage_Miss_IsRejected()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                defender,
                SpecialType.SecondWind);

        var session =
            DeclareControllerSequence(
                controller,
                Register(1, accuracy: 3));

        AttackResult attack =
            ResolveControllerAttack(
                controller,
                session,
                effectRollModifier: -100);

        Assert.IsTrue(attack.IsMiss);

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming
                    .AfterIncomingAttackDamage,
                session,
                0,
                session.CurrentExecution,
                attack);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .InvalidActivationContext,
            result.Outcome);
    }

    [Test]
    public void AfterIncomingDamage_DefeatedPlayer_IsRejected()
    {
        Initialize();

        AttackController controller =
            CreateAttackController();

        SpecialCardResolver resolver =
            CreateSpecialTimingResolver(controller);

        CardInstance card =
            RegisterSpecialTimingCard(
                defender,
                SpecialType.SecondWind);

        var session =
            DeclareControllerSequence(
                controller,
                Register(
                    1,
                    accuracy: 0,
                    damage: 10000));

        AttackResult attack =
            ResolveControllerAttack(
                controller,
                session);

        Assert.IsTrue(attack.DefenderDefeated);

        var result =
            ValidateLiveSpecial(
                resolver,
                card,
                SpecialActivationTiming
                    .AfterIncomingAttackDamage,
                session,
                0,
                session.CurrentExecution,
                attack);

        Assert.AreEqual(
            SpecialActivationValidationOutcome
                .ParticipantUnavailable,
            result.Outcome);
    }
}