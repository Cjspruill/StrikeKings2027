#if UNITY_EDITOR
using System;
using NUnit.Framework;
using StrikeKings.Core;
using StrikeKings.Infrastructure;
using StrikeKings.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

public sealed class TabletopFighterBinderViewTests
{
    private sealed class Scope : IDisposable
    {
        private readonly InputTestFixture input = new InputTestFixture();
        public readonly GameObject Root;
        public readonly ReleaseMatchSceneHost Host;
        public readonly PresentationLifecycleDriver Driver;
        public readonly TabletopLayout Layout;
        public readonly PhysicalCardView Template;
        public readonly PhysicalEnergyBoardView Board;
        public readonly TabletopFrontEndComposition Composition;
        public readonly TabletopFighterBinderView Binder;
        public readonly Mouse Mouse;
        public readonly Keyboard Keyboard;
        public readonly Gamepad Gamepad;
        public readonly ReleaseMatchContent Content;

        public Scope()
        {
            input.Setup();
            try
            {
                Keyboard = InputSystem.AddDevice<Keyboard>();
                Mouse = InputSystem.AddDevice<Mouse>();
                Gamepad = InputSystem.AddDevice<Gamepad>();
                Root = new GameObject("Strict tabletop front-end host");
                Host = Root.AddComponent<ReleaseMatchSceneHost>();
                Driver = Root.AddComponent<PresentationLifecycleDriver>();
                Content = AssetDatabase.LoadAssetAtPath<ReleaseMatchContent>(
                    "Assets/_StrikeKings/Data/ReleaseCatalog/ReleaseMatchContent.asset");
                Assert.That(Content, Is.Not.Null);
                Layout = TabletopPreviewMenu.CreateHierarchy();
                Template = PhysicalCardPreviewMenu.CreateHierarchy();
                Board = Layout.gameObject.AddComponent<PhysicalEnergyBoardView>();
                Composition = Layout.gameObject.AddComponent<TabletopFrontEndComposition>();
                Assert.That(Board.TryConfigure(Driver, Layout, Template), Is.True);
                Board.SetRenderPublicZones(true);
                Assert.That(Composition.TryConfigureContent(Content), Is.True);
                Binder = Layout.gameObject.AddComponent<TabletopFighterBinderView>();
                Assert.That(Binder.TryConfigureCardPrefab(Template), Is.True);
            }
            catch { Dispose(); throw; }
        }

        public void Start()
            => Assert.That(Host.TryStartMatch(Content, new ReleaseSceneLaunchOptions()), Is.True, Host.LastError);

        public ReleaseSceneMatchResult Stop()
        {
            Assert.That(Host.TryStopMatch(), Is.True, Host.LastError);
            Assert.That(Host.HasSession, Is.False);
            Driver.RefreshNow();
            Board.ReconcileNow();
            Assert.That(Board.AppliedFrame, Is.Null);
            Assert.That(Host.LastResult, Is.Not.Null);
            Assert.That(Composition.RefreshNow(), Is.True);
            return Host.LastResult;
        }

        public void Claim()
            => Assert.That(Driver.TryClaimInput(), Is.True);

        public TabletopFrontEndBinding OpenSetup()
        {
            Claim();
            Assert.That(Composition.RefreshNow(), Is.True);
            Assert.That(Composition.TryOpenSetup(Composition.CurrentBinding), Is.True);
            return Composition.CurrentBinding;
        }

        public void Confirm(int seat)
        {
            var setup = Composition.CurrentBinding;
            string fighter = seat == 0 ? setup.State.Setup.PlayerOneFighterId :
                setup.State.Setup.PlayerTwoFighterId;
            var token = Composition.BindFighterSeat(setup, seat);
            Assert.That(token, Is.Not.Null);
            Assert.That(Composition.TryConfirmFighter(setup, token, seat, fighter), Is.True);
        }

        public void Launch()
        {
            OpenSetup();
            Confirm(0);
            Confirm(1);
            Assert.That(Composition.TryLaunch(Composition.CurrentBinding), Is.True);
        }

