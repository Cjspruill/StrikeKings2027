using System;
using NUnit.Framework;
using StrikeKings.Presentation;

public sealed class PhysicalAttackDraftTests
{
    private PhysicalAttackDraft Draft() => new PhysicalAttackDraft(new[]
    {
        new PhysicalAttackCandidate(4, new[] { 1 }),
        new PhysicalAttackCandidate(7, new[] { 1, 2 }),
        new PhysicalAttackCandidate(8, new[] { 1, 2 }), // different exact variant
        new PhysicalAttackCandidate(9, new[] { 1, 2, 3 }),
        new PhysicalAttackCandidate(12, new[] { 2, 1 })
    });

    [Test]
    public void EmptyOrder_OnlyOfferedFirstCards()
    {
        var d = Draft();
        Assert.That(d.Order, Is.Empty);
        Assert.That(d.NextCardIds, Is.EqualTo(new[] { 1, 2 }));
        Assert.That(d.CompleteIndices, Is.Empty);
        Assert.That(d.MatchingIndices, Is.EqualTo(new[] { 4, 7, 8, 9, 12 }));
    }

    [Test]
    public void PrefixCanBeCompleteAndExtendable()
    {
        var d = Draft();
        Assert.That(d.TrySetOrder(new[] { 1 }), Is.True);
        Assert.That(d.CompleteIndices, Is.EqualTo(new[] { 4 }));
        Assert.That(d.NextCardIds, Is.EqualTo(new[] { 2 }));
        Assert.That(d.MatchingIndices, Is.EqualTo(new[] { 4, 7, 8, 9 }));
    }

    [Test]
    public void IdenticalOrderPreservesVariantIndices()
    {
        var d = Draft();
        Assert.That(d.TrySetOrder(new[] { 1, 2 }), Is.True);
        Assert.That(d.CompleteIndices, Is.EqualTo(new[] { 7, 8 }));
        Assert.That(d.NextCardIds, Is.EqualTo(new[] { 3 }));
    }

    [Test]
    public void ReorderRequiresOfferedPrefixAndExactIndex()
    {
        var d = Draft();
        Assert.That(d.TrySetOrder(new[] { 1, 2 }), Is.True);
        Assert.That(d.TrySetOrder(new[] { 2, 1 }), Is.True);
        Assert.That(d.CompleteIndices, Is.EqualTo(new[] { 12 }));
        Assert.That(d.TrySetOrder(new[] { 2, 1, 3 }), Is.False);
        Assert.That(d.Order, Is.EqualTo(new[] { 2, 1 }));
    }

    [TestCase(new int[] { 3 })]
    [TestCase(new int[] { 1, 1 })]
    [TestCase(new int[] { 1, 3 })]
    [TestCase(new int[] { 1, 2, 3, 4 })]
    [TestCase(new int[] { 99 })]
    public void InvalidOrderLeavesExistingDraft(int[] attempt)
    {
        var d = Draft();
        Assert.That(d.TrySetOrder(new[] { 1 }), Is.True);
        Assert.That(d.TrySetOrder(attempt), Is.False);
        Assert.That(d.Order, Is.EqualTo(new[] { 1 }));
    }

    [Test]
    public void ClearingDoesNotChangeHistoricalSnapshot()
    {
        var d = Draft();
        Assert.That(d.TrySetOrder(new[] { 1, 2, 3 }), Is.True);
        var previous = d.Order;
        Assert.That(d.CompleteIndices, Is.EqualTo(new[] { 9 }));
        Assert.That(d.NextCardIds, Is.Empty);
        Assert.That(d.TrySetOrder(Array.Empty<int>()), Is.True);
        Assert.That(d.Order, Is.Empty);
        Assert.That(previous, Is.EqualTo(new[] { 1, 2, 3 }));
    }

    [Test]
    public void CandidateCopiesCallerArrayAndRejectsDuplicateIds()
    {
        var ids = new[] { 1, 2 };
        var c = new PhysicalAttackCandidate(0, ids);
        ids[0] = 99;
        Assert.That(c.CardIds, Is.EqualTo(new[] { 1, 2 }));
        Assert.Throws<ArgumentException>(() => new PhysicalAttackCandidate(0, new[] { 1, 1 }));
    }

    [Test]
    public void DuplicateActionIndexRejected()
    {
        Assert.Throws<ArgumentException>(() => new PhysicalAttackDraft(new[]
        {
            new PhysicalAttackCandidate(1, new[] { 1 }),
            new PhysicalAttackCandidate(1, new[] { 2 })
        }));
    }
}
