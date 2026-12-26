using System;
using System.Collections.Generic;
using NUnit.Framework;
using StrikeKings.Core;

public sealed class AttackSelectionTests
{
    [TestCase(AttackTier.Tier1)]
    [TestCase(AttackTier.Tier2)]
    [TestCase(AttackTier.Tier3)]
    public void Selection_AcceptsIndividualTier(
        AttackTier tier)
    {
        var selection = new AttackSelection(
            1,
            tier);

        Assert.AreEqual(1, selection.CardInstanceId);
        Assert.AreEqual(tier, selection.AssignedTier);

        Assert.IsFalse(
            selection.RequestsTierSubstitution);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(int.MinValue)]
    public void Selection_RejectsInvalidInstanceId(int id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new AttackSelection(
                id,
                AttackTier.Tier1));
    }

    [TestCase(AttackTier.None)]
    [TestCase(AttackTier.Tier1 | AttackTier.Tier2)]
    [TestCase(AttackTier.Tier1 | AttackTier.Tier3)]
    [TestCase(AttackTier.Tier2 | AttackTier.Tier3)]
    [TestCase(
        AttackTier.Tier1 |
        AttackTier.Tier2 |
        AttackTier.Tier3)]
    [TestCase((AttackTier)8)]
    [TestCase((AttackTier)(-1))]
    public void Selection_RejectsInvalidAssignedTier(
        AttackTier tier)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new AttackSelection(1, tier));
    }

    [Test]
    public void Selection_PreservesSubstitutionRequest()
    {
        var selection = new AttackSelection(
            1,
            AttackTier.Tier3,
            requestsTierSubstitution: true);

        Assert.AreEqual(
            AttackTier.Tier3,
            selection.AssignedTier);

        Assert.IsTrue(
            selection.RequestsTierSubstitution);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void Sequence_AcceptsValidCardCount(
        int count)
    {
        var selections =
            new List<AttackSelection>();

        for (int i = 0; i < count; i++)
        {
            selections.Add(
                new AttackSelection(
                    i + 1,
                    (AttackTier)(1 << i)));
        }

        var sequence =
            new AttackSequenceSelection(selections);

        Assert.AreEqual(count, sequence.Count);

        for (int i = 0; i < count; i++)
        {
            Assert.AreSame(
                selections[i],
                sequence.Selections[i]);
        }
    }

    [Test]
    public void Sequence_RejectsNullCollection()
    {
        Assert.Throws<ArgumentNullException>(
            () => new AttackSequenceSelection(null));
    }

    [Test]
    public void Sequence_RejectsEmptyCollection()
    {
        Assert.Throws<ArgumentException>(
            () => new AttackSequenceSelection(
                Array.Empty<AttackSelection>()));
    }

    [Test]
    public void Sequence_RejectsMoreThanThreeCards()
    {
        var selections = new[]
        {
            new AttackSelection(1, AttackTier.Tier1),
            new AttackSelection(2, AttackTier.Tier2),
            new AttackSelection(3, AttackTier.Tier3),
            new AttackSelection(4, AttackTier.Tier1)
        };

        Assert.Throws<ArgumentException>(
            () => new AttackSequenceSelection(
                selections));
    }

    [Test]
    public void Sequence_RejectsNullSelection()
    {
        var selections = new AttackSelection[]
        {
            new AttackSelection(1, AttackTier.Tier1),
            null
        };

        Assert.Throws<ArgumentException>(
            () => new AttackSequenceSelection(
                selections));
    }

    [Test]
    public void Sequence_RejectsDuplicateCardInstance()
    {
        var selections = new[]
        {
            new AttackSelection(1, AttackTier.Tier1),
            new AttackSelection(1, AttackTier.Tier2)
        };

        Assert.Throws<ArgumentException>(
            () => new AttackSequenceSelection(
                selections));
    }

    [Test]
    public void Sequence_ProtectsOriginalSelectionOrder()
    {
        var first = new AttackSelection(
            10,
            AttackTier.Tier1);

        var second = new AttackSelection(
            5,
            AttackTier.Tier2);

        var source = new List<AttackSelection>
        {
            first,
            second
        };

        var sequence =
            new AttackSequenceSelection(source);

        source.Reverse();
        source.Clear();

        Assert.AreEqual(2, sequence.Count);

        Assert.AreSame(
            first,
            sequence.Selections[0]);

        Assert.AreSame(
            second,
            sequence.Selections[1]);

        var exposedList =
            (IList<AttackSelection>)sequence.Selections;

        Assert.Throws<NotSupportedException>(
            () => exposedList.Clear());
    }

    [Test]
    public void Sequence_PreservesUnvalidatedTierOrder()
    {
        var selections = new[]
        {
            new AttackSelection(1, AttackTier.Tier3),
            new AttackSelection(2, AttackTier.Tier1),
            new AttackSelection(
                3,
                AttackTier.Tier1,
                requestsTierSubstitution: true)
        };

        var sequence =
            new AttackSequenceSelection(selections);

        Assert.AreEqual(
            AttackTier.Tier3,
            sequence.Selections[0].AssignedTier);

        Assert.AreEqual(
            AttackTier.Tier1,
            sequence.Selections[1].AssignedTier);

        Assert.AreEqual(
            AttackTier.Tier1,
            sequence.Selections[2].AssignedTier);

        Assert.IsTrue(
            sequence.Selections[2]
                .RequestsTierSubstitution);
    }
}