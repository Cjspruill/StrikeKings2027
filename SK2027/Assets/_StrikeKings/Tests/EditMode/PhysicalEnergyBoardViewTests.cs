#if UNITY_EDITOR
using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;

public sealed class PhysicalEnergyBoardViewTests
{
    private sealed class Scope : IDisposable
    {
        private readonly GameObject hostObject;
        public ReleaseMatchSceneHost Host { get; }
        public PresentationLifecycleDriver Driver { get; }
        public ReleaseMatchContent Content { get; }
        public TabletopLayout Layout { get; }
        public PhysicalCardView Template { get; }
        public PhysicalEnergyBoardView View { get; }
        private readonly EnergyCardData definition;
        private int nextId = int.MaxValue - 100;

        public Scope()
        {
            hostObject = new GameObject("Energy presentation host");
            Host = hostObject.AddComponent<ReleaseMatchSceneHost>();
            Driver = hostObject.AddComponent<PresentationLifecycleDriver>();
            Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
            Layout = TabletopPreviewMenu.CreateHierarchy();
            Template = PhysicalCardPreviewMenu.CreateHierarchy();
            View = Layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
            definition = ScriptableObject.CreateInstance<EnergyCardData>();
            Assert.That(Content, Is.Not.Null);
            Assert.That(View.TryConfigure(Driver, Layout, Template), Is.True);
        }

        public MatchController Controller => Host.OwnedSession.Session.Controller;
        public void Start()
        {
            nextId = int.MaxValue - 100;
            Assert.That(Host.TryStartMatch(Content, new ReleaseSceneLaunchOptions()), Is.True, Host.LastError);
        }

        public PresentationCardIdentity Register(bool second = false, CardZone zone = CardZone.Energy)
        {
            var owner = second ? Controller.PlayerTwo : Controller.PlayerOne;
            var card = new CardInstance(nextId++, owner.PlayerId, definition);
            Controller.ZoneManager.RegisterCard(card, zone);
            return new PresentationCardIdentity(Controller.MatchId, card.InstanceId);
        }

        public void Move(PresentationCardIdentity id, CardZone from, CardZone to)
        {
            Assert.That(Controller.ZoneManager.TryTransferCard(id.InstanceId, from, to), Is.True);
        }

        public PresentationFrame Capture()
        {
            var frame = Driver.RefreshNow();
            Assert.That(frame, Is.Not.Null);
            Assert.That(View.ReconcileNow(), Is.True);
            Assert.That(View.AppliedFrame, Is.SameAs(frame));
            return frame;
        }

