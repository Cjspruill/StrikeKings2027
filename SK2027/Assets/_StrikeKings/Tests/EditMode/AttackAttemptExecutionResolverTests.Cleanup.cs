using System;
using NUnit.Framework;
using StrikeKings.Core;

public partial class AttackAttemptExecutionResolverTests
{
    private AttackSequenceCleanupResolver CreateCleanupResolver()
    {
        return new AttackSequenceCleanupResolver(match);
    }

    private AttackChain CommitUnresolvedCards(int count = 2)
    {
        var selections = new AttackSelection[count];

        for (int i = 0; i < count; i++)
        {
            selections[i] = Register(i + 1);
        }

        var committed = commitment.TryCommit(
            4,
            9,
            new AttackSequenceSelection(selections));

        Assert.That(committed.Success, Is.True);

        chain = committed.Chain;

        return chain;
    }

    [Test]
    public void TryCleanup_CompletedSequence_ReleasesResolutionLock()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        Assert.That(
            CreateFinalizer().TryFinalize(chain, attack).Success,
            Is.True);

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.Completed);

        Assert.That(result.Success, Is.True);
        Assert.That(result.ResolutionReleased, Is.True);
        Assert.That(result.DiscardedCardCount, Is.Zero);
        Assert.That(result.WasInterrupted, Is.False);

        Assert.That(chain.IsCompleted, Is.True);
        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.HasCommittedAttackThisTurn, Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TryCleanup_Defeat_DiscardsUnresolvedCardsBeforeVictory(
        bool hasRemainingAttack)
    {
        Initialize();

        var prepared = hasRemainingAttack
            ? PrepareFirstOfTwo(damage: 1000)
            : PrepareSingle(Register(1, damage: 1000));

        var attack = ResolveForFinalization(prepared);

        Assert.That(attack.DefenderDefeated, Is.True);

        Assert.That(
            CreateFinalizer().TryFinalize(chain, attack).Success,
            Is.True);

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.Defeat);

        Assert.That(result.Success, Is.True);

        Assert.That(
            result.DiscardedCardCount,
            Is.EqualTo(hasRemainingAttack ? 1 : 0));

        Assert.That(
            result.WasInterrupted,
            Is.EqualTo(hasRemainingAttack));

        Assert.That(
            attacker.GetZoneCount(CardZone.CommittedAttack),
            Is.Zero);

        Assert.That(
            attacker.GetZoneCount(CardZone.Resolving),
            Is.Zero);

        Assert.That(match.IsResolving, Is.False);
        Assert.That(match.IsActive, Is.True);

        var victory = new VictoryResolver(match)
            .ResolveResourceVictory(
                defender,
                attack.Damage.Transaction.Value);

        Assert.That(victory.Success, Is.True);
        Assert.That(match.Status, Is.EqualTo(MatchStatus.Completed));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void TryCleanup_InterruptedSequence_DiscardsEveryUnattemptedCard(
        int cardCount)
    {
        Initialize();

        CommitUnresolvedCards(cardCount);

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.ExplicitInterruption);

        Assert.That(result.Success, Is.True);
        Assert.That(result.WasInterrupted, Is.True);
        Assert.That(result.DiscardedCardCount, Is.EqualTo(cardCount));
        Assert.That(result.ResolvedAttemptCount, Is.Zero);
        Assert.That(result.ClosedChainId, Is.EqualTo(1));

        for (int i = 1; i <= cardCount; i++)
        {
            Assert.That(
                zones.GetZone(i),
                Is.EqualTo(CardZone.DiscardPile));
        }

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(3));
        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void TryCleanup_ResolvingAttack_DiscardsCurrentAndRemainingCards()
    {
        Initialize();

        var prepared = PrepareFirstOfTwo();

        var execution = BeginSuccessfully(prepared);

        Assert.That(execution.IsPaymentFinalized, Is.True);

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.AttemptRejected);

        Assert.That(result.Success, Is.True);
        Assert.That(result.DiscardedCardCount, Is.EqualTo(2));

        CollectionAssert.AreEqual(
            new[] { 1, 2 },
            result.DiscardedCardInstanceIds);

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.DiscardPile));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.DiscardPile));

        Assert.That(attacker.Energy.AvailableEnergy, Is.EqualTo(2));
    }

    [Test]
    public void TryCleanup_InsufficientEnergy_DiscardsOnlyRemainingAttacks()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareFirstOfTwo());

        Assert.That(
            CreateFinalizer().TryFinalize(chain, attack).Success,
            Is.True);

        Assert.That(
            attacker.ResourceResolver.TrySpendEnergy(2).Success,
            Is.True);

        var prepared = preparationResolver.TryPrepare(chain);

        Assert.That(
            prepared.Validation.Outcome,
            Is.EqualTo(
                AttackValidationOutcome.InsufficientAttemptEnergy));

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.InsufficientEnergy);

        Assert.That(result.Success, Is.True);
        Assert.That(result.DiscardedCardCount, Is.EqualTo(1));
        Assert.That(result.DiscardedCardInstanceIds[0], Is.EqualTo(2));
        Assert.That(result.ResolvedAttemptCount, Is.EqualTo(1));

        Assert.That(attacker.Energy.AvailableEnergy, Is.Zero);
    }

    [Test]
    public void TryCleanup_PreviouslyBrokenChain_DoesNotCloseChainAgain()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareFirstOfTwo(),
            rollModifier: -6);

        Assert.That(
            CreateFinalizer().TryFinalize(chain, attack).Success,
            Is.True);

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.ExplicitInterruption);

        Assert.That(result.Success, Is.True);
        Assert.That(result.WasInterrupted, Is.True);
        Assert.That(result.ClosedChainId, Is.Null);
        Assert.That(chain.HasBrokenChain, Is.True);
    }

    [TestCase(AttackSequenceTerminationReason.None)]
    [TestCase((AttackSequenceTerminationReason)99)]
    public void TryCleanup_InvalidTerminationReason_IsRejected(
        AttackSequenceTerminationReason reason)
    {
        Initialize();

        CommitUnresolvedCards();

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            reason);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackSequenceCleanupOutcome.InvalidTerminationReason));

        Assert.That(match.IsResolving, Is.True);
        Assert.That(chain.IsActive, Is.True);
    }

    [Test]
    public void TryCleanup_ActiveSequenceCannotCompleteNaturally()
    {
        Initialize();

        CommitUnresolvedCards();

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.Completed);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackSequenceCleanupOutcome.InvalidTerminationReason));
    }

    [Test]
    public void TryCleanup_DefeatWithoutDefeatedParticipant_IsRejected()
    {
        Initialize();

        CommitUnresolvedCards();

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.Defeat);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackSequenceCleanupOutcome.InvalidTerminationReason));
    }

    [Test]
    public void TryCleanup_NullSequence_IsRejected()
    {
        Initialize();

        CommitUnresolvedCards();

        var result = CreateCleanupResolver().TryCleanup(
            null,
            AttackSequenceTerminationReason.ExplicitInterruption);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackSequenceCleanupOutcome.StaleSequence));
    }

    [Test]
    public void TryCleanup_WrongSequenceIdentity_IsRejected()
    {
        Initialize();

        CommitUnresolvedCards();

        var unrelated = new AttackChain(
            2,
            2,
            4,
            9,
            1,
            1,
            chain.Sequence);

        var result = CreateCleanupResolver().TryCleanup(
            unrelated,
            AttackSequenceTerminationReason.ExplicitInterruption);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackSequenceCleanupOutcome.StaleSequence));
    }

    [Test]
    public void TryCleanup_WithoutResolutionLock_IsRejected()
    {
        Initialize();

        CommitUnresolvedCards();

        Assert.That(match.TryEndResolution(), Is.True);

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.ExplicitInterruption);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackSequenceCleanupOutcome.InvalidMatchContext));
    }

    [Test]
    public void TryCleanup_InvalidPendingCard_DoesNotMoveOtherCards()
    {
        Initialize();

        CommitUnresolvedCards();

        Assert.That(
            zones.TryTransferCard(
                2,
                CardZone.CommittedAttack,
                CardZone.Hand),
            Is.True);

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.ExplicitInterruption);

        Assert.That(
            result.Outcome,
            Is.EqualTo(AttackSequenceCleanupOutcome.InvalidUnresolvedCard));

        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.CommittedAttack));
        Assert.That(zones.GetZone(2), Is.EqualTo(CardZone.Hand));
        Assert.That(chain.IsActive, Is.True);
        Assert.That(match.IsResolving, Is.True);
    }

    [TestCase(4)]
    [TestCase(9)]
    public void TryCleanup_UnrelatedResolvingCard_IsRejected(
        int ownerId)
    {
        Initialize();

        CommitUnresolvedCards();

        zones.RegisterCard(
            new CardInstance(999, ownerId, energyDefinition),
            CardZone.Resolving);

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.ExplicitInterruption);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackSequenceCleanupOutcome.UnexpectedUnresolvedCards));

        Assert.That(zones.GetZone(999), Is.EqualTo(CardZone.Resolving));
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.CommittedAttack));
    }

    [Test]
    public void TryCleanup_CompletedSequenceWithUnrelatedCommittedCard_Fails()
    {
        Initialize();

        var attack = ResolveForFinalization(
            PrepareSingle(Register(1)));

        Assert.That(
            CreateFinalizer().TryFinalize(chain, attack).Success,
            Is.True);

        Register(2);

        zones.TryTransferCard(
            2,
            CardZone.Hand,
            CardZone.CommittedAttack);

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.Completed);

        Assert.That(
            result.Outcome,
            Is.EqualTo(
                AttackSequenceCleanupOutcome.UnexpectedUnresolvedCards));

        Assert.That(match.IsResolving, Is.True);
    }

    [Test]
    public void TryCleanup_RejectedTransfer_PreservesChainAndResolutionLock()
    {
        Initialize();

        CommitUnresolvedCards();

        var cleanup = CreateCleanupResolver();

        AttackSequenceCleanupResult nested = default;

        zones.OnTransactionCommitted += _ =>
        {
            nested = cleanup.TryCleanup(
                chain,
                AttackSequenceTerminationReason.ExplicitInterruption);
        };

        zones.RegisterCard(
            new CardInstance(999, 4, energyDefinition),
            CardZone.Hand);

        Assert.That(
            nested.Outcome,
            Is.EqualTo(AttackSequenceCleanupOutcome.TransferRejected));

        Assert.That(chain.IsActive, Is.True);
        Assert.That(match.IsResolving, Is.True);
        Assert.That(zones.GetZone(1), Is.EqualTo(CardZone.CommittedAttack));
    }

    [Test]
    public void TryCleanup_Notification_ObservesInterruptedSequence()
    {
        Initialize();

        CommitUnresolvedCards();

        bool observedInterruption = false;
        bool observedResolutionLock = false;
        int observedCommittedCount = -1;

        zones.OnTransactionCommitted += _ =>
        {
            observedInterruption = chain.IsInterrupted;
            observedResolutionLock = match.IsResolving;

            observedCommittedCount =
                attacker.GetZoneCount(CardZone.CommittedAttack);
        };

        var result = CreateCleanupResolver().TryCleanup(
            chain,
            AttackSequenceTerminationReason.ExplicitInterruption);

        Assert.That(result.Success, Is.True);
        Assert.That(observedInterruption, Is.True);
        Assert.That(observedResolutionLock, Is.True);
        Assert.That(observedCommittedCount, Is.Zero);

        Assert.That(match.IsResolving, Is.False);
    }

    [Test]
    public void TryCleanup_RepeatedCleanup_IsRejected()
    {
        Initialize();

        CommitUnresolvedCards();

        var cleanup = CreateCleanupResolver();

        Assert.That(
            cleanup.TryCleanup(
                chain,
                AttackSequenceTerminationReason.ExplicitInterruption)
                .Success,
            Is.True);

        var duplicate = cleanup.TryCleanup(
            chain,
            AttackSequenceTerminationReason.ExplicitInterruption);

        Assert.That(
            duplicate.Outcome,
            Is.EqualTo(AttackSequenceCleanupOutcome.InvalidMatchContext));

        Assert.That(duplicate.DiscardedCardCount, Is.Zero);
    }

    [Test]
    public void CleanupConstructor_NullMatch_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AttackSequenceCleanupResolver(null));
    }

    [Test]
    public void TryCleanup_IsNotPublic()
    {
        Assert.That(
            typeof(AttackSequenceCleanupResolver)
                .GetMethod("TryCleanup"),
            Is.Null);
    }
}