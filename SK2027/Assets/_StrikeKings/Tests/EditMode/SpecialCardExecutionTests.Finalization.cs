using NUnit.Framework;
using UnityEngine;
using StrikeKings.Core;

public sealed partial class SpecialCardExecutionTests
{
    [Test]
    public void Finalization_ResolvedSpecial_DiscardsAndReleases()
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
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            Assert.That(
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition).Success,
                Is.True);

            var instance = owner.Effects.ActiveSpecial;

            int discardBefore = owner.DiscardCount;

            var result =
                resolver.TryFinalizeCommittedSpecial(
                    commitment);

            Assert.That(result.Success, Is.True);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    SpecialCardFinalizationOutcome
                        .Finalized));

            Assert.That(
                commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState.Finalized));

            Assert.That(
                commitment.Finalization,
                Is.SameAs(result.Finalization));

            Assert.That(
                result.Finalization
                    .ReleasedMatchResolution,
                Is.True);

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.DiscardPile));

            Assert.That(
                owner.DiscardCount,
                Is.EqualTo(discardBefore + 1));

            Assert.That(
                owner.Effects.ActiveSpecial,
                Is.SameAs(instance));

            Assert.That(controller.IsResolving, Is.False);

            Assert.That(
                resolver.HasActiveCommitment,
                Is.False);

            Assert.That(
                resolver.IsFinalizingSpecial,
                Is.False);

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
    public void Finalization_UnexecutedSpecial_IsRejected()
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            var result =
                resolver.TryFinalizeCommittedSpecial(
                    commitment);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    SpecialCardFinalizationOutcome
                        .InvalidState));

            Assert.That(
                commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState.Committed));

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.Resolving));

            Assert.That(controller.IsResolving, Is.True);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Finalization_FailedExecution_DiscardsWithoutRefund(
        bool recordRejectedResult)
    {
        var controller = StartMatch();

        AdvanceToAttack(controller);

        var resolver =
            CreateExecutionResolver(controller);

        var card = RegisterExecutionSpecial(
            controller,
            SpecialType.Calculate);

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            // Simulate failure after the irreversible
            // execution claim has already been acquired.

            Assert.That(
                commitment.TryClaimEffectExecution(),
                Is.True);

            if (recordRejectedResult)
            {
                commitment.RecordEffectResolution(
                    new EffectResolutionResult(
                        EffectResolutionOutcome
                            .SlotRejected));
            }
            else
            {
                commitment.MarkEffectExecutionFailed();
            }

            var result =
                resolver.TryFinalizeCommittedSpecial(
                    commitment);

            Assert.That(result.Success, Is.True);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    SpecialCardFinalizationOutcome
                        .FinalizedWithoutSuccessfulEffect));

            Assert.That(
                result.WasEffectResolved,
                Is.False);

            Assert.That(
                commitment.IsFinalized,
                Is.True);

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.DiscardPile));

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
            ReleaseExecutionTest(controller, card);
        }
    }

    [Test]
    public void Finalization_RepeatedRequest_IsRejected()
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

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            Assert.That(
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition).Success,
                Is.True);

            var first =
                resolver.TryFinalizeCommittedSpecial(
                    commitment);

            Assert.That(first.Success, Is.True);

            int discardCount =
                controller.ActivePlayer.DiscardCount;

            var repeated =
                resolver.TryFinalizeCommittedSpecial(
                    commitment);

            Assert.That(
                repeated.Outcome,
                Is.EqualTo(
                    SpecialCardFinalizationOutcome
                        .InvalidCommitment));

            Assert.That(
                controller.ActivePlayer.DiscardCount,
                Is.EqualTo(discardCount));

            Assert.That(
                commitment.Finalization,
                Is.SameAs(first.Finalization));
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void Finalization_UnexpectedCardZone_IsRejected()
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

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            Assert.That(
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition).Success,
                Is.True);

            Assert.That(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId,
                    CardZone.Resolving,
                    CardZone.Hand),
                Is.True);

            var result =
                resolver.TryFinalizeCommittedSpecial(
                    commitment);

            Assert.That(
                result.Outcome,
                Is.EqualTo(
                    SpecialCardFinalizationOutcome
                        .InvalidCardZone));

            Assert.That(controller.IsResolving, Is.True);

            Assert.That(
                commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState
                        .AwaitingFinalization));

            Assert.That(
                controller.ZoneManager.TryTransferCard(
                    card.InstanceId,
                    CardZone.Hand,
                    CardZone.Resolving),
                Is.True);

            Assert.That(
                resolver.TryFinalizeCommittedSpecial(
                    commitment).Success,
                Is.True);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [TestCase(CardZone.Resolving)]
    [TestCase(CardZone.CommittedAttack)]
    public void Finalization_UnrelatedResolution_IsRejected(
        CardZone extraZone)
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

        CardInstance extra = null;

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            Assert.That(
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition).Success,
                Is.True);

            extra = new CardInstance(
                1100,
                controller.ActivePlayer.PlayerId,
                CreateDefinition(
                    CardType.Attack,
                    "extra_resolution"));

            controller.ZoneManager.RegisterCard(
                extra,
                extraZone);

            var rejected =
                resolver.TryFinalizeCommittedSpecial(
                    commitment);

            Assert.That(
                rejected.Outcome,
                Is.EqualTo(
                    SpecialCardFinalizationOutcome
                        .OtherResolutionPending));

            Assert.That(
                controller.ZoneManager.GetZone(
                    card.InstanceId),
                Is.EqualTo(CardZone.Resolving));

            Assert.That(controller.IsResolving, Is.True);

            Assert.That(
                controller.ZoneManager.TryTransferCard(
                    extra.InstanceId,
                    extraZone,
                    CardZone.DiscardPile),
                Is.True);

            Assert.That(
                resolver.TryFinalizeCommittedSpecial(
                    commitment).Success,
                Is.True);
        }
        finally
        {
            if (extra != null &&
                controller.ZoneManager.GetZone(
                    extra.InstanceId) == extraZone)
            {
                controller.ZoneManager.TryTransferCard(
                    extra.InstanceId,
                    extraZone,
                    CardZone.DiscardPile);
            }

            ReleaseExecutionTest(controller, card);

            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void Finalization_DiscardAlreadyCompleted_ReleasesOnly()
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

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            Assert.That(
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition).Success,
                Is.True);

            Assert.That(
                commitment.TryClaimFinalization(),
                Is.True);

            Assert.That(
                controller.ZoneManager.TryTransferCards(
                    new[]
                    {
                        new CardTransferRequest(
                            card.InstanceId,
                            CardZone.Resolving,
                            CardZone.DiscardPile)
                    },
                    commitment.MarkDiscardCompleted),
                Is.True);

            int discardCount =
                controller.ActivePlayer.DiscardCount;

            Assert.That(
                commitment.State,
                Is.EqualTo(
                    SpecialCardCommitmentState
                        .AwaitingResolutionRelease));

            Assert.That(
                resolver.TryFinalizeCommittedSpecial(
                    commitment).Success,
                Is.True);

            Assert.That(
                controller.ActivePlayer.DiscardCount,
                Is.EqualTo(discardCount));

            Assert.That(controller.IsResolving, Is.False);
        }
        finally
        {
            ReleaseExecutionTest(controller, card);
            Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void Finalization_ReentrantRequest_IsRejected()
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

        SpecialCardFinalizationOutcome observed =
            SpecialCardFinalizationOutcome.None;

        SpecialCardCommitmentState observedState =
            SpecialCardCommitmentState.None;

        bool observedResolving = false;

        void Observe(
            CardInstance changed,
            CardZone previous,
            CardZone current)
        {
            if (changed.InstanceId != card.InstanceId ||
                current != CardZone.DiscardPile)
            {
                return;
            }

            observedState =
                resolver.ActiveCommitment.State;

            observedResolving =
                controller.IsResolving;

            observed =
                resolver.TryFinalizeCommittedSpecial(
                    resolver.ActiveCommitment).Outcome;
        }

        controller.ZoneManager.OnCardZoneChanged += Observe;

        try
        {
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            Assert.That(
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition).Success,
                Is.True);

            Assert.That(
                resolver.TryFinalizeCommittedSpecial(
                    commitment).Success,
                Is.True);

            Assert.That(
                observed,
                Is.EqualTo(
                    SpecialCardFinalizationOutcome
                        .FinalizationInProgress));

            Assert.That(
                observedState,
                Is.EqualTo(
                    SpecialCardCommitmentState
                        .AwaitingResolutionRelease));

            Assert.That(observedResolving, Is.True);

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
    public void Finalization_DeckExhaustion_PreservesVictoryEvidence()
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
            var commitment = CommitExecutionSpecial(
                controller,
                resolver,
                card);

            // Prepare a fatal deck refresh after the
            // Special has already been committed.

            foreach (CardInstance deckCard in
                owner.GetCardsInZone(CardZone.DrawPile))
            {
                Assert.That(
                    controller.ZoneManager.TryTransferCard(
                        deckCard.InstanceId,
                        CardZone.DrawPile,
                        CardZone.Hand),
                    Is.True);
            }

            controller.ZoneManager.RegisterCard(
                new CardInstance(
                    1100,
                    owner.PlayerId,
                    CreateDefinition(
                        CardType.Energy,
                        "exhaustion_energy")),
                CardZone.DiscardPile);

            owner.Durability.ApplyDamage(
                owner.Durability.CurrentDurability - 1);

            var execution =
                resolver.TryExecuteCommittedSpecial(
                    commitment,
                    definition);

            Assert.That(
                execution.RequiresDeckExhaustionVictory,
                Is.True);

            Assert.That(owner.IsDefeated, Is.True);

            var finalization =
                resolver.TryFinalizeCommittedSpecial(
                    commitment);

            Assert.That(finalization.Success, Is.True);

            Assert.That(
                finalization.RequiresDeckExhaustionVictory,
                Is.True);

            Assert.That(
                finalization.Finalization
                    .EffectResolution.HasValue,
                Is.True);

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
}