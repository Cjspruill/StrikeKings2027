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
    public void CommittedDefenseSpecial_ExecutesWithinLiveAttack(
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

            var committed =
                resolver.TryCommitLiveAttackSpecial(
                    defender.PlayerId,
                    card.InstanceId,
                    match.TurnNumber,
                    match.RoundNumber,
                    SpecialActivationTiming
                        .IncomingAttackBeforeDamage,
                    session,
                    0,
                    begun.Execution);

            Assert.That(
                committed.Success,
                Is.True,
                committed.Outcome.ToString());

            var result =
                resolver.TryExecuteCommittedSpecial(
                    committed.Commitment,
                    effectDefinition);

            Assert.That(
                result.Success,
                Is.True,
                result.Outcome.ToString());

            Assert.That(
                result.EffectResolution.Value.Instance,
                Is.SameAs(
                    defender.Effects.ActiveSpecial));

            Assert.That(
                committed.Commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState
                        .AwaitingFinalization));

            Assert.That(
                committed.Commitment.OwnsMatchResolution,
                Is.False);

            Assert.That(
                match.IsResolving,
                Is.True);

            Assert.That(
                session.State,
                Is.EqualTo(
                    AttackChainResolutionState
                        .AwaitingContact));

            Assert.That(
                session.CurrentExecution,
                Is.SameAs(begun.Execution));

            Assert.That(
                zones.GetZone(1),
                Is.EqualTo(CardZone.Resolving));

            Assert.That(
                zones.GetZone(card.InstanceId),
                Is.EqualTo(CardZone.Resolving));

            var finalization =
    resolver.TryFinalizeCommittedSpecial(
        committed.Commitment);

            Assert.That(
                finalization.Success,
                Is.True);

            Assert.That(
                finalization.Finalization.PreservedAttackResolution,
                Is.True);

            Assert.That(
                finalization.Finalization.ReleasedMatchResolution,
                Is.False);

            Assert.That(
                committed.Commitment.IsFinalized,
                Is.True);

            Assert.That(
                resolver.HasActiveCommitment,
                Is.False);

            Assert.That(
                zones.GetZone(card.InstanceId),
                Is.EqualTo(CardZone.DiscardPile));

            Assert.That(
                zones.GetZone(1),
                Is.EqualTo(CardZone.Resolving));

            Assert.That(
                match.IsResolving,
                Is.True);

            Assert.That(
                controller.ActiveSession,
                Is.SameAs(session));

            Assert.That(
                session.CurrentExecution,
                Is.SameAs(begun.Execution));

            Assert.That(
                session.State,
                Is.EqualTo(
                    AttackChainResolutionState.AwaitingContact));
        }
        finally
        {
            Object.DestroyImmediate(cardDefinition);
            Object.DestroyImmediate(effectDefinition);
        }
    }
}