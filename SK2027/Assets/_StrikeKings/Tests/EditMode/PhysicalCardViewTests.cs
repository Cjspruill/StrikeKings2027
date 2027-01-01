#if UNITY_EDITOR
using System;
using NUnit.Framework;
using StrikeKings.Presentation;
using UnityEngine;

public sealed class PhysicalCardViewTests
{
    private sealed class Scope : IDisposable
    {
        public TabletopLayout Layout { get; } = TabletopPreviewMenu.CreateHierarchy();
        public PhysicalCardView Card { get; } = PhysicalCardPreviewMenu.CreateHierarchy();
        public PresentationLifetime Lifetime { get; } = new PresentationLifetime();
        public PresentationLifetimeToken Generation { get; }
        public PresentationCardIdentity Identity { get; }
        public GameObject Geometry => Card.transform.Find("Geometry").gameObject;
        public GameObject Front => Card.transform.Find("Geometry/Front").gameObject;
        public GameObject Back => Card.transform.Find("Geometry/Back").gameObject;
        public TextMesh Title => Front.GetComponentInChildren<TextMesh>(true);

        public Scope()
        {
            Generation = Lifetime.Begin(Guid.NewGuid());
            Identity = new PresentationCardIdentity(Generation.MatchId.Value, 1);
        }

        public PhysicalCardBinding BindKnown() =>
            Card.TryBindRuntimeFace(Generation, Identity, "Energy", Lifetime.IsCurrent);

        public void Dispose()
        {
            if (Card != null) UnityEngine.Object.DestroyImmediate(Card.gameObject);
            if (Layout != null) UnityEngine.Object.DestroyImmediate(Layout.gameObject);
        }
    }

    [Test]
    public void NewCard_IsUnboundInvisibleAndHasNoInputCollider()
    {
        using var s = new Scope();
        Assert.That(s.Card.CurrentBinding, Is.Null);
        Assert.That(s.Card.Face, Is.EqualTo(PhysicalCardFace.Unbound));
        Assert.That(s.Geometry.activeSelf, Is.False);
        Assert.That(s.Title.text, Is.Empty);
        Assert.That(s.Card.GetComponentsInChildren<Collider>(true), Is.Empty);
    }

    [Test]
    public void RuntimeFace_BindsExactIdentityAndShowsOnlyFront()
    {
        using var s = new Scope();
        var bound = s.BindKnown();
        Assert.That(bound, Is.Not.Null);
        Assert.That(bound.SourceGeneration, Is.SameAs(s.Generation));
        Assert.That(s.Card.CurrentBinding, Is.SameAs(bound));
        Assert.That(s.Card.Face, Is.EqualTo(PhysicalCardFace.RuntimeFace));
        Assert.That(s.Card.RuntimeIdentity(bound), Is.EqualTo(s.Identity));
        Assert.That(s.Card.CatalogId(bound), Is.Null);
        Assert.That(s.Card.DisplayName(bound), Is.EqualTo("Energy"));
        Assert.That(s.Geometry.activeSelf, Is.True);
        Assert.That(s.Front.activeSelf, Is.True);
        Assert.That(s.Back.activeSelf, Is.False);
    }

    [Test]
    public void Concealment_RemovesPreviousFaceDataAndRevokesPriorBinding()
    {
        using var s = new Scope();
        var old = s.BindKnown();
        var hidden = s.Card.TryBindConcealed(s.Generation, s.Lifetime.IsCurrent);
        Assert.That(hidden, Is.Not.Null);
        Assert.That(s.Card.IsCurrent(old), Is.False);
        Assert.That(s.Card.Face, Is.EqualTo(PhysicalCardFace.Concealed));
        Assert.That(s.Card.RuntimeIdentity(hidden), Is.Null);
        Assert.That(s.Card.RuntimeIdentity(old), Is.Null);
        Assert.That(s.Card.CatalogId(hidden), Is.Null);
        Assert.That(s.Card.DisplayName(hidden), Is.Null);
        Assert.That(s.Title.text, Is.Empty);
        Assert.That(s.Front.activeSelf, Is.False);
        Assert.That(s.Back.activeSelf, Is.True);
        Assert.That(s.Card.TryClear(old), Is.False);
        Assert.That(s.Card.IsCurrent(hidden), Is.True);
    }

