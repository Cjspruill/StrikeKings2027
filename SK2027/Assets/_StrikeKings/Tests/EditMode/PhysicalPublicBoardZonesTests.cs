#if UNITY_EDITOR
using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;

public sealed class PhysicalPublicBoardZonesTests
{
    private sealed class Scope : IDisposable
    {
        private readonly GameObject hostObject;
        private readonly ReleaseMatchContent content;
        private readonly EnergyCardData definition;
        private int nextId = int.MaxValue - 100;
        public ReleaseMatchSceneHost Host { get; }
        public PresentationLifecycleDriver Driver { get; }
        public TabletopLayout Layout { get; }
        public PhysicalCardView Template { get; }
        public PhysicalEnergyBoardView View { get; }
        public MatchController Controller => Host.OwnedSession.Session.Controller;

        public Scope(bool enablePublic = true)
        {
            hostObject = new GameObject("Public board host");
            Host = hostObject.AddComponent<ReleaseMatchSceneHost>();
            Driver = hostObject.AddComponent<PresentationLifecycleDriver>();
            content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Layout = TabletopPreviewMenu.CreateHierarchy();
            Template = PhysicalCardPreviewMenu.CreateHierarchy();
            View = Layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
            definition = ScriptableObject.CreateInstance<EnergyCardData>();
            Assert.That(content, Is.Not.Null);
            Assert.That(View.TryConfigure(Driver, Layout, Template), Is.True);
            View.SetRenderPublicZones(enablePublic);
        }

        public void Start()
        {
            nextId = int.MaxValue - 100;
            Assert.That(Host.TryStartMatch(content, new ReleaseSceneLaunchOptions()), Is.True, Host.LastError);
        }

        public PresentationFrame Capture()
        {
            var frame = Driver.RefreshNow();
            Assert.That(frame, Is.Not.Null);
            Assert.That(View.ReconcileNow(), Is.True);
            Assert.That(View.AppliedFrame, Is.SameAs(frame));
            return frame;
        }

        public PresentationCardIdentity Register(CardZone zone, bool second = false)
        {
            var owner = second ? Controller.PlayerTwo : Controller.PlayerOne;
            var card = new CardInstance(nextId++, owner.PlayerId, definition);
            Controller.ZoneManager.RegisterCard(card, zone);
            return new PresentationCardIdentity(Controller.MatchId, card.InstanceId);
        }

        public void Move(int id, CardZone from, CardZone to)
            => Assert.That(Controller.ZoneManager.TryTransferCard(id, from, to), Is.True);

        public PhysicalCardView Find(TabletopAnchorRole role, int index = 0)
        {
            Assert.That(View.TryGetPublicZoneCard(role, index, out var card), Is.True);
            Assert.That(Layout.TryGetAnchor(role, out var anchor), Is.True);
            Assert.That(card.transform.parent, Is.SameAs(anchor));
            return card;
        }

        public int Count(TabletopAnchorRole role)
        {
            Assert.That(View.TryGetPublicZoneCount(role, out var value), Is.True);
            return value;
        }

        public TextMesh Label(TabletopAnchorRole role)
        {
            Assert.That(Layout.TryGetAnchor(role, out var anchor), Is.True);
            var label = anchor.Find("Public Count Label");
            Assert.That(label, Is.Not.Null);
            return label.GetComponent<TextMesh>();
        }

        public void Dispose()
        {
            if (View != null) View.ClearOwnedViews();
            if (Host != null) Host.TryStopMatch();
            UnityEngine.Object.DestroyImmediate(hostObject);
            UnityEngine.Object.DestroyImmediate(Layout.gameObject);
            UnityEngine.Object.DestroyImmediate(Template.gameObject);
            UnityEngine.Object.DestroyImmediate(definition);
        }
    }

    private static void AssertAnonymous(PhysicalCardView card)
    {
        var binding = card.CurrentBinding;
        Assert.That(binding, Is.Not.Null);
        Assert.That(card.Face, Is.EqualTo(PhysicalCardFace.Concealed));
        Assert.That(card.RuntimeIdentity(binding), Is.Null);
        Assert.That(card.CatalogId(binding), Is.Null);
        Assert.That(card.DisplayName(binding), Is.Null);
        Assert.That(card.GetComponentInChildren<TextMesh>(true).text, Is.Empty);
        Assert.That(card.transform.Find("Geometry/Front").gameObject.activeSelf, Is.False);
        Assert.That(card.transform.Find("Geometry/Back").gameObject.activeSelf, Is.True);
    }

