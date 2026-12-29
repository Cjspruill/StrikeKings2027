using System.Linq;
using NUnit.Framework;
using UnityEditor;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static int OpenAndClaimSelection(
        ReactionManager manager,
        ReactionOpportunityContext context)
    {
        Assert.AreEqual(
            ReactionOpenOutcome.Opened,
            manager.OpenReaction(
                context,
                100d));

        int windowId =
            manager.CurrentWindowId.Value;

        Assert.IsTrue(
            manager.TryClaim(
                windowId,
                context.AuthorizedPlayerId,
                101d));

        return windowId;
    }

    [Test]
    public void ReactionSelection_ValidSpecial_CompletesLifecycle()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        int windowId =
            OpenAndClaimSelection(
                manager,
                CreateManagerOwnContext(controller));

        var result =
            manager.TrySelectReactionChoice(
                windowId,
                player.PlayerId,
                new ReactionChoice(card.InstanceId));

        Assert.IsTrue(result.Success);
        Assert.IsTrue(result.WasCommitted);
        Assert.IsTrue(result.WasFinalized);

        Assert.IsFalse(
            manager.HasPendingSpecialCommitment);

        Assert.IsFalse(controller.IsResolving);

        Assert.AreEqual(
            CardZone.DiscardPile,
            controller.ZoneManager.GetZone(
                card.InstanceId));

        Assert.IsNotNull(
            player.Effects.ActiveSpecial);

        Assert.AreEqual(
            SpecialType.Calculate,
            player.Effects.ActiveSpecial.Special);

        Assert.IsTrue(
            manager.HasPendingClosure);

        Assert.IsTrue(
            manager.TryConsumeClosure(
                windowId,
                out ReactionClosure closure));

        Assert.AreEqual(
            ReactionWindowCloseReason.Resolved,
            closure.Reason);

        Assert.AreEqual(
            1,
            closure.CommittedSpecialCount);

        Assert.AreSame(
            result.Finalization,
            closure.SpecialFinalizations[0]);

        Assert.IsTrue(
            controller.SpecialCards.Allowances
                .TryGetAllowance(
                    player.PlayerId,
                    out _,
                    out int used));

        Assert.AreEqual(1, used);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void ReactionSelection_InvalidRequest_DoesNotCommit(
        int rejectionType)
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        int opponentId =
            controller.Match.GetOpponent(
                player.PlayerId).PlayerId;

        var manager =
            new ReactionManager(controller);

        manager.OpenReaction(
            CreateManagerOwnContext(controller),
            100d);

        int windowId =
            manager.CurrentWindowId.Value;

        if (rejectionType != 0)
        {
            manager.TryClaim(
                windowId,
                player.PlayerId,
                101d);
        }

        var result =
            manager.TrySelectReactionChoice(
                rejectionType == 1
                    ? windowId + 1
                    : windowId,
                rejectionType == 2
                    ? opponentId
                    : player.PlayerId,
                rejectionType == 3
                    ? new ReactionChoice(999999)
                    : new ReactionChoice(
                        card.InstanceId));

        Assert.IsFalse(result.Success);
        Assert.IsFalse(result.WasCommitted);

        Assert.IsFalse(
            manager.HasPendingSpecialCommitment);

        Assert.AreEqual(
            CardZone.Hand,
            controller.ZoneManager.GetZone(
                card.InstanceId));

        Assert.IsNull(
            player.Effects.ActiveSpecial);

        Assert.IsTrue(
            controller.SpecialCards.Allowances
                .TryGetAllowance(
                    player.PlayerId,
                    out _,
                    out int used));

        Assert.AreEqual(0, used);
    }

    [Test]
    public void ReactionSelection_CommittedSpecial_CannotBeCancelled()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        var choice =
            new ReactionChoice(card.InstanceId);

        var manager =
            new ReactionManager(controller);

        int windowId =
            OpenAndClaimSelection(
                manager,
                CreateManagerOwnContext(controller));

        var committed =
            manager.TryCommitSelection(
                windowId,
                player.PlayerId,
                choice);

        bool wasResolving =
            controller.IsResolving;

        bool pending =
            manager.HasPendingSpecialCommitment;

        CardZone committedZone =
            controller.ZoneManager.GetZone(
                card.InstanceId);

        bool cancelled =
            manager.TryCancel(windowId);

        bool declined =
            manager.TryDecline(
                windowId,
                player.PlayerId,
                102d);

        bool consumed =
            manager.TryConsumeClosure(
                windowId,
                out _);

        var duplicate =
            manager.TryCommitSelection(
                windowId,
                player.PlayerId,
                choice);

        var completed =
            manager.TryCompleteSelection(
                windowId);

        Assert.AreEqual(
            ReactionSelectionOutcome.Committed,
            committed.Outcome);

        Assert.IsTrue(wasResolving);
        Assert.IsTrue(pending);

        Assert.AreEqual(
            CardZone.Resolving,
            committedZone);

        Assert.IsFalse(cancelled);
        Assert.IsFalse(declined);
        Assert.IsFalse(consumed);

        Assert.IsFalse(duplicate.WasCommitted);

        Assert.IsTrue(completed.Success);
        Assert.IsFalse(controller.IsResolving);

        Assert.IsFalse(
            manager.HasPendingSpecialCommitment);
    }

    [Test]
    public void ReactionSelection_FinalizationRetry_DoesNotRepeatEffect()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        int windowId =
            OpenAndClaimSelection(
                manager,
                CreateManagerOwnContext(controller));

        var committed =
            manager.TryCommitSelection(
                windowId,
                player.PlayerId,
                new ReactionChoice(card.InstanceId));

        Assert.IsTrue(committed.WasCommitted);

        var extra = new CardInstance(
            10000,
            player.PlayerId,
            CreateDefinition(
                CardType.Attack,
                "reaction_finalization_extra"));

        controller.ZoneManager.RegisterCard(
            extra,
            CardZone.Resolving);

        var first =
            manager.TryCompleteSelection(
                windowId);

        EffectInstance originalEffect =
            player.Effects.ActiveSpecial;

        bool pendingAfterFailure =
            manager.HasPendingSpecialCommitment;

        bool parentStillResolving =
            controller.IsResolving;

        bool prematureClosure =
            manager.TryConsumeClosure(
                windowId,
                out _);

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                extra.InstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile));

        var retry =
            manager.TryCompleteSelection(
                windowId);

        Assert.AreEqual(
            ReactionSelectionOutcome.FinalizationPending,
            first.Outcome);

        Assert.IsTrue(
            first.ExecutionResult.HasValue);

        Assert.IsTrue(
            first.ExecutionResult.Value.Success);

        Assert.IsFalse(first.WasFinalized);

        Assert.IsTrue(pendingAfterFailure);
        Assert.IsTrue(parentStillResolving);
        Assert.IsFalse(prematureClosure);

        Assert.IsTrue(retry.Success);
        Assert.IsTrue(retry.WasFinalized);

        Assert.IsNotNull(originalEffect);

        Assert.AreSame(
            originalEffect,
            player.Effects.ActiveSpecial);

        Assert.IsTrue(
            controller.SpecialCards.Allowances
                .TryGetAllowance(
                    player.PlayerId,
                    out _,
                    out int used));

        Assert.AreEqual(1, used);

        Assert.AreEqual(
            CardZone.DiscardPile,
            controller.ZoneManager.GetZone(
                card.InstanceId));

        Assert.IsTrue(
            manager.TryConsumeClosure(
                windowId,
                out ReactionClosure closure));

        Assert.AreEqual(
            1,
            closure.CommittedSpecialCount);
    }

    [Test]
    public void ReactionSelection_FailedExecution_FinalizesWithoutRefund()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        int windowId =
            OpenAndClaimSelection(
                manager,
                CreateManagerOwnContext(controller));

        var committed =
            manager.TryCommitSelection(
                windowId,
                player.PlayerId,
                new ReactionChoice(card.InstanceId));

        Assert.IsTrue(committed.WasCommitted);

        // Deliberate test-only invalidation after
        // the Special has already been committed.
        EffectData definition =
            catalog.GetSpecial(
                SpecialType.Calculate);

        var serialized =
            new SerializedObject(definition);

        serialized.FindProperty("specialType")
            .intValue = (int)SpecialType.Flow;

        serialized.ApplyModifiedPropertiesWithoutUndo();

        var result =
            manager.TryCompleteSelection(
                windowId);

        Assert.AreEqual(
            ReactionSelectionOutcome
                .FinalizedWithoutSuccessfulEffect,
            result.Outcome);

        Assert.IsFalse(result.Success);
        Assert.IsTrue(result.WasCommitted);
        Assert.IsTrue(result.WasFinalized);

        Assert.IsFalse(
            manager.HasPendingSpecialCommitment);

        Assert.IsFalse(controller.IsResolving);

        Assert.IsNull(
            player.Effects.ActiveSpecial);

        Assert.AreEqual(
            CardZone.DiscardPile,
            controller.ZoneManager.GetZone(
                card.InstanceId));

        Assert.IsTrue(
            controller.SpecialCards.Allowances
                .TryGetAllowance(
                    player.PlayerId,
                    out _,
                    out int used));

        Assert.AreEqual(1, used);

        Assert.IsTrue(
            manager.TryConsumeClosure(
                windowId,
                out ReactionClosure closure));

        Assert.AreEqual(
            1,
            closure.CommittedSpecialCount);

        Assert.IsFalse(
            closure.SpecialFinalizations[0]
                .WasEffectResolved);
    }

    [Test]
    public void ReactionSelection_ReentrantRequests_AreRejected()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        int windowId =
            OpenAndClaimSelection(
                manager,
                CreateManagerOwnContext(controller));

        var choice =
            new ReactionChoice(card.InstanceId);

        int notifications = 0;
        bool allRejected = true;

        void Observe(
            CardInstance changed,
            CardZone previous,
            CardZone current)
        {
            if (changed.InstanceId != card.InstanceId)
            {
                return;
            }

            notifications++;

            var nestedSelection =
                manager.TrySelectReactionChoice(
                    windowId,
                    player.PlayerId,
                    choice);

            var nestedCompletion =
                manager.TryCompleteSelection(
                    windowId);

            if (nestedSelection.Outcome !=
                    ReactionSelectionOutcome
                        .ResolutionInProgress ||
                nestedCompletion.Outcome !=
                    ReactionSelectionOutcome
                        .ResolutionInProgress)
            {
                allRejected = false;
            }
        }

        controller.ZoneManager.OnCardZoneChanged +=
            Observe;

        ReactionSelectionResult result;

        try
        {
            result =
                manager.TrySelectReactionChoice(
                    windowId,
                    player.PlayerId,
                    choice);
        }
        finally
        {
            controller.ZoneManager.OnCardZoneChanged -=
                Observe;
        }

        Assert.IsTrue(result.Success);

        Assert.AreEqual(2, notifications);
        Assert.IsTrue(allRejected);

        Assert.IsFalse(
            manager.IsProcessingSelection);

        Assert.IsFalse(controller.IsResolving);
    }

    [Test]
    public void ReactionSelection_LiveBlock_ModifiesParentAttack()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState attacker =
            BeginTurn(controller);

        PlayerState defender =
            controller.Match.GetOpponent(
                attacker.PlayerId);

        CardInstance block =
            PrepareActualSpecialCard(
                controller,
                defender,
                SpecialType.Block,
                SpecialTrigger.BeforeDamage);

        var sequence =
            PrepareSequence(
                controller,
                attacker,
                0,
                AttackTier.Tier1);

        EnterAttackPhase(controller);

        var session =
            Declare(controller, sequence);

        var execution =
            BeginAttempt(
                controller,
                session,
                0);

        int durabilityBefore =
            defender.Durability.CurrentDurability;

        var context =
            new ReactionOpportunityContext(
                controller.Match,
                defender.PlayerId,
                SpecialActivationTiming
                    .IncomingAttackBeforeDamage,
                session,
                0,
                execution);

        var manager =
            new ReactionManager(controller);

        int windowId =
            OpenAndClaimSelection(
                manager,
                context);

        var selection =
            manager.TrySelectReactionChoice(
                windowId,
                defender.PlayerId,
                new ReactionChoice(block.InstanceId));

        bool parentStillResolving =
            controller.IsResolving;

        bool consumed =
            manager.TryConsumeClosure(
                windowId,
                out ReactionClosure closure);

        var contact =
            controller.ResolveAttackContact(
                session,
                execution);

        Assert.IsTrue(contact.Success);

        AttackResult attack =
            contact.OperationResult.Value.Attack;

        Assert.IsTrue(
            controller.FinalizeAttackAttempt(
                session,
                attack).Success);

        Assert.IsTrue(selection.Success);
        Assert.IsTrue(selection.WasFinalized);

        Assert.IsTrue(parentStillResolving);
        Assert.IsTrue(consumed);

        Assert.IsTrue(
            selection.Finalization
                .PreservedAttackResolution);

        Assert.AreEqual(
            1,
            closure.CommittedSpecialCount);

        Assert.IsTrue(attack.IsContact);

        Assert.AreEqual(
            durabilityBefore,
            defender.Durability.CurrentDurability);

        Assert.AreEqual(
            CardZone.DiscardPile,
            controller.ZoneManager.GetZone(
                block.InstanceId));
    }

    [Test]
    public void ReactionSelection_DigDeep_DrawsExactlyThreeCards()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.DigDeep);

        int handBefore = player.HandCount;
        int deckBefore = player.DeckCount;
        int discardBefore = player.DiscardCount;

        var manager =
            new ReactionManager(controller);

        int windowId =
            OpenAndClaimSelection(
                manager,
                CreateManagerOwnContext(controller));

        var selection =
            manager.TrySelectReactionChoice(
                windowId,
                player.PlayerId,
                new ReactionChoice(card.InstanceId));

        Assert.IsTrue(selection.Success);

        Assert.AreEqual(
            handBefore + 2,
            player.HandCount);

        Assert.AreEqual(
            deckBefore - 3,
            player.DeckCount);

        Assert.AreEqual(
            discardBefore + 1,
            player.DiscardCount);

        var duplicate =
            manager.TryCompleteSelection(
                windowId);

        Assert.IsFalse(duplicate.Success);

        Assert.AreEqual(
            deckBefore - 3,
            player.DeckCount);
    }

    [Test]
    public void ReactionSelection_FatalDeckExhaustion_CompletesMatch()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        PlayerState opponent =
            controller.Match.GetOpponent(
                player.PlayerId);

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.DigDeep);

        foreach (CardInstance deckCard in
                 player.GetCardsInZone(
                     CardZone.DrawPile).ToArray())
        {
            Assert.IsTrue(
                controller.ZoneManager.TryTransferCard(
                    deckCard.InstanceId,
                    CardZone.DrawPile,
                    CardZone.Hand));
        }

        CardInstance energy =
            player.GetCardsInZone(CardZone.Hand)
                .First(candidate =>
                    candidate.CardType ==
                        CardType.Energy);

        Assert.IsTrue(
            controller.ZoneManager.TryTransferCard(
                energy.InstanceId,
                CardZone.Hand,
                CardZone.DiscardPile));

        player.Durability.ApplyDamage(
            player.Durability.CurrentDurability - 1);

        Assert.AreEqual(
            0,
            player.Energy.AvailableEnergy);

        var manager =
            new ReactionManager(controller);

        int windowId =
            OpenAndClaimSelection(
                manager,
                CreateManagerOwnContext(controller));

        var result =
            manager.TrySelectReactionChoice(
                windowId,
                player.PlayerId,
                new ReactionChoice(card.InstanceId));

        Assert.IsTrue(result.WasCommitted);
        Assert.IsTrue(result.WasFinalized);

        Assert.IsTrue(
            result.RequiresDeckExhaustionVictory);

        Assert.IsTrue(result.IsMatchCompleted);

        Assert.AreEqual(
            MatchStatus.Completed,
            controller.Status);

        Assert.AreEqual(
            VictoryReason.DeckExhaustion,
            controller.VictoryReason);

        Assert.AreSame(
            opponent,
            controller.Winner);

        Assert.AreEqual(
            CardZone.DiscardPile,
            controller.ZoneManager.GetZone(
                card.InstanceId));

        Assert.IsTrue(
            manager.TryConsumeClosure(
                windowId,
                out ReactionClosure closure));

        Assert.AreEqual(
            1,
            closure.CommittedSpecialCount);

        Assert.IsNull(
            manager.DecisionOwnerId);

        Assert.IsFalse(
            manager.CanProcessTurnDecision(
                opponent.PlayerId));
    }

    [Test]
    public void ReactionSelection_ClosurePreservesFinalizationEvidence()
    {
        using var catalog =
            new EffectCatalogTestFixture();

        using var controller =
            StartReactionManagerMatch(catalog);

        PlayerState player =
            controller.ActivePlayer;

        CardInstance card =
            PrepareActualSpecialCard(
                controller,
                player,
                SpecialType.Calculate);

        var manager =
            new ReactionManager(controller);

        int windowId =
            OpenAndClaimSelection(
                manager,
                CreateManagerOwnContext(controller));

        var selection =
            manager.TrySelectReactionChoice(
                windowId,
                player.PlayerId,
                new ReactionChoice(card.InstanceId));

        Assert.IsTrue(selection.Success);

        Assert.IsTrue(
            manager.TryConsumeClosure(
                windowId,
                out ReactionClosure closure));

        Assert.IsFalse(
            manager.TryConsumeClosure(
                windowId,
                out _));

        Assert.AreEqual(
            1,
            closure.SpecialFinalizations.Count);

        Assert.AreSame(
            selection.Finalization,
            closure.SpecialFinalizations[0]);

        Assert.IsFalse(
            manager.HasPendingReaction);

        Assert.IsFalse(
            manager.HasPendingSpecialCommitment);
    }
}