    [Test]
    public void CatalogFace_UsesPreMatchIdentityWithoutInventingRuntimeCard()
    {
        using var s = new Scope();
        var generation = s.Lifetime.Begin();
        var bound = s.Card.TryBindCatalogFace(generation, "fighter_abraxas", "Abraxis",
            s.Lifetime.IsCurrent);
        Assert.That(bound, Is.Not.Null);
        Assert.That(bound.SourceGeneration.MatchId, Is.Null);
        Assert.That(s.Card.CatalogId(bound), Is.EqualTo("fighter_abraxas"));
        Assert.That(s.Card.RuntimeIdentity(bound), Is.Null);
        Assert.That(s.Card.Face, Is.EqualTo(PhysicalCardFace.CatalogFace));
        Assert.That(s.Card.DisplayName(bound), Is.EqualTo("Abraxis"));
    }

    [Test]
    public void IdentityMismatchOrInvalidIdentity_CannotReplaceValidBinding()
    {
        using var s = new Scope();
        var bound = s.BindKnown();
        var other = new PresentationCardIdentity(Guid.NewGuid(), 1);
        Assert.That(s.Card.TryBindRuntimeFace(s.Generation, other, "Other", s.Lifetime.IsCurrent), Is.Null);
        Assert.That(s.Card.TryBindRuntimeFace(s.Generation, default, "Other", s.Lifetime.IsCurrent), Is.Null);
        Assert.That(s.Card.TryBindRuntimeFace(s.Generation, s.Identity, " ", s.Lifetime.IsCurrent), Is.Null);
        Assert.That(s.Card.IsCurrent(bound), Is.True);
    }

    [Test]
    public void InvalidOrMissingGuard_CannotExposeCard()
    {
        using var s = new Scope();
        Assert.That(s.Card.TryBindRuntimeFace(s.Generation, s.Identity, "Energy", null), Is.Null);
        Assert.That(s.Card.TryBindRuntimeFace(s.Generation, s.Identity, "Energy", _ => false), Is.Null);
        Assert.That(s.Card.TryBindRuntimeFace(s.Generation, s.Identity, "Energy", _ =>
            throw new InvalidOperationException()), Is.Null);
        Assert.That(s.Title.text, Is.Empty);
        Assert.That(s.Geometry.activeSelf, Is.False);
    }

    [Test]
    public void MatchGenerationInvalidation_ClearsVisibleFaceOnRefresh()
    {
        using var s = new Scope();
        var bound = s.BindKnown();
        s.Lifetime.Begin(s.Generation.MatchId);
        Assert.That(s.Card.RuntimeIdentity(bound), Is.Null);
        Assert.That(s.Card.DisplayName(bound), Is.Null);
        Assert.That(s.Card.RefreshAuthorization(), Is.False);
        Assert.That(s.Card.CurrentBinding, Is.Null);
        Assert.That(s.Title.text, Is.Empty);
        Assert.That(s.Geometry.activeSelf, Is.False);
    }

    [Test]
    public void PrivateGuardRevocation_ScrubsTitleEvenWithSameMatchGeneration()
    {
        using var s = new Scope();
        bool revealed = true;
        var bound = s.Card.TryBindRuntimeFace(s.Generation, s.Identity, "Private card",
            token => revealed && s.Lifetime.IsCurrent(token));
        Assert.That(bound, Is.Not.Null);
        revealed = false;
        Assert.That(s.Card.RefreshAuthorization(), Is.False);
        Assert.That(s.Title.text, Is.Empty);
        Assert.That(s.Card.Face, Is.EqualTo(PhysicalCardFace.Unbound));
        Assert.That(s.Front.activeSelf, Is.False);
    }

