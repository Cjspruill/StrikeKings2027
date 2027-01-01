#if UNITY_EDITOR
using System;
using System.Linq;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;

public sealed class PhysicalActionResolutionViewTests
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
        public PhysicalActionResolutionView Resolution { get; }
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
            Resolution = Layout.gameObject.AddComponent<PhysicalActionResolutionView>();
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
            if (Resolution != null) Resolution.ClearOwnedVisuals();
            if (View != null) View.ClearOwnedViews();
            if (Host != null) Host.TryStopMatch();
            UnityEngine.Object.DestroyImmediate(hostObject);
            UnityEngine.Object.DestroyImmediate(Layout.gameObject);
            UnityEngine.Object.DestroyImmediate(Template.gameObject);
            UnityEngine.Object.DestroyImmediate(definition);
        }
    }

    [Test]
    public void PassiveBaselineDoesNotReplayOrAdvanceHost()
    {
        using var s = new Scope();
        s.Start();
        s.Register();
        var frame = s.Capture();
        var ticks = s.Host.FrameTickCount;
        var events = s.Controller.GameplayEventCount;
        Assert.That(s.Resolution.RefreshNow(0), Is.True);
        Assert.That(s.Resolution.AppliedFrame, Is.SameAs(frame));
        Assert.That(s.Resolution.CueCount, Is.Zero);
        Assert.That(s.Resolution.ActiveMotionCount, Is.Zero);
        Assert.That(s.Resolution.FirstDie, Is.Null);
        Assert.That(s.Resolution.RefreshNow(1), Is.True);
        Assert.That(s.Host.FrameTickCount, Is.EqualTo(ticks));
        Assert.That(s.Controller.GameplayEventCount, Is.EqualTo(events));
        Assert.That(s.Driver.OwnsInput, Is.False);
    }

    [Test]
    public void ConfirmedDiscardMovesOriginalMeshNotAuthoritativeRoot()
    {
        using var s = new Scope();
        s.Start();
        var id = s.Register();
        s.Capture();
        s.Resolution.RefreshNow(0);
        var card = s.Find(id, TabletopAnchorRole.SeatOneEnergy);
        var binding = card.CurrentBinding;
        var geometry = card.transform.Find("Geometry");
        Assert.That(geometry, Is.Not.Null);
        var rest = geometry.localPosition;
        var previous = card.transform.position;
        s.Move(id, CardZone.Energy, CardZone.DiscardPile);
        s.Capture();
        var discard = s.Find(id, TabletopAnchorRole.SeatOneDiscard);
        var destination = discard.transform.position;
        Assert.That(discard, Is.SameAs(card));
        Assert.That(Vector3.Distance(previous, destination), Is.GreaterThan(0.1f));
        Assert.That(s.Resolution.RefreshNow(0.1), Is.True);
        Assert.That(s.Resolution.ActiveMotionCount, Is.EqualTo(1));
        Assert.That(card.transform.position, Is.EqualTo(destination));
        Assert.That(card.CurrentBinding, Is.SameAs(binding));
        Assert.That(Vector3.Distance(geometry.localPosition, rest), Is.GreaterThan(0.1f));
        Assert.That(s.Resolution.RefreshNow(0.2), Is.True);
        Assert.That(s.Resolution.ActiveMotionCount, Is.EqualTo(1));
        Assert.That(s.Resolution.RefreshNow(0.5), Is.True);
        Assert.That(s.Resolution.ActiveMotionCount, Is.Zero);
        Assert.That(card.transform.position, Is.EqualTo(destination));
        Assert.That(geometry.localPosition, Is.EqualTo(rest));
    }

    [Test]
    public void UnknownDepartureDoesNotInventDiscardMotion()
    {
        using var s = new Scope();
        s.Start();
        var id = s.Register();
        s.Capture();
        s.Resolution.RefreshNow(0);
        s.Move(id, CardZone.Energy, CardZone.DrawPile);
        s.Capture();
        Assert.That(s.Resolution.RefreshNow(0.1), Is.True);
        Assert.That(s.Resolution.ActiveMotionCount, Is.Zero);
        Assert.That(s.View.TryGetView(id, out _), Is.False);
    }

    [Test]
    public void DisableRestoresInFlightMeshAndReenableBaselines()
    {
        using var s = new Scope();
        s.Start();
        s.Capture();
        s.Resolution.RefreshNow(0);
        var id = s.Register();
        s.Capture();
        s.Resolution.RefreshNow(0.1);
        Assert.That(s.Resolution.ActiveMotionCount, Is.EqualTo(1));
        var card = s.Find(id, TabletopAnchorRole.SeatOneEnergy);
        var geometry = card.transform.Find("Geometry");
        var lifted = geometry.localPosition;
        s.Resolution.SetRenderResolution(false);
        Assert.That(Vector3.Distance(geometry.localPosition, lifted), Is.GreaterThan(0.1f));
        Assert.That(s.Resolution.ActiveMotionCount, Is.Zero);
        Assert.That(s.Resolution.AppliedFrame, Is.Null);
        Assert.That(card.CurrentBinding, Is.Not.Null);
        s.Resolution.SetRenderResolution(true);
        Assert.That(s.Resolution.RefreshNow(0.2), Is.True);
        Assert.That(s.Resolution.ActiveMotionCount, Is.Zero);
        Assert.That(s.Resolution.CueCount, Is.Zero);
    }
}
#endif
