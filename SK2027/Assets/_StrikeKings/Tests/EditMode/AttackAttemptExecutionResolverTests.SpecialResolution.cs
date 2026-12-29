using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    [TestCase(SpecialType.Evade)]
    [TestCase(SpecialType.Block)]
    [TestCase(SpecialType.PerfectBlock)]
    [TestCase(SpecialType.SideStep)]
    public void IntegratedDefenseSpecial_PreservesParentAttack(
        SpecialType special)
    {
        Initialize();

        var controller = CreateAttackController();

        var resolver = new SpecialCardResolver(
            new EffectResolver(match, controller));

        var cardDefinition =
            ScriptableObject
                .CreateInstance<SpecialCardData>();

        var effectDefinition =
            ScriptableObject
                .CreateInstance<EffectData>();

        try
        {
            var serializedCard =
                new SerializedObject(cardDefinition);

            serializedCard.FindProperty("specialType")
                .intValue = (int)special;

            serializedCard.FindProperty("triggers")
                .intValue = (int)SpecialTrigger.BeforeDamage;

            serializedCard
                .ApplyModifiedPropertiesWithoutUndo();

            var serializedEffect =
                new SerializedObject(effectDefinition);

            serializedEffect.FindProperty("specialType")
                .intValue = (int)special;

            serializedEffect
                .ApplyModifiedPropertiesWithoutUndo();

            var card = new CardInstance(
                1000,
                defender.PlayerId,
                cardDefinition);

            zones.RegisterCard(
                card,
                CardZone.Hand);

            var session = DeclareControllerSequence(
                controller,
                Register(1, accuracy: 0));

            var begun =
                controller.TryBeginNextAttempt(
                    session,
                    0);

            Assert.That(begun.Success, Is.True);

            var result =
                resolver.TryResolveLiveAttackSpecial(
                    defender.PlayerId,
                    card.InstanceId,
                    match.TurnNumber,
                    match.RoundNumber,
                    SpecialActivationTiming
                        .IncomingAttackBeforeDamage,
                    session,
                    0,
                    effectDefinition,
                    begun.Execution);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    SpecialCardResolutionOutcome.Resolved));

            Assert.That(result.WasCommitted, Is.True);
            Assert.That(result.WasFinalized, Is.True);

            Assert.That(
                result.Commitment.IsFinalized,
                Is.True);

            Assert.That(
                result.FinalizationResult.Value
                    .Finalization.PreservedAttackResolution,
                Is.True);

            Assert.That(
                defender.Effects.ActiveSpecial.Special,
                Is.EqualTo(special));

            Assert.That(
                zones.GetZone(card.InstanceId),
                Is.EqualTo(CardZone.DiscardPile));

            Assert.That(
                zones.GetZone(1),
                Is.EqualTo(CardZone.Resolving));

            Assert.That(
                controller.ActiveSession,
                Is.SameAs(session));

            Assert.That(
                session.CurrentExecution,
                Is.SameAs(begun.Execution));

            Assert.That(
                session.State,
                Is.EqualTo(
                    AttackChainResolutionState
                        .AwaitingContact));

            Assert.That(match.IsResolving, Is.True);

            Assert.That(
                resolver.HasActiveCommitment,
                Is.False);

            Assert.That(
                resolver.IsResolvingSpecial,
                Is.False);
        }
        finally
        {
            Object.DestroyImmediate(cardDefinition);
            Object.DestroyImmediate(effectDefinition);
        }
    }
}