    [Test]
    public void OptIn_LeavesExistingEnergyOnlyBehaviorUnchangedUntilEnabled()
    {
        using var s = new Scope(false);
        s.Start();
        var energy = s.Register(CardZone.Energy);
        var before = s.Capture();
        Assert.That(s.View.PublicZonesCurrent, Is.False);
        Assert.That(s.View.TryGetPublicZoneCard(TabletopAnchorRole.SeatOneFighter, 0, out _), Is.False);
        Assert.That(s.View.PublicZoneVisualCount, Is.Zero);
        Assert.That(s.View.TryGetView(energy, out var old), Is.True);
        s.View.SetRenderPublicZones(true);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(s.View.PublicZonesCurrent, Is.True);
        Assert.That(s.View.TryGetView(energy, out var same), Is.True);
        Assert.That(same, Is.SameAs(old));
        Assert.That(s.View.RenderedCardCount, Is.EqualTo(before.Board.PlayerOne.AvailableEnergy +
            before.Board.PlayerTwo.AvailableEnergy));
    }

    [Test]
    public void FighterCatalogCards_UseCorrectSeatAndNoRuntimeIdentity()
    {
        using var s = new Scope();
        s.Start();
        var frame = s.Capture();
        var one = s.Find(TabletopAnchorRole.SeatOneFighter);
        var two = s.Find(TabletopAnchorRole.SeatTwoFighter);
        Assert.That(one, Is.Not.SameAs(two));
        Assert.That(one.Face, Is.EqualTo(PhysicalCardFace.CatalogFace));
        Assert.That(two.Face, Is.EqualTo(PhysicalCardFace.CatalogFace));
        Assert.That(one.CatalogId(one.CurrentBinding), Is.EqualTo(frame.Board.PlayerOne.PublicState.FighterId));
        Assert.That(two.CatalogId(two.CurrentBinding), Is.EqualTo(frame.Board.PlayerTwo.PublicState.FighterId));
        Assert.That(one.DisplayName(one.CurrentBinding), Is.EqualTo(frame.Board.PlayerOne.PublicState.FighterName));
        Assert.That(two.DisplayName(two.CurrentBinding), Is.EqualTo(frame.Board.PlayerTwo.PublicState.FighterName));
        Assert.That(one.RuntimeIdentity(one.CurrentBinding), Is.Null);
        Assert.That(two.RuntimeIdentity(two.CurrentBinding), Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Hands_RenderExactNumberOfAnonymousBacks(bool second)
    {
        using var s = new Scope();
        s.Start();
        var frame = s.Capture();
        var role = second ? TabletopAnchorRole.SeatTwoHand : TabletopAnchorRole.SeatOneHand;
        int count = second ? frame.Board.PlayerTwo.PublicState.HandCount : frame.Board.PlayerOne.PublicState.HandCount;
        Assert.That(count, Is.GreaterThan(0));
        Assert.That(s.Count(role), Is.EqualTo(count));
        for (int i = 0; i < count; i++) AssertAnonymous(s.Find(role, i));
        Assert.That(s.View.TryGetPublicZoneCard(role, count, out _), Is.False);
        Assert.That(s.Label(role).text, Is.EqualTo("Hand " + count));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Deck_UsesBoundedAnonymousLayersAndExactCount(bool second)
    {
        using var s = new Scope();
        s.Start();
        var frame = s.Capture();
        var role = second ? TabletopAnchorRole.SeatTwoDeck : TabletopAnchorRole.SeatOneDeck;
        int count = second ? frame.Board.PlayerTwo.PublicState.DeckCount : frame.Board.PlayerOne.PublicState.DeckCount;
        Assert.That(count, Is.GreaterThan(6));
        Assert.That(s.Count(role), Is.EqualTo(count));
        var first = s.Find(role);
        var last = s.Find(role, 5);
        AssertAnonymous(first);
        AssertAnonymous(last);
        Assert.That(last.transform.localPosition.y, Is.GreaterThan(first.transform.localPosition.y));
        Assert.That(s.View.TryGetPublicZoneCard(role, 6, out _), Is.False);
        Assert.That(s.Label(role).text, Is.EqualTo("Deck " + count));
    }

    [Test]
    public void Discard_MixedAnonymousAndObservedEnergyUsesOneSharedStack()
    {
        using var s = new Scope();
        s.Start();
        var known = s.Register(CardZone.Energy);
        var unseen = s.Register(CardZone.DiscardPile);
        s.Capture();
        Assert.That(s.View.TryGetView(known, out var energy), Is.True);
        var binding = energy.CurrentBinding;
        s.Move(known.InstanceId, CardZone.Energy, CardZone.DiscardPile);
        var frame = s.Capture();
        var role = TabletopAnchorRole.SeatOneDiscard;
        int count = frame.Board.PlayerOne.PublicState.DiscardCount;
        int anonymous = Mathf.Min(6, count - 1);
        Assert.That(frame.Board.PlayerOne.ObservedDiscardEnergyCards.Single().Identity, Is.EqualTo(known));
        Assert.That(s.Count(role), Is.EqualTo(count));
        Assert.That(s.Label(role).text, Is.EqualTo("Discard " + count));
        for (int i = 0; i < anonymous; i++)
        {
            var back = s.Find(role, i);
            AssertAnonymous(back);
            Assert.That(back.transform.localPosition.y, Is.LessThan(energy.transform.localPosition.y));
        }
        Assert.That(s.View.TryGetPublicZoneCard(role, anonymous, out _), Is.False);
        Assert.That(s.View.TryGetView(known, out var moved), Is.True);
        Assert.That(moved, Is.SameAs(energy));
        Assert.That(moved.CurrentBinding, Is.SameAs(binding));
        Assert.That(s.View.TryGetView(unseen, out _), Is.False);
        Assert.That(s.Layout.TryGetAnchor(role, out var anchor), Is.True);
        Assert.That(anchor.GetComponentsInChildren<PhysicalCardView>().Length, Is.EqualTo(anonymous + 1));
    }

    [Test]
    public void LargeDiscard_HidesUnobservedIdentitiesAndCapsOnlyTheVisualLayers()
    {
        using var s = new Scope();
        s.Start();
        for (int i = 0; i < 9; i++) s.Register(CardZone.DiscardPile, second: true);
        var frame = s.Capture();
        var role = TabletopAnchorRole.SeatTwoDiscard;
        Assert.That(frame.Board.PlayerTwo.ObservedDiscardEnergyCards, Is.Empty);
        Assert.That(s.Count(role), Is.EqualTo(frame.Board.PlayerTwo.PublicState.DiscardCount));
        Assert.That(s.Count(role), Is.GreaterThanOrEqualTo(9));
        for (int i = 0; i < 6; i++) AssertAnonymous(s.Find(role, i));
        Assert.That(s.View.TryGetPublicZoneCard(role, 6, out _), Is.False);
        Assert.That(s.Label(role).text, Is.EqualTo("Discard " + s.Count(role)));
    }

    [Test]
    public void DrawAndDiscard_ReconcilesCountsWithoutRevealingActualCard()
    {
        using var s = new Scope();
        s.Start();
        var before = s.Capture();
        var card = s.Controller.PlayerOne.GetCardsInZone(CardZone.DrawPile).First();
        var hiddenIdentity = new PresentationCardIdentity(before.Board.MatchId, card.InstanceId);
        var existing = s.Find(TabletopAnchorRole.SeatOneHand);
        s.Move(card.InstanceId, CardZone.DrawPile, CardZone.Hand);
        s.Capture();
        Assert.That(s.Count(TabletopAnchorRole.SeatOneHand), Is.EqualTo(before.Board.PlayerOne.PublicState.HandCount + 1));
        Assert.That(s.Count(TabletopAnchorRole.SeatOneDeck), Is.EqualTo(before.Board.PlayerOne.PublicState.DeckCount - 1));
        Assert.That(s.Find(TabletopAnchorRole.SeatOneHand), Is.SameAs(existing));
        AssertAnonymous(s.Find(TabletopAnchorRole.SeatOneHand, before.Board.PlayerOne.PublicState.HandCount));
        Assert.That(s.View.TryGetView(hiddenIdentity, out _), Is.False);
        s.Move(card.InstanceId, CardZone.Hand, CardZone.DiscardPile);
        var after = s.Capture();
        Assert.That(s.Count(TabletopAnchorRole.SeatOneHand), Is.EqualTo(before.Board.PlayerOne.PublicState.HandCount));
        Assert.That(s.Count(TabletopAnchorRole.SeatOneDiscard), Is.EqualTo(before.Board.PlayerOne.PublicState.DiscardCount + 1));
        Assert.That(after.Board.PlayerOne.ObservedDiscardEnergyCards, Is.Empty);
        Assert.That(s.View.TryGetView(hiddenIdentity, out _), Is.False);
    }

    [Test]
    public void EmptyDiscard_RetiresAllItsBacksButKeepsExactZeroCount()
    {
        using var s = new Scope();
        s.Start();
        s.Register(CardZone.DiscardPile);
        s.Capture();
        var first = s.Find(TabletopAnchorRole.SeatOneDiscard);
        foreach (var card in s.Controller.PlayerOne.GetCardsInZone(CardZone.DiscardPile).ToArray())
            s.Move(card.InstanceId, CardZone.DiscardPile, CardZone.DrawPile);
        s.Capture();
        Assert.That(s.Count(TabletopAnchorRole.SeatOneDiscard), Is.Zero);
        Assert.That(s.View.TryGetPublicZoneCard(TabletopAnchorRole.SeatOneDiscard, 0, out _), Is.False);
        Assert.That(first == null, Is.True);
        Assert.That(s.Label(TabletopAnchorRole.SeatOneDiscard).text, Is.EqualTo("Discard 0"));
    }

    [Test]
    public void RepeatedFrames_DoNotRecreatePublicViewsLabelsOrTickGameplay()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        var card = s.Find(TabletopAnchorRole.SeatOneFighter);
        var label = s.Label(TabletopAnchorRole.SeatOneDeck);
        int visuals = s.View.PublicZoneVisualCount;
        var ticks = s.Host.FrameTickCount;
        var events = s.Controller.GameplayEventCount;
        Assert.That(s.View.ReconcileNow(), Is.True);
        s.Capture();
        Assert.That(s.Find(TabletopAnchorRole.SeatOneFighter), Is.SameAs(card));
        Assert.That(s.Label(TabletopAnchorRole.SeatOneDeck), Is.SameAs(label));
        Assert.That(s.View.PublicZoneVisualCount, Is.EqualTo(visuals));
        Assert.That(s.Host.FrameTickCount, Is.EqualTo(ticks));
        Assert.That(s.Controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(s.Driver.OwnsInput, Is.False);
    }

    [Test]
    public void PublicOptOut_RetiresAnonymousAndCatalogViewsButPreservesEnergy()
    {
        using var s = new Scope();
        s.Start();
        var id = s.Register(CardZone.Energy);
        s.Capture();
        var hand = s.Find(TabletopAnchorRole.SeatOneHand);
        Assert.That(s.View.TryGetView(id, out var energy), Is.True);
        s.View.SetRenderPublicZones(false);
        Assert.That(hand == null, Is.True);
        Assert.That(s.View.PublicZoneVisualCount, Is.Zero);
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(s.View.TryGetView(id, out var retained), Is.True);
        Assert.That(retained, Is.SameAs(energy));
        Assert.That(s.View.TryGetPublicZoneCount(TabletopAnchorRole.SeatOneHand, out _), Is.False);
    }

    [Test]
    public void FocusResync_RemakesPublicViewsWithoutExposingOldBindings()
    {
        using var s = new Scope();
        s.Start();
        var first = s.Capture();
        var hand = s.Find(TabletopAnchorRole.SeatOneHand);
        var old = hand.CurrentBinding;
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.View.ReconcileNow(), Is.False);
        Assert.That(s.View.PublicZoneVisualCount, Is.Zero);
        Assert.That(s.View.TryGetPublicZoneCard(TabletopAnchorRole.SeatOneHand, 0, out _), Is.False);
        s.Driver.SetPresentationFocus(true);
        var after = s.Capture();
        Assert.That(after.Generation, Is.Not.SameAs(first.Generation));
        var fresh = s.Find(TabletopAnchorRole.SeatOneHand);
        Assert.That(fresh.CurrentBinding, Is.Not.SameAs(old));
        AssertAnonymous(fresh);
    }

    [Test]
    public void EnergyCountUpdatesAlongsidePhysicalCardsWithoutDuplication()
    {
        using var s = new Scope();
        s.Start();
        var before = s.Capture();
        var id = s.Register(CardZone.Energy);
        s.Capture();
        Assert.That(s.Count(TabletopAnchorRole.SeatOneEnergy), Is.EqualTo(before.Board.PlayerOne.AvailableEnergy + 1));
        Assert.That(s.Label(TabletopAnchorRole.SeatOneEnergy).text, Is.EqualTo("Energy " + s.Count(TabletopAnchorRole.SeatOneEnergy)));
        Assert.That(s.View.TryGetView(id, out _), Is.True);
        Assert.That(s.View.TryGetPublicZoneCard(TabletopAnchorRole.SeatOneEnergy, 0, out _), Is.False);
    }

    [Test]
    public void Stop_ClearsOwnedPublicCardsLabelsAndCountsWithoutAffectingOtherObjects()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        var fighter = s.Find(TabletopAnchorRole.SeatOneFighter);
        var label = s.Label(TabletopAnchorRole.SeatOneHand);
        var unrelated = new GameObject("Unrelated scene object");
        unrelated.transform.SetParent(s.Layout.transform, false);
        Assert.That(s.Host.TryStopMatch(), Is.True, s.Host.LastError);
        Assert.That(s.View.ReconcileNow(), Is.False);
        Assert.That(fighter == null, Is.True);
        Assert.That(label == null, Is.True);
        Assert.That(unrelated != null, Is.True);
        Assert.That(s.View.PublicZoneVisualCount, Is.Zero);
        Assert.That(s.View.TryGetPublicZoneCount(TabletopAnchorRole.SeatOneHand, out _), Is.False);
    }

}
#endif
