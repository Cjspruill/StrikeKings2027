using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;

public partial class MatchEffectAttackCostIntegrationTests
{
    private static AttackChainResolutionSession CommitAutomaticTestAttack(
        MatchController controller, AttackSequenceSelection selection, double time = 102d)
    {
        var processor = controller.ParticipantCommands;
        int owner = controller.ActivePlayer.PlayerId;
        int opponent = controller.Match.GetOpponent(owner).PlayerId;
        Assert.That(processor.RefreshDecision(time), Is.True);
        var command = GameCommand.DeclareAttackSequence(Guid.NewGuid(), owner,
            processor.GetLegalActions(owner).Context, opponent, selection);
        var result = processor.Submit(owner, command, time);
        Assert.That(result.Success, Is.True, result.Outcome.ToString());
        Assert.That(result.WasCommitted, Is.True);
        Assert.That(controller.IsResolving, Is.True);
        return controller.Attacks.ActiveSession;
    }

    private static AutomaticResolutionResult AssertAutomaticTick(
        CommandProcessor processor, double time, AutomaticResolutionOperation operation,
        AutomaticResolutionOutcome outcome = AutomaticResolutionOutcome.Progressed)
    {
        var result = processor.AdvanceAutomaticResolution(time);
        Assert.That(result.Outcome, Is.EqualTo(outcome),
            $"Operation: {result.Operation}; gameplay: {result.GameplayOutcome}; reaction: {result.ReactionOutcome}");
        Assert.That(result.Operation, Is.EqualTo(operation));
        Assert.That(processor.IsProcessing, Is.False);
        return result;
    }

    [Test]
    public void AutomaticResolution_UninitializedAndAbortedDoNotAdvance()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var uninitialized = MatchController.CreateReactionAware(
            CreateSettings("Abraxas", "Bones", MatchMode.PlayerVsAI, 123));
        AssertAutomaticTick(uninitialized.ParticipantCommands, 100d,
            AutomaticResolutionOperation.None, AutomaticResolutionOutcome.MatchUnavailable);

