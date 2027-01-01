using System.Reflection;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private AttackChainResolutionSession DeclareControllerSequence(
        AttackController controller,
        params AttackSelection[] selections)
    {
        var declaration = controller.TryDeclareSequence(
            4,
            9,
            new AttackSequenceSelection(selections));

        Assert.That(declaration.Success, Is.True);

        return declaration.Session;
    }

    private AttackResult ResolveControllerAttack(
        AttackController controller,
        AttackChainResolutionSession session,
        int effectRollModifier = 0,
        AttackDefenseReaction reaction = AttackDefenseReaction.None)
    {
        var begun = controller.TryBeginNextAttempt(
            session,
            session.Chain.ResolvedAttemptCount,
            effectRollModifier: effectRollModifier);

        Assert.That(begun.Success, Is.True);

        var contact = controller.TryResolveContact(
            session,
            begun.Execution,
            defenseReaction: reaction);

        Assert.That(contact.Success, Is.True);

        return contact.Attack;
    }

    [Test]
    public void ControllerAttempts_NullSession_RejectsAllOperations()
    {
        Initialize();

        var controller = CreateAttackController();

        Assert.That(
            controller.TryBeginNextAttempt(null, 0).Outcome,
            Is.EqualTo(AttackChainBeginOutcome.InvalidSession));

        Assert.That(
            controller.TryResolveContact(null, null).Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidSession));

        Assert.That(
            controller.TryFinalizeCurrentAttempt(null, null).Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.InvalidSession));

        Assert.That(
            controller.TryInterruptSequence(null, 0).Outcome,
            Is.EqualTo(AttackChainInterruptionOutcome.InvalidSession));

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void ControllerAttempts_ForeignSession_RejectsAllOperations()
    {
        Initialize();

        var original = CreateAttackController();
        var foreign = CreateAttackController();

        var session = DeclareControllerSequence(
            original,
            Register(1));

        Assert.That(
            foreign.TryBeginNextAttempt(session, 0).Outcome,
            Is.EqualTo(AttackChainBeginOutcome.InvalidSession));

        Assert.That(
            foreign.TryResolveContact(session, null).Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidSession));

        Assert.That(
            foreign.TryFinalizeCurrentAttempt(session, null).Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.InvalidSession));

        Assert.That(
            foreign.TryInterruptSequence(session, 0).Outcome,
            Is.EqualTo(AttackChainInterruptionOutcome.InvalidSession));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Ready));
    }

    [TestCase(-1)]
    [TestCase(1)]
    public void ControllerBeginAttack_IncorrectAttemptIndex_IsRejected(
        int expectedAttemptIndex)
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1));

        int energyBefore =
            attacker.ResourceResolver.AvailableEnergy;

        var result = controller.TryBeginNextAttempt(
            session,
            expectedAttemptIndex);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainBeginOutcome.InvalidState));

        Assert.That(
            attacker.ResourceResolver.AvailableEnergy,
            Is.EqualTo(energyBefore));

        Assert.That(session.CurrentExecution, Is.Null);
        Assert.That(controller.IsExecutingAttemptOperation, Is.False);
    }

    [Test]
    public void ControllerBeginAttack_ValidAttempt_BeginsResolution()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0, cost: 1));

        int energyBefore =
            attacker.ResourceResolver.AvailableEnergy;

        var result = controller.TryBeginNextAttempt(session, 0);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Execution, Is.Not.Null);

        Assert.That(
            session.CurrentExecution,
            Is.SameAs(result.Execution));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.AwaitingContact));

        Assert.That(
            attacker.ResourceResolver.AvailableEnergy,
            Is.EqualTo(energyBefore - 1));

        Assert.That(controller.IsExecutingAttemptOperation, Is.False);
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void ControllerBeginAttack_DuplicateBegin_DoesNotSpendAgain()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0));

        var first = controller.TryBeginNextAttempt(session, 0);

        Assert.That(first.Success, Is.True);

        int energyAfterFirst =
            attacker.ResourceResolver.AvailableEnergy;

        var duplicate = controller.TryBeginNextAttempt(session, 0);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(AttackChainBeginOutcome.InvalidState));

        Assert.That(
            attacker.ResourceResolver.AvailableEnergy,
            Is.EqualTo(energyAfterFirst));

        Assert.That(session.CurrentExecution, Is.SameAs(first.Execution));
    }

    [Test]
    public void ControllerResolveContact_NullExecution_IsRejected()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0));

        Assert.That(
            controller.TryBeginNextAttempt(session, 0).Success,
            Is.True);

        var result = controller.TryResolveContact(session, null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidState));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.AwaitingContact));

        Assert.That(session.CurrentAttackResult, Is.Null);
        Assert.That(controller.IsExecutingAttemptOperation, Is.False);
    }

    [Test]
    public void ControllerResolveContact_ValidExecution_ResolvesAttack()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0, damage: 4));

        var begun = controller.TryBeginNextAttempt(session, 0);

        int durabilityBefore =
            defender.ResourceResolver.CurrentDurability;

        var result = controller.TryResolveContact(
            session,
            begun.Execution);

        Assert.That(result.Success, Is.True);
        Assert.That(result.Attack.IsContact, Is.True);

        Assert.That(
            defender.ResourceResolver.CurrentDurability,
            Is.EqualTo(durabilityBefore - 4));

        Assert.That(
            session.CurrentAttackResult,
            Is.SameAs(result.Attack));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.AwaitingFinalization));

        Assert.That(controller.IsExecutingAttemptOperation, Is.False);
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void ControllerResolveContact_PreviousExecution_CannotAffectNextAttack()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0),
            Register(2, accuracy: 0, assignedTier: AttackTier.Tier2));

        var first = controller.TryBeginNextAttempt(session, 0);

        var firstContact = controller.TryResolveContact(
            session,
            first.Execution);

        Assert.That(firstContact.Success, Is.True);

        Assert.That(
            controller.TryFinalizeCurrentAttempt(
                session,
                firstContact.Attack).CanContinue,
            Is.True);

        var second = controller.TryBeginNextAttempt(session, 1);

        Assert.That(second.Success, Is.True);

        int durabilityBefore =
            defender.ResourceResolver.CurrentDurability;

        var stale = controller.TryResolveContact(
            session,
            first.Execution);

        Assert.That(
            stale.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidState));

        Assert.That(
            defender.ResourceResolver.CurrentDurability,
            Is.EqualTo(durabilityBefore));

        Assert.That(
            session.CurrentExecution,
            Is.SameAs(second.Execution));

        Assert.That(
            controller.TryResolveContact(
                session,
                second.Execution).Success,
            Is.True);
    }

    [Test]
    public void ControllerResolveContact_InvalidReaction_AllowsRetry()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 3));

        var begun = controller.TryBeginNextAttempt(
            session,
            0,
            effectRollModifier: -100);

        Assert.That(begun.Success, Is.True);

        var invalid = controller.TryResolveContact(
            session,
            begun.Execution,
            defenseReaction: AttackDefenseReaction.Block);

        Assert.That(
            invalid.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidReaction));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.AwaitingContact));

        var retried = controller.TryResolveContact(
            session,
            begun.Execution);

        Assert.That(retried.Success, Is.True);
        Assert.That(retried.Attack.IsMiss, Is.True);
        Assert.That(controller.IsExecutingAttemptOperation, Is.False);
    }

    [Test]
    public void ControllerResolveContact_DuplicateContact_DoesNotApplyDamageAgain()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0));

        var begun = controller.TryBeginNextAttempt(session, 0);

        var first = controller.TryResolveContact(
            session,
            begun.Execution);

        Assert.That(first.Success, Is.True);

        int durabilityAfterFirst =
            defender.ResourceResolver.CurrentDurability;

        var duplicate = controller.TryResolveContact(
            session,
            begun.Execution);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(AttackChainContactOutcome.InvalidState));

        Assert.That(
            defender.ResourceResolver.CurrentDurability,
            Is.EqualTo(durabilityAfterFirst));

        Assert.That(session.CurrentAttackResult, Is.SameAs(first.Attack));
    }

    [Test]
    public void ControllerFinalizeAttack_NullAttack_IsRejected()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0));

        ResolveControllerAttack(controller, session);

        var result =
            controller.TryFinalizeCurrentAttempt(session, null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.InvalidState));

        Assert.That(session.FinalizedAttacks.Count, Is.Zero);
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void ControllerFinalizeAttack_PreviousResult_CannotFinalizeNextAttack()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0),
            Register(2, accuracy: 0, assignedTier: AttackTier.Tier2));

        var first = ResolveControllerAttack(controller, session);

        Assert.That(
            controller.TryFinalizeCurrentAttempt(session, first)
                .CanContinue,
            Is.True);

        var second = ResolveControllerAttack(controller, session);

        var stale = controller.TryFinalizeCurrentAttempt(
            session,
            first);

        Assert.That(
            stale.Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.InvalidState));

        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(session.CurrentAttackResult, Is.SameAs(second));

        var completed = controller.TryFinalizeCurrentAttempt(
            session,
            second);

        Assert.That(completed.SequenceCompleted, Is.True);
        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(2));
    }

    [Test]
    public void ControllerFinalizeAttack_FinalAttempt_ProducesSequenceResult()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0));

        var attack = ResolveControllerAttack(controller, session);

        var phase = match.CurrentPhase;

        var result = controller.TryFinalizeCurrentAttempt(
            session,
            attack);

        Assert.That(result.SequenceCompleted, Is.True);
        Assert.That(controller.HasActiveSequence, Is.False);

        Assert.That(
            controller.LatestSequenceResult,
            Is.SameAs(session.SequenceResult));

        Assert.That(
            controller.LatestSequenceResult.LastFinalizedAttack,
            Is.SameAs(attack));

        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.CurrentPhase, Is.EqualTo(phase));
        Assert.That(controller.IsExecutingAttemptOperation, Is.False);
    }

    [Test]
    public void ControllerInterruptSequence_BeforeFirstAttempt_InterruptsSequence()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1),
            Register(2));

        var result = controller.TryInterruptSequence(session, 0);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceResult.IsInterrupted, Is.True);
        Assert.That(result.SequenceResult.UnresolvedDiscardCount, Is.EqualTo(2));

        Assert.That(controller.HasActiveSequence, Is.False);
        Assert.That(controller.IsExecutingAttemptOperation, Is.False);
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void ControllerInterruptSequence_StaleAttemptCount_IsRejected()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0),
            Register(2, accuracy: 0));

        var first = ResolveControllerAttack(controller, session);

        Assert.That(
            controller.TryFinalizeCurrentAttempt(session, first)
                .CanContinue,
            Is.True);

        var stale = controller.TryInterruptSequence(session, 0);

        Assert.That(
            stale.Outcome,
            Is.EqualTo(AttackChainInterruptionOutcome.InvalidState));

        Assert.That(session.SequenceResult, Is.Null);
        Assert.That(match.IsResolving, Is.True);

        Assert.That(
            controller.TryInterruptSequence(session, 1).Success,
            Is.True);
    }

    [Test]
    public void ControllerInterruptSequence_AwaitingContact_IsRejected()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0));

        Assert.That(
            controller.TryBeginNextAttempt(session, 0).Success,
            Is.True);

        var result = controller.TryInterruptSequence(session, 0);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainInterruptionOutcome.InvalidState));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.AwaitingContact));

        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void ControllerBeginAttack_InsufficientRemainingEnergy_CleansSequence()
    {
        Initialize(availableEnergy: 2);

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, cost: 1, accuracy: 0),
            Register(2, cost: 1, accuracy: 0));

        // Simulate energy becoming unavailable after a valid commitment.
        Assert.That(attacker.ResourceResolver.TrySpendEnergy(1).Success, Is.True);

        var first = ResolveControllerAttack(controller, session);

        Assert.That(
            controller.TryFinalizeCurrentAttempt(session, first)
                .CanContinue,
            Is.True);

        var second = controller.TryBeginNextAttempt(session, 1);

        Assert.That(second.Success, Is.False);

        Assert.That(
            controller.LatestSequenceResult.TerminationReason,
            Is.EqualTo(
                AttackSequenceTerminationReason.InsufficientEnergy));

        Assert.That(controller.HasActiveSequence, Is.False);
        Assert.That(controller.IsExecutingAttemptOperation, Is.False);
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void ControllerFinalizeAttack_Defeat_CleansRemainingSequence()
    {
        Initialize();

        var controller = CreateAttackController();

        var session = DeclareControllerSequence(
            controller,
            Register(1, accuracy: 0, damage: 10000),
            Register(2, accuracy: 0));

        var attack = ResolveControllerAttack(controller, session);

        Assert.That(attack.DefenderDefeated, Is.True);

        var result = controller.TryFinalizeCurrentAttempt(
            session,
            attack);

        Assert.That(result.SequenceInterrupted, Is.True);
        Assert.That(controller.LatestSequenceResult.EndedByDefeat, Is.True);

        Assert.That(
            controller.LatestSequenceResult.UnresolvedDiscardCount,
            Is.EqualTo(1));

        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.IsTerminal, Is.False);
    }

    [TestCase("TryBeginNextAttempt")]
    [TestCase("TryResolveContact")]
    [TestCase("TryFinalizeCurrentAttempt")]
    [TestCase("TryInterruptSequence")]
    public void AttackController_AttemptOperationIsRestrictedToCoreAssembly(
        string methodName)
    {
        MethodInfo method = typeof(AttackController).GetMethod(
            methodName,
            BindingFlags.Instance |
            BindingFlags.Public |
            BindingFlags.NonPublic);

        Assert.That(method, Is.Not.Null);
        Assert.That(method.IsPublic, Is.False);
        Assert.That(method.IsAssembly, Is.True);
    }
}
