using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    [Test]
    public void InterruptSequence_BeforeFirstAttempt_DiscardsAllCards()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1),
            Register(2),
            Register(3));

        int energyBefore = attacker.ResourceResolver.AvailableEnergy;

        var result = chainResolver.TryInterruptSequence(session);

        Assert.That(result.Success, Is.True);

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Interrupted));

        Assert.That(result.Cleanup.Value.DiscardedCardCount, Is.EqualTo(3));
        Assert.That(session.FinalizedAttacks.Count, Is.Zero);

        Assert.That(
            attacker.GetZoneCount(CardZone.CommittedAttack),
            Is.Zero);

        Assert.That(
            attacker.GetZoneCount(CardZone.Resolving),
            Is.Zero);

        Assert.That(
            attacker.ResourceResolver.AvailableEnergy,
            Is.EqualTo(energyBefore));

        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.HasCommittedAttackThisTurn, Is.True);

        Assert.That(
            result.SequenceResult,
            Is.SameAs(session.SequenceResult));
    }

    [Test]
    public void InterruptSequence_BetweenAttempts_PreservesResolvedAttack()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0),
            Register(2, accuracy: 0, assignedTier: AttackTier.Tier2),
            Register(3, accuracy: 0, assignedTier: AttackTier.Tier3));

        var first = ResolveForFinalization(
            chainResolver,
            session);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session).CanContinue,
            Is.True);

        var result = chainResolver.TryInterruptSequence(session);

        Assert.That(result.Success, Is.True);

        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(session.FinalizedAttacks[0], Is.SameAs(first));

        var summary = result.SequenceResult;

        Assert.That(summary.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(summary.UnresolvedDiscardCount, Is.EqualTo(2));

        Assert.That(
            summary.DiscardedUnresolvedCardInstanceIds,
            Is.EqualTo(new[] { 2, 3 }));

        Assert.That(
            summary.FinalizedEnergySpent,
            Is.EqualTo(first.EnergySpent));

        Assert.That(
            summary.FinalizedDurabilityLost,
            Is.EqualTo(first.DurabilityLost));

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void InterruptSequence_NullSession_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var result = chainResolver.TryInterruptSequence(null);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainInterruptionOutcome.InvalidSession));

        Assert.That(result.Success, Is.False);
    }

    [Test]
    public void InterruptSequence_ForeignSession_IsRejected()
    {
        Initialize();

        var originalResolver = CreateChainResolver();
        var foreignResolver = CreateChainResolver();

        var session = CreateSession(
            originalResolver,
            Register(1));

        var result = foreignResolver.TryInterruptSequence(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainInterruptionOutcome.InvalidSession));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Ready));

        Assert.That(match.IsResolving, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void InterruptSequence_UnfinishedAttempt_IsRejected(
        bool resolveContact)
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0));

        Assert.That(
            chainResolver.TryBeginNextAttempt(session).Success,
            Is.True);

        if (resolveContact)
        {
            Assert.That(
                chainResolver.TryResolveContact(session).Success,
                Is.True);
        }

        var originalState = session.State;

        var result = chainResolver.TryInterruptSequence(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainInterruptionOutcome.InvalidState));

        Assert.That(session.State, Is.EqualTo(originalState));
        Assert.That(session.SequenceResult, Is.Null);
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void InterruptSequence_CompletedSequence_IsRejected()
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

        var originalSummary = session.SequenceResult;

        var result = chainResolver.TryInterruptSequence(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainInterruptionOutcome.InvalidState));

        Assert.That(session.SequenceResult, Is.SameAs(originalSummary));
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void InterruptSequence_DuplicateInterruption_IsRejected()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        var first = chainResolver.TryInterruptSequence(session);
        var duplicate = chainResolver.TryInterruptSequence(session);

        Assert.That(first.Success, Is.True);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(AttackChainInterruptionOutcome.InvalidState));

        Assert.That(
            session.SequenceResult,
            Is.SameAs(first.SequenceResult));

        Assert.That(
            session.SequenceResult.UnresolvedDiscardCount,
            Is.EqualTo(1));

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void InterruptSequence_CleanupRejected_FailsSafely()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        Register(99);

        var session = CreateSession(
            chainResolver,
            Register(1));

        MoveFinalizationTestCard(
            99,
            CardZone.Hand,
            CardZone.CommittedAttack);

        var result = chainResolver.TryInterruptSequence(session);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackChainInterruptionOutcome.CleanupFailed));

        Assert.That(
            session.State,
            Is.EqualTo(AttackChainResolutionState.Failed));

        Assert.That(session.SequenceResult, Is.Null);
        Assert.That(match.IsResolving, Is.True);

        Assert.That(
            chainResolver.TryInterruptSequence(session).Success,
            Is.False);
    }

    [Test]
    public void SequenceResult_CompletedAttack_RecordsContextAndStatistics()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0, damage: 4));

        var attack = ResolveForFinalization(chainResolver, session);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session).Success,
            Is.True);

        var summary = session.SequenceResult;

        Assert.That(summary, Is.Not.Null);
        Assert.That(summary.IsCompleted, Is.True);
        Assert.That(summary.IsInterrupted, Is.False);
        Assert.That(summary.EndedByDefeat, Is.False);

        Assert.That(
            summary.TerminationReason,
            Is.EqualTo(AttackSequenceTerminationReason.Completed));

        Assert.That(summary.SequenceId, Is.EqualTo(session.Chain.SequenceId));
        Assert.That(summary.AttackerId, Is.EqualTo(session.Chain.AttackerId));
        Assert.That(summary.DefenderId, Is.EqualTo(session.Chain.DefenderId));
        Assert.That(summary.TurnNumber, Is.EqualTo(session.Chain.TurnNumber));
        Assert.That(summary.RoundNumber, Is.EqualTo(session.Chain.RoundNumber));

        Assert.That(summary.Sequence, Is.SameAs(session.Chain.Sequence));

        Assert.That(summary.CommittedAttackCount, Is.EqualTo(1));
        Assert.That(summary.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(summary.UnresolvedDiscardCount, Is.Zero);

        Assert.That(summary.ContactCount, Is.EqualTo(1));
        Assert.That(summary.MissCount, Is.Zero);
        Assert.That(summary.BlockedCount, Is.Zero);
        Assert.That(summary.QualifiedFinisherCount, Is.Zero);

        Assert.That(
            summary.FinalizedEnergySpent,
            Is.EqualTo(attack.EnergySpent));

        Assert.That(
            summary.FinalizedDurabilityLost,
            Is.EqualTo(attack.DurabilityLost));

        Assert.That(summary.LastFinalizedAttack, Is.SameAs(attack));
    }

    [Test]
    public void SequenceResult_MixedContacts_AggregatesStatistics()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(
                1,
                accuracy: 3,
                assignedTier: AttackTier.Tier1),
            Register(
                2,
                accuracy: 0,
                damage: 1,
                assignedTier: AttackTier.Tier2),
            Register(
                3,
                accuracy: 0,
                damage: 4,
                assignedTier: AttackTier.Tier3));

        var first = ResolveForFinalization(
            chainResolver,
            session,
            effectRollModifier: -100);

        chainResolver.TryFinalizeCurrentAttempt(session);

        var second = ResolveForFinalization(
            chainResolver,
            session,
            reaction: AttackDefenseReaction.Block);

        chainResolver.TryFinalizeCurrentAttempt(session);

        var third = ResolveForFinalization(
            chainResolver,
            session);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session).Success,
            Is.True);

        var summary = session.SequenceResult;

        Assert.That(summary.FinalizedAttackCount, Is.EqualTo(3));
        Assert.That(summary.ContactCount, Is.EqualTo(2));
        Assert.That(summary.MissCount, Is.EqualTo(1));
        Assert.That(summary.BlockedCount, Is.EqualTo(1));

        Assert.That(
            summary.FinalizedEnergySpent,
            Is.EqualTo(
                (long)first.EnergySpent +
                second.EnergySpent +
                third.EnergySpent));

        Assert.That(
            summary.FinalizedDurabilityLost,
            Is.EqualTo(
                (long)first.DurabilityLost +
                second.DurabilityLost +
                third.DurabilityLost));

        Assert.That(summary.LastFinalizedAttack, Is.SameAs(third));
    }

    [Test]
    public void SequenceResult_DefeatWithRemainingAttacks_IsInterrupted()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0, damage: 10000),
            Register(2, accuracy: 0));

        var attack = ResolveForFinalization(chainResolver, session);

        chainResolver.TryFinalizeCurrentAttempt(session);

        var summary = session.SequenceResult;

        Assert.That(summary.IsInterrupted, Is.True);
        Assert.That(summary.EndedByDefeat, Is.True);
        Assert.That(summary.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(summary.UnresolvedDiscardCount, Is.EqualTo(1));

        Assert.That(
            summary.LastFinalizedAttack,
            Is.SameAs(attack));

        Assert.That(
            summary.LastFinalizedAttack.DefenderDefeated,
            Is.True);

        Assert.That(match.IsTerminal, Is.False);
    }

    [Test]
    public void SequenceResult_DefeatOnFinalAttack_IsCompleted()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0, damage: 10000));

        ResolveForFinalization(chainResolver, session);

        chainResolver.TryFinalizeCurrentAttempt(session);

        var summary = session.SequenceResult;

        Assert.That(summary.IsCompleted, Is.True);
        Assert.That(summary.EndedByDefeat, Is.True);
        Assert.That(summary.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(summary.UnresolvedDiscardCount, Is.Zero);
    }

    [Test]
    public void SequenceResult_InsufficientEnergy_RecordsInterruption()
    {
        Initialize(availableEnergy: 2);

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, cost: 1, accuracy: 0),
            Register(2, cost: 1, accuracy: 0));

        // Simulate energy becoming unavailable after a valid commitment.
        Assert.That(attacker.ResourceResolver.TrySpendEnergy(1).Success, Is.True);

        ResolveForFinalization(chainResolver, session);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session).CanContinue,
            Is.True);

        var next = chainResolver.TryBeginNextAttempt(session);

        Assert.That(next.Success, Is.False);
        Assert.That(session.SequenceResult, Is.Not.Null);

        var summary = session.SequenceResult;

        Assert.That(summary.IsInterrupted, Is.True);

        Assert.That(
            summary.TerminationReason,
            Is.EqualTo(
                AttackSequenceTerminationReason.InsufficientEnergy));

        Assert.That(summary.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(summary.UnresolvedDiscardCount, Is.EqualTo(1));
        Assert.That(summary.FinalizedEnergySpent, Is.EqualTo(1));

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void SequenceResult_CollectionsAreReadOnly()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0),
            Register(2, accuracy: 0));

        ResolveForFinalization(chainResolver, session);

        chainResolver.TryFinalizeCurrentAttempt(session);
        chainResolver.TryInterruptSequence(session);

        var summary = session.SequenceResult;

        var attacks =
            (IList<AttackResult>)summary.FinalizedAttacks;

        var discarded =
            (IList<int>)summary.DiscardedUnresolvedCardInstanceIds;

        Assert.That(attacks.IsReadOnly, Is.True);
        Assert.That(discarded.IsReadOnly, Is.True);

        Assert.Throws<NotSupportedException>(() => attacks.Clear());
        Assert.Throws<NotSupportedException>(() => discarded.Clear());

        Assert.That(summary.FinalizedAttackCount, Is.EqualTo(1));
        Assert.That(summary.UnresolvedDiscardCount, Is.EqualTo(1));
    }

    [Test]
    public void SequenceResult_FailedCleanup_DoesNotProduceTerminalSummary()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        Register(99);

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0));

        ResolveForFinalization(chainResolver, session);

        MoveFinalizationTestCard(
            99,
            CardZone.Hand,
            CardZone.CommittedAttack);

        var result =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(result.Success, Is.False);
        Assert.That(session.SequenceResult, Is.Null);
        Assert.That(session.FinalizedAttacks.Count, Is.EqualTo(1));
        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void InterruptSequence_ExistingDefeat_TakesPriority()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1));

        var damage =
            defender.ResourceResolver.TryApplyDamage(10000);

        Assert.That(damage.Success, Is.True);
        Assert.That(defender.IsDefeated, Is.True);

        var result = chainResolver.TryInterruptSequence(session);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.SequenceResult.TerminationReason,
            Is.EqualTo(AttackSequenceTerminationReason.Defeat));

        Assert.That(result.SequenceResult.EndedByDefeat, Is.True);
        Assert.That(result.SequenceResult.FinalizedAttackCount, Is.Zero);
        Assert.That(result.SequenceResult.LastFinalizedAttack, Is.Null);

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void SequenceResult_PendingFinalization_RemainsUnavailable()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        Register(99);

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0));

        ResolveForFinalization(chainResolver, session);

        MoveFinalizationTestCard(
            99,
            CardZone.Hand,
            CardZone.Resolving);

        var pending =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(
            pending.Outcome,
            Is.EqualTo(
                AttackChainFinalizationOutcome.FinalizationPending));

        Assert.That(session.SequenceResult, Is.Null);

        MoveFinalizationTestCard(
            99,
            CardZone.Resolving,
            CardZone.Hand);

        var finalized =
            chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(finalized.Success, Is.True);
        Assert.That(session.SequenceResult, Is.Not.Null);
        Assert.That(session.SequenceResult.FinalizedAttackCount, Is.EqualTo(1));
    }

    [Test]
    public void InterruptSequence_BrokenChain_CleansRemainingAttacks()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 3),
            Register(2, accuracy: 0));

        ResolveForFinalization(
            chainResolver,
            session,
            effectRollModifier: -100);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session).CanContinue,
            Is.True);

        Assert.That(session.Chain.HasBrokenChain, Is.True);

        var result = chainResolver.TryInterruptSequence(session);

        Assert.That(result.Success, Is.True);
        Assert.That(result.SequenceResult.MissCount, Is.EqualTo(1));
        Assert.That(result.SequenceResult.ContactCount, Is.Zero);
        Assert.That(result.SequenceResult.UnresolvedDiscardCount, Is.EqualTo(1));
    }

    [Test]
    public void SequenceResult_ActiveSequence_RemainsUnavailable()
    {
        Initialize();

        var chainResolver = CreateChainResolver();

        var session = CreateSession(
            chainResolver,
            Register(1, accuracy: 0),
            Register(2, accuracy: 0));

        Assert.That(session.SequenceResult, Is.Null);

        ResolveForFinalization(chainResolver, session);

        Assert.That(session.SequenceResult, Is.Null);

        Assert.That(
            chainResolver.TryFinalizeCurrentAttempt(session).CanContinue,
            Is.True);

        Assert.That(session.SequenceResult, Is.Null);
        Assert.That(match.IsResolving, Is.True);

        ResolveForFinalization(chainResolver, session);

        chainResolver.TryFinalizeCurrentAttempt(session);

        Assert.That(session.SequenceResult, Is.Not.Null);
        Assert.That(session.SequenceResult.FinalizedAttackCount, Is.EqualTo(2));
        Assert.That(match.IsResolving, Is.False);
    }
}
