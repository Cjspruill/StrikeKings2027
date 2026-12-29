using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public class EffectResolverDefenseTests :
    MatchFoundationIntegrationFixture
{
    private readonly List<EffectData> definitions =
        new List<EffectData>();

    [TearDown]
    public void DestroyEffectDefinitions()
    {
        foreach (EffectData definition in definitions)
        {
            if (definition != null)
                UnityEngine.Object.DestroyImmediate(
                    definition);
        }

        definitions.Clear();
    }

    private EffectData CreateDefenseDefinition(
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

        return definition;
    }

    private void RunWithAttempt(
        bool accuracySuccess,
        Action<
            MatchController,
            AttackChainResolutionSession,
            AttackAttemptExecution> test)
    {
        MatchController controller = StartMatch();

        PlayerState attacker = controller.ActivePlayer;

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        Assert.IsTrue(
            controller.ResolveBeginDraw(
                attacker.PlayerId).Success);

        Assert.IsTrue(
            controller.CompleteEnergyPhase(
                attacker.PlayerId).Success);

        var definition = (AttackCardData)CreateDefinition(
            CardType.Attack,
            "test_defense_resolution");

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("eligibleTiers").intValue =
            (int)AttackTier.Tier1;

        serialized.FindProperty("energyCost").intValue = 0;

        serialized.FindProperty("accuracy").intValue =
            accuracySuccess ? 0 : 5;

        serialized.FindProperty("damage").intValue = 5;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var card = new CardInstance(
            10001,
            attacker.PlayerId,
            definition);

        controller.ZoneManager.RegisterCard(
            card, CardZone.Hand);

        var selection = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(
                    card.InstanceId,
                    AttackTier.Tier1)
            });

        var declaration =
            controller.DeclareAttackSequence(
                attacker.PlayerId,
                defender.PlayerId,
                selection);

        Assert.IsTrue(declaration.Success);

        AttackChainResolutionSession session =
            declaration.Session;

        try
        {
            var begun =
                controller.BeginAttackAttempt(
                    session,
                    0,
                    effectRollModifier:
                        accuracySuccess ? 0 : -100);

            Assert.IsTrue(begun.Success);

            AttackAttemptExecution execution =
                begun.OperationResult.Value.Execution;

            Assert.AreEqual(
                accuracySuccess,
                execution.Accuracy.IsSuccessful);

            test(controller, session, execution);
        }
        finally
        {
            CleanupAttempt(controller, session);
        }
    }

    private static void CleanupAttempt(
        MatchController controller,
        AttackChainResolutionSession session)
    {
        if (session.State ==
            AttackChainResolutionState.AwaitingContact)
        {
            var contact =
                controller.ResolveAttackContact(
                    session,
                    session.CurrentExecution);

            Assert.IsTrue(contact.Success);
        }

        if (session.State ==
            AttackChainResolutionState.AwaitingFinalization)
        {
            var finalization =
                controller.FinalizeAttackAttempt(
                    session,
                    session.CurrentAttackResult);

            Assert.IsTrue(finalization.Success);
        }

        if (session.State ==
            AttackChainResolutionState.Ready)
        {
            var interruption =
                controller.InterruptAttackSequence(
                    session,
                    session.Chain.ResolvedAttemptCount);

            Assert.IsTrue(interruption.Success);
        }
    }

    [Test]
    public void Constructor_RejectsNullAttackController()
    {
        MatchController controller = CreateMatch();

        Assert.Throws<ArgumentNullException>(
            () => new EffectResolver(
                controller.Match, null));
    }

    [Test]
    public void Constructor_RejectsForeignAttackController()
    {
        MatchController first = CreateMatch();
        MatchController second = CreateMatch();

        Assert.Throws<ArgumentException>(
            () => new EffectResolver(
                first.Match,
                second.Attacks));
    }

    [TestCase(SpecialType.Evade,
        AttackDefenseReaction.Evade)]
    [TestCase(SpecialType.Block,
        AttackDefenseReaction.Block)]
    [TestCase(SpecialType.PerfectBlock,
        AttackDefenseReaction.PerfectBlock)]
    [TestCase(SpecialType.SideStep,
        AttackDefenseReaction.SideStep)]
    public void ValidDefense_InstallsBoundEffect(
        SpecialType special,
        AttackDefenseReaction reaction)
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                AttackContext context =
                    execution.Context;

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        context.DefenderId,
                        CreateDefenseDefinition(special),
                        session,
                        execution);

                Assert.IsTrue(result.Success);

                PlayerState defender =
                    controller.Match.GetPlayer(
                        context.DefenderId);

                Assert.AreSame(
                    result.Instance,
                    defender.Effects.ActiveSpecial);

                Assert.AreEqual(
                    context.SequenceId,
                    result.Instance.BoundSequenceId);

                Assert.AreEqual(
                    context.AttemptIndex,
                    result.Instance.BoundAttemptIndex);

                DefenseEffectModifiers modifiers =
                    ModifierResolver.EvaluateDefenseModifiers(
                        defender.Effects,
                        context.TurnNumber,
                        context.RoundNumber,
                        context.SequenceId,
                        context.AttemptIndex,
                        true,
                        context.ChainId);

                Assert.AreEqual(
                    reaction, modifiers.Reaction);

                Assert.AreSame(
                    result.Instance,
                    modifiers.DefenseEffect);
            });
    }

    [Test]
    public void SideStep_PreservesUnboundAccuracyLifetime()
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        execution.Context.DefenderId,
                        CreateDefenseDefinition(
                            SpecialType.SideStep),
                        session,
                        execution);

                Assert.IsTrue(result.Success);

                Assert.IsNull(
                    result.Instance.BoundTurnNumber);

                Assert.IsTrue(
                    result.Instance.HasRemainingDefenseUse);

                Assert.IsTrue(
                    result.Instance.HasRemainingSingleUse);
            });
    }

    [Test]
    public void FailedAccuracy_RejectsDefense()
    {
        RunWithAttempt(
            false,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        execution.Context.DefenderId,
                        CreateDefenseDefinition(
                            SpecialType.Block),
                        session,
                        execution);

                Assert.AreEqual(
                    EffectResolutionOutcome
                        .InvalidActivationContext,
                    result.Outcome);

                Assert.IsNull(result.Instance);
            });
    }

    [Test]
    public void ForeignSession_IsRejected()
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                var foreign =
                    new AttackChainResolutionSession(
                        session.Chain);

                foreign.State = session.State;
                foreign.CurrentExecution = execution;

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        execution.Context.DefenderId,
                        CreateDefenseDefinition(
                            SpecialType.Block),
                        foreign,
                        execution);

                Assert.AreEqual(
                    EffectResolutionOutcome
                        .InvalidActivationContext,
                    result.Outcome);
            });
    }

    [Test]
    public void ForeignExecution_IsRejected()
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                var foreign = new AttackAttemptExecution(
                    execution.Context,
                    execution.Link,
                    execution.Accuracy,
                    execution.CostResolver,
                    execution.TierSubstitutionAuthorized);

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        execution.Context.DefenderId,
                        CreateDefenseDefinition(
                            SpecialType.Block),
                        session,
                        foreign);

                Assert.AreEqual(
                    EffectResolutionOutcome
                        .InvalidActivationContext,
                    result.Outcome);
            });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void MissingAttackEvidence_IsRejected(
        bool missingSession)
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        execution.Context.DefenderId,
                        CreateDefenseDefinition(
                            SpecialType.Block),
                        missingSession ? null : session,
                        missingSession ? execution : null);

                Assert.AreEqual(
                    EffectResolutionOutcome
                        .InvalidActivationContext,
                    result.Outcome);
            });
    }

    [Test]
    public void Attacker_CannotActivateDefendersEffect()
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        execution.Context.AttackerId,
                        CreateDefenseDefinition(
                            SpecialType.Block),
                        session,
                        execution);

                Assert.AreEqual(
                    EffectResolutionOutcome
                        .InvalidParticipants,
                    result.Outcome);
            });
    }

    [TestCase(SpecialType.Flow)]
    [TestCase(SpecialType.BiteDown)]
    [TestCase(SpecialType.SecondWind)]
    public void UnsupportedDefense_IsRejected(
        SpecialType special)
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        execution.Context.DefenderId,
                        CreateDefenseDefinition(special),
                        session,
                        execution);

                Assert.AreEqual(
                    EffectResolutionOutcome
                        .RequiresSpecializedResolution,
                    result.Outcome);
            });
    }

    [Test]
    public void InvalidDefinition_IsRejected()
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        execution.Context.DefenderId,
                        CreateDefenseDefinition(
                            SpecialType.Taunt),
                        session,
                        execution);

                Assert.AreEqual(
                    EffectResolutionOutcome.InvalidDefinition,
                    result.Outcome);
            });
    }

    [Test]
    public void ResolverWithoutAttackController_RejectsDefense()
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver =
                    new EffectResolver(controller.Match);

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        execution.Context.DefenderId,
                        CreateDefenseDefinition(
                            SpecialType.Block),
                        session,
                        execution);

                Assert.AreEqual(
                    EffectResolutionOutcome
                        .InvalidActivationContext,
                    result.Outcome);
            });
    }

    [Test]
    public void ResolvedAttack_RejectsLateDefense()
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                Assert.IsTrue(
                    controller.ResolveAttackContact(
                        session,
                        execution).Success);

                EffectResolutionResult result =
                    resolver.TryResolveDefenseEffect(
                        execution.Context.DefenderId,
                        CreateDefenseDefinition(
                            SpecialType.Block),
                        session,
                        execution);

                Assert.AreEqual(
                    EffectResolutionOutcome
                        .InvalidActivationContext,
                    result.Outcome);
            });
    }

    [Test]
    public void NewDefense_ReplacesPreviousDefense()
    {
        RunWithAttempt(
            true,
            (controller, session, execution) =>
            {
                var resolver = new EffectResolver(
                    controller.Match,
                    controller.Attacks);

                int defenderId =
                    execution.Context.DefenderId;

                EffectResolutionResult first =
                    resolver.TryResolveDefenseEffect(
                        defenderId,
                        CreateDefenseDefinition(
                            SpecialType.Block),
                        session,
                        execution);

                EffectResolutionResult second =
                    resolver.TryResolveDefenseEffect(
                        defenderId,
                        CreateDefenseDefinition(
                            SpecialType.PerfectBlock),
                        session,
                        execution);

                Assert.IsTrue(first.Success);
                Assert.IsTrue(second.Success);

                Assert.AreEqual(
                    EffectSlotChangeOutcome.Replaced,
                    second.SlotOutcome);

                Assert.IsTrue(first.Instance.IsExpired);

                Assert.AreNotEqual(
                    first.Instance.InstanceId,
                    second.Instance.InstanceId);

                PlayerState defender =
                    controller.Match.GetPlayer(defenderId);

                Assert.AreSame(
                    second.Instance,
                    defender.Effects.ActiveSpecial);
            });
    }
}