using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Presentation;

public sealed class AttackCompositionCatalogTests
{
    private static AttackSelection S(int id, int tier, bool substitute = false) =>
        new AttackSelection(id, tier == 1 ? AttackTier.Tier1 :
            tier == 2 ? AttackTier.Tier2 : AttackTier.Tier3, substitute);

    private static AttackCompositionCandidate C(int index, long cost, params AttackSelection[] selections) =>
        new AttackCompositionCandidate(index, selections, cost);

    private static AttackCompositionCatalog Catalog(int energy, params AttackCompositionCandidate[] candidates) =>
        new AttackCompositionCatalog(energy, candidates);

    private static int[] Ids(AttackCompositionCandidate candidate) =>
        candidate.Selections.Select(s => s.CardInstanceId).ToArray();

    [Test]
    public void FixedTiersReorderForEverySelectionChronology()
    {
        var catalog = Catalog(3, C(0, 3, S(10, 1), S(20, 2), S(30, 3)));
        foreach (var order in new[] { new[] {10,20,30}, new[] {10,30,20},
            new[] {20,10,30}, new[] {20,30,10}, new[] {30,10,20}, new[] {30,20,10} })
            CollectionAssert.AreEqual(new[] {10,20,30}, Ids(catalog.Resolve(order)));
    }

    [Test]
    public void EqualTiersPreserveChronology()
    {
        var catalog = Catalog(3, C(0, 3, S(10,1), S(20,1), S(30,3)),
            C(1, 3, S(20,1), S(10,1), S(30,3)));
        Assert.That(catalog.Resolve(new[] {30,20,10}).ActionIndex, Is.EqualTo(1));
        Assert.That(catalog.Resolve(new[] {30,10,20}).ActionIndex, Is.EqualTo(0));
    }

    [Test]
    public void DistinctTiersTakePriorityOverSelectionInversions()
    {
        var catalog = Catalog(3, C(0, 3, S(10,1), S(20,1), S(30,3)),
            C(1, 3, S(20,1), S(10,2), S(30,3)));
        Assert.That(catalog.Resolve(new[] {10,20,30}).ActionIndex, Is.EqualTo(1));
    }

    [Test]
    public void FewerInversionsTakePriorityOverLowerTierVector()
    {
        var catalog = Catalog(3, C(0, 2, S(20,1), S(10,2)), C(1, 2, S(10,2), S(20,3)));
        Assert.That(catalog.Resolve(new[] {10,20}).ActionIndex, Is.EqualTo(1));
    }

    [Test]
    public void PrintedFinalAssignmentWinsBeforeLowerTierVector()
    {
        // Synthetic offers isolate ranking; existing authority determines
        // whether a particular substitution is actually eligible.
        var catalog = Catalog(3, C(0, 2, S(10,1), S(20,2,true)),
            C(1, 2, S(10,2), S(20,3)));
        Assert.That(catalog.Resolve(new[] {10,20}).ActionIndex, Is.EqualTo(1));
    }

    [Test]
    public void TiersBreakRemainingTie()
    {
        var catalog = Catalog(3, C(8, 1, S(10,3)), C(9, 1, S(10,1)), C(0, 1, S(10,2)));
        Assert.That(catalog.Resolve(new[] {10}).ActionIndex, Is.EqualTo(9));
    }

    [Test]
    public void StableInstanceIdVectorBreaksRemainingTie()
    {
        var catalog = Catalog(3, C(1, 3, S(30,1), S(10,2), S(20,3)),
            C(2, 3, S(20,1), S(30,2), S(10,3)));
        Assert.That(catalog.Resolve(new[] {30,20,10}).ActionIndex, Is.EqualTo(2));
    }

    [Test]
    public void UnstableEqualTiersCannotBeUsedAsFallback()
    {
        var catalog = Catalog(2, C(0, 2, S(10,1), S(20,1)));
        Assert.That(catalog.Resolve(new[] {20,10}), Is.Null);
    }