        using var controller = StartEnumerationMatch(catalog);
        var processor = controller.ParticipantCommands;
        Assert.That(controller.AbortMatch().Success, Is.True);
        AssertAutomaticTick(processor, 101d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.MatchUnavailable);
    }

    [Test]
    public void AutomaticResolution_IdlePreservesIssuedDecisionAndDoesNotDraw()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        ClearSchedulingFixtureHandSpecials(controller);
        var owner = controller.ActivePlayer;
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(100d), Is.True);
        var context = processor.GetLegalActions(owner.PlayerId).Context;
        int deck = owner.DeckCount;
        int hand = owner.HandCount;

        AssertAutomaticTick(processor, 101d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.AwaitingParticipantDecision);
        Assert.That(processor.GetLegalActions(owner.PlayerId).Context, Is.EqualTo(context));
        Assert.That(owner.DeckCount, Is.EqualTo(deck));
        Assert.That(owner.HandCount, Is.EqualTo(hand));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.BeginDraw));
    }

    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(-1d)]
    [TestCase(101d)]
    public void AutomaticResolution_RejectedClockCannotDispatch(double invalidTime)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var session = CommitAutomaticTestAttack(controller,
            PrepareDamageSequence(controller, attacker, 12));
        var processor = controller.ParticipantCommands;
        int durability = defender.Durability.CurrentDurability;

        AssertAutomaticTick(processor, invalidTime, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.ClockRejected);
        Assert.That(session.State, Is.EqualTo(AttackChainResolutionState.Ready));
        Assert.That(session.CurrentExecution, Is.Null);
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durability));

        AssertAutomaticTick(processor, 103d, AutomaticResolutionOperation.BeginAttackAttempt);
        AssertAutomaticTick(processor, 104d, AutomaticResolutionOperation.ResolveAttackContact);
        AssertAutomaticTick(processor, 105d, AutomaticResolutionOperation.FinalizeAttackAttempt);
    }

    [Test]
    public void AutomaticResolution_SingleAttackProgressesExactlyOnce()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var attack = PrepareDamageSequence(controller, attacker, 12);
        var session = CommitAutomaticTestAttack(controller, attack);
        var processor = controller.ParticipantCommands;
        int durability = defender.Durability.CurrentDurability;

        Assert.That(processor.DecisionOwnerId, Is.Null);
        AssertAutomaticTick(processor, 103d, AutomaticResolutionOperation.BeginAttackAttempt);
        Assert.That(session.State, Is.EqualTo(AttackChainResolutionState.AwaitingContact));
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durability));
        AssertAutomaticTick(processor, 104d, AutomaticResolutionOperation.ResolveAttackContact);
        Assert.That(session.State, Is.EqualTo(AttackChainResolutionState.AwaitingFinalization));
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durability - 12));
        Assert.That(processor.GetLegalActions(attacker.PlayerId).HasActions, Is.False);
        AssertAutomaticTick(processor, 105d, AutomaticResolutionOperation.FinalizeAttackAttempt);
        Assert.That(session.SequenceResult.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(session.SequenceResult.FinalizedDurabilityLost, Is.EqualTo(12));
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(controller.ZoneManager.GetZone(attack.Selections[0].CardInstanceId),
            Is.EqualTo(CardZone.DiscardPile));

        AssertAutomaticTick(processor, 106d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.AwaitingParticipantDecision);
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durability - 12));
        Assert.That(processor.RefreshDecision(106d), Is.True);
        Assert.That(processor.DecisionOwnerId, Is.EqualTo(attacker.PlayerId));
    }

    [Test]
    public void AutomaticResolution_ThreeLinkSequenceFinalizesInOrder()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var sequence = PrepareSequence(controller, attacker, 0,
            AttackTier.Tier1, AttackTier.Tier2, AttackTier.Tier3);
        var session = CommitAutomaticTestAttack(controller, sequence);
        var processor = controller.ParticipantCommands;

        double time = 103d;
        for (int index = 0; index < 3; index++)
        {
            AssertAutomaticTick(processor, time++, AutomaticResolutionOperation.BeginAttackAttempt);
            AssertAutomaticTick(processor, time++, AutomaticResolutionOperation.ResolveAttackContact);
            AssertAutomaticTick(processor, time++, AutomaticResolutionOperation.FinalizeAttackAttempt);
            Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(index + 1));
            Assert.That(session.FinalizedAttacks[index].Context.AttemptIndex, Is.EqualTo(index));
        }
        Assert.That(session.SequenceResult.FinalizedAttackCount, Is.EqualTo(3));
        Assert.That(session.SequenceResult.ContactCount, Is.EqualTo(3));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(controller.IsResolving, Is.False);
        foreach (var selection in sequence.Selections)
            Assert.That(controller.ZoneManager.GetZone(selection.CardInstanceId), Is.EqualTo(CardZone.DiscardPile));
    }

    [Test]
    public void AutomaticResolution_UnaffordableLaterLinkCompletesInterruptedSequence()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        ClearEnumerationHand(controller, attacker);
        var sequence = PrepareSequence(controller, attacker, 0, AttackTier.Tier1, AttackTier.Tier2);
        ConfigureEnumerationAttack(controller, sequence.Selections[0].CardInstanceId, AttackTier.Tier1);
        ConfigureEnumerationAttack(controller, sequence.Selections[1].CardInstanceId, AttackTier.Tier2, 1);
        PrepareEnergy(controller, attacker, 1);
        var session = CommitAutomaticTestAttack(controller, sequence);
        Assert.That(attacker.ResourceResolver.TrySpendEnergy(1).Success, Is.True);
        var processor = controller.ParticipantCommands;

        AssertAutomaticTick(processor, 103d, AutomaticResolutionOperation.BeginAttackAttempt);
        AssertAutomaticTick(processor, 104d, AutomaticResolutionOperation.ResolveAttackContact);
        AssertAutomaticTick(processor, 105d, AutomaticResolutionOperation.FinalizeAttackAttempt);
        var interrupted = AssertAutomaticTick(processor, 106d, AutomaticResolutionOperation.BeginAttackAttempt);
        Assert.That(interrupted.MadeProgress, Is.True);
        Assert.That(session.SequenceResult.IsInterrupted, Is.True);
        Assert.That(session.SequenceResult.TerminationReason,
            Is.EqualTo(AttackSequenceTerminationReason.InsufficientEnergy));
        Assert.That(session.SequenceResult.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(session.SequenceResult.UnresolvedDiscardCount, Is.EqualTo(1));
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AutomaticResolution_DefenseWindowPausesUntilSelectionOrExpiry(bool selectBlock)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var block = PrepareActualSpecialCard(controller, defender, SpecialType.Block,
            SpecialTrigger.BeforeDamage | SpecialTrigger.BeforeDefeat);
        var session = CommitAutomaticTestAttack(controller, PrepareDamageSequence(controller, attacker, 12));
        var processor = controller.ParticipantCommands;
        int durability = defender.Durability.CurrentDurability;

        AssertAutomaticTick(processor, 103d, AutomaticResolutionOperation.BeginAttackAttempt);
        var execution = session.CurrentExecution;
        AssertAutomaticTick(processor, 104d, AutomaticResolutionOperation.ResolveAttackContact,
            AutomaticResolutionOutcome.AwaitingReaction);
        int window = controller.Reactions.CurrentWindowId.Value;
        AssertAutomaticTick(processor, 105d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.AwaitingReaction);
        Assert.That(session.CurrentExecution, Is.SameAs(execution));
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durability));

        double resume = 104d + controller.Settings.ReactionClaimDurationSeconds;
        if (selectBlock)
        {
            SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ClaimReaction, 105d);
            var choice = ProcessorAction(processor, defender.PlayerId, GameCommandType.SelectReactionChoice);
            Assert.That(choice.SelectedReactionChoice.Value.CardInstanceId, Is.EqualTo(block.InstanceId));
            resume = 1000d;
            AssertAutomaticTick(processor, resume, AutomaticResolutionOperation.None,
                AutomaticResolutionOutcome.AwaitingReaction);
            Assert.That(processor.GetLegalActions(defender.PlayerId).Context, Is.EqualTo(choice.Context));
            Assert.That(processor.Submit(defender.PlayerId, choice, resume).Success, Is.True);
        }

        AssertAutomaticTick(processor, resume, AutomaticResolutionOperation.ResolveAttackContact);
        Assert.That(session.CurrentExecution, Is.SameAs(execution));
        Assert.That(controller.ReactionScheduling.LastConsumedClosure.WindowId, Is.EqualTo(window));
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durability - (selectBlock ? 7 : 12)));
        AssertAutomaticTick(processor, resume + 1d, AutomaticResolutionOperation.FinalizeAttackAttempt);
        Assert.That(controller.IsResolving, Is.False);
    }

    [Test]
    public void AutomaticResolution_PrecommitmentReadinessAndDeclineNeverReplayDeclaration()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartLifecycleCustomMatch(catalog, "Abraxas",
            MatchMode.LocalPlayerVsPlayer, MatchInputScheme.SharedKeyboardMouse);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        PrepareActualSpecialCard(controller, defender, SpecialType.Intimidate,
            SpecialTrigger.AttackDeclared | SpecialTrigger.BeforeAttackResolution);
        var attack = PrepareDamageSequence(controller, attacker, 12);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        var declaration = GameCommand.DeclareAttackSequence(Guid.NewGuid(), attacker.PlayerId,
            processor.GetLegalActions(attacker.PlayerId).Context, defender.PlayerId, attack);
        Assert.That(processor.Submit(attacker.PlayerId, declaration, 102d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.PendingReaction));

        AssertAutomaticTick(processor, 1000d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.AwaitingReaction);
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ConfirmReactionReadiness, 1000d);
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.ClaimReaction, 1001d);
        SubmitProcessorAction(processor, defender.PlayerId, GameCommandType.DeclineReaction, 1002d);
        AssertAutomaticTick(processor, 1003d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.AwaitingParticipantDecision);
        Assert.That(controller.Match.HasCommittedAttackThisTurn, Is.False);
        Assert.That(controller.ZoneManager.GetZone(attack.Selections[0].CardInstanceId), Is.EqualTo(CardZone.Hand));
        Assert.That(processor.Submit(attacker.PlayerId, declaration, 1003d).Outcome,
            Is.EqualTo(CommandProcessingOutcome.DuplicateCommand));
        Assert.That(processor.GetLegalActions(attacker.PlayerId).Context, Is.Not.EqualTo(declaration.Context));
    }

    [Test]
    public void AutomaticResolution_AlreadyCommittedSpecialFinishesWithoutReselection()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var card = PrepareActualSpecialCard(controller, owner, SpecialType.Flow);
        var processor = controller.ParticipantCommands;
        Assert.That(processor.RefreshDecision(102d), Is.True);
        SubmitProcessorAction(processor, owner.PlayerId, GameCommandType.ClaimReaction, 103d);
        var choice = ProcessorAction(processor, owner.PlayerId, GameCommandType.SelectReactionChoice);

        // Fault-injection boundary: the manager successfully committed
        // the choice, but completion was not called by the host.
        var committed = controller.Reactions.TryCommitSelection(choice.ReactionWindowId.Value,
            owner.PlayerId, choice.SelectedReactionChoice.Value);
        Assert.That(committed.Outcome, Is.EqualTo(ReactionSelectionOutcome.Committed));
        Assert.That(controller.Reactions.HasPendingSpecialCommitment, Is.True);
        Assert.That(processor.DecisionOwnerId, Is.Null);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.Resolving));

        var finished = AssertAutomaticTick(processor, 104d, AutomaticResolutionOperation.RetrySpecialSelection);
        Assert.That(finished.ReactionOutcome, Is.EqualTo(ReactionSelectionOutcome.Resolved));
        Assert.That(controller.Reactions.HasPendingSpecialCommitment, Is.False);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        AssertAutomaticTick(processor, 105d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.AwaitingParticipantDecision);
        Assert.That(controller.IsResolving, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void AutomaticResolution_NowOrNeverRecoveryKeepsExistingExecution(bool finalizedBeforeTick)
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var owner = EnterReactionAuthorityAttackPhase(controller);
        var card = owner.GetCardsInZone(CardZone.Hand).Concat(owner.GetCardsInZone(CardZone.DrawPile))
            .First(item => item.CardType == CardType.NowOrNever);
        if (controller.ZoneManager.GetZone(card.InstanceId) == CardZone.DrawPile)
            Assert.That(controller.ZoneManager.TryTransferCard(card.InstanceId, CardZone.DrawPile, CardZone.Hand), Is.True);
        PrepareEnergy(controller, owner, 2);

        // Trusted fault-injection fixture leaves an exact existing
        // execution, and optionally its finalization, for recovery.
        var committed = controller.NowOrNeverCommitments.TryCommit(owner.PlayerId, card.InstanceId);
        Assert.That(committed.Success, Is.True);
        var commitment = committed.Commitment;
        Assert.That(controller.NowOrNeverExecutions.TryExecute(commitment).Success, Is.True);
        var execution = commitment.Execution;
        Assert.That(owner.Energy.AvailableEnergy, Is.Zero);

        if (finalizedBeforeTick)
            Assert.That(controller.NowOrNeverFinalizations.TryFinalize(commitment).Success, Is.True);

        var processor = controller.ParticipantCommands;
        Assert.That(processor.DecisionOwnerId, Is.Null);
        var recovered = processor.AdvanceAutomaticResolution(102d);
        Assert.That(recovered.Operation, Is.EqualTo(finalizedBeforeTick
            ? AutomaticResolutionOperation.RetryNowOrNeverOutcome
            : AutomaticResolutionOperation.RetryNowOrNeverCommitment));
        Assert.That(recovered.Outcome, Is.EqualTo(controller.IsActive
            ? AutomaticResolutionOutcome.Progressed : AutomaticResolutionOutcome.MatchCompleted));
        Assert.That(commitment.Execution, Is.SameAs(execution));
        Assert.That(commitment.IsFinalized, Is.True);
        Assert.That(owner.Energy.AvailableEnergy, Is.Zero);
        Assert.That(controller.ZoneManager.GetZone(card.InstanceId), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(!controller.IsActive || controller.CurrentPhase == MatchPhase.Cleanup, Is.True);
    }

    [Test]
    public void AutomaticResolution_RecoversCleanedAttackPhaseWithoutReapplyingDamage()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        var session = CommitAutomaticTestAttack(controller, PrepareDamageSequence(controller, attacker, 12));
        var processor = controller.ParticipantCommands;
        AssertAutomaticTick(processor, 103d, AutomaticResolutionOperation.BeginAttackAttempt);
        AssertAutomaticTick(processor, 104d, AutomaticResolutionOperation.ResolveAttackContact);

        // Simulate the boundary after engine cleanup but before phase dispatch.
        Assert.That(controller.AttackChains.TryFinalizeCurrentAttempt(session).Success, Is.True);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
        Assert.That(processor.GetLegalActions(attacker.PlayerId).HasActions, Is.False);
        int durability = defender.Durability.CurrentDurability;

        AssertAutomaticTick(processor, 105d, AutomaticResolutionOperation.CompleteAttackPhase);
        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(session.SequenceResult.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(defender.Durability.CurrentDurability, Is.EqualTo(durability));
    }

    [Test]
    public void AutomaticResolution_RecoversCleanedLethalAttackUsingItsOwnEvidence()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var defender = GetFinisherDefender(controller);
        int reduce = defender.Durability.CurrentDurability - 1;
        Assert.That(defender.ResourceResolver.TryApplyDamage(reduce).Success, Is.True);
        var session = CommitAutomaticTestAttack(controller, PrepareDamageSequence(controller, attacker, 12));
        var processor = controller.ParticipantCommands;
        AssertAutomaticTick(processor, 103d, AutomaticResolutionOperation.BeginAttackAttempt);
        AssertAutomaticTick(processor, 104d, AutomaticResolutionOperation.ResolveAttackContact);
        Assert.That(defender.IsDefeated, Is.True);

        // Fault-injection boundary: finish the genuine chain cleanup
        // without dispatching its retained lethal transaction.
        Assert.That(controller.AttackChains.TryFinalizeCurrentAttempt(session).Success, Is.True);
        Assert.That(session.SequenceResult.EndedByDefeat, Is.True);
        Assert.That(controller.IsActive, Is.True);
        Assert.That(controller.IsResolving, Is.False);
        AssertAutomaticTick(processor, 105d, AutomaticResolutionOperation.ResolveCleanedAttackVictory,
            AutomaticResolutionOutcome.MatchCompleted);
        Assert.That(controller.Winner, Is.SameAs(attacker));
        Assert.That(controller.VictoryReason, Is.EqualTo(VictoryReason.DurabilityDepleted));
        Assert.That(defender.Durability.CurrentDurability, Is.Zero);
        AssertAutomaticTick(processor, 106d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.MatchCompleted);
    }

    [Test]
    public void AutomaticResolution_ReentrantTickCannotAdvanceClockOrDiscoverActions()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var attack = PrepareDamageSequence(controller, attacker, 12);
        CommitAutomaticTestAttack(controller, attack);
        var processor = controller.ParticipantCommands;
        AutomaticResolutionOutcome? nested = null;
        bool? visible = null;
        Action<CardInstance, CardZone, CardZone> callback = (card, from, to) =>
        {
            if (card.InstanceId != attack.Selections[0].CardInstanceId || to != CardZone.DiscardPile)
                return;
            nested = processor.AdvanceAutomaticResolution(9999d).Outcome;
            visible = processor.GetLegalActions(attacker.PlayerId).HasActions;
        };
        controller.ZoneManager.OnCardZoneChanged += callback;
        try
        {
            AssertAutomaticTick(processor, 103d, AutomaticResolutionOperation.BeginAttackAttempt);
            AssertAutomaticTick(processor, 104d, AutomaticResolutionOperation.ResolveAttackContact);
            AssertAutomaticTick(processor, 105d, AutomaticResolutionOperation.FinalizeAttackAttempt);
        }
        finally
        {
            controller.ZoneManager.OnCardZoneChanged -= callback;
        }
        Assert.That(nested, Is.EqualTo(AutomaticResolutionOutcome.Busy));
        Assert.That(visible, Is.False);
        AssertAutomaticTick(processor, 106d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.AwaitingParticipantDecision);
    }

    [Test]
    public void AutomaticResolution_FailedSessionFailsClosedWithoutReplayOrUnlock()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var attacker = EnterReactionAuthorityAttackPhase(controller);
        var session = CommitAutomaticTestAttack(controller, PrepareDamageSequence(controller, attacker, 12));
        var processor = controller.ParticipantCommands;

        // Inject a session state that must never authorize a restart.
        session.State = AttackChainResolutionState.Failed;
        try
        {
            AssertAutomaticTick(processor, 103d, AutomaticResolutionOperation.None,
                AutomaticResolutionOutcome.IntegrityRecoveryRequired);
            Assert.That(controller.IsResolving, Is.True);
            Assert.That(session.CurrentExecution, Is.Null);
            Assert.That(processor.DecisionOwnerId, Is.Null);
        }
        finally
        {
            session.State = AttackChainResolutionState.Ready;
            processor.AdvanceAutomaticResolution(104d);
            processor.AdvanceAutomaticResolution(105d);
            processor.AdvanceAutomaticResolution(106d);
        }
    }

    [Test]
    public void AutomaticResolution_RetriesRetainedResourceVictoryWithoutApplyingDamageAgain()
    {
        using var catalog = new EffectCatalogTestFixture();
        using var controller = StartEnumerationMatch(catalog);
        var defender = GetFinisherDefender(controller);
        var damage = defender.ResourceResolver.TryApplyDamage(defender.Durability.CurrentDurability);
        Assert.That(damage.Success, Is.True);
        Assert.That(damage.IsDefeated, Is.True);

        // Simulate the exact evidence stored by DispatchResourceVictory
        // after a retryable rejection; do not manufacture damage evidence.
        void SetPending(string name, object value)
        {
            var field = typeof(MatchController).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            field.SetValue(controller, value);
        }
        SetPending("pendingResourceVictoryPlayer", defender);
        SetPending("pendingResourceVictoryTransaction", damage);
        SetPending("pendingResourceVictoryTurnNumber", controller.TurnNumber);
        SetPending("pendingResourceVictoryPhase", controller.CurrentPhase);
        Assert.That(controller.HasPendingResourceVictory, Is.True);

        var processor = controller.ParticipantCommands;
        Assert.That(processor.DecisionOwnerId, Is.Null);
        AssertAutomaticTick(processor, 100d, AutomaticResolutionOperation.RetryResourceVictory,
            AutomaticResolutionOutcome.MatchCompleted);
        Assert.That(controller.Status, Is.EqualTo(MatchStatus.Completed));
        Assert.That(controller.HasPendingResourceVictory, Is.False);
        Assert.That(defender.Durability.CurrentDurability, Is.Zero);
        var repeated = AssertAutomaticTick(processor, 101d, AutomaticResolutionOperation.None,
            AutomaticResolutionOutcome.MatchCompleted);
        Assert.That(repeated.MadeProgress, Is.False);
    }
}
