using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private AttackResult ResolveForFinalization(
        AttackChainResolver chainResolver,
        AttackChainResolutionSession session,
        int effectRollModifier = 0,
        AttackDefenseReaction reaction = AttackDefenseReaction.None,
        bool authorizedBiteDown = false)
    {
        var begun = chainResolver.TryBeginNextAttempt(
            session,
            effectRollModifier: effectRollModifier);

        Assert.That(begun.Success, Is.True);

        var contact = chainResolver.TryResolveContact(
            session,
            defenseReaction: reaction,
            authorizedBiteDown: authorizedBiteDown);

        Assert.That(contact.Success, Is.True);
        Assert.That(contact.Attack, Is.Not.Null);

        return contact.Attack;
    }

    private void MoveFinalizationTestCard(
        int instanceId,
        CardZone source,
        CardZone destination)
    {
        Assert.That(
            zones.TryTransferCards(
                new[]
                {
                    new CardTransferRequest(
                        instanceId,
                        source,
                        destination)
                },
                null),
            Is.True);
    }

    [Test]
    public void FinalizeCurrentAttempt_SingleAttack_CompletesSequence()
    {
        Initialize();

        var chainResolver = CreateChainResolver();
        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0));

        var attack = ResolveForFinalization(
            chainResolver,
            session);

        var phase = match.CurrentPhase;

        var result = chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceCompleted, Is.True);
        Assert.That(result.SequenceEnded, Is.True);
        Assert.That(result.CanContinue, Is.False);

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Completed));

        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(session.FinalizedAttacks[0], Is.SameAs(attack));

        Assert.That(result.Cleanup.HasValue, Is.True);
        Assert.That(result.Cleanup.Value.ResolutionReleased, Is.True);
        Assert.That(match.IsResolving, Is.False);

        Assert.That(
            match.CurrentPhase,
            Is.EqualTo(phase));
    }

    [Test]
    public void FinalizeCurrentAttempt_ThreeAttacks_RecordsOrderedHistory()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0, assignedTier: AttackTier.Tier1),
            Register(2, accuracy: 0, assignedTier: AttackTier.Tier2),
            Register(3, accuracy: 0, assignedTier: AttackTier.Tier3));

        var first = ResolveForFinalization(chainResolver, session);

        var firstFinalization =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(firstFinalization.CanContinue, Is.True);
        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(match.IsResolving, Is.True);

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Ready));

        Assert.That(session.CurrentPreparation, Is.Null);
        Assert.That(session.CurrentExecution, Is.Null);
        Assert.That(session.CurrentResolution, Is.Null);
        Assert.That(session.CurrentAttackResult, Is.Null);

        var second = ResolveForFinalization(chainResolver, session);

        Assert.That(second.IsLinked, Is.True);

        var secondFinalization =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(secondFinalization.CanContinue, Is.True);
        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(2));

        var third = ResolveForFinalization(chainResolver, session);

        Assert.That(third.IsLinked, Is.True);

        var thirdFinalization =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(thirdFinalization.SequenceCompleted, Is.True);
        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(3));

        Assert.That(session.FinalizedAttacks[0], Is.SameAs(first));
        Assert.That(session.FinalizedAttacks[1], Is.SameAs(second));
        Assert.That(session.FinalizedAttacks[2], Is.SameAs(third));

        Assert.That(match.IsResolving, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FinalizeCurrentAttempt_Miss_AllowsIndependentContinuation(
        bool forcedMiss)
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(
                1,
                accuracy: forcedMiss ? 0 : 3,
                assignedTier: AttackTier.Tier1),
            Register(
                2,
                accuracy: 0,
                assignedTier: AttackTier.Tier2));

        var first = ResolveForFinalization(
            chainResolver,
            session,
            effectRollModifier: forcedMiss ? 0 : -100,
            reaction: forcedMiss
                ? AttackDefenseReaction.Evade
                : AttackDefenseReaction.None);

        Assert.That(
            first.ContactType,
            Is.EqualTo(
                forcedMiss
                    ? AttackContactType.ForcedMiss
                    : AttackContactType.Miss));

        var finalized =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(finalized.CanContinue, Is.True);
        Assert.That(session.Chain.HasBrokenChain, Is.True);

        var second = ResolveForFinalization(
            chainResolver,
            session);

        Assert.That(second.IsLinked, Is.False);

        var completed =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(completed.SequenceCompleted, Is.True);
        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(2));
    }

    [Test]
    public void FinalizeCurrentAttempt_BlockedAttack_PreservesChain()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(
                1,
                accuracy: 0,
                damage: 1,
                assignedTier: AttackTier.Tier1),
            Register(
                2,
                accuracy: 0,
                assignedTier: AttackTier.Tier2));

        var first = ResolveForFinalization(
            chainResolver,
            session,
            reaction: AttackDefenseReaction.Block);

        Assert.That(first.IsBlocked, Is.True);
        Assert.That(first.IsContact, Is.True);
        Assert.That(first.DurabilityLost, Is.Zero);

        var finalized =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(finalized.CanContinue, Is.True);
        Assert.That(session.Chain.HasActiveChain, Is.True);

        var second = ResolveForFinalization(chainResolver, session);

        Assert.That(second.IsLinked, Is.True);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session)
                .SequenceCompleted,
            Is.True);
    }

    [Test]
    public void FinalizeCurrentAttempt_Defeat_DiscardsRemainingAttacks()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0, damage: 10000),
            Register(2, accuracy: 0, assignedTier: AttackTier.Tier2));

        var attack = ResolveForFinalization(chainResolver, session);

        Assert.That(attack.DefenderDefeated, Is.True);

        var result =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(result.SequenceInterrupted, Is.True);

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Interrupted));

        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(session.FinalizedAttacks[0], Is.SameAs(attack));

        Assert.That(result.Cleanup.HasValue, Is.True);

        Assert.That(
            result.Cleanup.Value.Reason,
            Is.EqualTo(AttackSequenceTerminationReason.Defeat));

        Assert.That(
            result.Cleanup.Value.DiscardedCardCount,
            Is.EqualTo(1));

        Assert.That(
            result.Cleanup.Value.DiscardedCardInstanceIds[0],
            Is.EqualTo(2));

        Assert.That(
            attacker.GetZoneCount(CardZone.CommittedAttack),
            Is.Zero);

        Assert.That(
            attacker.GetZoneCount(CardZone.Resolving),
            Is.Zero);

        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.IsTerminal, Is.False);
    }

    [Test]
    public void FinalizeCurrentAttempt_DefeatOnLastAttack_CompletesSequence()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0, damage: 10000));

        ResolveForFinalization(chainResolver, session);

        var result =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(result.SequenceCompleted, Is.True);
        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));

        Assert.That(
            result.Cleanup.Value.Reason,
            Is.EqualTo(AttackSequenceTerminationReason.Defeat));

        Assert.That(result.Cleanup.Value.DiscardedCardCount, Is.Zero);
        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.IsTerminal, Is.False);
    }

    [Test]
    public void FinalizeCurrentAttempt_DefeatPrevented_ContinuesSequence()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0, damage: 10000),
            Register(2, accuracy: 0, assignedTier: AttackTier.Tier2));

        var attack = ResolveForFinalization(
            chainResolver,
            session,
            authorizedBiteDown: true);

        Assert.That(attack.DefeatPrevented, Is.True);
        Assert.That(attack.DefenderDefeated, Is.False);
        Assert.That(attack.Damage.DurabilityAfter, Is.EqualTo(5));

        var result =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(result.CanContinue, Is.True);
        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void FinalizeCurrentAttempt_NullSession_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var result =
            chainResolver.TryFinalizeCurrentAttempt(null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.InvalidSession));

        Assert.That(result.Success, Is.False);
    }

    [Test]
    public void FinalizeCurrentAttempt_ForeignSession_IsRejected()
    {
        Initialize();

        var originalResolver = CreateChainResolver();
        var foreignResolver = CreateChainResolver();

        var session = CreateSession(
            originalResolver,
            Register(1, accuracy: 0));

        ResolveForFinalization(originalResolver, session);

        var result =
            foreignResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.InvalidSession));

        Assert.That(
            session.State,
            Is.EqualTo(
                AttackChainResolutionState.AwaitingFinalization));

        Assert.That(session.FinalizedAttacks.Count, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FinalizeCurrentAttempt_BeforeContact_IsRejected(
        bool beginAttack)
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0));

        if (beginAttack)
        {
            Assert.That(
                chainResolver.TryBeginNextAttempt(session).Success,
                Is.True);
        }

        var expectedState = session.State;

        var result =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.InvalidState));

        Assert.That(session.State, Is.EqualTo(expectedState));
        Assert.That(session.FinalizedAttacks.Count, Is.Zero);
    }

    [Test]
    public void FinalizeCurrentAttempt_CompletedSequence_PreventsDuplicate()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0));

        ResolveForFinalization(chainResolver, session);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session).Success,
            Is.True);

        var duplicate =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.InvalidState));

        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(session.Chain.ResolvedAttemptCount, Is.EqualTo(1));
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void FinalizeCurrentAttempt_ReadyForNextAttack_PreventsDuplicate()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0),
            Register(2, accuracy: 0, assignedTier: AttackTier.Tier2));

        ResolveForFinalization(chainResolver, session);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session).CanContinue,
            Is.True);

        var duplicate =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.InvalidState));

        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(session.Chain.ResolvedAttemptCount, Is.EqualTo(1));
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void FinalizeCurrentAttempt_OtherResolutionPending_AllowsRetry()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        Register(99);

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0));

        var attack = ResolveForFinalization(chainResolver, session);

        MoveFinalizationTestCard(
            99,
            CardZone.Hand,
            CardZone.Resolving);

        var rejected =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(
            rejected.Outcome,
            Is.EqualTo(
                AttackChainFinalizationOutcome.FinalizationPending));

        Assert.That(
            session.State,
            Is.EqualTo(
                AttackChainResolutionState.AwaitingFinalization));

        Assert.That(session.FinalizedAttacks.Count, Is.Zero);
        Assert.That(session.CurrentAttackResult, Is.SameAs(attack));
        Assert.That(match.IsResolving, Is.True);

        MoveFinalizationTestCard(
            99,
            CardZone.Resolving,
            CardZone.Hand);

        var retried =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(retried.SequenceCompleted, Is.True);
        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(session.FinalizedAttacks[0], Is.SameAs(attack));
    }

    [Test]
    public void FinalizeCurrentAttempt_StaleCard_FailsWithoutReplay()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0));

        var attack = ResolveForFinalization(chainResolver, session);

        MoveFinalizationTestCard(
            1,
            CardZone.Resolving,
            CardZone.Hand);

        var result =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackChainFinalizationOutcome.FinalizationFailed));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Failed));

        Assert.That(session.FinalizedAttacks.Count, Is.Zero);
        Assert.That(session.CurrentAttackResult, Is.SameAs(attack));
        Assert.That(match.IsResolving, Is.True);

        Assert.That(
            chainResolver.TryBeginNextAttempt(session).Success,
            Is.False);
    }

    [Test]
    public void FinalizeCurrentAttempt_CleanupFailure_PreservesHistory()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        Register(99);

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0));

        var attack = ResolveForFinalization(chainResolver, session);

        MoveFinalizationTestCard(
            99,
            CardZone.Hand,
            CardZone.CommittedAttack);

        var result =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainFinalizationOutcome.CleanupFailed));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Failed));

        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(session.FinalizedAttacks[0], Is.SameAs(attack));

        Assert.That(session.LastCleanup.HasValue, Is.True);
        Assert.That(session.LastCleanup.Value.Success, Is.False);

        Assert.That(match.IsResolving, Is.True);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session).Success,
            Is.False);

        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
    }

    [Test]
    public void FinalizedAttacks_CollectionIsReadOnly()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0));

        ResolveForFinalization(chainResolver, session);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session).Success,
            Is.True);

        var collection =
            (IList<AttackResult>)session.FinalizedAttacks;

        Assert.That(collection.IsReadOnly, Is.True);

        Assert.Throws<NotSupportedException>(
            () => collection.Clear());

        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
    }
}