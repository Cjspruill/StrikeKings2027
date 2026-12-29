using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using StrikeKings.Core;

public sealed partial class SpecialCardExecutionTests
{
    private static SpecialCardResolutionResult
        ResolveOpenSpecial(
            MatchController controller,
            SpecialCardResolver resolver,
            CardInstance card,
            EffectData definition,
            FightOrFlightChoice choice =
                FightOrFlightChoice.None)
    {
        return resolver.TryResolveOpenPhaseSpecial(
            card.OwnerId,
            card.InstanceId,
            controller.TurnNumber,
            controller.RoundNumber,
            SpecialActivationTiming.OwnTurnOpenPhase,
            definition,
            choice);
    }

    [Test]
    public void IntegratedResolution_PersistentSpecial_CompletesLifecycle()
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var owner = controller.ActivePlayer;

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        var definition =
            CreateExecutionDefinition(
                SpecialType.Calculate);

        try
        {
            int handBefore = owner.HandCount;

            int discardBefore = owner.DiscardCount;

            var result = ResolveOpenSpecial(
                controller,
                resolver,
                card,
                definition);

            Assert.That(result.Success, Is.True);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    SpecialCardResolutionOutcome.Resolved));

            Assert.That(result.WasCommitted, Is.True);
            Assert.That(result.WasFinalized, Is.True);

            Assert.That(
                result.HasCommittedActivation,
                Is.True);

            Assert.That(
                result.Commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState.Finalized));

            Assert.That(
                owner.HandCount,
                Is.EqualTo(handBefore - 1));

            Assert.That(
                owner.DiscardCount,
                Is.EqualTo(discardBefore + 1));

            Assert.That(
                owner.Effects.ActiveSpecial.Special,
                Is.EqualTo(SpecialType.Calculate));

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.DiscardPile));

            Assert.That(controller.IsResolving, Is.False);
            Assert.That(resolver.IsResolvingSpecial, Is.False);
            Assert.That(resolver.HasActiveCommitment, Is.False);

            Assert.That(
                resolver.Allowances.TryGetAllowance(
                    owner.PlayerId,
                    out _,
                    out int committedUses),
                Is.True);

            Assert.That(committedUses, Is.EqualTo(1));
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void IntegratedResolution_DigDeep_DrawsAndDiscards()
    {
        var controller = StartMatch();

        var owner = controller.ActivePlayer;

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.DigDeep);

        var definition =
            CreateExecutionDefinition(
                SpecialType.DigDeep);

        try
        {
            int handBefore = owner.HandCount;

            int deckBefore = owner.DeckCount;

            var result = ResolveOpenSpecial(
                controller,
                resolver,
                card,
                definition);

            Assert.That(result.Success, Is.True);

            Assert.That(
                owner.HandCount,
                Is.EqualTo(handBefore + 2));

            Assert.That(
                owner.DeckCount,
                Is.EqualTo(deckBefore - 3));

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.Null);

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.DiscardPile));

            Assert.That(controller.IsResolving, Is.False);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void IntegratedResolution_InvalidDefinition_DoesNotCommit(
        bool useNull)
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        var incorrect =
            CreateExecutionDefinition(
                SpecialType.Flow);

        var correct =
            CreateExecutionDefinition(
                SpecialType.Calculate);

        try
        {
            var rejected = ResolveOpenSpecial(
                controller,
                resolver,
                card,
                useNull ? null : incorrect);

            Assert.That(
                rejected.Outcome,
                Is.EqualTo(
                    SpecialCardResolutionOutcome
                        .InvalidEffectDefinition));

            Assert.That(rejected.WasCommitted, Is.False);
            Assert.That(rejected.WasFinalized, Is.False);

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.Hand));

            Assert.That(controller.IsResolving, Is.False);

            Assert.That(
                resolver.Allowances.TryGetAllowance(
                    card.OwnerId,
                    out _,
                    out int committedUses),
                Is.True);

            Assert.That(committedUses, Is.Zero);

            var corrected = ResolveOpenSpecial(
                controller,
                resolver,
                card,
                correct);

            Assert.That(corrected.Success, Is.True);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(incorrect);
            Object.DestroyImmediate(correct);
        }
    }

    [Test]
    public void IntegratedResolution_IncorrectChoice_DoesNotCommit()
    {
        var controller = StartMatch();

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.FightOrFlight);

        var definition =
            CreateExecutionDefinition(
                SpecialType.FightOrFlight,
                FightOrFlightChoice.Fight);

        try
        {
            var result = ResolveOpenSpecial(
                controller,
                resolver,
                card,
                definition,
                FightOrFlightChoice.Flight);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    SpecialCardResolutionOutcome
                        .InvalidEffectDefinition));

            Assert.That(result.WasCommitted, Is.False);

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.Hand));

            Assert.That(controller.IsResolving, Is.False);

            Assert.That(
                resolver.Allowances.TryGetAllowance(
                    card.OwnerId,
                    out _,
                    out int committedUses),
                Is.True);

            Assert.That(committedUses, Is.Zero);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void IntegratedResolution_SecondSpecialInRound_IsRejected()
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var resolver =
            CreateExecutionResolver(controller);

        var first = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        var second = new CardInstance(
            1001,
            first.OwnerId,
            first.Definition);

        controller.ZoneManager.RegisterCard(
            second,
            CardZone.Hand);

        var definition =
            CreateExecutionDefinition(
                SpecialType.Calculate);

        try
        {
            Assert.That(
                ResolveOpenSpecial(
                    controller,
                    resolver,
                    first,
                    definition).Success,
                Is.True);

            var active =
                controller.ActivePlayer.Effects.ActiveSpecial;

            var rejected = ResolveOpenSpecial(
                controller,
                resolver,
                second,
                definition);

            Assert.That(
                rejected.Outcome,
                Is.EqualTo(
                    SpecialCardResolutionOutcome
                        .CommitmentRejected));

            Assert.That(rejected.WasCommitted, Is.False);

            Assert.That(
                controller.ZoneManager.GetZone(
                    second.InstanceId),
                Is.EqualTo(CardZone.Hand));

            Assert.That(
                controller.ActivePlayer.Effects.ActiveSpecial,
                Is.SameAs(active));

            Assert.That(controller.IsResolving, Is.False);
        }
        finally
        {
            ReleaseExecutionTest(controller, first);
            ReleaseExecutionTest(controller, second);

            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void IntegratedResolution_ReentrantRequests_AreRejected()
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        var definition =
            CreateExecutionDefinition(
                SpecialType.Calculate);

        int observedNotifications = 0;

        bool allRejected = true;

        void Observe(
            CardInstance changed,
            CardZone previous,
            CardZone current)
        {
            if (changed.InstanceId != card.InstanceId)
                return;

            observedNotifications++;

            var nested = ResolveOpenSpecial(
                controller,
                resolver,
                card,
                definition);

            if (nested.Outcome !=
                SpecialCardResolutionOutcome
                    .ResolutionInProgress)
            {
                allRejected = false;
            }
        }

        controller.ZoneManager.OnCardZoneChanged += Observe;

        try
        {
            var result = ResolveOpenSpecial(
                controller,
                resolver,
                card,
                definition);

            Assert.That(result.Success, Is.True);

            Assert.That(
                observedNotifications,
                Is.EqualTo(2));

            Assert.That(allRejected, Is.True);

            Assert.That(
                resolver.IsResolvingSpecial,
                Is.False);

            Assert.That(controller.IsResolving, Is.False);
        }
        finally
        {
            controller.ZoneManager.OnCardZoneChanged -=
                Observe;

            ReleaseExecutionTest(controller, card);

            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void IntegratedResolution_DefinitionInvalidatedAfterCommit_CleansUp()
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        var definition =
            CreateExecutionDefinition(
                SpecialType.Calculate);

        void Observe(
            CardInstance changed,
            CardZone previous,
            CardZone current)
        {
            if (changed.InstanceId != card.InstanceId ||
                current != CardZone.Resolving)
            {
                return;
            }

            // Deliberate test-only definition corruption
            // after commitment has become irreversible.

            var serialized =
                new SerializedObject(definition);

            serialized.FindProperty("specialType")
                .intValue = (int)SpecialType.Flow;

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        controller.ZoneManager.OnCardZoneChanged += Observe;

        try
        {
            var result = ResolveOpenSpecial(
                controller,
                resolver,
                card,
                definition);

            Assert.That(result.Success, Is.False);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    SpecialCardResolutionOutcome
                        .FinalizedWithoutSuccessfulEffect));

            Assert.That(result.WasCommitted, Is.True);
            Assert.That(result.WasFinalized, Is.True);

            Assert.That(
                result.ExecutionResult.Value.Outcome,
                Is.EqualTo(
                    SpecialCardExecutionOutcome
                        .InvalidDefinition));

            Assert.That(
                result.Commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState.Finalized));

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.DiscardPile));

            Assert.That(
                controller.ActivePlayer
                    .Effects.ActiveSpecial,
                Is.Null);

            Assert.That(
                resolver.Allowances.TryGetAllowance(
                    card.OwnerId,
                    out _,
                    out int committedUses),
                Is.True);

            Assert.That(committedUses, Is.EqualTo(1));

            Assert.That(controller.IsResolving, Is.False);
        }
        finally
        {
            controller.ZoneManager.OnCardZoneChanged -=
                Observe;

            ReleaseExecutionTest(controller, card);

            Object.DestroyImmediate(definition);
        }
    }
}