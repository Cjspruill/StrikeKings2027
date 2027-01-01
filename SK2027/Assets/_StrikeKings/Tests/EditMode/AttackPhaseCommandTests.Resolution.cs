using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackPhaseCommandTests
{
    private AttackChainResolutionSession CreateCommittedCommandSequence(
        int attackCount = 1,
        int energyCount = -1)
    {
        EnterAttack(playerOne);
        if (energyCount < 0)
            energyCount = attackCount;

        for (int i = 0; i < energyCount; i++)
        {
            RegisterCard(playerOne, CardZone.Energy);
        }

        var selections = new AttackSelection[attackCount];

        for (int i = 0; i < attackCount; i++)
        {
            selections[i] =
                CreateDeclarationSelection(playerOne).Selections[0];
        }

        var declared = controller.DeclareAttackSequence(
            playerOne.PlayerId,
            playerTwo.PlayerId,
            new AttackSequenceSelection(selections));

        Assert.That(declared.Success, Is.True);

        return declared.Session;
    }

    private AttackResult ResolveCommandAttempt(
        AttackChainResolutionSession session,
        int attemptIndex,
        int effectRollModifier = 100,
        int effectDamageModifier = 0)
    {
        var begun = controller.BeginAttackAttempt(
            session,
            attemptIndex,
            effectRollModifier: effectRollModifier);

        Assert.That(begun.Success, Is.True);

        var resolved = controller.ResolveAttackContact(
            session,
            begun.OperationResult.Value.Execution,
            effectDamageModifier: effectDamageModifier);

        Assert.That(resolved.Success, Is.True);

        return resolved.OperationResult.Value.Attack;
    }

    private void CompleteOpenCommandAttempt(
        AttackChainResolutionSession session,
        AttackAttemptExecution execution)
    {
        var contact = controller.ResolveAttackContact(
            session,
            execution);

        Assert.That(contact.Success, Is.True);

        var finalized = controller.FinalizeAttackAttempt(
            session,
            contact.OperationResult.Value.Attack);

        Assert.That(finalized.Success, Is.True);
    }

    [Test]
    public void AttackResolutionCommands_UnstartedMatch_RejectAllOperations()
    {
        Assert.That(
            controller.BeginAttackAttempt(null, 0).Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));

        Assert.That(
            controller.ResolveAttackContact(null, null).Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));

        Assert.That(
            controller.FinalizeAttackAttempt(null, null).Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));

        Assert.That(
            controller.InterruptAttackSequence(null, 0).Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));
    }

    [Test]
    public void AttackResolutionCommands_LockWithoutSession_IsInsufficient()
    {
        EnterAttack(playerOne);

        Assert.That(controller.Match.TryBeginResolution(), Is.True);

        try
        {
            var result = controller.BeginAttackAttempt(null, 0);

            Assert.That(
                result.Outcome,
                Is.EqualTo(MatchCommandOutcome.InvalidContext));

            Assert.That(result.WasDispatched, Is.False);
            Assert.That(result.ResolutionLockHeld, Is.True);
        }
        finally
        {
            controller.Match.TryEndResolution();
        }
    }

    [Test]
    public void AttackResolutionCommands_ForeignSession_IsRejected()
    {
        var session = CreateCommittedCommandSequence();

        var foreign = new AttackChainResolutionSession(session.Chain);

        var result = controller.BeginAttackAttempt(foreign, 0);

        Assert.That(
            result.Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));

        Assert.That(result.WasDispatched, Is.False);

        Assert.That(
            controller.Attacks.ActiveSession,
            Is.SameAs(session));
    }

    [Test]
    public void BeginAttackAttempt_ValidSession_ExecutesCommand()
    {
        var session = CreateCommittedCommandSequence();

        var result = controller.BeginAttackAttempt(
            session,
            0,
            effectRollModifier: 100);

        Assert.That(result.Success, Is.True);
        Assert.That(result.WasDispatched, Is.True);

        Assert.That(
            result.StateBefore,
            Is.EqualTo(AttackChainResolutionState.Ready));

        Assert.That(
            result.StateAfter,
            Is.EqualTo(AttackChainResolutionState.AwaitingContact));

        Assert.That(result.ResolutionLockHeld, Is.True);
        Assert.That(controller.IsExecutingCommand, Is.False);

        CompleteOpenCommandAttempt(
            session,
            result.OperationResult.Value.Execution);
    }

    [TestCase(-1)]
    [TestCase(1)]
    public void BeginAttackAttempt_StaleAttemptIndex_IsRejected(int index)
    {
        var session = CreateCommittedCommandSequence();

        var result = controller.BeginAttackAttempt(session, index);

        Assert.That(
            result.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(result.WasDispatched, Is.True);
        Assert.That(result.OperationResult.Value.Success, Is.False);
        Assert.That(session.CurrentExecution, Is.Null);
        Assert.That(controller.IsExecutingCommand, Is.False);
    }

    [Test]
    public void BeginAttackAttempt_DuplicateCommand_DoesNotSpendAgain()
    {
        var session = CreateCommittedCommandSequence();

        var first = controller.BeginAttackAttempt(
            session,
            0,
            effectRollModifier: 100);

        Assert.That(first.Success, Is.True);

        int energyAfterFirst = playerOne.Energy.AvailableEnergy;

        var duplicate = controller.BeginAttackAttempt(session, 0);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(
            playerOne.Energy.AvailableEnergy,
            Is.EqualTo(energyAfterFirst));

        CompleteOpenCommandAttempt(
            session,
            first.OperationResult.Value.Execution);
    }

    [Test]
    public void ResolveAttackContact_ValidExecution_ResolvesDamage()
    {
        var session = CreateCommittedCommandSequence();

        int durabilityBefore = playerTwo.Durability.CurrentDurability;

        var attack = ResolveCommandAttempt(session, 0);

        Assert.That(attack.IsContact, Is.True);

        Assert.That(
            playerTwo.Durability.CurrentDurability,
            Is.EqualTo(durabilityBefore - 5));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.AwaitingFinalization));

        Assert.That(controller.IsExecutingCommand, Is.False);

        Assert.That(
            controller.FinalizeAttackAttempt(session, attack).Success,
            Is.True);
    }

    [Test]
    public void ResolveAttackContact_DuplicateCommand_DoesNotApplyDamageAgain()
    {
        var session = CreateCommittedCommandSequence();

        var begun = controller.BeginAttackAttempt(
            session,
            0,
            effectRollModifier: 100);

        var execution = begun.OperationResult.Value.Execution;

        var first = controller.ResolveAttackContact(
            session,
            execution);

        Assert.That(first.Success, Is.True);

        int durabilityAfterFirst = playerTwo.Durability.CurrentDurability;

        var duplicate = controller.ResolveAttackContact(
            session,
            execution);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(
            playerTwo.Durability.CurrentDurability,
            Is.EqualTo(durabilityAfterFirst));

        Assert.That(
            controller.FinalizeAttackAttempt(
                session,
                first.OperationResult.Value.Attack).Success,
            Is.True);
    }

    [Test]
    public void ResolveAttackContact_InvalidReaction_PermitsCorrectedCommand()
    {
        var session = CreateCommittedCommandSequence();

        var begun = controller.BeginAttackAttempt(
            session,
            0,
            effectRollModifier: -100);

        var execution = begun.OperationResult.Value.Execution;

        var invalid = controller.ResolveAttackContact(
            session,
            execution,
            defenseReaction: AttackDefenseReaction.Block);

        Assert.That(
            invalid.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(
            invalid.OperationResult.Value.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidReaction));

        Assert.That(controller.IsExecutingCommand, Is.False);

        var valid = controller.ResolveAttackContact(
            session,
            execution);

        Assert.That(valid.Success, Is.True);
        Assert.That(valid.OperationResult.Value.Attack.IsMiss, Is.True);

        Assert.That(
            controller.FinalizeAttackAttempt(
                session,
                valid.OperationResult.Value.Attack).Success,
            Is.True);
    }

    [Test]
    public void FinalizeAttackAttempt_FinalAttack_ReleasesResolutionLock()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(session, 0);

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceEnded, Is.True);
        Assert.That(result.SequenceResult.IsCompleted, Is.True);

        Assert.That(
            result.StateAfter,
            Is.EqualTo(AttackChainResolutionState.Completed));

        Assert.That(result.ResolutionLockHeld, Is.False);
        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.IsExecutingCommand, Is.False);

        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Cleanup));
        Assert.That(result.AttackPhaseCompleted, Is.True);
    }

    [Test]
    public void FinalizeAttackAttempt_PreviousAttackResult_IsRejected()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2,
            energyCount: 2);

        var first = ResolveCommandAttempt(session, 0);

        var firstFinalized = controller.FinalizeAttackAttempt(
            session,
            first);

        Assert.That(firstFinalized.Success, Is.True);
        Assert.That(firstFinalized.ResolutionLockHeld, Is.True);

        var second = ResolveCommandAttempt(session, 1);

        var stale = controller.FinalizeAttackAttempt(
            session,
            first);

        Assert.That(
            stale.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));

        var completed = controller.FinalizeAttackAttempt(
            session,
            second);

        Assert.That(completed.Success, Is.True);
        Assert.That(completed.SequenceResult.FinalizedAttackCount, Is.EqualTo(2));
    }

    [Test]
    public void FinalizeAttackAttempt_DefeatedDefender_AllowsMandatoryCleanup()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2,
            energyCount: 2);

        var attack = ResolveCommandAttempt(
            session,
            0,
            effectDamageModifier: 10000);

        Assert.That(attack.DefenderDefeated, Is.True);

        var result = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceResult.EndedByDefeat, Is.True);
        Assert.That(result.SequenceResult.IsInterrupted, Is.True);

        Assert.That(
            result.SequenceResult.UnresolvedDiscardCount,
            Is.EqualTo(1));

        Assert.That(controller.IsResolving, Is.False);
        Assert.That(controller.IsTerminal, Is.True);
        Assert.That(result.IsMatchCompleted, Is.True);
        Assert.That(controller.Winner, Is.SameAs(playerOne));
    }

    [Test]
    public void BeginAttackAttempt_InsufficientRemainingEnergy_ExposesSequenceResult()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2,
            energyCount: 2);
        Assert.That(playerOne.ResourceResolver.TrySpendEnergy(1).Success, Is.True);

        var first = ResolveCommandAttempt(session, 0);

        Assert.That(
            controller.FinalizeAttackAttempt(session, first).Success,
            Is.True);

        var second = controller.BeginAttackAttempt(session, 1);

        Assert.That(
            second.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(second.WasDispatched, Is.True);
        Assert.That(second.SequenceEnded, Is.True);

        Assert.That(
            second.SequenceResult.TerminationReason,
            Is.EqualTo(AttackSequenceTerminationReason.InsufficientEnergy));

        Assert.That(second.ResolutionLockHeld, Is.False);
        Assert.That(controller.IsExecutingCommand, Is.False);
    }

    [Test]
    public void InterruptAttackSequence_BeforeFirstAttempt_CleansSequence()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2);

        var result = controller.InterruptAttackSequence(session, 0);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceEnded, Is.True);
        Assert.That(result.SequenceResult.IsInterrupted, Is.True);
        Assert.That(result.SequenceResult.UnresolvedDiscardCount, Is.EqualTo(2));
        Assert.That(result.ResolutionLockHeld, Is.False);
        Assert.That(controller.IsExecutingCommand, Is.False);
    }

    [Test]
    public void InterruptAttackSequence_AwaitingContact_IsRejected()
    {
        var session = CreateCommittedCommandSequence();

        var begun = controller.BeginAttackAttempt(
            session,
            0,
            effectRollModifier: 100);

        Assert.That(begun.Success, Is.True);

        var result = controller.InterruptAttackSequence(session, 0);

        Assert.That(
            result.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(result.SequenceEnded, Is.False);
        Assert.That(result.ResolutionLockHeld, Is.True);

        CompleteOpenCommandAttempt(
            session,
            begun.OperationResult.Value.Execution);
    }

    [Test]
    public void InterruptAttackSequence_StaleAttemptCount_IsRejected()
    {
        var session = CreateCommittedCommandSequence(
            attackCount: 2,
            energyCount: 2);

        var first = ResolveCommandAttempt(session, 0);

        Assert.That(
            controller.FinalizeAttackAttempt(session, first).Success,
            Is.True);

        var stale = controller.InterruptAttackSequence(session, 0);

        Assert.That(
            stale.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(stale.ResolutionLockHeld, Is.True);

        var valid = controller.InterruptAttackSequence(session, 1);

        Assert.That(valid.Success, Is.True);
        Assert.That(valid.SequenceResult.FinalizedAttackCount, Is.EqualTo(1));
    }

    [Test]
    public void AttackResolutionCommands_ReentrantCommand_IsRejected()
    {
        var session = CreateCommittedCommandSequence();

        AttackResolutionCommandResult<AttackChainBeginAttemptResult>
            nested = null;

        PhaseCompletionCommandResult nestedCompletion = null;

        zones.OnTransactionCommitted += changes =>
        {
            nested = controller.BeginAttackAttempt(session, 0);

            nestedCompletion = controller.CompleteAttackPhase(
                playerOne.PlayerId);
        };

        var outer = controller.BeginAttackAttempt(
            session,
            0,
            effectRollModifier: 100);

        Assert.That(outer.Success, Is.True);
        Assert.That(nested, Is.Not.Null);
        Assert.That(nestedCompletion, Is.Not.Null);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(MatchCommandOutcome.CommandInProgress));

        Assert.That(
            nestedCompletion.Outcome,
            Is.EqualTo(MatchCommandOutcome.CommandInProgress));

        Assert.That(nested.WasDispatched, Is.False);
        Assert.That(controller.IsExecutingCommand, Is.False);

        CompleteOpenCommandAttempt(
            session,
            outer.OperationResult.Value.Execution);
    }

    [Test]
    public void AttackResolutionCommands_OrdinaryCommandsRemainBlocked()
    {
        CreateCommittedCommandSequence();

        var phaseCompletion = controller.CompleteAttackPhase(
            playerOne.PlayerId);

        var abort = controller.AbortMatch();

        Assert.That(
            phaseCompletion.Outcome,
            Is.EqualTo(MatchCommandOutcome.ResolutionInProgress));

        Assert.That(
            abort.Outcome,
            Is.EqualTo(MatchCommandOutcome.ResolutionInProgress));

        Assert.That(controller.CurrentPhase, Is.EqualTo(MatchPhase.Attack));
        Assert.That(controller.IsResolving, Is.True);
    }

    [Test]
    public void AttackResolutionCommands_TerminalSession_IsRejected()
    {
        var session = CreateCommittedCommandSequence();

        Assert.That(
            controller.InterruptAttackSequence(session, 0).Success,
            Is.True);

        var result = controller.BeginAttackAttempt(session, 0);

        Assert.That(
            result.Outcome,
            Is.EqualTo(MatchCommandOutcome.InvalidContext));

        Assert.That(result.WasDispatched, Is.False);
        Assert.That(result.ResolutionLockHeld, Is.False);
    }

    [Test]
    public void AttackResolutionCommands_PendingVictory_IsRejected()
    {
        Activate(playerOne);

        RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        RegisterCard(
            playerOne,
            CardZone.DiscardPile);

        playerOne.Durability.ApplyDamage(50);

        controller.ResolveBeginDraw(playerOne.PlayerId);

        Assert.That(controller.HasPendingVictory, Is.True);

        var result = controller.BeginAttackAttempt(null, 0);

        Assert.That(
            result.Outcome,
            Is.EqualTo(MatchCommandOutcome.PendingVictory));

        Assert.That(result.WasDispatched, Is.False);
    }

    [Test]
    public void FinalizeAttackAttempt_OtherResolutionPending_SupportsRetry()
    {
        var session = CreateCommittedCommandSequence();

        var attack = ResolveCommandAttempt(session, 0);

        var unrelated = RegisterCard(
            playerTwo,
            CardZone.Resolving,
            attackDefinition);

        var pending = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(
            pending.Outcome,
            Is.EqualTo(MatchCommandOutcome.PhaseRejected));

        Assert.That(
            pending.OperationResult.Value.Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.FinalizationPending));

        Assert.That(pending.ResolutionLockHeld, Is.True);
        Assert.That(pending.SequenceEnded, Is.False);

        Assert.That(
            zones.TryTransferCard(
                unrelated.InstanceId,
                CardZone.Resolving,
                CardZone.DiscardPile),
            Is.True);

        var retried = controller.FinalizeAttackAttempt(session, attack);

        Assert.That(retried.Success, Is.True);
        Assert.That(retried.SequenceEnded, Is.True);
        Assert.That(retried.ResolutionLockHeld, Is.False);
    }

    [TestCase("BeginAttackAttempt")]
    [TestCase("ResolveAttackContact")]
    [TestCase("FinalizeAttackAttempt")]
    [TestCase("InterruptAttackSequence")]
    public void AttackResolutionCommand_IsRestrictedToCoreAssembly(
        string methodName)
    {
        MethodInfo method = typeof(MatchController).GetMethod(
            methodName,
            BindingFlags.Instance |
            BindingFlags.Public |
            BindingFlags.NonPublic);

        Assert.That(method, Is.Not.Null);
        Assert.That(method.IsPublic, Is.False);
        Assert.That(method.IsAssembly, Is.True);
    }
}