    [Test]
    public void SemanticDuplicatesUseLowestIndexRegardlessOfEnumerationOrder()
    {
        var first = C(7, 1, S(10,3));
        var second = C(2, 1, S(10,3));
        Assert.That(Catalog(1, first, second).Resolve(new[] {10}).ActionIndex, Is.EqualTo(2));
        Assert.That(Catalog(1, second, first).Resolve(new[] {10}).ActionIndex, Is.EqualTo(2));
    }

    [Test]
    public void ThreeAllTierCardsFollowClickOrderWithOneTwoThree()
    {
        var offers = new List<AttackCompositionCandidate>();
        var ids = new[] {10,20,30};
        foreach (int a in ids)
        foreach (int b in ids.Where(i => i != a))
        {
            int c = ids.Single(i => i != a && i != b);
            for (int x = 1; x <= 3; x++)
            for (int y = x; y <= 3; y++)
            for (int z = y; z <= 3; z++)
                offers.Add(C(offers.Count, 3, S(a,x), S(b,y), S(c,z)));
        }
        var chosen = Catalog(3, offers.ToArray()).Resolve(new[] {30,10,20});
        CollectionAssert.AreEqual(new[] {30,10,20}, Ids(chosen));
        CollectionAssert.AreEqual(new[] {AttackTier.Tier1,AttackTier.Tier2,AttackTier.Tier3},
            chosen.Selections.Select(s => s.AssignedTier));
    }

    [Test]
    public void UnaffordableOffersAreNotSelectable()
    {
        var catalog = Catalog(3, C(0, 2, S(10,1)), C(1, 2, S(20,2)),
            C(2, 4, S(10,1), S(20,2)), C(3, 1, S(30,3)),
            C(4, 3, S(10,1), S(30,3)));
        CollectionAssert.AreEqual(new[] {30}, catalog.NextCardIds(new[] {10}));
        Assert.That(catalog.Resolve(new[] {10,20}), Is.Null);
    }

    [Test]
    public void ExactSetOnlyAndInvalidChronologyRejected()
    {
        var catalog = Catalog(3, C(0, 3, S(10,1), S(20,2), S(30,3)));
        Assert.That(catalog.Resolve(new[] {10,20}), Is.Null);
        Assert.That(catalog.Resolve(new[] {10,10,30}), Is.Null);
        Assert.That(catalog.Resolve(new[] {10,20,40}), Is.Null);
        Assert.That(catalog.Resolve(Array.Empty<int>()), Is.Null);
        Assert.That(catalog.Resolve(null), Is.Null);
        Assert.That(catalog.NextCardIds(null), Is.Empty);
    }

    [Test]
    public void ReachableActionsExcludeNoncanonicalVariantsAndUnreachablePrefixes()
    {
        var catalog = Catalog(3, C(0, 1, S(10,1)), C(1, 1, S(10,2)),
            C(2, 1, S(20,1)), C(3, 2, S(10,1), S(20,2)),
            C(4, 2, S(20,1), S(10,2)), C(5, 2, S(10,1), S(20,1)),
            C(6, 1, S(40,1), S(50,2)));
        CollectionAssert.AreEqual(new[] {0,2,3,4}, catalog.ReachableActionIndices());
    }

    [Test]
    public void ConstructorDefensivelyCopiesAndRejectsMalformedOffers()
    {
        var selections = new[] {S(10,1)};
        var candidate = new AttackCompositionCandidate(0, selections, 1);
        selections[0] = S(20,3);
        Assert.That(candidate.Selections[0].CardInstanceId, Is.EqualTo(10));
        Assert.Throws<ArgumentException>(() => C(1, 0, S(10,3), S(20,1)));
        Assert.Throws<ArgumentException>(() => C(1, 0, S(10,1), S(10,2)));
        Assert.Throws<ArgumentException>(() => C(1, 0, S(10,1,true)));
        Assert.Throws<ArgumentException>(() => C(1, 0, (AttackSelection)null));
        Assert.Throws<ArgumentException>(() => C(1, 0, S(10,1),S(20,1),S(30,2),S(40,3)));
        Assert.Throws<ArgumentOutOfRangeException>(() => C(1, -1, S(10,1)));
        Assert.Throws<ArgumentException>(() => Catalog(1, candidate, candidate));
        Assert.Throws<ArgumentOutOfRangeException>(() => Catalog(-1, candidate));
    }

