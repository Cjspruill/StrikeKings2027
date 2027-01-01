using System;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private AttackChainResolver CreateChainResolver()
    {
        return new AttackChainResolver(
            preparationResolver,
            resolver,
            new AttackAttemptFinalizationResolver(match),
            new AttackSequenceCleanupResolver(match));
    }

    private AttackSequenceCommitmentResult CommitSelections(
        params AttackSelection[] selections)
    {
        var committed = commitment.TryCommit(
            4,
            9,
            new AttackSequenceSelection(selections));

        Assert.That(committed.Success, Is.True);

        chain = committed.Chain;

        return committed;
    }

    private AttackChainResolutionSession CreateSession(
        AttackChainResolver chainResolver,
        params AttackSelection[] selections)
    {
        var committed = CommitSelections(selections);

        Assert.That(
            chainResolver.TryCreateSession(
                committed,
                out var session),
            Is.True);

        return session;
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void ChainResolverConstructor_NullDependency_Throws(
        int nullDependency)
    {
        Initialize();

        Assert.Throws<ArgumentNullException>(
            () => new AttackChainResolver(
                nullDependency == 0
                    ? null
                    : preparationResolver,
                nullDependency == 1
                    ? null
                    : resolver,
                nullDependency == 2
                    ? null
                    : new AttackAttemptFinalizationResolver(match),
                nullDependency == 3
                    ? null
                    : new AttackSequenceCleanupResolver(match)));
    }

    [Test]
    public void ChainResolverConstructor_MismatchedMatch_Throws()
    {
        Initialize();

        var otherMatch = new MatchState(
            match.Settings,
            attacker,
            defender);

        Assert.Throws<ArgumentException>(
            () => new AttackChainResolver(
                preparationResolver,
                resolver,
                new AttackAttemptFinalizationResolver(match),
                new AttackSequenceCleanupResolver(otherMatch)));
    }

    [Test]
    public void TryCreateSession_InvalidCommitment_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        Assert.That(
            chainResolver.TryCreateSession(
                default,
                out var session),
            Is.False);

        Assert.That(session, Is.Null);
        Assert.That(chainResolver.ActiveSession, Is.Null);
    }

    [Test]
    public void TryCreateSession_ValidCommitment_CreatesReadySession()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(session.Chain, Is.SameAs(chain));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Ready));

        Assert.That(chainResolver.ActiveSession, Is.SameAs(session));
        Assert.That(session.CurrentExecution, Is.Null);
        Assert.That(session.IsTerminal, Is.False);
    }

    [Test]
    public void TryCreateSession_DuplicateCommitment_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var committed = CommitSelections(Register(1));

        Assert.That(
            chainResolver.TryCreateSession(
                committed,
                out var first),
            Is.True);

        Assert.That(
            chainResolver.TryCreateSession(
                committed,
                out var second),
            Is.False);

        Assert.That(second, Is.Null);
        Assert.That(chainResolver.ActiveSession, Is.SameAs(first));
    }

    [Test]
    public void TryCreateSession_WithoutResolutionLock_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var committed = CommitSelections(Register(1));

        Assert.That(match.TryEndResolution(), Is.True);

        Assert.That(
            chainResolver.TryCreateSession(
                committed,
                out _),
            Is.False);
    }

    [Test]
    public void TryBeginNextAttempt_StandardAttack_AwaitsContact()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1),
            Register(2, assignedTier: AttackTier.Tier2));

        var result = chainResolver.TryBeginNextAttempt(session);

        Assert.That(result.Success, Is.True);

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.AwaitingContact));

        Assert.That(session.CurrentPreparation.HasValue, Is.True);
        Assert.That(session.CurrentExecution, Is.SameAs(result.Execution));

        Assert.That(
            result.Execution.Context.Card.InstanceId,
            Is.EqualTo(1));

        Assert.That(result.Execution.IsPaymentFinalized, Is.True);
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.Resolving));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.CommittedAttack));

        Assert.That(chain.ResolvedAttemptCount, Is.Zero);
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void TryBeginNextAttempt_Neteru_AwaitsContactWithoutPayment()
    {
        Initialize(FighterAbilityType.PreserveEnergyOnMiss);

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        var result = chainResolver.TryBeginNextAttempt(session);

        Assert.That(result.Success, Is.True);
        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(3));

        Assert.That(
            result.Execution.PaymentState,
            Is.EqualTo(AttackCostTransactionState.AwaitingContact));
    }

    [Test]
    public void TryBeginNextAttempt_AlreadyAwaitingContact_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        Assert.That(
            chainResolver.TryBeginNextAttempt(session).Success,
            Is.True);

        var duplicate =
            chainResolver.TryBeginNextAttempt(session);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(AttackChainBeginOutcome.InvalidState));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [Test]
    public void TryBeginNextAttempt_NullSession_IsRejected()
    {
        Initialize();

        var result = CreateChainResolver()
            .TryBeginNextAttempt(null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainBeginOutcome.InvalidSession));
    }

    [Test]
    public void TryBeginNextAttempt_UnownedSession_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        CreateSession(chainResolver, Register(1));

        var unrelated = new AttackChainResolutionSession(chain);

        var result =
            chainResolver.TryBeginNextAttempt(unrelated);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainBeginOutcome.InvalidSession));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.CommittedAttack));
    }

    [Test]
    public void TryBeginNextAttempt_InsufficientEnergy_InterruptsSequence()
    {
        Initialize(availableEnergy: 3);

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, cost: 2),
            Register(2));

        Assert.That(
            attacker.ResourceResolver.TrySpendEnergy(2).Success,
            Is.True);

        var result =
            chainResolver.TryBeginNextAttempt(session);

        Assert.That(result.SequenceInterrupted, Is.True);

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Interrupted));

        Assert.That(
            result.Cleanup.Value.Reason,
            Is.EqualTo(
                AttackSequenceTerminationReason.InsufficientEnergy));

        Assert.That(result.Cleanup.Value.DiscardedCardCount, Is.EqualTo(2));
        Assert.That(chain.IsInterrupted, Is.True);
        Assert.That(match.IsResolving, Is.False);

        Assert.That(
            dice.RollD6().FirstDie,
            Is.EqualTo(referenceDice.RollD6().FirstDie));
    }

    [Test]
    public void TryBeginNextAttempt_DefeatedParticipant_TriggersCleanup()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        defender.ResourceResolver.TryApplyDamage(
            defender.Durability.CurrentDurability);

        var result =
            chainResolver.TryBeginNextAttempt(session);

        Assert.That(result.SequenceInterrupted, Is.True);

        Assert.That(
            result.Cleanup.Value.Reason,
            Is.EqualTo(AttackSequenceTerminationReason.Defeat));

        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.IsActive, Is.True);
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.DiscardPile));
    }

    [Test]
    public void TryBeginNextAttempt_FailedCleanup_PreservesResolutionLock()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1),
            Register(2));

        Assert.That(
            zones.TryTransferCard(
                1,
                CardZone.CommittedAttack,
                CardZone.Hand),
            Is.True);

        var result =
            chainResolver.TryBeginNextAttempt(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainBeginOutcome.CleanupFailed));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Failed));

        Assert.That(
            result.Cleanup.Value.Outcome,
            Is.EqualTo(
                AttackSequenceCleanupOutcome.InvalidUnresolvedCard));

        Assert.That(match.IsResolving, Is.True);
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.CommittedAttack));
    }

    [Test]
    public void TryBeginNextAttempt_RejectedPayment_CleansPreparedCard()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1),
            Register(2));

        AttackChainBeginAttemptResult nested = default;

        attacker.ResourceResolver.OnResourceTransactionCommitted += _ =>
        {
            nested = chainResolver.TryBeginNextAttempt(session);
        };

        Assert.That(
            attacker.ResourceResolver.TrySpendEnergy(0).Success,
            Is.True);

        Assert.That(nested.SequenceInterrupted, Is.True);

        Assert.That(
            nested.Start.Value.Outcome,
            Is.EqualTo(AttackAttemptStartOutcome.CostRejected));

        Assert.That(
            nested.Cleanup.Value.Reason,
            Is.EqualTo(AttackSequenceTerminationReason.AttemptRejected));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.DiscardPile));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(3));
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void TryBeginNextAttempt_ReentrantStart_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        AttackChainBeginAttemptResult nested = default;

        attacker.ResourceResolver.OnResourceTransactionCommitted += _ =>
        {
            nested = chainResolver.TryBeginNextAttempt(session);
        };

        Assert.That(
            chainResolver.TryBeginNextAttempt(session).Success,
            Is.True);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(AttackChainBeginOutcome.InvalidState));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [TestCase("TryCreateSession")]
    [TestCase("TryBeginNextAttempt")]
    public void ChainResolver_MutationMethod_IsNotPublic(
        string methodName)
    {
        Assert.That(
            typeof(AttackChainResolver).GetMethod(methodName),
            Is.Null);
    }
}
