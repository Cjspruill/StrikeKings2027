using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;
using UnityEditor;
using UnityEngine;

public sealed class EffectResolverConsumptionTests
    : MatchFoundationIntegrationFixture
{
    private readonly List<EffectData> definitions =
        new List<EffectData>();

    private int nextActivationId = 1;

    [TearDown]
    public void DestroyConsumptionDefinitions()
    {
        foreach (EffectData definition in definitions)
        {
            UnityEngine.Object.DestroyImmediate(
                definition);
        }

        definitions.Clear();
    }

    private EffectInstance InstallEffect(
        MatchController controller,
        PlayerState source,
        PlayerState owner,
        SpecialType special = SpecialType.None,
        FinisherType finisher = FinisherType.None)
    {
        var definition =
            ScriptableObject.CreateInstance<EffectData>();

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)special;

        serialized.FindProperty("finisherType")
            .intValue = (int)finisher;

        if (special == SpecialType.FightOrFlight)
        {
            serialized.FindProperty("fightOrFlightChoice")
                .intValue = (int)FightOrFlightChoice.Fight;
        }

        serialized.ApplyModifiedPropertiesWithoutUndo();

        definitions.Add(definition);

        Assert.IsTrue(definition.IsValidDefinition);

        var instance = new EffectInstance(
            nextActivationId++,
            source.PlayerId,
            owner.PlayerId,
            definition,
            controller.TurnNumber,
            controller.RoundNumber);

        if (special == SpecialType.SideStep)
        {
            Assert.IsTrue(
                instance.TryBindCurrentAttack(
                    owner.PlayerId,
                    controller.TurnNumber,
                    controller.TurnNumber,
                    0));
        }

        Assert.AreEqual(
            EffectSlotChangeOutcome.Applied,
            owner.Effects.TryApplyEffect(instance));

        if (special == SpecialType.SideStep)
        {
            Assert.IsTrue(
                owner.Effects.TryConsumeDefenseUse(
                    instance));
        }

        return instance;
    }

    private static void InitializeTurn(
        MatchController controller)
    {
        if (!controller.TurnManager.IsCurrentTurnInitialized)
        {
            Assert.IsTrue(
                controller.TurnManager.TryInitializeCurrentTurn());
        }
    }

    private static void AdvanceToAttack(
        MatchState match)
    {
        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.EnergyPlacement));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Attack));
    }

    private static void AdvanceToNextTurn(
        MatchController controller)
    {
        MatchState match = controller.Match;

        PlayerState next =
            match.GetOpponent(
                match.ActivePlayer.PlayerId);

        AdvanceToAttack(match);

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.Cleanup));

        Assert.IsTrue(
            match.TryAdvancePhase(
                MatchPhase.End));

        int nextRound =
            ReferenceEquals(next, match.OpeningPlayer)
                ? match.RoundNumber + 1
                : match.RoundNumber;

        Assert.IsTrue(
            match.TryBeginNextTurn(
                next.PlayerId,
                match.TurnNumber + 1,
                nextRound));

        InitializeTurn(controller);
    }

    private void RunAttackScenario(
        SpecialType special,
        bool staggered,
        int accuracy,
        Action<
            MatchController,
            EffectResolver,
            AttackChainResolutionSession,
            EffectInstance,
            EffectInstance> action)
    {
        MatchController controller = StartMatch();

        MatchState match = controller.Match;

        InitializeTurn(controller);

        EffectResolver effects =
            EffectResolver.CreateForMatch(controller);

        EffectInstance specialInstance = null;
        EffectInstance staggerInstance = null;

        bool requiresPreviousTurn =
            staggered ||
            special == SpecialType.SideStep;

        if (requiresPreviousTurn)
        {
            PlayerState source = match.ActivePlayer;

            PlayerState owner =
                match.GetOpponent(source.PlayerId);

            if (staggered)
            {
                staggerInstance =
                    InstallEffect(
                        controller,
                        source,
                        owner,
                        finisher: FinisherType.Staggered);
            }

            if (special == SpecialType.SideStep)
            {
                specialInstance =
                    InstallEffect(
                        controller,
                        owner,
                        owner,
                        special: SpecialType.SideStep);
            }

            AdvanceToNextTurn(controller);
        }

        PlayerState attacker = match.ActivePlayer;

        PlayerState defender =
            match.GetOpponent(attacker.PlayerId);

        if (special != SpecialType.None &&
            special != SpecialType.SideStep)
        {
            specialInstance =
                InstallEffect(
                    controller,
                    attacker,
                    attacker,
                    special: special);
        }

        AdvanceToAttack(match);

        Assert.IsTrue(
            effects.TryBindAttackPhaseEffects(
                attacker.PlayerId,
                match.TurnNumber,
                match.RoundNumber));

        var attackDefinition =
            (AttackCardData)CreateDefinition(
                CardType.Attack,
                "consumption_test_attack");

        var serialized =
            new SerializedObject(attackDefinition);

        serialized.FindProperty("accuracy")
            .intValue = accuracy;

        serialized.FindProperty("energyCost")
            .intValue = 0;

        serialized.FindProperty("damage")
            .intValue = 4;

        serialized.FindProperty("eligibleTiers")
            .intValue = (int)AttackTier.Tier1;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var card = new CardInstance(
            10000,
            attacker.PlayerId,
            attackDefinition);

        controller.ZoneManager.RegisterCard(
            card,
            CardZone.Hand);

        var selection =
            new AttackSequenceSelection(
                new[]
                {
                    new AttackSelection(
                        card.InstanceId,
                        AttackTier.Tier1)
                });

        try
        {
            var declaration =
                controller.Attacks.TryDeclareSequence(
                    attacker.PlayerId,
                    defender.PlayerId,
                    selection);

            Assert.IsTrue(declaration.Success);

            action(
                controller,
                effects,
                declaration.Session,
                specialInstance,
                staggerInstance);
        }
        finally
        {
            if (match.IsResolving)
            {
                match.TryEndResolution();
            }
        }
    }

    private static AttackAttemptExecution BeginAttempt(
        MatchController controller,
        AttackChainResolutionSession session,
        bool includeAccuracyBonus = true)
    {
        var modifiers =
            ModifierResolver.EvaluateAttackModifiers(
                controller.ActivePlayer.Effects,
                controller.TurnNumber,
                controller.RoundNumber);

        var begun =
            controller.Attacks.TryBeginNextAttempt(
                session,
                0,
                effectRollModifier:
                    includeAccuracyBonus
                        ? modifiers.AccuracyRollModifier
                        : 0);

        Assert.IsTrue(begun.Success);

        return begun.Execution;
    }

    private static AttackResult ResolveContact(
        MatchController controller,
        AttackChainResolutionSession session,
        AttackAttemptExecution execution,
        AttackDefenseReaction reaction,
        bool includeDamageBonus = true)
    {
        var modifiers =
            ModifierResolver.EvaluateAttackModifiers(
                controller.ActivePlayer.Effects,
                controller.TurnNumber,
                controller.RoundNumber);

        var contact =
            controller.Attacks.TryResolveContact(
                session,
                execution,
                defenseReaction: reaction,
                effectDamageModifier:
                    includeDamageBonus
                        ? modifiers.FlatDamageModifier
                        : 0,
                halveDamage: modifiers.HalveDamage);

        Assert.IsTrue(contact.Success);

        return contact.Attack;
    }

    [TestCase(0, false)]
    [TestCase(3, true)]
    public void Calculate_ConsumesOnlyOnActualRoll(
        int accuracy,
        bool expectedConsumption)
    {
        RunAttackScenario(
            SpecialType.Calculate,
            false,
            accuracy,
            (controller, effects, session, special, stagger) =>
            {
                AttackAttemptExecution execution =
                    BeginAttempt(controller, session);

                Assert.AreEqual(
                    expectedConsumption,
                    execution.Accuracy.WasRolled);

                Assert.AreEqual(
                    expectedConsumption,
                    effects.TryConsumeAccuracyRollEffect(
                        session,
                        execution,
                        special));

                Assert.AreEqual(
                    expectedConsumption,
                    special.HasConsumedSingleUse);

                Assert.IsFalse(
                    effects.TryConsumeAccuracyRollEffect(
                        session,
                        execution,
                        special));
            });
    }

    [Test]
    public void Calculate_UnappliedModifier_IsNotConsumed()
    {
        RunAttackScenario(
            SpecialType.Calculate,
            false,
            3,
            (controller, effects, session, special, stagger) =>
            {
                AttackAttemptExecution execution =
                    BeginAttempt(
                        controller,
                        session,
                        includeAccuracyBonus: false);

                Assert.IsFalse(
                    effects.TryConsumeAccuracyRollEffect(
                        session,
                        execution,
                        special));

                Assert.IsFalse(
                    special.HasConsumedSingleUse);
            });
    }

    [Test]
    public void SideStep_ConsumesRemainingAccuracyBonus()
    {
        RunAttackScenario(
            SpecialType.SideStep,
            false,
            3,
            (controller, effects, session, special, stagger) =>
            {
                Assert.IsTrue(
                    special.HasConsumedDefenseUse);

                Assert.IsFalse(
                    special.HasConsumedSingleUse);

                AttackAttemptExecution execution =
                    BeginAttempt(controller, session);

                Assert.IsTrue(
                    effects.TryConsumeAccuracyRollEffect(
                        session,
                        execution,
                        special));

                Assert.IsTrue(
                    special.HasConsumedSingleUse);

                Assert.IsTrue(
                    special.HasConsumedDefenseUse);
            });
    }

    [TestCase(
        SpecialType.FightOrFlight,
        AttackDefenseReaction.None)]
    [TestCase(
        SpecialType.FightOrFlight,
        AttackDefenseReaction.Evade)]
    [TestCase(
        SpecialType.AdrenalineRush,
        AttackDefenseReaction.None)]
    [TestCase(
        SpecialType.AdrenalineRush,
        AttackDefenseReaction.Evade)]
    public void DamageBonus_ConsumesOnResolvedAttack(
        SpecialType specialType,
        AttackDefenseReaction reaction)
    {
        RunAttackScenario(
            specialType,
            false,
            0,
            (controller, effects, session, special, stagger) =>
            {
                AttackAttemptExecution execution =
                    BeginAttempt(controller, session);

                AttackResult attack =
                    ResolveContact(
                        controller,
                        session,
                        execution,
                        reaction);

                Assert.IsTrue(
                    effects.TryConsumeResolvedAttackEffects(
                        session,
                        attack,
                        special,
                        null,
                        out int consumedCount));

                Assert.AreEqual(1, consumedCount);

                Assert.IsTrue(
                    special.HasConsumedSingleUse);

                Assert.IsFalse(
                    effects.TryConsumeResolvedAttackEffects(
                        session,
                        attack,
                        special,
                        null,
                        out _));
            });
    }

    [TestCase(AttackDefenseReaction.None, true)]
    [TestCase(AttackDefenseReaction.Block, true)]
    [TestCase(AttackDefenseReaction.Evade, false)]
    public void Staggered_ConsumesOnlyOnContact(
        AttackDefenseReaction reaction,
        bool expectedConsumption)
    {
        RunAttackScenario(
            SpecialType.None,
            true,
            0,
            (controller, effects, session, special, stagger) =>
            {
                AttackAttemptExecution execution =
                    BeginAttempt(controller, session);

                AttackResult attack =
                    ResolveContact(
                        controller,
                        session,
                        execution,
                        reaction);

                Assert.AreEqual(
                    expectedConsumption,
                    attack.IsContact);

                Assert.IsTrue(
                    effects.TryConsumeResolvedAttackEffects(
                        session,
                        attack,
                        null,
                        stagger,
                        out int consumedCount));

                Assert.AreEqual(
                    expectedConsumption ? 1 : 0,
                    consumedCount);

                Assert.AreEqual(
                    expectedConsumption,
                    stagger.HasConsumedSingleUse);
            });
    }

    [Test]
    public void Consumption_BothGroups_ConsumeIndependently()
    {
        RunAttackScenario(
            SpecialType.FightOrFlight,
            true,
            0,
            (controller, effects, session, special, stagger) =>
            {
                AttackAttemptExecution execution =
                    BeginAttempt(controller, session);

                AttackResult attack =
                    ResolveContact(
                        controller,
                        session,
                        execution,
                        AttackDefenseReaction.None);

                Assert.IsTrue(
                    effects.TryConsumeResolvedAttackEffects(
                        session,
                        attack,
                        special,
                        stagger,
                        out int consumedCount));

                Assert.AreEqual(2, consumedCount);

                Assert.IsTrue(
                    special.HasConsumedSingleUse);

                Assert.IsTrue(
                    stagger.HasConsumedSingleUse);
            });
    }

    [Test]
    public void DamageBonus_UnappliedModifier_IsNotConsumed()
    {
        RunAttackScenario(
            SpecialType.FightOrFlight,
            false,
            0,
            (controller, effects, session, special, stagger) =>
            {
                AttackAttemptExecution execution =
                    BeginAttempt(controller, session);

                AttackResult attack =
                    ResolveContact(
                        controller,
                        session,
                        execution,
                        AttackDefenseReaction.None,
                        includeDamageBonus: false);

                Assert.IsFalse(
                    effects.TryConsumeResolvedAttackEffects(
                        session,
                        attack,
                        special,
                        null,
                        out int consumedCount));

                Assert.AreEqual(0, consumedCount);

                Assert.IsFalse(
                    special.HasConsumedSingleUse);
            });
    }

    [Test]
    public void Consumption_MissingExpectedEffect_IsRejected()
    {
        RunAttackScenario(
            SpecialType.AdrenalineRush,
            false,
            0,
            (controller, effects, session, special, stagger) =>
            {
                AttackAttemptExecution execution =
                    BeginAttempt(controller, session);

                AttackResult attack =
                    ResolveContact(
                        controller,
                        session,
                        execution,
                        AttackDefenseReaction.None);

                Assert.IsFalse(
                    effects.TryConsumeResolvedAttackEffects(
                        session,
                        attack,
                        null,
                        null,
                        out int consumedCount));

                Assert.AreEqual(0, consumedCount);

                Assert.IsFalse(
                    special.HasConsumedSingleUse);
            });
    }
}