        public void Dispose()
        {
            if (Binder != null) Binder.ClearOwnedVisuals();
            if (Composition != null) Composition.ClearBinding();
            if (Board != null) Board.ClearOwnedViews();
            if (Host != null) Host.TryStopMatch();
            if (Root != null) Object.DestroyImmediate(Root);
            if (Layout != null) Object.DestroyImmediate(Layout.gameObject);
            if (Template != null) Object.DestroyImmediate(Template.gameObject);
            input.TearDown();
        }
    }

    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(8, 1)]
    [TestCase(9, 1)]
    [TestCase(10, 2)]
    [TestCase(18, 2)]
    [TestCase(19, 3)]
    public void PageCapacityTracksRoster(int count, int pages)
        => Assert.That(FighterBinderPageLayout.PageCount(count), Is.EqualTo(pages));

    [Test]
    public void PageMappingUsesRosterInOrderAndLeavesUnusedSlotsEmpty()
    {
        for (int page = 0; page < 3; page++)
            for (int slot = 0; slot < 9; slot++)
            {
                int index = page * 9 + slot;
                Assert.That(FighterBinderPageLayout.TryGetRosterIndex(19, page, slot, out int actual), Is.EqualTo(index < 19));
                Assert.That(actual, Is.EqualTo(index < 19 ? index : -1));
            }
        Assert.That(FighterBinderPageLayout.TryGetRosterIndex(19, -1, 0, out _), Is.False);
        Assert.That(FighterBinderPageLayout.TryGetRosterIndex(19, 3, 0, out _), Is.False);
        Assert.That(FighterBinderPageLayout.TryGetRosterIndex(19, 0, 9, out _), Is.False);
    }

    [Test]
    public void PocketOffsetsAreThreeRowsOfThreeNonOverlappingCards()
    {
        for (int i = 0; i < 9; i++)
        {
            Assert.That(FighterBinderPageLayout.TryGetSlotOffset(i, out var offset), Is.True);
            Assert.That(offset.x, Is.EqualTo((i % 3 - 1) * FighterBinderPageLayout.ColumnPitch));
            Assert.That(offset.z, Is.EqualTo((1 - i / 3) * FighterBinderPageLayout.RowPitch));
        }
        Assert.That(FighterBinderPageLayout.ColumnPitch, Is.GreaterThan(TabletopLayoutDefinition.CardFootprint.x));
        Assert.That(FighterBinderPageLayout.RowPitch, Is.GreaterThan(TabletopLayoutDefinition.CardFootprint.y));
        Assert.That(FighterBinderPageLayout.TryGetSlotOffset(-1, out _), Is.False);
        Assert.That(FighterBinderPageLayout.TryGetSlotOffset(9, out _), Is.False);
    }

    [Test]
    public void SetupCreatesEightCatalogCardsAndNinePhysicalPockets()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        Assert.That(s.Binder.RefreshNow(), Is.True);
        var page = s.Binder.CurrentPage;
        Assert.That(page.FrontEnd, Is.SameAs(setup));
        Assert.That(page.Generation.MatchId, Is.Null);
        Assert.That(page.PageIndex, Is.Zero);
        Assert.That(page.PageCount, Is.EqualTo(1));
        Assert.That(s.Binder.PocketCount, Is.EqualTo(9));
        Assert.That(s.Binder.CardCount, Is.EqualTo(8));
        Assert.That(s.Layout.TryGetAnchor(TabletopAnchorRole.Binder, out var anchor), Is.True);
        Assert.That(s.Binder.BookRoot.parent, Is.SameAs(anchor));
        for (int i = 0; i < 9; i++)
        {
            Assert.That(s.Binder.TryGetPocket(page, i, out var pocket), Is.True);
            if (i == 8)
            {
                Assert.That(page.FighterAt(i), Is.Null);
                Assert.That(s.Binder.TryGetCard(page, i, out _), Is.False);
                continue;
            }
            var fighter = s.Composition.Fighters[i];
            Assert.That(page.FighterAt(i).FighterId, Is.EqualTo(fighter.FighterId));
            Assert.That(s.Binder.TryGetCard(page, i, out var card), Is.True);
            Assert.That(card.transform.parent, Is.SameAs(pocket));
            Assert.That(card.Face, Is.EqualTo(PhysicalCardFace.CatalogFace));
            Assert.That(card.CatalogId(card.CurrentBinding), Is.EqualTo(fighter.FighterId));
            Assert.That(card.DisplayName(card.CurrentBinding), Is.EqualTo(fighter.DisplayName));
            Assert.That(card.RuntimeIdentity(card.CurrentBinding), Is.Null);
            Assert.That(card.HandHitTargetEnabled, Is.False);
        }
        Assert.That(s.Binder.PageCanvas, Is.Not.Null);
        Assert.That(s.Composition.CurrentBinding.FirstFighterConfirmed, Is.False);
        Assert.That(s.Composition.CurrentBinding.SecondFighterConfirmed, Is.False);
        Assert.That(s.Host.HasSession, Is.False);
    }

    [Test]
    public void SinglePageBoundsAndStableRefreshDoNotChangeSetupOrCardInstances()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        Assert.That(s.Binder.RefreshNow(), Is.True);
        var page = s.Binder.CurrentPage;
        var book = s.Binder.BookRoot;
        Assert.That(s.Binder.TryGetCard(page, 0, out var card), Is.True);
        Assert.That(s.Binder.TryTurnPage(page, -1, s.Mouse), Is.False);
        Assert.That(s.Binder.TryTurnPage(page, 1, s.Mouse), Is.False);
        Assert.That(s.Binder.TryTurnPage(page, 0, s.Mouse), Is.False);
        Assert.That(s.Binder.TryTurnPage(page, 1, null), Is.False);
        Assert.That(s.Binder.RefreshNow(), Is.True);
        Assert.That(s.Binder.CurrentPage, Is.SameAs(page));
        Assert.That(s.Binder.BookRoot, Is.SameAs(book));
        Assert.That(s.Binder.TryGetCard(page, 0, out var same), Is.True);
        Assert.That(same, Is.SameAs(card));
        Assert.That(s.Composition.CurrentBinding, Is.SameAs(setup));
    }

    [Test]
    public void ChangedSetupRetiresPageTokenAndKeepsBook()
    {
        using var s = new Scope();
        var setup = s.OpenSetup();
        Assert.That(s.Binder.RefreshNow(), Is.True);
        var first = s.Binder.CurrentPage;
        var book = s.Binder.BookRoot;
        Assert.That(s.Composition.TryConfigureSetup(setup, setup.State.Setup.With(seed: 456)), Is.True);
        Assert.That(s.Binder.CurrentPage, Is.Null);
        Assert.That(s.Binder.RefreshNow(), Is.True);
        var next = s.Binder.CurrentPage;
        Assert.That(next, Is.Not.SameAs(first));
        Assert.That(next.Generation, Is.Not.SameAs(first.Generation));
        Assert.That(s.Binder.BookRoot, Is.SameAs(book));
        Assert.That(s.Binder.TryGetCard(first, 0, out _), Is.False);
        Assert.That(s.Binder.TryTurnPage(first, 1, s.Mouse), Is.False);
        Assert.That(s.Binder.TryGetCard(next, 0, out _), Is.True);
    }

    [Test]
    public void HomeAndDisabledBinderRetireAllOwnedVisuals()
    {
        using var s = new Scope();
        s.Claim();
        Assert.That(s.Composition.RefreshNow(), Is.True);
        Assert.That(s.Binder.RefreshNow(), Is.False);
        Assert.That(s.Binder.PageCanvas, Is.Null);
        Assert.That(s.Composition.TryOpenSetup(s.Composition.CurrentBinding), Is.True);
        Assert.That(s.Binder.RefreshNow(), Is.True);
        var first = s.Binder.CurrentPage;
        s.Binder.SetPresentationEnabled(false);
        Assert.That(s.Binder.CurrentPage, Is.Null);
        Assert.That(s.Binder.PageCanvas, Is.Null);
        s.Binder.SetPresentationEnabled(true);
        Assert.That(s.Binder.RefreshNow(), Is.True);
        Assert.That(s.Binder.CurrentPage, Is.Not.SameAs(first));
        Assert.That(s.Composition.TryBackHome(s.Composition.CurrentBinding), Is.True);
        Assert.That(s.Binder.RefreshNow(), Is.False);
        Assert.That(s.Binder.BookRoot, Is.Null);
        Assert.That(s.Binder.PageCanvas, Is.Null);
    }

    [Test]
    public void RenderControlsOptOutAndRestoreDoesNotRebindCards()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Binder.RefreshNow(), Is.True);
        var page = s.Binder.CurrentPage;
        s.Binder.SetRenderPageControls(false);
        Assert.That(s.Binder.RefreshNow(), Is.True);
        Assert.That(s.Binder.PageCanvas, Is.Null);
        Assert.That(s.Binder.CurrentPage, Is.SameAs(page));
        s.Binder.SetRenderPageControls(true);
        Assert.That(s.Binder.RefreshNow(), Is.True);
        Assert.That(s.Binder.PageCanvas, Is.Not.Null);
        Assert.That(s.Binder.CurrentPage, Is.SameAs(page));
        s.Binder.SetRenderBinder(false);
        Assert.That(s.Binder.RefreshNow(), Is.False);
        Assert.That(s.Binder.PageCanvas, Is.Null);
        s.Binder.SetRenderBinder(true);
        Assert.That(s.Binder.RefreshNow(), Is.True);
        Assert.That(s.Binder.CurrentPage, Is.Not.SameAs(page));
    }

    [Test]
    public void LostInputOwnershipInvalidatesBinderEvenBeforeRefresh()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Binder.RefreshNow(), Is.True);
        var page = s.Binder.CurrentPage;
        Assert.That(s.Binder.TryGetCard(page, 0, out var card), Is.True);
        s.Driver.ReleaseInput();
        Assert.That(s.Binder.CurrentPage, Is.Null);
        Assert.That(card.CurrentBinding, Is.Null);
        Assert.That(s.Binder.TryGetCard(page, 0, out _), Is.False);
        Assert.That(s.Binder.RefreshNow(), Is.False);
        Assert.That(s.Binder.PageCanvas, Is.Null);
    }

    [Test]
    public void MatchAndResultsNeverRetainBinder()
    {
        using var s = new Scope();
        s.OpenSetup();
        Assert.That(s.Binder.RefreshNow(), Is.True);
        s.Confirm(0);
        s.Confirm(1);
        Assert.That(s.Composition.TryLaunch(s.Composition.CurrentBinding), Is.True);
        Assert.That(s.Binder.RefreshNow(), Is.False);
        Assert.That(s.Binder.BookRoot, Is.Null);
        s.Stop();
        Assert.That(s.Binder.RefreshNow(), Is.False);
        Assert.That(s.Binder.PageCanvas, Is.Null);
    }
}
#endif
