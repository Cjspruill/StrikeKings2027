using System;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class AttackLinkEvaluatorTests
{
    private AttackChain CreateChain(
        AttackTier firstTier = AttackTier.Tier1,
        AttackTier secondTier = AttackTier.Tier2)
    {
        var sequence = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(1, firstTier),
                new AttackSelection(2, secondTier)
            });

        return new AttackChain(
            1, 2, 4, 9, 3, 2, sequence);
    }

    private AttackChain CreateContactedChain(
        AttackTier firstTier = AttackTier.Tier1,
        AttackTier secondTier = AttackTier.Tier2)
    {
        var chain = CreateChain(
            firstTier,
            secondTier);

        Assert.IsTrue(
            chain.TryRecordAttempt(
                1,
                AttackContactType.Contact,
                false));

        return chain;
    }

    [TestCase(AttackTier.Tier1, AttackTier.Tier1, false)]
    [TestCase(AttackTier.Tier1, AttackTier.Tier2, true)]
    [TestCase(AttackTier.Tier1, AttackTier.Tier3, false)]
    [TestCase(AttackTier.Tier2, AttackTier.Tier1, false)]
    [TestCase(AttackTier.Tier2, AttackTier.Tier2, false)]
    [TestCase(AttackTier.Tier2, AttackTier.Tier3, true)]
    [TestCase(AttackTier.Tier3, AttackTier.Tier1, false)]
    [TestCase(AttackTier.Tier3, AttackTier.Tier2, false)]
    [TestCase(AttackTier.Tier3, AttackTier.Tier3, false)]
    public void StandardLink_RequiresAdjacentAscendingTiers(
        AttackTier previousTier,
        AttackTier currentTier,
        bool expectedLink)
    {
        var chain = CreateContactedChain(
            previousTier,
            currentTier);

        var result =
            AttackLinkEvaluator.Evaluate(chain);

        Assert.AreEqual(
            expectedLink,
            result.IsLinked);

        Assert.AreEqual(
            expectedLink
                ? AttackLinkOutcome.StandardLink
                : AttackLinkOutcome.TierMismatch,
            result.Outcome);

        Assert.AreEqual(
            expectedLink ? -1 : 0,
            result.AccuracyThresholdModifier);

        Assert.AreEqual(
            !expectedLink,
            result.ShouldCloseChain);
    }

    [TestCase(AttackTier.Tier1, AttackTier.Tier1)]
    [TestCase(AttackTier.Tier1, AttackTier.Tier2)]
    [TestCase(AttackTier.Tier1, AttackTier.Tier3)]
    [TestCase(AttackTier.Tier2, AttackTier.Tier1)]
    [TestCase(AttackTier.Tier2, AttackTier.Tier2)]
    [TestCase(AttackTier.Tier2, AttackTier.Tier3)]
    [TestCase(AttackTier.Tier3, AttackTier.Tier1)]
    [TestCase(AttackTier.Tier3, AttackTier.Tier2)]
    [TestCase(AttackTier.Tier3, AttackTier.Tier3)]
    public void BurnOut_AllowsEveryTierCombination(
        AttackTier previousTier,
        AttackTier currentTier)
    {
        var chain = CreateContactedChain(
            previousTier,
            currentTier);

        var result = AttackLinkEvaluator.Evaluate(
            chain,
            burnOutActive: true);

        Assert.AreEqual(
            AttackLinkOutcome.BurnOutLink,
            result.Outcome);

        Assert.IsTrue(result.IsLinked);
        Assert.IsTrue(result.IsBurnOutLink);

        Assert.AreEqual(
            -1,
            result.AccuracyThresholdModifier);

        Assert.IsFalse(result.ShouldCloseChain);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Stunned_PreventsLinkBenefits(
        bool burnOutActive)
    {
        var chain = CreateContactedChain();

        var result = AttackLinkEvaluator.Evaluate(
            chain,
            burnOutActive,
            stunnedActive: true);

        Assert.AreEqual(
            AttackLinkOutcome.Stunned,
            result.Outcome);

        Assert.IsFalse(result.IsLinked);
        Assert.IsTrue(result.ShouldCloseChain);

        Assert.AreEqual(
            0,
            result.AccuracyThresholdModifier);
    }

    [TestCase(AttackContactType.Miss, false)]
    [TestCase(AttackContactType.Miss, true)]
    [TestCase(AttackContactType.ForcedMiss, false)]
    [TestCase(AttackContactType.ForcedMiss, true)]
    public void BrokenChain_CannotResumeLinking(
        AttackContactType contactType,
        bool burnOutActive)
    {
        var chain = CreateChain();

        chain.TryRecordAttempt(
            1,
            contactType,
            false);

        var result = AttackLinkEvaluator.Evaluate(
            chain,
            burnOutActive);

        Assert.AreEqual(
            AttackLinkOutcome.ChainUnavailable,
            result.Outcome);

        Assert.IsFalse(result.IsLinked);
        Assert.IsFalse(result.ShouldCloseChain);

        Assert.AreEqual(
            0,
            result.AccuracyThresholdModifier);
    }

    [Test]
    public void FirstAttack_NeverReceivesLinkBonus()
    {
        var chain = CreateChain();

        var result = AttackLinkEvaluator.Evaluate(
            chain,
            burnOutActive: true);

        Assert.AreEqual(
            AttackLinkOutcome.FirstAttempt,
            result.Outcome);

        Assert.IsFalse(result.IsLinked);
        Assert.AreEqual(
            0,
            result.AccuracyThresholdModifier);
    }

    [Test]
    public void BlockedAttack_PreservesLinkEligibility()
    {
        var chain = CreateChain();

        chain.TryRecordAttempt(
            1,
            AttackContactType.Blocked,
            false);

        var result =
            AttackLinkEvaluator.Evaluate(chain);

        Assert.IsTrue(result.IsLinked);

        Assert.AreEqual(
            AttackLinkOutcome.StandardLink,
            result.Outcome);
    }

    [Test]
    public void ClosedChain_CannotBeReopened()
    {
        var chain = CreateContactedChain();

        Assert.IsTrue(chain.TryEndChain());

        var result = AttackLinkEvaluator.Evaluate(
            chain,
            burnOutActive: true);

        Assert.AreEqual(
            AttackLinkOutcome.ChainUnavailable,
            result.Outcome);

        Assert.IsFalse(result.IsLinked);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void TerminalSequence_HasNoLinkOpportunity(
        bool completed)
    {
        var chain = CreateContactedChain();

        if (completed)
        {
            chain.TryRecordAttempt(
                2,
                AttackContactType.Contact,
                true);
        }
        else
        {
            chain.TryInterrupt();
        }

        var result =
            AttackLinkEvaluator.Evaluate(chain);

        Assert.AreEqual(
            AttackLinkOutcome.NoPendingAttempt,
            result.Outcome);

        Assert.IsFalse(result.IsLinked);
    }

    [Test]
    public void ThreeCardChain_LinkBonusDoesNotStack()
    {
        var sequence = new AttackSequenceSelection(
            new[]
            {
                new AttackSelection(1, AttackTier.Tier1),
                new AttackSelection(2, AttackTier.Tier2),
                new AttackSelection(3, AttackTier.Tier3)
            });

        var chain = new AttackChain(
            1, 2, 4, 9, 3, 2, sequence);

        chain.TryRecordAttempt(
            1,
            AttackContactType.Contact,
            false);

        var second =
            AttackLinkEvaluator.Evaluate(chain);

        Assert.AreEqual(
            -1,
            second.AccuracyThresholdModifier);

        chain.TryRecordAttempt(
            2,
            AttackContactType.Contact,
            true);

        var third =
            AttackLinkEvaluator.Evaluate(chain);

        Assert.AreEqual(
            -1,
            third.AccuracyThresholdModifier);
    }

    [Test]
    public void Evaluation_DoesNotMutateChain()
    {
        var chain = CreateContactedChain();

        var result = AttackLinkEvaluator.Evaluate(
            chain,
            stunnedActive: true);

        Assert.IsTrue(result.ShouldCloseChain);

        Assert.IsTrue(chain.HasActiveChain);
        Assert.IsTrue(chain.IsActive);
        Assert.AreEqual(1, chain.ResolvedAttemptCount);
        Assert.AreEqual(1, chain.ChainContactCount);
        Assert.IsFalse(chain.HasBrokenChain);
    }

    [Test]
    public void Evaluate_RejectsNullChain()
    {
        Assert.Throws<ArgumentNullException>(
            () => AttackLinkEvaluator.Evaluate(null));
    }
}