    [Test]
    public void MoveToDiscard_RetainsIdentityAndReparentsToExactAnchor()
    {
        using var s = new Scope();
        var bound = s.BindKnown();
        Assert.That(s.Card.TryPlaceInRow(bound, s.Layout, TabletopAnchorRole.SeatTwoEnergy, 1, 3), Is.True);
        Assert.That(s.Layout.TryGetAnchor(TabletopAnchorRole.SeatTwoEnergy, out var energy), Is.True);
        Assert.That(s.Card.transform.parent, Is.SameAs(energy));
        Assert.That(Quaternion.Angle(s.Card.transform.rotation, energy.rotation), Is.LessThan(0.01f));
        Assert.That(s.Card.TryPlaceAtAnchor(bound, s.Layout, TabletopAnchorRole.SeatTwoDiscard), Is.True);
        Assert.That(s.Layout.TryGetAnchor(TabletopAnchorRole.SeatTwoDiscard, out var discard), Is.True);
        Assert.That(s.Card.transform.parent, Is.SameAs(discard));
        Assert.That(s.Card.transform.localPosition, Is.EqualTo(Vector3.zero));
        Assert.That(s.Card.CurrentBinding, Is.SameAs(bound));
        Assert.That(s.Card.RuntimeIdentity(bound), Is.EqualTo(s.Identity));
    }

    [Test]
    public void Rebind_RejectsStaleMovementAndClear()
    {
        using var s = new Scope();
        var old = s.BindKnown();
        var fresh = s.BindKnown();
        Assert.That(old, Is.Not.SameAs(fresh));
        Assert.That(s.Card.TryPlaceAtAnchor(old, s.Layout, TabletopAnchorRole.Combat), Is.False);
        Assert.That(s.Card.TryClear(old), Is.False);
        Assert.That(s.Card.IsCurrent(fresh), Is.True);
        Assert.That(s.Card.TryClear(fresh), Is.True);
        Assert.That(s.Card.CurrentBinding, Is.Null);
        Assert.That(s.Geometry.activeSelf, Is.False);
    }

    [Test]
    public void InvalidPlacement_DoesNotChangeParentOrBinding()
    {
        using var s = new Scope();
        var bound = s.BindKnown();
        Assert.That(s.Card.TryPlaceAtAnchor(bound, s.Layout, TabletopAnchorRole.Dice), Is.False);
        Assert.That(s.Card.TryPlaceAtAnchor(bound, s.Layout, (TabletopAnchorRole)999), Is.False);
        Assert.That(s.Card.TryPlaceInRow(bound, s.Layout, TabletopAnchorRole.SeatOneDeck, 0, 1), Is.False);
        Assert.That(s.Card.TryPlaceInRow(bound, s.Layout, TabletopAnchorRole.SeatOneHand, -1, 5), Is.False);
        Assert.That(s.Card.transform.parent, Is.Null);
        Assert.That(s.Card.IsCurrent(bound), Is.True);
    }

    [TestCase(TabletopAnchorRole.SeatOneEnergy, 1)]
    [TestCase(TabletopAnchorRole.SeatOneEnergy, 3)]
    [TestCase(TabletopAnchorRole.SeatTwoEnergy, 12)]
    [TestCase(TabletopAnchorRole.SeatOneHand, 5)]
    [TestCase(TabletopAnchorRole.SeatTwoHand, 7)]
    [TestCase(TabletopAnchorRole.Combat, 3)]
    public void RowLayout_FitsAndCentersAllCards(TabletopAnchorRole role, int count)
    {
        var spec = System.Linq.Enumerable.Single(TabletopLayoutDefinition.Anchors, a => a.Role == role);
        float sum = 0;
        float last = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
        {
            Assert.That(PhysicalCardPlacement.TryGetRowOffset(role, i, count, out var offset), Is.True);
            Assert.That(Mathf.Abs(offset.x) + TabletopLayoutDefinition.CardFootprint.x / 2,
                Is.LessThanOrEqualTo(spec.Footprint.x / 2 + 0.0001f));
            Assert.That(offset.x, Is.GreaterThan(last));
            Assert.That(offset.y, Is.InRange(0f, 0.05001f));
            last = offset.x;
            sum += offset.x;
        }
        Assert.That(sum, Is.EqualTo(0f).Within(0.001f));
    }

    [TestCase(-1, 3)]
    [TestCase(0, 0)]
    [TestCase(3, 3)]
    public void RowLayout_RejectsInvalidIndexOrCount(int index, int count)
    {
        Assert.That(PhysicalCardPlacement.TryGetRowOffset(TabletopAnchorRole.SeatOneEnergy,
            index, count, out var offset), Is.False);
        Assert.That(offset, Is.EqualTo(Vector3.zero));
    }
}
#endif