    [Test]
    public void DraftSortsByTierButUndoUsesClickChronology()
    {
        var draft = new AttackCompositionDraft(Catalog(3,
            C(0,1,S(30,3)), C(1,2,S(10,1),S(30,3)),
            C(2,3,S(10,1),S(20,2),S(30,3))));
        Assert.That(draft.TryAdd(30), Is.True);
        Assert.That(draft.TryAdd(10), Is.True);
        Assert.That(draft.TryAdd(20), Is.True);
        CollectionAssert.AreEqual(new[] {30,10,20}, draft.SelectionChronology);
        CollectionAssert.AreEqual(new[] {10,20,30}, draft.DisplayOrder);
        Assert.That(draft.Current.ActionIndex, Is.EqualTo(2));
        Assert.That(draft.TryUndo(), Is.True);
        CollectionAssert.AreEqual(new[] {10,30}, draft.DisplayOrder);
        Assert.That(draft.RunningEnergy, Is.EqualTo(1));
    }

    [Test]
    public void RemovingMiddleReassignsEntireDraft()
    {
        var draft = new AttackCompositionDraft(Catalog(3,
            C(0,1,S(10,1)), C(1,2,S(10,1),S(20,2)),
            C(2,3,S(10,1),S(20,2),S(30,3)),
            C(3,2,S(10,1),S(30,2))));
        Assert.That(draft.TryAdd(10), Is.True);
        Assert.That(draft.TryAdd(20), Is.True);
        Assert.That(draft.TryAdd(30), Is.True);
        Assert.That(draft.TryRemove(20), Is.True);
        Assert.That(draft.Current.Selections[1].AssignedTier, Is.EqualTo(AttackTier.Tier2));
        CollectionAssert.AreEqual(new[] {10,30}, draft.SelectionChronology);
        Assert.That(draft.ReservedEnergy, Is.EqualTo(2));
    }

    [Test]
    public void RunningEnergyReservesWithoutChangingPlacedEnergy()
    {
        var draft = new AttackCompositionDraft(Catalog(3,
            C(0,2,S(10,1)), C(1,4,S(10,1),S(20,2)),
            C(2,3,S(10,1),S(30,3))));
        Assert.That(draft.CanConfirm, Is.False);
        Assert.That(draft.TryAdd(10), Is.True);
        Assert.That(draft.RunningEnergy, Is.EqualTo(1));
        var original = draft.Current;
        Assert.That(draft.TryAdd(20), Is.False);
        Assert.That(draft.TryAdd(10), Is.False);
        Assert.That(draft.Current, Is.SameAs(original));
        Assert.That(draft.TryAdd(30), Is.True);
        Assert.That(draft.RunningEnergy, Is.Zero);
        Assert.That(draft.PlacedEnergy, Is.EqualTo(3));
        Assert.That(draft.TryRemove(30), Is.True);
        Assert.That(draft.RunningEnergy, Is.EqualTo(1));
        draft.Clear();
        Assert.That(draft.Current, Is.Null);
        Assert.That(draft.CanConfirm, Is.False);
        Assert.That(draft.ReservedEnergy, Is.Zero);
        Assert.That(draft.RunningEnergy, Is.EqualTo(3));
        Assert.That(draft.DisplayOrder, Is.Empty);
    }

    [Test]
    public void ZeroCostRepeatedTierThreeAllowedAtZeroEnergy()
    {
        var draft = new AttackCompositionDraft(Catalog(0,
            C(0,0,S(10,3)), C(1,0,S(10,3),S(20,3)),
            C(2,0,S(10,3),S(20,3),S(30,3))));
        Assert.That(draft.TryAdd(10), Is.True);
        Assert.That(draft.TryAdd(20), Is.True);
        Assert.That(draft.TryAdd(30), Is.True);
        Assert.That(draft.CanConfirm, Is.True);
        Assert.That(draft.RunningEnergy, Is.Zero);
        Assert.That(draft.NextCardIds, Is.Empty);
        Assert.That(draft.TryAdd(40), Is.False);
    }
}