        public PhysicalCardView Find(PresentationCardIdentity id, TabletopAnchorRole role)
        {
            Assert.That(View.TryGetView(id, out var card), Is.True);
            Assert.That(Layout.TryGetAnchor(role, out var anchor), Is.True);
            Assert.That(card.transform.parent, Is.SameAs(anchor));
            Assert.That(card.RuntimeIdentity(card.CurrentBinding), Is.EqualTo(id));
            return card;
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

    [Test]
    public void Idle_DoesNotStartHostOrRenderCards()
    {
        using var s = new Scope();
        Assert.That(s.View.ReconcileNow(), Is.False);
        Assert.That(s.Host.HasSession, Is.False);
        Assert.That(s.View.AppliedFrame, Is.Null);
        Assert.That(s.View.RenderedCardCount, Is.Zero);
    }

    [Test]
    public void BothSeats_InitialCaptureCreatesOneViewForEachPublicEnergyIdentity()
    {
        using var s = new Scope();
        s.Start();
        var a = s.Register();
        var b = s.Register(second: true);
        var frame = s.Capture();
        Assert.That(frame.RequiresBoardResync, Is.True);
        var one = s.Find(a, TabletopAnchorRole.SeatOneEnergy);
        var two = s.Find(b, TabletopAnchorRole.SeatTwoEnergy);
        Assert.That(one, Is.Not.SameAs(two));
        Assert.That(s.View.RenderedCardCount, Is.EqualTo(frame.Board.PlayerOne.AvailableEnergy +
            frame.Board.PlayerTwo.AvailableEnergy));
        Assert.That(frame.Board.PlayerOne.ObservedDiscardEnergyCards, Is.Empty);
        Assert.That(frame.Board.PlayerTwo.ObservedDiscardEnergyCards, Is.Empty);
    }

    [Test]
    public void RepeatedAndFreshFrames_ReusesSameViewAndDoesNotTickHost()
    {
        using var s = new Scope();
        s.Start();
        var id = s.Register();
        var frame = s.Capture();
        var view = s.Find(id, TabletopAnchorRole.SeatOneEnergy);
        var token = view.CurrentBinding;
        var ticks = s.Host.FrameTickCount;
        var events = s.Controller.GameplayEventCount;
        Assert.That(s.View.ReconcileNow(), Is.True);
        Assert.That(s.View.AppliedFrame, Is.SameAs(frame));
        s.Capture();
        Assert.That(s.Find(id, TabletopAnchorRole.SeatOneEnergy), Is.SameAs(view));
        Assert.That(view.CurrentBinding, Is.SameAs(token));
        Assert.That(s.Host.FrameTickCount, Is.EqualTo(ticks));
        Assert.That(s.Controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(s.Host.FrameInputDispatchCount, Is.Zero);
        Assert.That(s.Driver.OwnsInput, Is.False);
    }

    [Test]
    public void ConfirmedDiscard_RetainsExactViewWhileLeavingAvailableEnergy()
    {
        using var s = new Scope();
        s.Start();
        var spent = s.Register();
        var retained = s.Register();
        var before = s.Capture();
        var view = s.Find(spent, TabletopAnchorRole.SeatOneEnergy);
        var token = view.CurrentBinding;
        s.Move(spent, CardZone.Energy, CardZone.DiscardPile);
        var after = s.Capture();
        Assert.That(after.Board.PlayerOne.AvailableEnergy, Is.EqualTo(before.Board.PlayerOne.AvailableEnergy - 1));
        Assert.That(after.Board.PlayerOne.ObservedDiscardEnergyCards.Single().Identity, Is.EqualTo(spent));
        Assert.That(after.Board.PlayerOne.ObservedDiscardEnergyCards.Single().Zone, Is.EqualTo(PresentationZone.DeckAndDiscard));
        Assert.That(after.Energy.Left.Single().Identity, Is.EqualTo(spent));
        Assert.That(s.Find(spent, TabletopAnchorRole.SeatOneDiscard), Is.SameAs(view));
        Assert.That(view.CurrentBinding, Is.SameAs(token));
        s.Find(retained, TabletopAnchorRole.SeatOneEnergy);
        s.Capture();
        Assert.That(s.Find(spent, TabletopAnchorRole.SeatOneDiscard), Is.SameAs(view));
    }

    [Test]
    public void UnknownDiscard_IsNotExposedEvenWhenItIsAnEnergyCard()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        var unseen = s.Register(zone: CardZone.DiscardPile);
        var observed = s.Register(second: true);
        s.Capture();
        s.Move(observed, CardZone.Energy, CardZone.DiscardPile);
        var frame = s.Capture();
        Assert.That(frame.Board.PlayerOne.ObservedDiscardEnergyCards, Is.Empty);
        Assert.That(frame.Board.PlayerTwo.ObservedDiscardEnergyCards.Single().Identity, Is.EqualTo(observed));
        Assert.That(s.View.TryGetView(unseen, out _), Is.False);
        s.Find(observed, TabletopAnchorRole.SeatTwoDiscard);
    }

    [Test]
    public void DepartureWithoutDiscardEvidence_RemovesViewRatherThanInventingDestination()
    {
        using var s = new Scope();
        s.Start();
        var id = s.Register();
        s.Capture();
        s.Find(id, TabletopAnchorRole.SeatOneEnergy);
        s.Move(id, CardZone.Energy, CardZone.DrawPile);
        var frame = s.Capture();
        Assert.That(frame.Energy.Left.Single().Identity, Is.EqualTo(id));
        Assert.That(frame.Board.PlayerOne.ObservedDiscardEnergyCards, Is.Empty);
        Assert.That(s.View.TryGetView(id, out _), Is.False);
    }

    [Test]
    public void KnownDiscardLeavesForHiddenZone_LosesKnowledgeUntilActuallyPlacedAgain()
    {
        using var s = new Scope();
        s.Start();
        var id = s.Register();
        s.Capture();
        s.Move(id, CardZone.Energy, CardZone.DiscardPile);
        s.Capture();
        s.Find(id, TabletopAnchorRole.SeatOneDiscard);
        s.Move(id, CardZone.DiscardPile, CardZone.DrawPile);
        var hidden = s.Capture();
        Assert.That(hidden.Board.PlayerOne.ObservedDiscardEnergyCards, Is.Empty);
        Assert.That(s.View.TryGetView(id, out _), Is.False);
        s.Move(id, CardZone.DrawPile, CardZone.DiscardPile);
        Assert.That(s.Capture().Board.PlayerOne.ObservedDiscardEnergyCards, Is.Empty);
        Assert.That(s.View.TryGetView(id, out _), Is.False);
        s.Move(id, CardZone.DiscardPile, CardZone.Energy);
        s.Capture();
        s.Find(id, TabletopAnchorRole.SeatOneEnergy);
    }

    [Test]
    public void TwoObservedDiscards_AreStackedAtDistinctHeights()
    {
        using var s = new Scope();
        s.Start();
        var one = s.Register();
        var two = s.Register();
        s.Capture();
        s.Move(one, CardZone.Energy, CardZone.DiscardPile);
        s.Move(two, CardZone.Energy, CardZone.DiscardPile);
        s.Capture();
        var a = s.Find(one, TabletopAnchorRole.SeatOneDiscard);
        var b = s.Find(two, TabletopAnchorRole.SeatOneDiscard);
        Assert.That(b.transform.localPosition.y, Is.GreaterThan(a.transform.localPosition.y));
    }

    [Test]
    public void FocusResync_RebuildsEnergyAndForgetsObservedDiscardHistory()
    {
        using var s = new Scope();
        s.Start();
        var spent = s.Register();
        var retained = s.Register();
        s.Capture();
        s.Move(spent, CardZone.Energy, CardZone.DiscardPile);
        var old = s.Capture();
        var oldView = s.Find(retained, TabletopAnchorRole.SeatOneEnergy);
        s.Driver.SetPresentationFocus(false);
        Assert.That(s.View.ReconcileNow(), Is.False);
        Assert.That(s.View.RenderedCardCount, Is.Zero);
        s.Driver.SetPresentationFocus(true);
        var next = s.Capture();
        Assert.That(next.Generation, Is.Not.SameAs(old.Generation));
        Assert.That(next.Board.PlayerOne.ObservedDiscardEnergyCards, Is.Empty);
        Assert.That(s.View.TryGetView(spent, out _), Is.False);
        Assert.That(s.Find(retained, TabletopAnchorRole.SeatOneEnergy), Is.Not.SameAs(oldView));
    }

    [Test]
    public void Rematch_CannotInheritCardIdentitiesOrDiscardKnowledge()
    {
        using var s = new Scope();
        s.Start();
        var old = s.Register();
        s.Capture();
        s.Move(old, CardZone.Energy, CardZone.DiscardPile);
        s.Capture();
        Assert.That(s.Host.TryStopMatch(), Is.True, s.Host.LastError);
        Assert.That(s.View.ReconcileNow(), Is.False);
        Assert.That(s.View.RenderedCardCount, Is.Zero);
        s.Start();
        var next = s.Register();
        Assert.That(next.InstanceId, Is.EqualTo(old.InstanceId));
        s.Capture();
        Assert.That(s.View.TryGetView(old, out _), Is.False);
        Assert.That(s.Find(next, TabletopAnchorRole.SeatOneEnergy), Is.Not.Null);
        Assert.That(s.View.AppliedFrame.Board.PlayerOne.ObservedDiscardEnergyCards, Is.Empty);
    }

    [Test]
    public void NewDriverFrame_RevokesAppliedFrameUntilReconciled()
    {
        using var s = new Scope();
        s.Start();
        var id = s.Register();
        s.Capture();
        Assert.That(s.Driver.RefreshNow(), Is.Not.Null);
        Assert.That(s.View.AppliedFrame, Is.Null);
        Assert.That(s.View.TryGetView(id, out _), Is.False);
        Assert.That(s.View.ReconcileNow(), Is.True);
        s.Find(id, TabletopAnchorRole.SeatOneEnergy);
    }

    [Test]
    public void SkippedConsumerFrame_ReconcilesActualCurrentMembership()
    {
        using var s = new Scope();
        s.Start();
        var id = s.Register();
        s.Capture();
        var original = s.Find(id, TabletopAnchorRole.SeatOneEnergy);
        s.Move(id, CardZone.Energy, CardZone.DiscardPile);
        s.Driver.RefreshNow(); // Consumer misses this capture.
        s.Capture();
        Assert.That(s.Find(id, TabletopAnchorRole.SeatOneDiscard), Is.SameAs(original));
    }

    [Test]
    public void InvalidLayout_ClearsOnlyOwnedViews()
    {
        using var s = new Scope();
        s.Start();
        var id = s.Register();
        s.Capture();
        var owned = s.Find(id, TabletopAnchorRole.SeatOneEnergy);
        var unrelated = PhysicalCardPreviewMenu.CreateHierarchy();
        unrelated.transform.SetParent(s.Layout.transform, false);
        Assert.That(s.Layout.TryGetAnchor(TabletopAnchorRole.Dice, out var dice), Is.True);
        UnityEngine.Object.DestroyImmediate(dice.gameObject);
        Assert.That(s.View.ReconcileNow(), Is.False);
        Assert.That(owned == null, Is.True);
        Assert.That(unrelated != null, Is.True);
    }
}
#endif
