using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class AttackChainTests
{
    private AttackChain CreateChain(
        int count = 3,
        int sequenceId = 1,
        int chainId = 2,
        int attackerId = 4,
        int defenderId = 9,
        int turnNumber = 3,
        int roundNumber = 2)
    {
        var selections =
            new AttackSelection[count];

        for (int i = 0; i < count; i++)
        {
            selections[i] = new AttackSelection(
                i + 1,
                (AttackTier)(1 << i));
        }

        return new AttackChain(
            sequenceId,
            chainId,
            attackerId,
            defenderId,
            turnNumber,
            roundNumber,
            new AttackSequenceSelection(selections));
    }

    [Test]
    public void InitialState_TracksCommittedSequence()
    {
        var chain = CreateChain();

        Assert.AreEqual(1, chain.SequenceId);
        Assert.AreEqual(2, chain.InitialChainId);
        Assert.AreEqual(2, chain.ActiveChainId);

        Assert.AreEqual(4, chain.AttackerId);
        Assert.AreEqual(9, chain.DefenderId);

        Assert.AreEqual(3, chain.TurnNumber);
        Assert.AreEqual(2, chain.RoundNumber);

        Assert.IsTrue(chain.IsActive);
        Assert.IsTrue(chain.HasActiveChain);
        Assert.IsTrue(chain.HasPendingAttempt);

        Assert.IsFalse(chain.HasBrokenChain);
        Assert.IsFalse(chain.HasLinkCandidate);

        Assert.AreEqual(0, chain.ResolvedAttemptCount);
        Assert.AreEqual(3, chain.RemainingAttemptCount);

        Assert.AreEqual(
            1,
            chain.CurrentSelection.CardInstanceId);
    }

    [TestCase(AttackContactType.Contact)]
    [TestCase(AttackContactType.Blocked)]
    public void FirstContact_CreatesLinkCandidate(
        AttackContactType contactType)
    {
        var chain = CreateChain();

        Assert.IsTrue(
            chain.TryRecordAttempt(
                1, contactType, false));

        Assert.AreEqual(1, chain.ResolvedAttemptCount);
        Assert.AreEqual(1, chain.ChainContactCount);
        Assert.AreEqual(1, chain.TotalContactCount);

        Assert.IsTrue(chain.HasLinkCandidate);

        Assert.AreEqual(
            AttackTier.Tier1,
            chain.PreviousChainContactTier);
    }

    [TestCase(AttackContactType.Miss)]
    [TestCase(AttackContactType.ForcedMiss)]
    public void Miss_BreaksChainWithoutInterruptingSequence(
        AttackContactType contactType)
    {
        var chain = CreateChain();

        Assert.IsTrue(
            chain.TryRecordAttempt(
                1, contactType, false));

        Assert.IsTrue(chain.IsActive);
        Assert.IsTrue(chain.HasBrokenChain);

        Assert.IsFalse(chain.HasActiveChain);
        Assert.IsFalse(chain.HasLinkCandidate);
        Assert.IsFalse(chain.IsInterrupted);

        Assert.AreEqual(2, chain.RemainingAttemptCount);
    }

    [Test]
    public void BrokenChain_CannotRestartThroughContact()
    {
        var chain = CreateChain();

        Assert.IsTrue(
            chain.TryRecordAttempt(
                1, AttackContactType.Miss, false));

        Assert.IsTrue(
            chain.TryRecordAttempt(
                2, AttackContactType.Contact, false));

        Assert.AreEqual(1, chain.TotalContactCount);
        Assert.AreEqual(0, chain.ChainContactCount);

        Assert.IsTrue(chain.HasBrokenChain);
        Assert.IsFalse(chain.HasActiveChain);
        Assert.IsFalse(chain.HasLinkCandidate);
    }

    [Test]
    public void LinkedContact_AdvancesCurrentChain()
    {
        var chain = CreateChain();

        Assert.IsTrue(
            chain.TryRecordAttempt(
                1, AttackContactType.Contact, false));

        Assert.IsTrue(
            chain.TryRecordAttempt(
                2, AttackContactType.Blocked, true));

        Assert.AreEqual(2, chain.ChainContactCount);
        Assert.AreEqual(2, chain.TotalContactCount);

        Assert.AreEqual(
            AttackTier.Tier2,
            chain.PreviousChainContactTier);

        Assert.IsTrue(chain.HasLinkCandidate);
    }

    [Test]
    public void FinalAttack_CompletesSequence()
    {
        var chain = CreateChain();

        chain.TryRecordAttempt(
            1, AttackContactType.Contact, false);

        chain.TryRecordAttempt(
            2, AttackContactType.Contact, true);

        Assert.IsTrue(
            chain.TryRecordAttempt(
                3, AttackContactType.Contact, true));

        Assert.IsTrue(chain.IsCompleted);
        Assert.IsFalse(chain.HasActiveChain);
        Assert.IsFalse(chain.HasPendingAttempt);

        Assert.AreEqual(3, chain.ResolvedAttemptCount);
        Assert.AreEqual(3, chain.ChainContactCount);
        Assert.AreEqual(0, chain.RemainingAttemptCount);

        Assert.IsNull(chain.CurrentSelection);
    }

    [Test]
    public void StandaloneAttack_CompletesSequence()
    {
        var chain = CreateChain(count: 1);

        Assert.IsTrue(
            chain.TryRecordAttempt(
                1, AttackContactType.Contact, false));

        Assert.IsTrue(chain.IsCompleted);
        Assert.IsFalse(chain.HasActiveChain);
        Assert.AreEqual(1, chain.TotalContactCount);
    }

    [Test]
    public void EndChain_AllowsIndependentContinuation()
    {
        var chain = CreateChain();

        chain.TryRecordAttempt(
            1, AttackContactType.Contact, false);

        Assert.IsTrue(chain.TryEndChain());

        Assert.IsTrue(chain.IsActive);
        Assert.IsFalse(chain.HasActiveChain);
        Assert.IsFalse(chain.HasBrokenChain);

        Assert.IsTrue(
            chain.TryRecordAttempt(
                2, AttackContactType.Contact, false));

        Assert.AreEqual(1, chain.ChainContactCount);
        Assert.AreEqual(2, chain.TotalContactCount);
    }

    [Test]
    public void ActiveChain_RejectsUnlinkedContinuation()
    {
        var chain = CreateChain();

        chain.TryRecordAttempt(
            1, AttackContactType.Contact, false);

        Assert.IsFalse(
            chain.TryRecordAttempt(
                2, AttackContactType.Contact, false));

        Assert.AreEqual(1, chain.ResolvedAttemptCount);
        Assert.IsTrue(chain.HasActiveChain);
    }

    [TestCase(AttackContactType.None)]
    [TestCase((AttackContactType)99)]
    public void InvalidContactType_IsRejected(
        AttackContactType contactType)
    {
        var chain = CreateChain();

        Assert.IsFalse(
            chain.TryRecordAttempt(
                1, contactType, false));

        Assert.AreEqual(0, chain.ResolvedAttemptCount);
    }

    [Test]
    public void OutOfOrderCard_IsRejected()
    {
        var chain = CreateChain();

        Assert.IsFalse(
            chain.TryRecordAttempt(
                2, AttackContactType.Contact, false));

        Assert.AreEqual(0, chain.ResolvedAttemptCount);
    }

    [Test]
    public void DuplicateAttempt_IsRejected()
    {
        var chain = CreateChain();

        chain.TryRecordAttempt(
            1, AttackContactType.Contact, false);

        Assert.IsFalse(
            chain.TryRecordAttempt(
                1, AttackContactType.Contact, true));

        Assert.AreEqual(1, chain.ResolvedAttemptCount);
    }

    [Test]
    public void FirstAttempt_CannotBeLinked()
    {
        var chain = CreateChain();

        Assert.IsFalse(
            chain.TryRecordAttempt(
                1, AttackContactType.Contact, true));

        Assert.AreEqual(0, chain.ResolvedAttemptCount);
    }

    [Test]
    public void BrokenChain_RejectsLinkedAttempt()
    {
        var chain = CreateChain();

        chain.TryRecordAttempt(
            1, AttackContactType.Miss, false);

        Assert.IsFalse(
            chain.TryRecordAttempt(
                2, AttackContactType.Contact, true));

        Assert.AreEqual(1, chain.ResolvedAttemptCount);
    }

    [Test]
    public void Interrupt_PreservesUnresolvedCards()
    {
        var chain = CreateChain();

        chain.TryRecordAttempt(
            1, AttackContactType.Contact, false);

        Assert.IsTrue(chain.TryInterrupt());

        Assert.IsTrue(chain.IsInterrupted);
        Assert.IsFalse(chain.HasActiveChain);
        Assert.IsFalse(chain.HasPendingAttempt);

        Assert.AreEqual(1, chain.ResolvedAttemptCount);
        Assert.AreEqual(2, chain.RemainingAttemptCount);

        Assert.IsNull(chain.CurrentSelection);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void TerminalSequence_RejectsFurtherMutation(
        bool completed)
    {
        var chain = CreateChain(count: 1);

        if (completed)
        {
            chain.TryRecordAttempt(
                1, AttackContactType.Contact, false);
        }
        else
        {
            chain.TryInterrupt();
        }

        Assert.IsFalse(chain.TryInterrupt());
        Assert.IsFalse(chain.TryEndChain());

        Assert.IsFalse(
            chain.TryRecordAttempt(
                1, AttackContactType.Contact, false));
    }

    [TestCase(-1, 9)]
    [TestCase(4, -1)]
    [TestCase(4, 4)]
    public void Constructor_RejectsInvalidParticipants(
        int attackerId,
        int defenderId)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateChain(
                attackerId: attackerId,
                defenderId: defenderId));
    }

    [TestCase(0, 2, 3, 2)]
    [TestCase(1, 0, 3, 2)]
    [TestCase(1, 2, 0, 2)]
    [TestCase(1, 2, 3, 0)]
    public void Constructor_RejectsInvalidIdentifiers(
        int sequenceId,
        int chainId,
        int turnNumber,
        int roundNumber)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => CreateChain(
                sequenceId: sequenceId,
                chainId: chainId,
                turnNumber: turnNumber,
                roundNumber: roundNumber));
    }

    [Test]
    public void Constructor_RejectsNullSequence()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AttackChain(
                1, 2, 4, 9, 3, 2, null));
    }
}